"""Plays one persona run on a running game, and a batch of runs over a pool of games.

A run: restart with the seed into the persona's start mode, then loop: read `state detail:"full"`, run the
code checks, ask the brain for a move, send the move's commands. It ends when the frame budget is spent,
Player mode runs out of boids, the game faults (assert/crash), or the game dies.
"""

import json
import os
import queue
import random
import threading
import time
from collections import Counter

from playtest import faults, jev
from playtest.client import ProtocolError
from playtest.macros import MACROS, SPRINT_COOLDOWN_FRAMES, View, candidates, num

ARENA_SLACK = 64.0
MIN_OPACITY, MAX_OPACITY = 0.4, 1.0
MODE_AFTER_CLICK = {"Player Mode": "Player", "Simulation Mode": "Simulation", "Options": "Options", "Back": "None"}
MAX_SIM_BOIDS = 1000


class RunLog:
    """One JSONL file per run. Every line goes through jev.redact, so the API key can never land on disk."""

    def __init__(self, path):
        self.path = path
        self._f = open(path, "w", encoding="utf-8")

    def write(self, kind, **fields):
        line = json.dumps({"t": kind, **fields}, separators=(",", ":"), default=str)
        self._f.write(jev.redact(line) + "\n")

    def close(self):
        self._f.close()


def digest(reply):
    """A short reply for the log: enough to follow the run, without boid lists or stacks."""
    if not isinstance(reply, dict):
        return reply
    d = {k: reply[k] for k in ("ok", "frame", "mode", "error", "event", "msg", "seed") if k in reply}
    if "boids" in reply:
        b = reply["boids"]
        d["boids"] = {k: b.get(k) for k in ("count", "fleeing", "eatenTotal")}
    if reply.get("player"):
        p = reply["player"]
        d["player"] = {k: p.get(k) for k in ("x", "y", "flight", "opacity", "inCloud", "inTrees")}
    if "buttons" in reply:
        d["buttons"] = [b.get("text") for b in reply["buttons"]]
    if "sliders" in reply:
        d["sliders"] = reply["sliders"]
    if "name" in reply and "value" in reply:
        d.update(name=reply["name"], value=reply["value"])
    return d


class Checks:
    """Exact rules checked in code from what the client sees. A failure is an anomaly in the report, not an issue:
    the game's own invariants are the asserts that file issues."""

    def __init__(self, log):
        self.log = log
        self.counts = Counter()
        self.first = {}
        self.round_total = None

    def fail(self, name, detail, frame=None):
        self.counts[name] += 1
        self.first.setdefault(name, {"detail": detail, "frame": frame})
        if self.counts[name] <= 3:
            self.log.write("check", name=name, detail=detail, frame=frame)

    def new_round(self):
        self.round_total = None

    def on_state(self, st):
        frame = st.get("frame")
        p, boids = st.get("player"), st.get("boids") or {}
        if st.get("mode") != "Player" or not p:
            return
        values = [p.get(k) for k in ("x", "y", "vx", "vy", "opacity")]
        if any(isinstance(v, str) for v in values):
            self.fail("player value not finite", str(values), frame)
            return
        arena = st.get("arena") or {}
        x, y = num(p["x"]), num(p["y"])
        if not (-ARENA_SLACK <= x <= num(arena.get("w"), 1280) + ARENA_SLACK
                and -ARENA_SLACK <= y <= num(arena.get("h"), 720) + ARENA_SLACK):
            self.fail("player outside arena", f"({x:.0f}, {y:.0f})", frame)
        o = num(p["opacity"])
        if not (MIN_OPACITY - 1e-4 <= o <= MAX_OPACITY + 1e-4):
            self.fail("player opacity out of range", f"{o}", frame)
        total = int(boids.get("count") or 0) + int(boids.get("eatenTotal") or 0)
        if self.round_total is None:
            self.round_total = total
        elif total != self.round_total:
            self.fail("boids + eaten changed within a round", f"{self.round_total} -> {total}", frame)
            self.round_total = total

    def on_reply(self, cmd, reply, before):
        if reply.get("ok") is not True:
            return
        name = cmd["cmd"]
        if name == "hold" and "Escape" in cmd.get("keys", []) and reply.get("mode") != "None":
            self.fail("Escape did not return to the menu", f"mode {reply.get('mode')}", reply.get("frame"))
        elif name == "click" and cmd["target"] in MODE_AFTER_CLICK:
            want = MODE_AFTER_CLICK[cmd["target"]]
            if reply.get("mode") != want:
                self.fail(f"click {cmd['target']} did not open {want}", f"mode {reply.get('mode')}")
        elif name == "ui":
            for s in reply.get("sliders", []):
                if not (num(s.get("min")) <= num(s.get("value"), float("nan")) <= num(s.get("max"))):
                    self.fail("slider value outside its range", json.dumps(s))

    def on_sim_count(self, target, before, after):
        n = int(target[1:])
        want = before + n if target.startswith("+") else max(before - n, 0)
        if target.startswith("+") and want > MAX_SIM_BOIDS:
            return
        if after != want:
            self.fail(f"Simulation {target[0]}N changed the count wrongly", f"{target}: {before} -> {after}, expected {want}")


class RunContext:
    def __init__(self, frame_budget):
        self.frame_budget = frame_budget
        self.frames = 0
        self.last_sprint = -10 ** 9
        self.recent = []

    @property
    def remaining(self):
        return self.frame_budget - self.frames


def clip_to_budget(cmds, remaining):
    """Commands trimmed so their frames fit what is left of the run's budget."""
    out = []
    for cmd in cmds:
        if cmd["cmd"] in ("hold", "step"):
            if remaining <= 0:
                break
            cmd = dict(cmd, frames=min(cmd["frames"], remaining))
            remaining -= cmd["frames"]
        out.append(cmd)
    return out


def situation(view, ctx):
    s = view.summary()
    s["time"] = {"secondsPlayed": round(ctx.frames / 60), "secondsLeft": round(ctx.remaining / 60)}
    if view.mode == "Player":
        s["sprintReady"] = ctx.frames - ctx.last_sprint >= SPRINT_COOLDOWN_FRAMES
    s["recentMoves"] = ctx.recent[-4:]
    return s


def play(game, persona, seed, brain, rng, frame_budget, log, max_seconds=900.0):
    """One run. Returns its result dict; a fault reply is in result["fault"]."""
    ctx = RunContext(frame_budget)
    checks = Checks(log)
    moves = Counter()
    sources = Counter()
    result = {"persona": persona.name, "seed": seed, "brain": brain.name, "outcome": "time",
              "eaten": 0, "errors": 0, "restarts": 0, "modes": Counter(), "eatenBy10s": []}
    started = time.monotonic()
    last_eaten, round_live = 0, False

    def send(cmd):
        reply = game.request(cmd)
        log.write("cmd", req=cmd, reply=digest(reply))
        return reply

    def observe(st):
        """Counts what was eaten since the last read (eatenTotal restarts at 0 with each round)."""
        nonlocal last_eaten, round_live
        view = View(st)
        result["modes"][view.mode] += 1
        checks.on_state(st)
        if view.mode == "Player":
            eaten_now = view.eaten_total
            result["eaten"] += eaten_now - last_eaten if round_live and eaten_now >= last_eaten else eaten_now
            last_eaten, round_live = eaten_now, True
        else:
            round_live, last_eaten = False, 0
            checks.new_round()
        if ctx.recent and "eatenDuringMove" not in ctx.recent[-1]:
            ctx.recent[-1]["eatenDuringMove"] = result["eaten"] - ctx.recent[-1].pop("eatenBefore")
        return view

    def sample_eaten():
        # Eaten so far at each 10 s of run frames, read at the first state after the mark
        while ctx.frames >= len(result["eatenBy10s"]) * 600 + 600:
            result["eatenBy10s"].append(result["eaten"])

    def finish(outcome, fault=None):
        result.update(outcome=outcome, frames=ctx.frames, moves=dict(moves), sources=dict(sources),
                      checks=dict(checks.counts), checkFirst=checks.first, modes=dict(result["modes"]),
                      wallSeconds=round(time.monotonic() - started, 1))
        if fault is not None:
            result["fault"] = fault
        log.write("end", **{k: v for k, v in result.items() if k != "fault"})
        return result

    try:
        reply = send({"cmd": "restart", "seed": seed, "mode": persona.start})
        if faults.is_fault(reply):
            return finish("fault", reply)
        while ctx.remaining > 0:
            if time.monotonic() - started > max_seconds:
                return finish("wall_timeout")
            st = game.request({"cmd": "state", "detail": "full"})
            log.write("state", reply=digest(st))
            if st.get("ok") is not True:
                result["errors"] += 1
                return finish("error")
            view = observe(st)
            sample_eaten()
            if view.mode == "Player" and view.boid_count == 0:
                return finish("cleared")

            cands = candidates(persona.moves, view.mode, game.hello.get("version", 1))
            decision = brain.decide(persona, cands, situation(view, ctx))
            moves[decision.move] += 1
            sources[decision["source"]] += 1
            log.write("decision", frame=st.get("frame"), mode=view.mode, candidates=cands, **decision)

            macro = MACROS[decision.move]
            ui = {}
            if macro.slider_move:
                ui_cmd = {"cmd": "ui"}
                ui = send(ui_cmd)
                checks.on_reply(ui_cmd, ui, view)
                if ui.get("ok") is not True:
                    result["errors"] += 1
                    ui = {}
            for cmd in clip_to_budget(macro.commands(view, rng, ui), ctx.remaining):
                reply = send(cmd)
                if faults.is_fault(reply):
                    if cmd["cmd"] in ("hold", "step"):
                        ctx.frames += cmd["frames"]
                    # A faulted game still answers state: count the bites of this move's earlier commands
                    st = game.request({"cmd": "state"})
                    if st.get("ok") is True:
                        observe(st)
                    return finish("fault", reply)
                if reply.get("ok") is not True:
                    result["errors"] += 1
                    break
                if cmd["cmd"] in ("hold", "step"):
                    ctx.frames += cmd["frames"]
                    if "LeftShift" in cmd.get("pressFirst", []) + cmd.get("keys", []):
                        ctx.last_sprint = ctx.frames
                if cmd["cmd"] == "restart" or (cmd["cmd"] == "hold" and "Escape" in cmd["keys"]) \
                        or (cmd["cmd"] == "click" and cmd["target"] == "Player Mode"):
                    round_live, last_eaten = False, 0
                    checks.new_round()
                    result["restarts"] += cmd["cmd"] == "restart"
                if cmd["cmd"] == "click" and cmd["target"][:1] in "+-" and view.mode == "Simulation":
                    after = send({"cmd": "state"})
                    checks.on_sim_count(cmd["target"], view.boid_count, (after.get("boids") or {}).get("count"))
                    view = View(after)
                checks.on_reply(cmd, reply, view)
            ctx.recent.append({"move": decision.move, "mode": view.mode, "eatenBefore": result["eaten"]})
        st = game.request({"cmd": "state"})
        log.write("state", reply=digest(st))
        if st.get("ok") is True:
            observe(st)
            sample_eaten()
        return finish("time")
    except ProtocolError as ex:
        result["error"] = str(ex)
        return finish("died")


def fault_record(reply, result, log_path):
    return {
        "hash": faults.stack_hash(reply),
        "signature": faults.signature(reply),
        "title": faults.title(reply),
        "event": reply.get("event"), "msg": reply.get("msg"), "type": faults.exception_type(reply),
        "seed": reply.get("seed"), "frame": reply.get("frame"), "stack": reply.get("stack"),
        "repro": reply.get("repro") or [], "reproTruncated": bool(reply.get("reproTruncated")),
        "persona": result["persona"], "brain": result["brain"], "runSeed": result["seed"], "log": str(log_path),
    }


RETIRE_GAME_AFTER = ("died", "error", "wall_timeout", "runner_error")
FAILED_OUTCOMES = ("died", "launch_failed", "runner_error")


class Batch:
    """Runs (persona, seed) jobs over `parallel` games. Each worker owns one game process and reuses it through
    `restart`; a game that dies is replaced before the next job."""

    def __init__(self, launcher, out_dir, make_brain, frame_budget, parallel, judge=None, max_run_seconds=900.0,
                 echo=print):
        self.launcher = launcher
        self.out_dir = out_dir
        self.make_brain = make_brain
        self.frame_budget = frame_budget
        self.parallel = parallel
        self.judge = judge
        self.max_run_seconds = max_run_seconds
        self.echo = echo
        self.results = []
        self.faults = []
        self.brain_stats = []
        self._lock = threading.Lock()
        self._stopping = threading.Event()

    def run(self, jobs):
        work = queue.Queue()
        for job in jobs:
            work.put(job)
        workers = [threading.Thread(target=self._worker, args=(work,), daemon=True)
                   for _ in range(max(1, min(self.parallel, len(jobs))))]
        for w in workers:
            w.start()
        try:
            for w in workers:
                while w.is_alive():
                    w.join(0.5)
        except BaseException:
            # Ctrl-C or SIGTERM: no new jobs start while the launcher stops the games
            self._stopping.set()
            raise
        self.results.sort(key=lambda r: (r["persona"], r["seed"]))
        return self.results

    def _worker(self, work):
        game = None
        try:
            while not self._stopping.is_set():
                try:
                    persona, seed = work.get_nowait()
                except queue.Empty:
                    return
                if game is None or not game.alive:
                    if game is not None:
                        self.launcher.stop(game)
                    try:
                        game = self.launcher.start(seed)
                    except Exception as ex:
                        self._record({"persona": persona.name, "seed": seed, "brain": "-", "outcome": "launch_failed",
                                      "error": str(ex)}, None)
                        game = None
                        continue
                try:
                    outcome = self._one(game, persona, seed)
                except Exception as ex:  # a runner bug ends this job, not the worker and its queue
                    outcome = "runner_error"
                    self._record({"persona": persona.name, "seed": seed, "brain": "-", "outcome": outcome,
                                  "error": jev.redact(f"{type(ex).__name__}: {ex}")}, None)
                    self.echo(f"{persona.name}-seed{seed}: runner error {type(ex).__name__}: {ex}")
                if outcome in RETIRE_GAME_AFTER:
                    # The connection may be unusable (a reply timed out) even while the process lives
                    self.launcher.stop(game)
                    game = None
        finally:
            if game is not None:
                self.launcher.stop(game)

    def _one(self, game, persona, seed):
        name = f"{persona.name}-seed{seed}"
        brain = self.make_brain(persona, seed)
        rng = random.Random(f"macro:{persona.name}:{seed}")
        log = RunLog(self.out_dir / f"{name}.jsonl")
        try:
            log.write("start", persona=persona.name, seed=seed, brain=brain.name, port=game.port,
                      frameBudget=self.frame_budget, pid=os.getpid())
            result = play(game, persona, seed, brain, rng, self.frame_budget, log, self.max_run_seconds)
            if self.judge:
                result["judge"] = self.judge(persona, result)
                log.write("judge", **result["judge"])
        finally:
            log.close()
        result["log"] = log.path.name
        if getattr(brain, "stats", None):
            result["jev"] = summarize_brain(brain.stats)
        fault = result.pop("fault", None)
        self._record(result, fault and fault_record(fault, result, log.path), getattr(brain, "stats", None))
        msg = f"{name}: {result['outcome']}, {result.get('frames', 0)} frames, {result.get('eaten', 0)} eaten"
        if fault:
            msg += f" ({fault.get('event')}: {fault.get('msg')})"
        self.echo(msg)
        return result["outcome"]

    def _record(self, result, fault, stats=None):
        with self._lock:
            if fault:
                result["faultHash"] = fault["hash"]
                self.faults.append(fault)
            self.results.append(result)
            if stats:
                self.brain_stats.append(stats)


def summarize_brain(stats):
    conf = stats["confidences"]
    lat = sorted(stats["latencies"])
    return {
        "requests": stats["requests"], "answers": stats["answers"], "fallbacks": dict(stats["fallbacks"]),
        "meanConfidence": round(sum(conf) / len(conf), 3) if conf else None,
        "latencyP50Ms": round(lat[len(lat) // 2] * 1000) if lat else None,
        "latencyP95Ms": round(lat[min(len(lat) - 1, int(len(lat) * 0.95))] * 1000) if lat else None,
        "inputTokens": stats["input_tokens"],
    }


def parse_seeds(text):
    """"1-5", "3", "1,4,9-11" -> list of ints."""
    seeds = []
    for part in str(text).split(","):
        part = part.strip()
        if "-" in part:
            lo, hi = (int(x) for x in part.split("-", 1))
            if hi < lo:
                raise ValueError(f"seed range {part} runs backwards")
            seeds.extend(range(lo, hi + 1))
        elif part:
            seeds.append(int(part))
    if not seeds:
        raise ValueError("no seeds given")
    return seeds

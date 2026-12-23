"""python3 -m playtest run|replay|report (see playtest/README.md)."""

import argparse
import json
import math
import os
import random
import shlex
import signal
import subprocess
import sys
import time
from datetime import datetime
from pathlib import Path

from playtest import brains, issues, jev, personas as personas_mod, report, runner
from playtest.launcher import DEFAULT_DLL, REPO_ROOT, Launcher, dotnet_command

RUNS_DIR = REPO_ROOT / ".agent" / "Playtest" / "runs"
# The caps stop a runaway batch; they are not a cost limit (5000 requests is about $0.20 at the standard rate).
# A glutton decides about 100 times per game minute, so 150 per minute keeps whole runs on Jev.
DEFAULT_JEV_PER_RUN_MINUTE = 150
DEFAULT_JEV_PER_BATCH = 5000
DEFAULT_MIN_CONFIDENCE = 0.25


def _sigterm(signum, frame):
    raise SystemExit(128 + signum)


def game_command(args):
    if args.game_cmd:
        return shlex.split(args.game_cmd)
    if args.build:
        subprocess.run(["dotnet", "build", "-c", "Release"], cwd=REPO_ROOT, check=True)
    return dotnet_command(args.dll)


def add_game_args(p):
    p.add_argument("--dll", default=str(DEFAULT_DLL), help="Boids.dll to run (default: the Release build)")
    p.add_argument("--build", action="store_true", help="run `dotnet build -c Release` first")
    p.add_argument("--game-cmd", help="argv prefix instead of `dotnet <dll>`, e.g. a fake game for pipeline tests")


def judge_summary(persona, result):
    return {
        "persona": {"name": persona.name, "goal": persona.description},
        "outcome": result["outcome"], "gameSeconds": round(result.get("frames", 0) / 60),
        "boidsEaten": result.get("eaten", 0), "boidsAtRoundStart": 150 if persona.start == "Player" else None,
        "eatenAfterEach10s": result.get("eatenBy10s", []), "movesUsed": result.get("moves", {}),
        "screensVisited": result.get("modes", {}), "restarts": result.get("restarts", 0),
        "refusedCommands": result.get("errors", 0),
    }


def cmd_run(args):
    all_personas = personas_mod.load(args.personas_file)
    chosen = personas_mod.select(all_personas, args.personas)
    seeds = runner.parse_seeds(args.seeds)
    key = os.environ.get(jev.KEY_ENV)
    if (args.brain == "jev" or args.judge) and not key:
        print(f"--brain jev and --judge need {jev.KEY_ENV} in the environment", file=sys.stderr)
        return 2
    prefix = game_command(args)

    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    out = Path(args.out) if args.out else RUNS_DIR / stamp
    out.mkdir(parents=True, exist_ok=True)
    frame_budget = max(1, round(args.minutes * 3600))
    if args.jev_max_per_run is None:
        args.jev_max_per_run = max(1, math.ceil(DEFAULT_JEV_PER_RUN_MINUTE * args.minutes))

    batch_budget = jev.Budget(args.jev_max_per_batch)
    client = jev.JevClient(key, model=args.model, timeout=args.jev_timeout) if key else None
    shared = {}

    def make_brain(persona, seed):
        rng = random.Random(f"brain:{persona.name}:{seed}")
        if args.brain == "random":
            return brains.RandomBrain(rng)
        # With --judge, one of the run's requests is kept for the judge, so the per-run cap holds for both
        moves_cap = max(0, args.jev_max_per_run - (1 if args.judge else 0))
        return brains.JevBrain(client, jev.RunBudget(batch_budget, moves_cap), rng, args.min_confidence, shared)

    def judge(persona, result):
        if shared.get("disabled"):
            return {"error": f"Jev off for this batch after {shared['disabled']}"}
        try:
            budget = jev.RunBudget(batch_budget, min(1, args.jev_max_per_run))
            return brains.judge_run(client, budget, judge_summary(persona, result))
        except jev.JevError as ex:
            if ex.auth:
                shared["disabled"] = f"http {ex.status}"
            return {"error": ex.reason}

    config = {"personas": [p.name for p in chosen], "seeds": args.seeds, "brain": args.brain,
              "minutes": args.minutes, "frameBudget": frame_budget, "parallel": args.parallel,
              "minConfidence": args.min_confidence, "jevMaxPerRun": args.jev_max_per_run,
              "jevMaxPerBatch": args.jev_max_per_batch, "model": args.model, "judge": args.judge,
              "fileIssues": not args.no_file, "repo": args.repo, "gameCmd": prefix}
    (out / "config.json").write_text(json.dumps(config, indent=2))
    print(f"batch {stamp}: {len(chosen)} personas x {len(seeds)} seeds, brain {args.brain}, logs in {out}")

    started = time.monotonic()
    jobs = [(p, s) for p in chosen for s in seeds]
    with Launcher(prefix, log_dir=out / "games") as launcher:
        batch = runner.Batch(launcher, out, make_brain, frame_budget, args.parallel,
                             judge=judge if args.judge else None, max_run_seconds=args.max_run_seconds)
        results = batch.run(jobs)

        groups = issues.group_faults(batch.faults)
        for g in groups:
            fdir = out / "faults"
            fdir.mkdir(exist_ok=True)
            (fdir / f"{g['hash']}.jsonl").write_text(issues.repro_jsonl(g["fault"]["repro"]))
        gh = issues.GitHub(args.repo)
        fault_outcomes = issues.process(groups, launcher, gh, stamp, file_issues=not args.no_file) if groups else []

    summary = {"batch": stamp, "commit": issues.git_commit(), "config": config, "results": results,
               "faults": fault_outcomes, "jev": report.jev_totals(results, batch.brain_stats) if args.brain == "jev"
               or args.judge else None, "wallSeconds": round(time.monotonic() - started, 1)}
    report.write_summary(out / "summary.json", summary)
    text = report.render(summary)
    (out / "report.md").write_text(text)
    print(text)
    print(f"report: {out / 'report.md'}")
    return 1 if any(r["outcome"] in runner.FAILED_OUTCOMES for r in results) else 0


def cmd_replay(args):
    with open(args.file, encoding="utf-8") as f:
        repro = [json.loads(line) for line in f if line.strip()]
    with Launcher(game_command(args)) as launcher:
        result = issues.replay(repro, launcher)
    print(json.dumps(result, indent=2))
    return 1 if result.get("hash") else 0


def cmd_report(args):
    d = Path(args.dir)
    summary = json.loads((d / "summary.json").read_text())
    text = report.render(summary)
    (d / "report.md").write_text(text)
    print(text)
    return 0


def main(argv=None):
    signal.signal(signal.SIGTERM, _sigterm)
    parser = argparse.ArgumentParser(prog="python3 -m playtest", description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)

    r = sub.add_parser("run", help="play a batch of persona runs")
    r.add_argument("--personas", default="all", help="comma list, or all (default)")
    r.add_argument("--personas-file", default=str(personas_mod.PERSONAS_FILE))
    r.add_argument("--brain", choices=["random", "jev"], default="random")
    r.add_argument("--seeds", default="1", help='e.g. "1-5" or "3,7,9-11"')
    r.add_argument("--parallel", type=int, default=2, help="game processes at once")
    r.add_argument("--minutes", type=float, default=2.0, help="game minutes per run (3600 frames each)")
    r.add_argument("--max-run-seconds", type=float, default=900.0, help="wall-clock limit per run")
    r.add_argument("--min-confidence", type=float, default=DEFAULT_MIN_CONFIDENCE,
                   help="Jev answers below this confidence fall back to random")
    r.add_argument("--jev-max-per-run", type=int,
                   help=f"default {DEFAULT_JEV_PER_RUN_MINUTE} per game minute of --minutes")
    r.add_argument("--jev-max-per-batch", type=int, default=DEFAULT_JEV_PER_BATCH)
    r.add_argument("--jev-timeout", type=float, default=15.0, help="seconds per Jev HTTP request")
    r.add_argument("--model", default=jev.DEFAULT_MODEL)
    r.add_argument("--judge", action="store_true", help="ask Jev a difficulty Score and a stalled Noul per run")
    r.add_argument("--no-file", action="store_true", help="print would-be issues instead of filing them")
    r.add_argument("--repo", default=issues.DEFAULT_REPO)
    r.add_argument("--out", help="log directory (default .agent/Playtest/runs/<stamp>)")
    add_game_args(r)
    r.set_defaults(func=cmd_run)

    p = sub.add_parser("replay", help="replay a repro JSONL in a fresh game")
    p.add_argument("file")
    add_game_args(p)
    p.set_defaults(func=cmd_replay)

    q = sub.add_parser("report", help="regenerate report.md from a batch's summary.json")
    q.add_argument("dir")
    q.set_defaults(func=cmd_report)

    args = parser.parse_args(argv)
    try:
        return args.func(args)
    except (ValueError, FileNotFoundError) as ex:
        print(f"error: {ex}", file=sys.stderr)
        return 2
    except KeyboardInterrupt:
        print("interrupted; games stopped", file=sys.stderr)
        return 130

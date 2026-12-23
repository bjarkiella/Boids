"""Macro moves: a named intent ("hide_in_cloud") turned into one or a few long agent-mode commands, in code.

A macro uses the latest `state detail:"full"` reply, the `ui` reply for slider moves, and a seeded random
stream, so the same replies and seed give the same commands. Brains pick macro names; the runner sends the commands, then reads the
state again. Positions: player and boids are centres, clouds and trees are top-left rectangles, y grows down.
"""

import math

FRAME_SECONDS = 1 / 60
CRUISE_PX_PER_FRAME = 240 / 60     # PlayerConstants.maxSpeed
EAT_REACH = 40.0                    # roughly PlayerEntity.EatRadius; the state does not report it
SPRINT_COOLDOWN_FRAMES = 6 * 60     # sprintTime 1 s + sprintCoolDown 5 s
LONG_IDLE_FRAMES = 700              # past ~11 s idle, the velocity that remains underflows (the old sprint ±∞ bug)
FLOCK_RADIUS = 110.0
WALL_NEAR = 60.0
MAX_FRAMES = 3600
MAX_KEYS = 16


def num(value, default=0.0):
    """A state float, or `default` when it is missing or not finite (agent mode sends "NaN"/"Infinity" strings).
    The code checks flag those values; the macros just need a usable number."""
    try:
        x = float(value)
    except (TypeError, ValueError):
        return default
    return x if math.isfinite(x) else default


class View:
    """Helpers over one state reply."""

    def __init__(self, state):
        self.state = state
        self.mode = state.get("mode")
        arena = state.get("arena") or {}
        self.w = num(arena.get("w"), 1280.0)
        self.h = num(arena.get("h"), 720.0)
        self.player = state.get("player")
        boids = state.get("boids") or {}
        self.boid_count = int(boids.get("count") or 0)
        self.fleeing = int(boids.get("fleeing") or 0)
        self.eaten_total = int(boids.get("eatenTotal") or 0)
        self.boids = [(num(b.get("x")), num(b.get("y"))) for b in boids.get("list") or []]
        self.clouds = state.get("clouds") or []
        self.trees = state.get("trees") or []

    @property
    def pos(self):
        p = self.player or {}
        return num(p.get("x"), self.w / 2), num(p.get("y"), self.h / 2)

    def clamp(self, x, y, margin=24.0):
        return min(max(x, margin), self.w - margin), min(max(y, margin), self.h - margin)

    def offset(self, target):
        px, py = self.pos
        return target[0] - px, target[1] - py

    def _nearest_rect(self, rects):
        best = None
        for r in rects:
            cx, cy = self.clamp(num(r.get("x")) + num(r.get("w")) / 2, num(r.get("y")) + num(r.get("h")) / 2)
            d = math.dist(self.pos, (cx, cy))
            if best is None or d < best[0]:
                best = (d, (cx, cy))
        return best[1] if best else None

    def nearest_cloud(self):
        return self._nearest_rect(self.clouds)

    def nearest_tree(self):
        return self._nearest_rect(self.trees)

    def nearest_boid(self):
        if not self.boids:
            return None
        return min(self.boids, key=lambda b: math.dist(self.pos, b))

    def flocks(self, radius=FLOCK_RADIUS):
        """Greedy clusters as (centre, size), biggest first: take the boid with most neighbours, remove them, repeat."""
        left = list(self.boids)
        found = []
        while left:
            best = max(left, key=lambda b: sum(1 for o in left if math.dist(b, o) <= radius))
            members = [o for o in left if math.dist(best, o) <= radius]
            cx = sum(m[0] for m in members) / len(members)
            cy = sum(m[1] for m in members) / len(members)
            found.append(((cx, cy), len(members)))
            left = [o for o in left if math.dist(best, o) > radius]
        return found

    def nearest_flock(self, min_size=3):
        flocks = [f for f in self.flocks() if f[1] >= min_size] or self.flocks()
        if not flocks:
            return None
        # Bigger flocks are worth a longer trip: distance per boid
        return min(flocks, key=lambda f: math.dist(self.pos, f[0]) / math.sqrt(f[1]))

    def nearest_wall(self):
        x, y = self.pos
        walls = {"Left": x, "Right": self.w - x, "Up": y, "Down": self.h - y}
        key = min(walls, key=walls.get)
        return key, walls[key]

    def summary(self):
        """The compact facts a brain sees (and the Jev state is built from)."""
        out = {"mode": self.mode, "boidsLeft": self.boid_count, "fleeing": self.fleeing, "eatenTotal": self.eaten_total}
        if self.player is None:
            return out
        p = self.player
        wall, wall_d = self.nearest_wall()
        out["player"] = {
            "x": round(self.pos[0]), "y": round(self.pos[1]), "flight": p.get("flight"),
            "opacity": round(num(p.get("opacity"), 1.0), 2), "inCloud": bool(p.get("inCloud")),
            "inTrees": bool(p.get("inTrees")), "nearestWall": wall.lower(), "wallDistance": round(wall_d),
        }
        for name, target in (("nearestCloud", self.nearest_cloud()), ("nearestTree", self.nearest_tree()),
                             ("nearestBoid", self.nearest_boid())):
            if target:
                dx, dy = self.offset(target)
                out[name] = {"dx": round(dx), "dy": round(dy), "distance": round(math.hypot(dx, dy))}
        flock = self.nearest_flock()
        if flock:
            dx, dy = self.offset(flock[0])
            out["nearestFlock"] = {"dx": round(dx), "dy": round(dy), "distance": round(math.hypot(dx, dy)), "size": flock[1]}
        return out


def keys_toward(dx, dy, deadzone=8.0, diagonal=0.4):
    """Arrow keys for a direction (y down). A minor axis under `diagonal` of the major one is dropped."""
    keys = []
    big = max(abs(dx), abs(dy))
    if big < deadzone:
        return keys
    if abs(dx) >= deadzone and abs(dx) >= diagonal * big:
        keys.append("Right" if dx > 0 else "Left")
    if abs(dy) >= deadzone and abs(dy) >= diagonal * big:
        keys.append("Down" if dy > 0 else "Up")
    return keys


def travel_frames(distance, lo=6, hi=120):
    # About half a second to reach cruise speed, then 4 px per frame
    return int(min(max(distance / CRUISE_PX_PER_FRAME + 15, lo), hi))


def hold(keys, frames, press_first=None):
    """A hold command. With press_first it runs at least 2 frames, so the pressed keys are up on its last frame and
    the next command's press is a new edge (a 1-frame press followed by another would read as one press)."""
    press_first = list(dict.fromkeys(press_first or []))[:MAX_KEYS]
    keys = [k for k in dict.fromkeys(keys) if k not in press_first][:MAX_KEYS - len(press_first)]
    frames = int(min(max(frames, 2 if press_first else 1), MAX_FRAMES))
    cmd = {"cmd": "hold", "keys": keys, "frames": frames}
    if press_first:
        cmd["pressFirst"] = press_first
    return cmd


def step(frames):
    return {"cmd": "step", "frames": int(min(max(frames, 1), MAX_FRAMES))}


def click(target):
    return {"cmd": "click", "target": target}


def _toward(view, target, rng, hi=120):
    if target is None:
        return []
    dx, dy = view.offset(target)
    keys = keys_toward(dx, dy)
    if not keys:
        return []
    return [hold(keys, travel_frames(math.hypot(dx, dy), hi=hi))]


def _random_keys(rng):
    return rng.choice([["Up"], ["Down"], ["Left"], ["Right"], ["Up", "Left"], ["Up", "Right"],
                       ["Down", "Left"], ["Down", "Right"]])


def _bites(keys, count, gap):
    """`count` eat presses while moving along `keys`: Space is down on each hold's first frame only, so each is an edge."""
    return [hold(keys, gap, press_first=["Space"]) for _ in range(count)]


# ── Player-mode moves ───────────────────────────────────────────────────────

def m_wait(view, rng, ctx):
    return [step(rng.randint(30, 90))]


def m_wander(view, rng, ctx):
    return [hold(_random_keys(rng), rng.randint(30, 90))]


def m_hide_in_cloud(view, rng, ctx):
    return _toward(view, view.nearest_cloud(), rng) or [step(20)]


def m_hide_in_trees(view, rng, ctx):
    return _toward(view, view.nearest_tree(), rng) or [step(20)]


def m_ambush(view, rng, ctx):
    """Sit still; bite if a boid is close, else keep waiting."""
    boid = view.nearest_boid()
    if boid and math.dist(view.pos, boid) <= EAT_REACH * 1.5:
        keys = keys_toward(*view.offset(boid), deadzone=2.0)
        return [hold(keys, 4, press_first=["Space"]), step(20)]
    return [step(rng.randint(20, 45))]


def m_stalk_flock(view, rng, ctx):
    flock = view.nearest_flock()
    if not flock:
        return [step(30)]
    keys = keys_toward(*view.offset(flock[0]))
    if not keys:
        return [step(20)]
    return [hold(keys, rng.randint(12, 24)), step(rng.randint(8, 16))]


def m_chase_nearest(view, rng, ctx):
    boid = view.nearest_boid()
    if not boid:
        return [step(30)]
    dx, dy = view.offset(boid)
    keys = keys_toward(dx, dy, deadzone=2.0) or _random_keys(rng)
    frames = travel_frames(math.hypot(dx, dy), lo=4, hi=40)
    return [hold(keys, frames)] + _bites(keys, 2, 4)


def m_spam_eat(view, rng, ctx):
    boid = view.nearest_boid()
    keys = keys_toward(*view.offset(boid), deadzone=2.0) if boid else []
    return _bites(keys, rng.randint(5, 8), 2)


def m_sprint_and_eat(view, rng, ctx):
    flock = view.nearest_flock()
    target = flock[0] if flock else view.nearest_boid()
    keys = keys_toward(*view.offset(target), deadzone=2.0) if target else []
    keys = keys or _random_keys(rng)
    return [hold(keys, rng.randint(10, 20), press_first=["LeftShift"])] + _bites(keys, 3, 5)


def m_sprint_dash(view, rng, ctx):
    return [hold(_random_keys(rng), rng.randint(20, 70), press_first=["LeftShift"])]


def m_idle_then_sprint(view, rng, ctx):
    """A long idle, then a sprint: the shape of the old sprint-from-standstill bug (±∞ particle spawn)."""
    return [step(LONG_IDLE_FRAMES + rng.randint(0, 120)),
            hold(_random_keys(rng), rng.randint(1, 30), press_first=["LeftShift"])]


def m_sprint_stop_sprint(view, rng, ctx):
    """Sprint briefly, stop dead, sprint again on the next frames (cooldown edge)."""
    keys = _random_keys(rng)
    return [hold(keys, rng.randint(1, 3), press_first=["LeftShift"]), step(rng.randint(1, 5)),
            hold(keys, rng.randint(1, 10), press_first=["LeftShift"])]


def m_hug_wall(view, rng, ctx):
    wall, distance = view.nearest_wall()
    return [hold([wall], travel_frames(distance, lo=20, hi=120))]


def m_patrol_wall(view, rng, ctx):
    """Slide along the nearest wall with the wall key held, biting on the way."""
    wall, distance = view.nearest_wall()
    along = rng.choice(["Up", "Down"] if wall in ("Left", "Right") else ["Left", "Right"])
    keys = [wall, along]
    cmds = [hold([wall], travel_frames(distance, lo=4, hi=60))] if distance > WALL_NEAR else []
    return cmds + [hold(keys, rng.randint(30, 90))] + _bites(keys, 2, 6)


def m_corner_camp(view, rng, ctx):
    x, y = view.pos
    keys = ["Left" if x < view.w / 2 else "Right", "Up" if y < view.h / 2 else "Down"]
    return [hold(keys, rng.randint(60, 150)), step(rng.randint(30, 90))]


def m_escape_mid_run(view, rng, ctx):
    """Escape while moving (and maybe sprinting): leaves the round mid-flight."""
    keys = _random_keys(rng)
    first = ["LeftShift"] if rng.random() < 0.5 else None
    return [hold(keys, rng.randint(5, 40), press_first=first), hold(keys + ["Escape"], 1)]


def m_restart_round(view, rng, ctx):
    return [{"cmd": "restart", "mode": "Player"}]


# ── Menu moves ──────────────────────────────────────────────────────────────

def m_escape_to_menu(view, rng, ctx):
    return [hold(["Escape"], rng.randint(1, 3)), step(rng.randint(1, 10))]


def m_start_player(view, rng, ctx):
    return [click("Player Mode"), step(rng.randint(1, 30))]


def m_open_simulation(view, rng, ctx):
    return [click("Simulation Mode"), step(rng.randint(10, 60))]


def m_sim_add_boids(view, rng, ctx):
    return [click(rng.choice(["+1", "+10", "+100"])), step(rng.randint(5, 60))]


def m_sim_remove_boids(view, rng, ctx):
    return [click(rng.choice(["-1", "-10", "-100"])), step(rng.randint(5, 60))]


def m_sim_watch(view, rng, ctx):
    """Read the sliders (checked in code) and let the flock run."""
    return [{"cmd": "ui"}, step(rng.randint(60, 240))]


def m_move_slider(view, rng, ctx):
    options = view.mode == "Options"
    targets = []
    for slider in ctx.get("sliders", []):
        name = slider.get("name")
        if not name or (options and name not in {"Music", "Sound Effects"}):
            continue
        lo, hi, value = (num(slider.get(k), float("nan")) for k in ("min", "max", "value"))
        if lo < hi and lo <= value <= hi:
            targets.append((name, [edge for edge in (lo, hi) if edge != value]))
    cmds = []
    if targets:
        name, values = rng.choice(targets)
        cmds.append({"cmd": "slider", "name": name, "value": rng.choice(values)})
        if options:
            cmds.append(click("OK"))  # Changing volume opens a popup and resets the slider.
    return [*cmds, step(rng.randint(10, 60))]


def m_open_options(view, rng, ctx):
    return [click("Options"), {"cmd": "ui"}, step(rng.randint(1, 20))]


def m_options_back(view, rng, ctx):
    return [click("Back"), step(rng.randint(1, 10))]


def m_restart_into_simulation(view, rng, ctx):
    return [{"cmd": "restart", "mode": "Simulation"}, step(rng.randint(10, 60))]


PLAYER = frozenset({"Player"})
MENU = frozenset({"None"})
SIM = frozenset({"Simulation"})
OPTIONS = frozenset({"Options"})
WORLD = frozenset({"Player", "Simulation", "Options"})


class Macro:
    def __init__(self, name, modes, description, build, *, slider_move=False):
        self.name = name
        self.modes = modes
        self.description = description
        self.build = build
        self.slider_move = slider_move

    def commands(self, view, rng, ctx=None):
        return self.build(view, rng, ctx or {})


MACROS = {m.name: m for m in [
    Macro("wait", PLAYER | SIM, "Stay still and let the boids come", m_wait),
    Macro("wander", PLAYER, "Fly in a random direction for a second or so", m_wander),
    Macro("hide_in_cloud", PLAYER, "Fly to the nearest cloud, where the predator is hardest to see", m_hide_in_cloud),
    Macro("hide_in_trees", PLAYER, "Fly to the nearest trees, which hide the predator a little and slow it", m_hide_in_trees),
    Macro("ambush", PLAYER, "Hold still where you are and bite only if a boid comes within reach", m_ambush),
    Macro("stalk_flock", PLAYER, "Drift a short way toward the nearest big flock, then coast", m_stalk_flock),
    Macro("chase_nearest", PLAYER, "Fly straight at the nearest boid and bite twice", m_chase_nearest),
    Macro("spam_eat", PLAYER, "Press eat many times quickly toward the nearest boid", m_spam_eat),
    Macro("sprint_and_eat", PLAYER, "Sprint at the nearest flock and bite three times", m_sprint_and_eat),
    Macro("sprint_dash", PLAYER, "Sprint in a random direction", m_sprint_dash),
    Macro("idle_then_sprint", PLAYER, "Stand idle for about twelve seconds, then sprint", m_idle_then_sprint),
    Macro("sprint_stop_sprint", PLAYER, "Sprint for a frame or two, stop, and try to sprint again at once", m_sprint_stop_sprint),
    Macro("hug_wall", PLAYER, "Fly to the nearest arena edge and press against it", m_hug_wall),
    Macro("patrol_wall", PLAYER, "Slide along the nearest edge with the wall key held, biting on the way", m_patrol_wall),
    Macro("corner_camp", PLAYER, "Push into the nearest corner and sit there", m_corner_camp),
    Macro("escape_mid_run", PLAYER, "Press Escape while flying, which leaves the round for the menu", m_escape_mid_run),
    Macro("restart_round", PLAYER, "Restart the round with the same seed", m_restart_round),
    Macro("escape_to_menu", WORLD, "Press Escape to go back to the start menu", m_escape_to_menu),
    Macro("start_player", MENU, "Click Player Mode in the start menu", m_start_player),
    Macro("open_simulation", MENU, "Click Simulation Mode in the start menu", m_open_simulation),
    Macro("open_options", MENU, "Open the Options screen and read its controls", m_open_options),
    Macro("restart_into_simulation", MENU | PLAYER, "Restart straight into Simulation mode", m_restart_into_simulation),
    Macro("sim_add_boids", SIM, "Click one of the +1/+10/+100 buttons in Simulation mode", m_sim_add_boids),
    Macro("sim_remove_boids", SIM, "Click one of the -1/-10/-100 buttons in Simulation mode", m_sim_remove_boids),
    Macro("sim_watch", SIM, "Read the Simulation sliders and watch the flock for a few seconds", m_sim_watch),
    Macro("sim_set_slider", SIM, "Set a Simulation slider to one end of its range and watch the flock",
          m_move_slider, slider_move=True),
    Macro("options_set_volume", OPTIONS, "Change Music or Sound Effects volume and dismiss the popup",
          m_move_slider, slider_move=True),
    Macro("options_back", OPTIONS, "Click Back on the Options screen", m_options_back),
]}

# When a persona has no move for the current mode (it pressed Escape, say), this gets it back to play
MODE_DEFAULT = {"None": "start_player", "Simulation": "escape_to_menu", "Options": "options_back", "Player": "wait"}


def candidates(move_set, mode, protocol_version=1):
    moves = [m for m in move_set if m in MACROS and mode in MACROS[m].modes
             and (protocol_version >= 2 or not MACROS[m].slider_move)]
    return moves or [MODE_DEFAULT.get(mode, "escape_to_menu")]

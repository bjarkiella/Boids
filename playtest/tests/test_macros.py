import random
import unittest

from playtest import macros, personas
from playtest.macros import MACROS, View, keys_toward


def state(player=(640, 360), boids=(), clouds=(), trees=(), mode="Player", in_cloud=False):
    return {
        "ok": True, "frame": 0, "mode": mode, "arena": {"w": 1280, "h": 720},
        "player": None if player is None else {"x": player[0], "y": player[1], "vx": 0, "vy": 0, "flight": "Cruise",
                                               "opacity": 1, "inCloud": in_cloud, "inTrees": False},
        "boids": {"count": len(boids), "fleeing": 0, "eatenTotal": 0,
                  "list": [{"x": x, "y": y, "vx": 0, "vy": 0} for x, y in boids]},
        "clouds": [{"x": x, "y": y, "w": w, "h": h} for x, y, w, h in clouds],
        "trees": [{"x": x, "y": y, "w": w, "h": h} for x, y, w, h in trees],
    }


def run(name, st, seed=1):
    return MACROS[name].commands(View(st), random.Random(seed))


class KeysToward(unittest.TestCase):
    def test_directions(self):
        cases = [((100, 0), ["Right"]), ((-100, 0), ["Left"]), ((0, 100), ["Down"]), ((0, -100), ["Up"]),
                 ((100, 90), ["Right", "Down"]), ((-100, -50), ["Left", "Up"]),
                 ((100, 20), ["Right"]),  # minor axis under 40% of the major one is dropped
                 ((3, 2), [])]            # inside the dead zone
        for (dx, dy), keys in cases:
            with self.subTest(dx=dx, dy=dy):
                self.assertEqual(keys_toward(dx, dy), keys)


class Helpers(unittest.TestCase):
    def test_nearest_cloud_is_its_centre_clamped_into_the_arena(self):
        v = View(state(player=(100, 100), clouds=[(-60, 80, 80, 40), (900, 500, 100, 60)]))
        self.assertEqual(v.nearest_cloud(), (24.0, 100.0))

    def test_flocks_find_the_big_group(self):
        group = [(800 + i, 200 + i) for i in range(10)]
        v = View(state(player=(640, 360), boids=group + [(100, 600), (110, 610)]))
        centre, size = v.nearest_flock()
        self.assertEqual(size, 10)
        self.assertAlmostEqual(centre[0], 804.5)

    def test_not_finite_values_read_as_the_default(self):
        st = state()
        st["player"]["x"] = "NaN"
        self.assertEqual(View(st).pos, (640.0, 360.0))


class MacroCommands(unittest.TestCase):
    def test_hide_in_cloud_holds_toward_the_cloud(self):
        cmds = run("hide_in_cloud", state(player=(640, 360), clouds=[(200, 100, 100, 60)]))
        self.assertEqual(cmds, [{"cmd": "hold", "keys": ["Left", "Up"], "frames": cmds[0]["frames"]}])
        self.assertGreater(cmds[0]["frames"], 60)

    def test_sprint_and_eat_presses_sprint_then_bites_on_separate_edges(self):
        cmds = run("sprint_and_eat", state(player=(640, 360), boids=[(900, 360)] * 5))
        self.assertEqual(cmds[0]["pressFirst"], ["LeftShift"])
        self.assertEqual(cmds[0]["keys"], ["Right"])
        bites = cmds[1:]
        self.assertEqual(len(bites), 3)
        # Space only in pressFirst: down on the first frame of each hold, so every bite is a new press
        self.assertTrue(all(c["pressFirst"] == ["Space"] and "Space" not in c["keys"] for c in bites))

    def test_spam_eat_bites_with_an_edge_each_time(self):
        cmds = run("spam_eat", state(boids=[(700, 360)]))
        self.assertGreaterEqual(len(cmds), 5)
        self.assertTrue(all(c["pressFirst"] == ["Space"] for c in cmds))

    def test_idle_then_sprint_idles_past_the_underflow_point(self):
        idle, sprint = run("idle_then_sprint", state())
        self.assertEqual(idle["cmd"], "step")
        self.assertGreaterEqual(idle["frames"], macros.LONG_IDLE_FRAMES)
        self.assertEqual(sprint["pressFirst"], ["LeftShift"])

    def test_hug_wall_goes_to_the_nearest_edge(self):
        self.assertEqual(run("hug_wall", state(player=(1200, 300)))[0]["keys"], ["Right"])
        self.assertEqual(run("hug_wall", state(player=(600, 30)))[0]["keys"], ["Up"])

    def test_escape_mid_run_ends_with_escape(self):
        last = run("escape_mid_run", state())[-1]
        self.assertIn("Escape", last["keys"])

    def test_menu_moves_click_their_buttons(self):
        cases = {"start_player": "Player Mode", "open_simulation": "Simulation Mode", "open_options": "Options",
                 "options_back": "Back"}
        for move, target in cases.items():
            with self.subTest(move=move):
                self.assertEqual(run(move, state(player=None, mode="None"))[0], {"cmd": "click", "target": target})
        self.assertIn(run("sim_add_boids", state(player=None, mode="Simulation"))[0]["target"], ["+1", "+10", "+100"])

    def test_every_macro_stays_inside_the_protocol_caps(self):
        st = state(player=(30, 700), boids=[(40, 690), (1000, 100)], clouds=[(5, 5, 50, 50)], trees=[(600, 400, 112, 256)])
        for name, macro in MACROS.items():
            for seed in range(20):
                for cmd in macro.commands(View(dict(st, mode=next(iter(macro.modes)))), random.Random(seed)):
                    with self.subTest(macro=name, seed=seed, cmd=cmd):
                        if cmd["cmd"] in ("hold", "step"):
                            self.assertTrue(1 <= cmd["frames"] <= macros.MAX_FRAMES)
                        if cmd["cmd"] == "hold":
                            self.assertLessEqual(len(set(cmd["keys"]) | set(cmd.get("pressFirst", []))), macros.MAX_KEYS)

    def test_command_builders_clamp_frames_to_the_protocol_range(self):
        self.assertEqual(macros.hold(["Up"], 5000)["frames"], macros.MAX_FRAMES)
        self.assertEqual(macros.step(0)["frames"], 1)
        self.assertEqual(macros.hold(["Up"], 1)["frames"], 1)

    def test_a_press_leaves_a_release_frame_before_the_next_press(self):
        # pressFirst on a 1-frame hold would keep the key down into the next command's first frame: no new edge
        self.assertEqual(macros.hold(["Up"], 1, press_first=["LeftShift"])["frames"], 2)
        for name in ("sprint_stop_sprint", "idle_then_sprint", "sprint_dash", "spam_eat"):
            for seed in range(30):
                for cmd in run(name, state(boids=[(700, 360)]), seed):
                    if cmd.get("pressFirst"):
                        self.assertGreaterEqual(cmd["frames"], 2, (name, seed))

    def test_hold_caps_distinct_keys_across_both_lists(self):
        keys = [f"F{i}" for i in range(1, 17)]
        cmd = macros.hold(keys + ["F1"], 5, press_first=["Space", "Space"])
        self.assertEqual(cmd["pressFirst"], ["Space"])
        self.assertEqual(len(cmd["keys"]) + len(cmd["pressFirst"]), macros.MAX_KEYS)

    def test_same_state_and_seed_give_the_same_commands(self):
        st = state(boids=[(700, 300), (720, 310)], clouds=[(100, 100, 80, 40)])
        for name in MACROS:
            with self.subTest(macro=name):
                self.assertEqual(run(name, st, seed=5), run(name, st, seed=5))


class Candidates(unittest.TestCase):
    def test_only_moves_for_the_current_mode(self):
        moves = ["hide_in_cloud", "open_simulation", "sim_add_boids", "escape_to_menu"]
        self.assertEqual(macros.candidates(moves, "Player"), ["hide_in_cloud", "escape_to_menu"])
        self.assertEqual(macros.candidates(moves, "Simulation"), ["sim_add_boids", "escape_to_menu"])
        self.assertEqual(macros.candidates(moves, "None"), ["open_simulation"])

    def test_a_persona_stuck_in_a_menu_gets_back_to_play(self):
        self.assertEqual(macros.candidates(["hide_in_cloud"], "None"), ["start_player"])
        self.assertEqual(macros.candidates(["hide_in_cloud"], "Options"), ["options_back"])

    def test_shipped_personas_load_and_cover_the_required_styles(self):
        loaded = personas.load()
        for name in ("hider", "glutton", "wall-hugger", "speedrunner", "menu-masher"):
            self.assertIn(name, loaded)
            self.assertTrue(loaded[name].description)
        self.assertEqual(loaded["menu-masher"].start, "None")


if __name__ == "__main__":
    unittest.main()

import random
import unittest

from playtest import brains, personas, runner


class NullLog:
    def __init__(self):
        self.lines = []

    def write(self, kind, **fields):
        self.lines.append((kind, fields))


def player_state(count=150, eaten=0, x=640, y=360, opacity=1):
    return {"mode": "Player", "frame": 1, "arena": {"w": 1280, "h": 720},
            "player": {"x": x, "y": y, "vx": 0, "vy": 0, "opacity": opacity},
            "boids": {"count": count, "eatenTotal": eaten}}


class SliderMoves(unittest.TestCase):
    def play(self, mode, version, sliders, errors=0):
        class Game:
            hello = {} if version is None else {"version": version}
            commands = []

            def request(self, cmd):
                if len(self.commands) >= 10:
                    raise AssertionError("the move never spent its one-frame budget")
                self.commands.append(cmd)
                if cmd["cmd"] == "ui":
                    return {"ok": False, "error": "read refused"} if sliders is None else {"ok": True, "sliders": sliders}
                return {"ok": True, "mode": mode}

        class Brain:
            name = "test"

            def decide(self, persona, choices, situation):
                preferred = ("sim_set_slider", "options_set_volume", "sim_remove_boids", "options_back")
                return brains.Decision(move=next(m for m in preferred if m in choices), source="test")

        game = Game()
        result = runner.play(game, personas.load()["menu-masher"], 1, Brain(), random.Random(1), 1, NullLog())
        self.assertEqual("time", result["outcome"])
        self.assertEqual(errors, result["errors"])
        return [c for c in game.commands if c["cmd"] in {"ui", "slider"} or c.get("target") == "OK"]

    def test_only_protocol_2_and_later_offer_slider_moves(self):
        for version in (None, 1, 2, 3):
            with self.subTest(version=version):
                cmds = self.play("Simulation", version, [{"name": "Cohesion", "min": 2, "max": 7, "value": 2}])
                self.assertEqual(cmds, [] if version in (None, 1) else [
                    {"cmd": "ui"}, {"cmd": "slider", "name": "Cohesion", "value": 7},
                ])

    def test_volume_uses_the_other_endpoint_then_dismisses_the_popup(self):
        self.assertEqual(self.play("Options", 2, [{"name": "Sound Effects", "min": 10, "max": 90, "value": 90}]), [
            {"cmd": "ui"}, {"cmd": "slider", "name": "Sound Effects", "value": 10}, {"cmd": "click", "target": "OK"},
        ])

    def test_no_slider_with_room_to_move_still_spends_a_frame(self):
        self.assertEqual(self.play("Options", 2, [
            {"name": "Music", "min": 50, "max": 50, "value": 50},
            {"name": "Unrelated slider", "min": 0, "max": 100, "value": 50},
        ]), [{"cmd": "ui"}])

    def test_refused_ui_read_counts_an_error_without_sending_a_slider_command(self):
        self.assertEqual(self.play("Options", 2, None, errors=1), [{"cmd": "ui"}])

    def test_log_keeps_the_slider_read_back_instead_of_only_the_request(self):
        reply = {"ok": True, "mode": "Options", "name": "Music", "value": 50}
        self.assertEqual(runner.digest(reply), reply)


class Seeds(unittest.TestCase):
    def test_ranges_and_lists(self):
        self.assertEqual(runner.parse_seeds("1-5"), [1, 2, 3, 4, 5])
        self.assertEqual(runner.parse_seeds("3,7,9-11"), [3, 7, 9, 10, 11])
        for bad in ("", "5-1", "x"):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                runner.parse_seeds(bad)


class ClipToBudget(unittest.TestCase):
    def test_frames_past_the_budget_are_cut(self):
        cmds = [{"cmd": "click", "target": "+1"}, {"cmd": "hold", "keys": [], "frames": 50},
                {"cmd": "step", "frames": 50}, {"cmd": "step", "frames": 5}]
        self.assertEqual(runner.clip_to_budget(cmds, 70), [cmds[0], dict(cmds[1]), dict(cmds[2], frames=20)])


class Checks(unittest.TestCase):
    def checks(self):
        return runner.Checks(NullLog())

    def test_a_healthy_round_passes(self):
        c = self.checks()
        c.on_state(player_state())
        c.on_state(player_state(count=140, eaten=10))
        self.assertEqual(dict(c.counts), {})

    def test_rules(self):
        cases = [
            ([player_state(), player_state(count=149, eaten=0)], "boids + eaten changed within a round"),
            ([player_state(x=2000)], "player outside arena"),
            ([player_state(opacity=0.2)], "player opacity out of range"),
            ([player_state(opacity="NaN")], "player value not finite"),
        ]
        for states, name in cases:
            with self.subTest(name=name):
                c = self.checks()
                for st in states:
                    c.on_state(st)
                self.assertEqual(list(c.counts), [name])

    def test_a_new_round_resets_the_boid_total(self):
        c = self.checks()
        c.on_state(player_state(count=140, eaten=10))
        c.new_round()
        c.on_state(player_state(count=150, eaten=0))
        self.assertEqual(dict(c.counts), {})

    def test_reply_rules(self):
        cases = [
            ({"cmd": "hold", "keys": ["Escape"], "frames": 1}, {"ok": True, "mode": "Player"}, "Escape did not return to the menu"),
            ({"cmd": "click", "target": "Options"}, {"ok": True, "mode": "None"}, "click Options did not open Options"),
            ({"cmd": "ui"}, {"ok": True, "sliders": [{"name": "Music", "value": 120, "min": 0, "max": 100}]},
             "slider value outside its range"),
        ]
        for cmd, reply, name in cases:
            with self.subTest(name=name):
                c = self.checks()
                c.on_reply(cmd, reply, None)
                self.assertEqual(list(c.counts), [name])
        c = self.checks()
        c.on_reply({"cmd": "hold", "keys": ["Escape"], "frames": 1}, {"ok": True, "mode": "None"}, None)
        self.assertEqual(dict(c.counts), {})

    def test_sim_counts(self):
        c = self.checks()
        c.on_sim_count("+10", 100, 110)
        c.on_sim_count("-100", 50, 0)
        c.on_sim_count("+100", 4950, 4950)  # refused past the 5000 cap: not checked
        self.assertEqual(dict(c.counts), {})
        c.on_sim_count("+10", 100, 100)
        self.assertEqual(list(c.counts), ["Simulation +N changed the count wrongly"])


if __name__ == "__main__":
    unittest.main()

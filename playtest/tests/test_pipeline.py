"""End to end over fake_game.py, a stand-in for the game that can assert on demand (the real one has no fault hook):
launch, play, fault, replay in a fresh process, dedupe, would-file. Mocks only gh."""

import json
import random
import sys
import tempfile
import unittest
from pathlib import Path

from playtest import brains, issues, personas, runner
from playtest.launcher import Launcher
from playtest.tests.test_issues import FakeGh

FAKE = [sys.executable, str(Path(__file__).with_name("fake_game.py"))]


class Pipeline(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.out = Path(self.tmp.name)
        self.personas = personas.load()

    def tearDown(self):
        self.tmp.cleanup()

    def batch(self, launcher, frames=600):
        return runner.Batch(launcher, self.out, lambda p, s: brains.RandomBrain(random.Random(s)), frames, 2,
                            echo=lambda m: None)

    def test_fault_replays_and_files_once(self):
        with Launcher(FAKE + ["--fault-at", "300"]) as launcher:
            batch = self.batch(launcher)
            results = batch.run([(self.personas["glutton"], 1), (self.personas["hider"], 2)])
            self.assertEqual([r["outcome"] for r in results], ["fault", "fault"])
            groups = issues.group_faults(batch.faults)
            self.assertEqual(len(groups), 1)
            gh = FakeGh()
            out = issues.process(groups, launcher, issues.GitHub(run=gh), "b", commit="c", echo=lambda m: None)
        self.assertEqual(out[0]["replay"]["reason"], "same stack hash")
        self.assertEqual(out[0]["action"], "file")
        self.assertEqual([v for v in gh.verbs() if v == "issue create"], ["issue create"])
        self.assertEqual(launcher._games, [])
        log = (self.out / "glutton-seed1.jsonl").read_text().splitlines()
        kinds = {json.loads(line)["t"] for line in log}
        self.assertTrue({"start", "state", "decision", "cmd", "end"} <= kinds)

    def test_a_fault_that_does_not_come_back_is_flaky(self):
        marker = self.out / "fired"
        with Launcher(FAKE + ["--fault-at", "300", "--flaky-marker", str(marker)]) as launcher:
            batch = self.batch(launcher)
            batch.run([(self.personas["glutton"], 1)])
            gh = FakeGh()
            out = issues.process(issues.group_faults(batch.faults), launcher, issues.GitHub(run=gh), "b",
                                 commit="c", echo=lambda m: None)
        self.assertEqual(out[0]["action"], "flaky")
        self.assertEqual(gh.calls, [])

    def test_clean_runs_spend_the_budget_and_stop_their_games(self):
        procs = []
        with Launcher(FAKE) as launcher:
            start = launcher.start
            launcher.start = lambda seed: (g := start(seed), procs.append(g.proc))[0]
            batch = self.batch(launcher, frames=400)
            results = batch.run([(self.personas["menu-masher"], 1), (self.personas["wall-hugger"], 1)])
        self.assertEqual([r["outcome"] for r in results], ["time", "time"])
        self.assertTrue(all(r["frames"] == 400 for r in results))
        self.assertEqual(batch.faults, [])
        self.assertEqual(len(procs), 2)
        self.assertTrue(all(p.poll() is not None for p in procs))

    def test_launcher_close_kills_running_games(self):
        launcher = Launcher(FAKE)
        game = launcher.start(1)
        self.assertTrue(game.alive)
        launcher.close()
        self.assertFalse(game.alive)


if __name__ == "__main__":
    unittest.main()

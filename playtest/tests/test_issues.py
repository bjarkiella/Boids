import json
import unittest

from playtest import issues
from playtest.tests.test_faults import MSG, STACK

HASH = "robo-0123456789abcdef"


def record(persona="hider", seed=1, h=HASH, repro=None):
    return {"hash": h, "title": "[robo] ParticleManager spawn position is not finite", "event": "assert",
            "msg": MSG, "type": "Boids.Shared.InvariantViolationException", "seed": seed, "frame": 812,
            "stack": STACK, "repro": repro or [{"cmd": "restart", "seed": seed, "mode": "Player"},
                                               {"cmd": "hold", "keys": ["Up"], "frames": 811}],
            "persona": persona, "brain": "random", "runSeed": seed,
            "signature": {"event": "assert", "rule": "x", "frames": []}}


class FakeGh:
    """Answers gh argv like the CLI would; records every call."""

    def __init__(self, open_issues=(), labels=("bug",), fail=None, search_lag=False):
        self.open_issues = list(open_issues)
        self.labels = list(labels)
        self.fail = fail
        self.search_lag = search_lag  # search does not see the issues yet; plain listing does
        self.calls = []

    def __call__(self, argv, input_text=None):
        self.calls.append((argv, input_text))
        verb = " ".join(argv[1:3])
        if self.fail and self.fail in verb:
            return 1, "", "HTTP 401: Bad credentials"
        if verb == "issue list":
            self.assert_flags(argv, ["--state", "open"], ["--label", issues.LABEL])
            if "--search" not in argv:
                return 0, json.dumps(self.open_issues), ""
            search = argv[argv.index("--search") + 1]
            hits = [i for i in self.open_issues if search in i["body"] or search in i["title"]]
            return 0, json.dumps([] if self.search_lag else hits), ""
        if verb == "label list":
            return 0, json.dumps([{"name": n} for n in self.labels]), ""
        if verb == "label create":
            self.labels.append(argv[3])
            return 0, "", ""
        if verb == "issue create":
            return 0, "https://github.com/bjarkiella/Boids/issues/99\n", ""
        raise AssertionError(f"unexpected gh call {argv}")

    @staticmethod
    def assert_flags(argv, *pairs):
        for flag, value in pairs:
            assert argv[argv.index(flag) + 1] == value, (flag, argv)

    def verbs(self):
        return [" ".join(a[1:3]) for a, _ in self.calls]


def process(groups, gh, replay_result, file_issues=True):
    original = issues.replay
    issues.replay = lambda repro, launcher, expected_hash=None: replay_result
    try:
        lines = []
        out = issues.process(groups, launcher=None, gh=issues.GitHub(run=gh), batch_name="b1",
                             file_issues=file_issues, commit="abc123", echo=lines.append)
        return out, lines
    finally:
        issues.replay = original


REPRODUCED = {"reproduced": True, "hash": HASH, "frame": 812, "reason": "same stack hash"}


class Grouping(unittest.TestCase):
    def test_same_hash_in_a_batch_is_one_group(self):
        groups = issues.group_faults([record("hider", 1), record("glutton", 2), record("hider", 3, h="robo-other")])
        self.assertEqual([(g["hash"], g["count"]) for g in groups], [(HASH, 2), ("robo-other", 1)])
        self.assertEqual(groups[0]["runs"], ["hider/seed 1", "glutton/seed 2"])
        self.assertEqual(groups[0]["fault"]["persona"], "hider")


class Decide(unittest.TestCase):
    def test_table(self):
        cases = [({"reproduced": False}, [], "flaky"), ({"reproduced": False}, [{"number": 3}], "flaky"),
                 (REPRODUCED, [{"number": 3}], "existing"), (REPRODUCED, [], "file")]
        for rep, existing, action in cases:
            with self.subTest(rep=rep, existing=existing):
                self.assertEqual(issues.decide(rep, existing), action)


class Filing(unittest.TestCase):
    def test_new_hash_creates_the_label_then_files_one_issue(self):
        gh = FakeGh()
        out, _ = process(issues.group_faults([record(), record("glutton", 2)]), gh, REPRODUCED)
        self.assertEqual(gh.verbs(), ["issue list", "issue list", "label list", "label create", "issue create"])
        argv, body = gh.calls[-1]
        self.assertEqual(argv[argv.index("--title") + 1], "[robo] ParticleManager spawn position is not finite")
        self.assertEqual(argv[argv.index("--label") + 1], issues.LABEL)
        self.assertEqual(argv[argv.index("--repo") + 1], issues.DEFAULT_REPO)
        self.assertEqual(out[0]["action"], "file")
        self.assertEqual(out[0]["issue"]["url"], "https://github.com/bjarkiella/Boids/issues/99")

    def test_existing_label_is_not_created_again(self):
        gh = FakeGh(labels=[issues.LABEL])
        process(issues.group_faults([record()]), gh, REPRODUCED)
        self.assertNotIn("label create", gh.verbs())

    def test_open_issue_with_the_hash_is_not_filed_again(self):
        gh = FakeGh(open_issues=[{"number": 7, "url": "u7", "title": "[robo] x", "body": f"<!-- {HASH} -->"}])
        out, lines = process(issues.group_faults([record()]), gh, REPRODUCED)
        self.assertEqual(gh.verbs(), ["issue list"])
        self.assertEqual((out[0]["action"], out[0]["issue"]["number"]), ("existing", 7))
        self.assertIn("#7", lines[0])

    def test_an_issue_not_yet_in_the_search_index_is_still_found(self):
        gh = FakeGh(open_issues=[{"number": 7, "url": "u7", "title": "[robo] x", "body": f"<!-- {HASH} -->"}],
                    search_lag=True)
        out, _ = process(issues.group_faults([record()]), gh, REPRODUCED)
        self.assertEqual((out[0]["action"], out[0]["issue"]["number"]), ("existing", 7))
        self.assertNotIn("issue create", gh.verbs())

    def test_a_search_hit_without_the_hash_in_its_body_is_not_a_duplicate(self):
        gh = FakeGh(open_issues=[{"number": 8, "url": "u8", "title": f"mentions {HASH}", "body": "other text"}])
        out, _ = process(issues.group_faults([record()]), gh, REPRODUCED)
        self.assertEqual(out[0]["action"], "file")

    def test_a_fault_that_does_not_replay_is_flaky_and_never_reaches_gh(self):
        gh = FakeGh()
        out, _ = process(issues.group_faults([record()]), gh,
                         {"reproduced": False, "hash": None, "reason": "no fault after 2 commands"})
        self.assertEqual(gh.calls, [])
        self.assertEqual(out[0]["action"], "flaky")

    def test_no_file_prints_the_issue_and_creates_nothing(self):
        gh = FakeGh()
        out, lines = process(issues.group_faults([record()]), gh, REPRODUCED, file_issues=False)
        self.assertNotIn("issue create", gh.verbs())
        self.assertNotIn("label create", gh.verbs())
        self.assertEqual(out[0]["action"], "dry_run")
        self.assertIn("would file", lines[0])
        self.assertIn(HASH, out[0]["wouldFile"]["body"])

    def test_no_file_still_prints_when_gh_is_unavailable(self):
        def missing_gh(argv, input_text=None):
            raise FileNotFoundError("gh")
        out, lines = process(issues.group_faults([record()]), missing_gh, REPRODUCED, file_issues=False)
        self.assertEqual(out[0]["action"], "dry_run")
        self.assertIn("gh could not run", out[0]["ghError"])
        self.assertTrue(any("would file" in line for line in lines))

    def test_a_later_repro_of_the_same_hash_is_tried_and_filed(self):
        first = record("hider", 1)
        second = record("glutton", 2)
        tried = []

        def replay(repro, launcher, expected_hash=None):
            tried.append(repro[0]["seed"])
            return REPRODUCED if repro[0]["seed"] == 2 else {"reproduced": False, "reason": "no fault"}

        original, issues.replay = issues.replay, replay
        try:
            gh = FakeGh()
            out = issues.process(issues.group_faults([first, second]), None, issues.GitHub(run=gh), "b",
                                 commit="c", echo=lambda m: None)
        finally:
            issues.replay = original
        self.assertEqual(tried, [1, 2])
        self.assertEqual(out[0]["action"], "file")
        body = gh.calls[-1][1]
        self.assertIn("| Persona | glutton |", body)
        self.assertIn('{"cmd":"restart","seed":2,"mode":"Player"}', body)

    def test_gh_failure_files_nothing(self):
        gh = FakeGh(fail="issue list")
        out, _ = process(issues.group_faults([record()]), gh, REPRODUCED)
        self.assertEqual(out[0]["action"], "gh_error")
        self.assertNotIn("issue create", gh.verbs())


class ScriptedGame:
    def __init__(self, replies):
        self.replies = list(replies)
        self.sent = []

    def request(self, cmd):
        self.sent.append(cmd)
        return self.replies.pop(0)


class ScriptedLauncher:
    def __init__(self, game):
        self.game = game
        self.stopped = []

    def start(self, seed):
        self.seed = seed
        return self.game

    def stop(self, game):
        self.stopped.append(game)


class Replay(unittest.TestCase):
    REPRO = [{"cmd": "restart", "seed": 4, "mode": "Player"}, {"cmd": "step", "frames": 9}]

    def replay(self, last_reply, expected):
        game = ScriptedGame([{"ok": True, "seed": 4, "mode": "Player", "frame": 0}, last_reply])
        launcher = ScriptedLauncher(game)
        result = issues.replay(self.REPRO, launcher, expected)
        self.assertEqual((launcher.seed, game.sent, launcher.stopped), (4, self.REPRO, [game]))
        return result

    def test_reproduces_only_with_the_same_hash(self):
        from playtest import faults
        fault = {"ok": False, "event": "assert", "msg": MSG, "stack": STACK, "frame": 9}
        same = self.replay(fault, faults.stack_hash(fault))
        self.assertTrue(same["reproduced"])
        other = self.replay(dict(fault, msg="Invariant violated: boid left the arena: boid 1"), faults.stack_hash(fault))
        self.assertFalse(other["reproduced"])
        self.assertIn("another hash", other["reason"])

    def test_no_fault_is_not_reproduced(self):
        result = self.replay({"ok": True, "frame": 9, "mode": "Player"}, HASH)
        self.assertEqual((result["reproduced"], result["reason"]), (False, "no fault after 2 commands"))


class Body(unittest.TestCase):
    def test_body_has_what_a_maintainer_needs_and_no_local_paths(self):
        g = issues.group_faults([record(), record("glutton", 2)])[0]
        body = issues.issue_body(g, "abc123", REPRODUCED, "b1")
        for needle in [HASH, MSG, "| Seed | 1 |", "| Failing frame | 812 |", "| Persona | hider |", "| Brain | random |",
                       "abc123", '{"cmd":"restart","seed":1,"mode":"Player"}', "python3 -m playtest replay repro.jsonl",
                       "--seed 1", "<repo>/Player/PlayerEntity.cs:line 70", "2x in batch"]:
            self.assertIn(needle, body)
        self.assertNotIn("/home/", body)

    def test_a_long_repro_is_packed(self):
        repro = [{"cmd": "restart", "seed": 1, "mode": "Player"}] + [{"cmd": "hold", "keys": ["Up"], "frames": 1}] * 3000
        g = issues.group_faults([record(repro=repro)])[0]
        body = issues.issue_body(g, "abc", REPRODUCED, "b1")
        self.assertIn("base64 -d repro.b64 | gunzip > repro.jsonl", body)
        self.assertLess(len(body), issues.MAX_BODY_CHARS)


if __name__ == "__main__":
    unittest.main()

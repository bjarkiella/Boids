import json
import random
import tempfile
import threading
import unittest
import urllib.error
from pathlib import Path
from unittest import mock

from playtest import brains, jev
from playtest.personas import Persona
from playtest.runner import RunLog

SECRET = "ts-test-secret-key-12345"
PERSONA = Persona("hider", "Hider: stays unseen.", ["hide_in_cloud", "ambush", "wait"])
CANDIDATES = ["hide_in_cloud", "ambush", "wait"]


def choice_body(choice="hide_in_cloud", confidence=0.8, probabilities=None):
    probabilities = probabilities or {"hide_in_cloud": 0.86, "ambush": 0.09, "wait": 0.05}
    return json.dumps({"model": "jev-1.16.0", "answers": {"next_move": {
        "type": "choice", "choice": choice, "confidence": confidence, "probabilities": probabilities}},
        "usage": {"input_tokens": 300, "output_tokens": 10}}).encode()


class FakeTransport:
    """Records each request; answers from a list of (status, body) or exceptions."""

    def __init__(self, *answers):
        self.answers = list(answers)
        self.calls = []

    def __call__(self, url, body, headers, timeout):
        self.calls.append({"url": url, "body": json.loads(body), "headers": headers})
        answer = self.answers.pop(0) if len(self.answers) > 1 else self.answers[0]
        if isinstance(answer, Exception):
            raise answer
        return answer


def brain(transport, per_run=10, per_batch=100, min_confidence=0.25, shared=None):
    client = jev.JevClient(SECRET, transport=transport, sleep=lambda s: None)
    budget = jev.RunBudget(jev.Budget(per_batch), per_run)
    return brains.JevBrain(client, budget, random.Random(1), min_confidence, shared)


class Request(unittest.TestCase):
    def test_sends_a_choice_over_the_candidates_with_the_persona_in_state(self):
        t = FakeTransport((200, choice_body()))
        d = brain(t).decide(PERSONA, CANDIDATES, {"mode": "Player", "boidsLeft": 150})
        sent = t.calls[0]
        self.assertEqual(sent["url"], jev.API_URL)
        self.assertEqual(sent["headers"]["Authorization"], "Bearer " + SECRET)
        q = sent["body"]["questions"]["next_move"]
        self.assertEqual(q["type"], "choice")
        self.assertEqual(sorted(q["criteria"]), sorted(CANDIDATES))
        self.assertEqual(sent["body"]["state"]["persona"]["goal"], PERSONA.description)
        self.assertEqual(sent["body"]["state"]["boidsLeft"], 150)
        self.assertEqual(d.move, "hide_in_cloud")
        self.assertEqual(d["source"], "jev")
        self.assertEqual(d["confidence"], 0.8)
        self.assertEqual(d["probabilities"]["ambush"], 0.09)

    def test_one_candidate_needs_no_request(self):
        t = FakeTransport((200, choice_body()))
        d = brain(t).decide(PERSONA, ["start_player"], {})
        self.assertEqual((d.move, d["source"], len(t.calls)), ("start_player", "forced", 0))


class Fallback(unittest.TestCase):
    def assert_fallback(self, transport, kind, **kw):
        b = brain(transport, **kw)
        d = b.decide(PERSONA, CANDIDATES, {})
        self.assertEqual(d["source"], "random")
        self.assertEqual(d["fallbackKind"], kind)
        self.assertIn(d.move, CANDIDATES)
        self.assertEqual(b.stats["fallbacks"], {kind: 1})
        return d, b

    def test_low_confidence_falls_back_and_keeps_what_jev_said(self):
        d, _ = self.assert_fallback(FakeTransport((200, choice_body(confidence=0.1))), "low_confidence", min_confidence=0.25)
        self.assertEqual(d["jevChoice"], "hide_in_cloud")
        self.assertIn("0.10 < 0.25", d["fallback"])

    def test_confidence_at_the_threshold_is_used(self):
        d = brain(FakeTransport((200, choice_body(confidence=0.25)))).decide(PERSONA, CANDIDATES, {})
        self.assertEqual(d["source"], "jev")

    def test_http_and_network_errors_and_bad_answers_fall_back(self):
        cases = [
            (FakeTransport((500, b'{"detail":"boom"}')), "http"),
            (FakeTransport(urllib.error.URLError("no route")), "network"),
            (FakeTransport(TimeoutError("timed out")), "network"),
            (FakeTransport((200, b"not json")), "bad_response"),
            (FakeTransport((200, b'{"answers":{}}')), "bad_response"),
            (FakeTransport((200, b'[]')), "bad_response"),
            (FakeTransport((200, b'{"usage":[],"answers":[]}')), "bad_response"),
            (FakeTransport((200, choice_body(choice="fly_to_moon"))), "bad_response"),
        ]
        for transport, kind in cases:
            with self.subTest(kind=kind, answer=transport.answers[0]):
                self.assert_fallback(transport, kind)

    def test_rate_limit_is_retried_once_then_used(self):
        t = FakeTransport((429, b""), (200, choice_body()))
        b = brain(t)
        d = b.decide(PERSONA, CANDIDATES, {})
        self.assertEqual((d["source"], len(t.calls), b.stats["requests"]), ("jev", 2, 2))

    def test_auth_failure_turns_jev_off_for_the_batch(self):
        shared = {}
        t = FakeTransport((401, b'{"detail":"bad key"}'))
        first = brain(t, shared=shared)
        first.decide(PERSONA, CANDIDATES, {})
        other_run = brain(t, shared=shared)
        d = other_run.decide(PERSONA, CANDIDATES, {})
        self.assertEqual(d["fallbackKind"], "disabled")
        self.assertEqual(len(t.calls), 1)

    def test_the_key_never_reaches_decisions_or_logs(self):
        echo = SECRET.encode()
        t = FakeTransport((401, b'{"detail":"key ' + echo + b' is invalid"}'))
        d = brain(t).decide(PERSONA, CANDIDATES, {})
        with tempfile.TemporaryDirectory() as tmp, mock.patch.dict("os.environ", {jev.KEY_ENV: SECRET}):
            log = RunLog(Path(tmp) / "run.jsonl")
            log.write("decision", **d)
            log.write("note", text=f"leak {SECRET}")
            log.close()
            text = (Path(tmp) / "run.jsonl").read_text()
        self.assertNotIn(SECRET, json.dumps(d))
        self.assertNotIn(SECRET, text)
        self.assertNotIn(SECRET, repr(jev.JevClient(SECRET)))


class Caps(unittest.TestCase):
    def test_run_cap_stops_requests(self):
        t = FakeTransport((200, choice_body()))
        b = brain(t, per_run=3)
        sources = [b.decide(PERSONA, CANDIDATES, {})["source"] for _ in range(5)]
        self.assertEqual(sources, ["jev"] * 3 + ["random"] * 2)
        self.assertEqual(len(t.calls), 3)
        self.assertEqual(b.stats["fallbacks"], {"cap": 2})

    def test_batch_cap_is_shared_by_runs(self):
        t = FakeTransport((200, choice_body()))
        batch = jev.Budget(4)
        client = jev.JevClient(SECRET, transport=t)
        runs = [brains.JevBrain(client, jev.RunBudget(batch, 10), random.Random(i)) for i in range(3)]
        for _ in range(3):
            for b in runs:
                b.decide(PERSONA, CANDIDATES, {})
        self.assertEqual(len(t.calls), 4)
        self.assertEqual(batch.used, 4)

    def test_retries_count_against_the_cap(self):
        t = FakeTransport((429, b""), (200, choice_body()))
        b = brain(t, per_run=1)
        d = b.decide(PERSONA, CANDIDATES, {})
        self.assertEqual((d["fallbackKind"], len(t.calls)), ("cap", 1))

    def test_batch_cap_holds_under_threads(self):
        batch = jev.Budget(50)
        taken = []

        def take():
            for _ in range(100):
                if batch.take():
                    taken.append(1)

        threads = [threading.Thread(target=take) for _ in range(8)]
        for th in threads:
            th.start()
        for th in threads:
            th.join()
        self.assertEqual(len(taken), 50)


class Judge(unittest.TestCase):
    def test_score_and_noul_in_one_request(self):
        body = json.dumps({"model": "jev", "usage": {"input_tokens": 500, "output_tokens": 5}, "answers": {
            "difficulty": {"type": "score", "score": 2.2, "confidence": 0.6, "legend": {}, "probabilities": {"2": 0.7}},
            "stalled": {"type": "noul", "noul": 0.81}}}).encode()
        t = FakeTransport((200, body))
        out = brains.judge_run(jev.JevClient(SECRET, transport=t), jev.RunBudget(jev.Budget(5), 1), {"persona": "x"})
        self.assertEqual(len(t.calls), 1)
        self.assertEqual(set(t.calls[0]["body"]["questions"]), {"difficulty", "stalled"})
        self.assertEqual((out["difficulty"]["score"], out["stalled"]), (2.2, 0.81))


if __name__ == "__main__":
    unittest.main()

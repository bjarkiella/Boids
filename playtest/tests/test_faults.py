import unittest

from playtest import faults

STACK = (
    "   at Boids.Shared.Invariants.Fail(String rule, String detail) in /home/a/Boids/Shared/Invariants.cs:line 62\n"
    "   at Boids.Shared.Invariants.Finite(Vector2 value, Object owner, String field) in /home/a/Boids/Shared/Invariants.cs:line 33\n"
    "   at Boids.Particles.ParticleManager.SpawnParticles(Vector2 position, Vector2 velocity) in /home/a/Boids/Particles/ParticleManager.cs:line 21\n"
    "   at Boids.Player.PlayerEntity.<Update>b__12_0(Int32 i) in /home/a/Boids/Player/PlayerEntity.cs:line 88\n"
    "   at Boids.Player.PlayerEntity.Update(PredatorIntent intent) in /home/a/Boids/Player/PlayerEntity.cs:line 70\n"
    "   at Boids.Rounds.PlayerRound.Step(PredatorIntent intent) in /home/a/Boids/Rounds/PlayerRound.cs:line 33\n"
    "   at Boids.Agent.AgentSession.Hold(AgentCall call) in /home/a/Boids/Agent/AgentSession.cs:line 150\n"
)
MSG = "Invariant violated: ParticleManager spawn position is not finite: {X:-Infinity Y:-Infinity}"


def assert_fault(stack=STACK, msg=MSG):
    return {"ok": False, "event": "assert", "msg": msg, "stack": stack, "seed": 1, "frame": 9, "repro": []}


class ParseRule(unittest.TestCase):
    def test_rule_is_the_part_between_prefix_and_detail(self):
        cases = [
            (MSG, "ParticleManager spawn position is not finite"),
            ("Invariant violated: boid left the arena: boid 3 at {X:-40 Y:2}, arena 1280x720, margin 32", "boid left the arena"),
            ("Invariant violated: player opacity out of range: NaN, expected 0.4..1", "player opacity out of range"),
            ("Invariant violated: rule without detail", "rule without detail"),
            # Only ": " ends the rule; a bare colon belongs to it
            ("Invariant violated: lane 2:3 overlap: at 4", "lane 2:3 overlap"),
            ("Object reference not set to an instance of an object.", None),
            ("", None),
            (None, None),
        ]
        for msg, rule in cases:
            with self.subTest(msg=msg):
                self.assertEqual(faults.parse_rule(msg), rule)


class NormalizeStack(unittest.TestCase):
    def test_keeps_bare_method_names_of_the_top_frames(self):
        self.assertEqual(faults.normalize_stack(STACK), [
            "Boids.Shared.Invariants.Fail",
            "Boids.Shared.Invariants.Finite",
            "Boids.Particles.ParticleManager.SpawnParticles",
            "Boids.Player.PlayerEntity.<Update>b__N_N",
            "Boids.Player.PlayerEntity.Update",
        ])

    def test_drops_offsets_and_addresses(self):
        line = "   at Boids.X.Y(Int32 a) + 0x1f in /tmp/x.cs:line 3"
        self.assertEqual(faults.normalize_frame(line), "Boids.X.Y")
        self.assertIsNone(faults.normalize_frame("--- End of stack trace from previous location ---"))

    def test_compiler_ordinals_do_not_split_a_bug(self):
        for a, b in [("<Update>g__Check|12_0", "<Update>g__Check|13_1"), ("<>c__DisplayClass5_0.<Step>b__2", "<>c__DisplayClass7_0.<Step>b__4")]:
            with self.subTest(a=a):
                self.assertEqual(faults.normalize_frame(f"   at Boids.X.{a}(Int32 i)"), faults.normalize_frame(f"   at Boids.X.{b}(Int32 i)"))


class StackHash(unittest.TestCase):
    def test_same_failure_elsewhere_hashes_the_same(self):
        moved = (STACK.replace("/home/a/Boids", "/srv/ci/checkout").replace("line 88", "line 91")
                 .replace("b__12_0", "b__14_1").replace("Int32 i", "Int32 index"))
        other_detail = MSG.replace("-Infinity Y:-Infinity", "NaN Y:3")
        base = faults.stack_hash(assert_fault())
        self.assertTrue(base.startswith("robo-"))
        self.assertEqual(faults.stack_hash(assert_fault(moved, other_detail)), base)

    def test_a_different_rule_type_or_top_frame_hashes_differently(self):
        base = faults.stack_hash(assert_fault())
        crash = dict(assert_fault(), event="crash", type="System.NullReferenceException")
        other_rule = assert_fault(msg="Invariant violated: boid left the arena: boid 1")
        other_frame = assert_fault(STACK.replace("SpawnParticles", "SpawnTrail"))
        deep_change = assert_fault(STACK.replace("AgentSession.Hold", "AgentSession.Step"))
        self.assertNotEqual(faults.stack_hash(crash), base)
        self.assertNotEqual(faults.stack_hash(other_rule), base)
        self.assertNotEqual(faults.stack_hash(other_frame), base)
        # Frames below the top five (which command ran the frame) do not split a bug
        self.assertEqual(faults.stack_hash(deep_change), base)

    def test_crash_title_drops_numbers(self):
        crash = {"event": "crash", "type": "System.ArgumentException", "msg": "min 3 cannot be greater than max 1.5",
                 "stack": STACK}
        self.assertEqual(faults.title(crash), "[robo] min N cannot be greater than max N")
        self.assertEqual(faults.stack_hash(crash), faults.stack_hash(dict(crash, msg="min 7 cannot be greater than max 2")))


class ScrubPaths(unittest.TestCase):
    def test_paths_become_repo_relative_or_file_names(self):
        text = faults.scrub_paths(STACK, ["Shared", "Player", "Boids", "Rounds", "Particles", "Agent"])
        self.assertNotIn("/home/a", text)
        self.assertIn("in <repo>/Player/PlayerEntity.cs:line 88", text)
        self.assertIn("in <repo>/Shared/Invariants.cs:line 62", text)
        self.assertEqual(faults.scrub_paths("at X() in /opt/x/File.cs:line 1", []), "at X() in <path>/File.cs:line 1")

    def test_a_checkout_named_like_a_repo_folder_keeps_the_inner_part(self):
        text = faults.scrub_paths("in /home/a/Boids/Boids/BoidManager.cs:line 4", ["Boids", "Shared"])
        self.assertEqual(text, "in <repo>/Boids/BoidManager.cs:line 4")


if __name__ == "__main__":
    unittest.main()

using System;
using System.IO;
using Microsoft.Xna.Framework;
using Xunit;
using Boids.Particles;
using Boids.Player;
using Boids.Rounds;
using Boids.Shared;

namespace Boids.Tests
{
    public class InvariantsTests
    {
        [Theory]
        [InlineData("player", "position", float.NaN)]
        [InlineData("player", "velocity", float.PositiveInfinity)]
        [InlineData("boid", "position", float.NegativeInfinity)]
        [InlineData("boid", "velocity", float.NaN)]
        public void EntityPositionAndVelocityMustBeFinite(string entity, string field, float bad)
        {
            PlayerRound round = HeadlessRound.Start(seed: 1);
            BaseEntity target = entity == "player" ? round.Player : round.Boids[0];
            Vector2 value = new(bad, 10f);

            InvariantViolationException e = Assert.Throws<InvariantViolationException>(() =>
            {
                if (field == "position") target.Position = value;
                else target.Velocity = value;
            });
            Assert.Contains($"{field} is not finite", e.Message);
        }

        [Theory]
        [InlineData(float.NaN, 0f, "spawn position")]
        [InlineData(0f, float.PositiveInfinity, "spawn velocity")]
        public void ParticleSpawnMustBeFinite(float positionX, float velocityX, string field)
        {
            HeadlessRound.Start(seed: 1);
            ParticleManager particles = new(PlayerResources.Headless().SprintParticleAnimation);

            InvariantViolationException e = Assert.Throws<InvariantViolationException>(() =>
                particles.SpawnParticles(new Vector2(positionX, 5f), new Vector2(velocityX, 5f), lifetime: 0.5f, isGravity: false, rotation: 0f));
            Assert.Contains($"ParticleManager {field} is not finite", e.Message);
        }

        // Arena 1280x720, margin 32
        [Theory]
        [InlineData(640f, 360f, false)]
        [InlineData(-31f, 360f, false)]
        [InlineData(1311f, 360f, false)]
        [InlineData(640f, -31f, false)]
        [InlineData(640f, 751f, false)]
        [InlineData(-33f, 360f, true)]
        [InlineData(1313f, 360f, true)]
        [InlineData(640f, -33f, true)]
        [InlineData(640f, 753f, true)]
        public void BoidMustStayInsideTheArenaMargin(float x, float y, bool violates)
        {
            HeadlessRound.Start(seed: 1);
            AssertViolation(violates, () => Invariants.BoidInArena(new Vector2(x, y), index: 0));
        }

        [Theory]
        [InlineData(150, 151, true)]
        [InlineData(150, 150, false)]
        [InlineData(150, 148, false)]
        public void BoidCountMustNotRiseDuringAStep(int before, int after, bool violates)
        {
            Invariants.Strict = true;
            AssertViolation(violates, () => Invariants.BoidCountDidNotRise(before, after));
        }

        // Flight eases between the cloud (0.4) and open-sky (1.0) targets
        [Theory]
        [InlineData(0.4f, false)]
        [InlineData(0.7f, false)]
        [InlineData(1.0f, false)]
        [InlineData(0.39f, true)]
        [InlineData(1.01f, true)]
        [InlineData(float.NaN, true)]
        public void PlayerOpacityMustStayWithinTheFlightTargets(float opacity, bool violates)
        {
            Invariants.Strict = true;
            AssertViolation(violates, () => Invariants.PlayerOpacityInRange(opacity));
        }

        [Fact]
        public void NonStrictModeReportsEachRuleOnceAndKeepsPlaying()
        {
            PlayerRound round = HeadlessRound.Start(seed: 1);
            TextWriter stderr = Console.Error;
            StringWriter captured = new();
            Console.SetError(captured);
            try
            {
                Invariants.Strict = false;
                // A field name no other test uses keeps this rule unreported before the test
                Invariants.Finite(new Vector2(float.NaN, 0f), round, "non-strict test value");
                Invariants.Finite(new Vector2(0f, float.NaN), round, "non-strict test value");
                round.Boids[0].Velocity = new Vector2(float.NaN, 0f);
            }
            finally
            {
                Invariants.Strict = true;
                Console.SetError(stderr);
            }

            string log = captured.ToString();
            int reports = log.Split("PlayerRound non-strict test value is not finite").Length - 1;
            Assert.Equal(1, reports);
            Assert.True(float.IsNaN(round.Boids[0].Velocity.X), "non-strict mode should keep the assigned value");
        }

        private static void AssertViolation(bool violates, Action check)
        {
            if (violates) Assert.Throws<InvariantViolationException>(check);
            else check();
        }
    }
}

using System;
using System.Collections.Generic;
using Xunit;
using Boids.Boids;
using Boids.Rounds;

namespace Boids.Tests
{
    public class PlayerRoundTests
    {
        // Player and boid positions, velocities and animation frames per frame, as raw bits so -0f and NaN compare exactly.
        private static List<int> Trace(int seed, int frames)
        {
            PlayerRound round = HeadlessRound.Start(seed);
            List<int> trace = [];
            void Add(float v) => trace.Add(BitConverter.SingleToInt32Bits(v));
            for (int f = 0; f < frames; f++)
            {
                HeadlessRound.Step(round, HeadlessRound.OrdinaryInput(f));
                Add(round.Player.Position.X); Add(round.Player.Position.Y);
                Add(round.Player.Velocity.X); Add(round.Player.Velocity.Y);
                trace.Add(round.Boids.Count);
                foreach (BoidEntity b in round.Boids)
                {
                    Add(b.Position.X); Add(b.Position.Y);
                    Add(b.Velocity.X); Add(b.Velocity.Y);
                    trace.Add(b.Animation.CurrentFrame.X);
                }
            }
            return trace;
        }

        [Fact]
        public void SameSeedAndInputReplayTheSameRound()
        {
            Assert.Equal(Trace(seed: 7, frames: 300), Trace(seed: 7, frames: 300));
        }

        [Fact]
        public void DifferentSeedsGiveDifferentRounds()
        {
            Assert.NotEqual(Trace(seed: 7, frames: 30), Trace(seed: 8, frames: 30));
        }

        [Fact]
        public void OrdinaryPlayRunsHalfAMinuteWithinInvariantsAndCountsEveryBoidEaten()
        {
            PlayerRound round = HeadlessRound.Start(seed: 1);

            for (int f = 0; f < 1800; f++)
                HeadlessRound.Step(round, HeadlessRound.OrdinaryInput(f));

            Assert.Equal(1800, round.Frame);
            Assert.True(round.EatenTotal > 1, $"expected the square flight to eat more than one boid, ate {round.EatenTotal}");
            Assert.Equal(PlayerRound.DefaultBoidCount, round.EatenTotal + round.Boids.Count);
        }
    }
}

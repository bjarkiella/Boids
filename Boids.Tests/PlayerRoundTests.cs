using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Xunit;
using Boids.Boids;
using Boids.Rounds;

namespace Boids.Tests
{
    public class PlayerRoundTests
    {
        // Per frame: player and boid positions and velocities, plus boid animation frames, as raw bits so -0f and NaN compare exactly.
        private static List<int> Trace(int seed, int frames)
        {
            PlayerRound round = HeadlessRound.Start(seed);
            List<int> trace = [];
            void Add(Vector2 v)
            {
                trace.Add(BitConverter.SingleToInt32Bits(v.X));
                trace.Add(BitConverter.SingleToInt32Bits(v.Y));
            }
            for (int f = 0; f < frames; f++)
            {
                HeadlessRound.Step(round, HeadlessRound.OrdinaryInput(f));
                Add(round.Player.Position);
                Add(round.Player.Velocity);
                trace.Add(round.Boids.Count);
                foreach (BoidEntity b in round.Boids)
                {
                    Add(b.Position);
                    Add(b.Velocity);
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
            Assert.Equal(RoundConstants.PlayerModeBoidCount, round.EatenTotal + round.Boids.Count);
        }
    }
}

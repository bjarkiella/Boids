using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Xunit;
using Boids.Boids;

namespace Boids.Tests
{
    public class BoidGridTests
    {
        private const float CellSize = 60f;
        private const float RadiusSq = CellSize * CellSize;
        private const float CloseLenSq = 10f * 10f;

        [Fact]
        public void GatherFindsANeighbourInTheNextCellAndSkipsOneOutOfRange()
        {
            using RestoreStatics _ = new();
            HeadlessRound.UseArena(panelHeight: 0);
            // Cells are 60 wide: the first boid is in column 1, the neighbour 50 away in column 2, the far one 70 away
            List<BoidEntity> boids = Flock(
                    (new Vector2(100f, 100f), new Vector2(1f, 0f)),
                    (new Vector2(150f, 100f), new Vector2(0f, 2f)),
                    (new Vector2(170f, 100f), new Vector2(3f, 0f)));
            BoidGrid grid = Build(boids);

            FlockSums sums = grid.Gather(0, RadiusSq, CloseLenSq);

            Assert.Equal(1, sums.Count);
            Assert.Equal(new Vector2(0f, 2f), sums.Align);
            Assert.Equal(new Vector2(150f, 100f), sums.Center);
            Assert.Equal(Vector2.Zero, sums.Sep); // 50 away is outside the close range of 10
        }

        [Fact]
        public void GatherPushesAwayFromANeighbourInsideTheCloseRange()
        {
            using RestoreStatics _ = new();
            HeadlessRound.UseArena(panelHeight: 0);
            List<BoidEntity> boids = Flock(
                    (new Vector2(100f, 100f), new Vector2(1f, 0f)),
                    (new Vector2(104f, 100f), new Vector2(1f, 0f)));
            BoidGrid grid = Build(boids);

            FlockSums sums = grid.Gather(0, RadiusSq, CloseLenSq);

            // Offset (4, 0) pushes back by offset / distance^2 = (-0.25, 0)
            Assert.Equal(new Vector2(-0.25f, 0f), sums.Sep);
        }

        [Fact]
        public void GatherLeavesOutAnExcludedBoid()
        {
            using RestoreStatics _ = new();
            HeadlessRound.UseArena(panelHeight: 0);
            List<BoidEntity> boids = Flock(
                    (new Vector2(100f, 100f), new Vector2(1f, 0f)),
                    (new Vector2(110f, 100f), new Vector2(1f, 0f)),
                    (new Vector2(120f, 100f), new Vector2(0f, 5f)));
            BoidGrid grid = Build(boids);

            grid.Exclude(1);
            FlockSums sums = grid.Gather(0, RadiusSq, CloseLenSq);

            Assert.Equal(1, sums.Count);
            Assert.Equal(new Vector2(0f, 5f), sums.Align);
        }

        // Brute force over every pair is the oracle: the grid must find the same neighbours for every boid, including
        // boids on cell borders, on the arena edge and slightly outside it (clamped into the edge cells).
        [Fact]
        public void GatherMatchesBruteForceForEveryBoid()
        {
            using RestoreStatics _ = new();
            HeadlessRound.UseArena(panelHeight: 0);
            Random random = new(7);
            List<(Vector2, Vector2)> layout = [];
            for (int i = 0; i < 600; i++)
            {
                // Every 10th boid sits exactly on a cell corner
                Vector2 position = i % 10 == 0
                    ? new Vector2(random.Next(0, 22) * CellSize, random.Next(0, 13) * CellSize)
                    : new Vector2(Range(random, -20f, HeadlessRound.ArenaWidth + 20f), Range(random, -20f, HeadlessRound.ArenaHeight + 20f));
                layout.Add((position, new Vector2(Range(random, -1f, 1f), Range(random, -1f, 1f))));
            }
            List<BoidEntity> boids = Flock([.. layout]);
            BoidGrid grid = Build(boids);

            for (int i = 0; i < boids.Count; i++)
            {
                FlockSums sums = grid.Gather(i, RadiusSq, CloseLenSq);

                int count = 0;
                Vector2 align = Vector2.Zero, center = Vector2.Zero;
                for (int j = 0; j < boids.Count; j++)
                {
                    if (j == i || Vector2.DistanceSquared(boids[i].Position, boids[j].Position) > RadiusSq) continue;
                    count++;
                    align += boids[j].Velocity;
                    center += boids[j].Position;
                }
                Assert.True(count == sums.Count, $"boid {i} at {boids[i].Position}: brute force {count}, grid {sums.Count}");
                Assert.True(Vector2.Distance(align, sums.Align) < 1e-3f, $"boid {i}: align {align} vs {sums.Align}");
                Assert.True(Vector2.Distance(center, sums.Center) < 1e-1f, $"boid {i}: center {center} vs {sums.Center}");
            }
        }

        private static BoidGrid Build(List<BoidEntity> boids)
        {
            BoidGrid grid = new();
            grid.Build(boids, CellSize, HeadlessRound.ArenaWidth, HeadlessRound.ArenaHeight);
            return grid;
        }

        private static List<BoidEntity> Flock(params (Vector2 Position, Vector2 Velocity)[] layout)
        {
            BoidResources resources = BoidResources.Headless();
            List<BoidEntity> boids = [];
            foreach ((Vector2 position, Vector2 velocity) in layout)
                boids.Add(new BoidEntity(resources.BoidAnimation, resources, position, velocity, BoidConstants.visionFactor));
            return boids;
        }

        private static float Range(Random random, float min, float max) => min + (float)random.NextDouble() * (max - min);
    }
}

using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using Boids.Shared;
using Boids.Boids;
using Boids.Player;

namespace Boids.Rounds
{
    // One Player-mode round: the predator and the flock, stepped one frame at a time.
    // Background, UI and sound stay with the caller, which passes in this frame's cloud and tree bounds.
    // Reads the arena size from Constants (Player mode uses PHeight = 0); set it before constructing.
    internal class PlayerRound
    {
        private readonly BoidManager _boidManager;

        internal PlayerEntity Player { get; }
        internal IReadOnlyList<BoidEntity> Boids => _boidManager.ListOfBoids;
        internal int Frame { get; private set; }
        internal int EatenTotal { get; private set; }

        internal PlayerRound(PlayerResources playerResources, BoidResources boidResources, int boidCount = RoundConstants.PlayerModeBoidCount)
        {
            Player = new PlayerEntity(playerResources, new Vector2(Constants.ActiveWidth / 2, Constants.ActiveHeight / 2), Vector2.Zero, PlayerConstants.eatRadiusFactor);
            _boidManager = new BoidManager(boidResources);
            for (int i = 0; i < boidCount; i++) _boidManager.SpawnBoid();
        }

        // Call once per frame, after Time.Update.
        internal void Step(PredatorIntent intent, List<Rectangle> cloudBounds, List<Rectangle> treeBounds)
        {
            int boidsBefore = Boids.Count;
            Player.Update(intent, cloudBounds, treeBounds);
            PredatorSnapshot predator = new(Player.Position, Player.EatRadius, Player.EatBoid, Player.OpacityFactor);
            _boidManager.Update(predator);

            // Finite positions and velocities are checked where they are set, in BaseEntity
            Invariants.BoidCountDidNotRise(boidsBefore, Boids.Count);
            Invariants.PlayerOpacityInRange(Player.OpacityFactor);
            for (int i = 0; i < Boids.Count; i++)
                Invariants.BoidInArena(Boids[i].Position, i);

            // Frame and EatenTotal count completed steps: a step that throws an invariant violation leaves them unchanged.
            // Only eating removes boids during a round.
            EatenTotal += boidsBefore - Boids.Count;
            Frame++;
        }

        internal void Draw(SpriteBatch sb)
        {
            Player.Draw(sb);
            _boidManager.Draw(sb);
        }
    }
}

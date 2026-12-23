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
        internal const int DefaultBoidCount = 150;

        private readonly PlayerEntity _player;
        private readonly BoidManager _boidManager;

        internal PlayerEntity Player => _player;
        internal IReadOnlyList<BoidEntity> Boids => _boidManager.ListOfBoids;
        internal int Frame { get; private set; }
        internal int EatenTotal { get; private set; }

        internal PlayerRound(PlayerResources playerResources, BoidResources boidResources, int boidCount = DefaultBoidCount)
        {
            _player = new PlayerEntity(playerResources, new Vector2(Constants.ActiveWidth / 2, Constants.ActiveHeight / 2), new Vector2(0, 0), PlayerConstants.eatRadiusFactor);
            _boidManager = new BoidManager(boidResources);
            for (int i = 0; i < boidCount; i++) _boidManager.SpawnBoid();
        }

        // Call once per frame, after Time.Update.
        internal void Step(PredatorIntent intent, List<Rectangle> cloudBounds, List<Rectangle> treeBounds)
        {
            int boidsBefore = _boidManager.ListOfBoids.Count;
            _player.Update(intent, cloudBounds, treeBounds);
            PredatorSnapshot predator = new(_player.Position, _player.EatRadius, _player.EatBoid, _player.OpacityFactor);
            _boidManager.Update(predator);
            // Only eating removes boids during a round
            EatenTotal += boidsBefore - _boidManager.ListOfBoids.Count;

            // Finite positions and velocities are checked where they are set, in BaseEntity
            Invariants.BoidCountDidNotRise(boidsBefore, _boidManager.ListOfBoids.Count);
            Invariants.PlayerOpacityInRange(_player.OpacityFactor);
            for (int i = 0; i < _boidManager.ListOfBoids.Count; i++)
                Invariants.BoidInArena(_boidManager.ListOfBoids[i].Position, i);

            // Frame counts completed steps: a step that throws an invariant violation leaves it unchanged
            Frame++;
        }

        internal void Draw(SpriteBatch sb)
        {
            _player.Draw(sb);
            _boidManager.Draw(sb);
        }
    }
}

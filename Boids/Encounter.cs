using Microsoft.Xna.Framework;

namespace Boids.Boids
{
    internal enum BoidReaction { Unaware, Flee, Eaten }

    internal static class Encounter
    {
        internal static BoidReaction Decide(Vector2 boidPosition, float boidSight, PredatorSnapshot predator)
        {
            float distanceSq = Vector2.DistanceSquared(boidPosition, predator.Position);
            float sight = boidSight * predator.Visibility;

            if (distanceSq > sight * sight) return BoidReaction.Unaware;
            if (predator.WantsToEat && distanceSq <= predator.EatReach * predator.EatReach) return BoidReaction.Eaten;
            return BoidReaction.Flee;
        }
    }
}

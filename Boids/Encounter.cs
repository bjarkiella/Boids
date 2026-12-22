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

            // Eating is checked first: a boid within reach is caught even if it never saw the predator.
            if (predator.WantsToEat && distanceSq <= predator.EatReach * predator.EatReach) return BoidReaction.Eaten;
            if (distanceSq <= sight * sight) return BoidReaction.Flee;
            return BoidReaction.Unaware;
        }
    }
}

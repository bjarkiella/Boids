using Microsoft.Xna.Framework;

namespace Boids.Boids
{
    internal readonly record struct PredatorSnapshot(Vector2 Position, float EatReach, bool WantsToEat, float Visibility);
}

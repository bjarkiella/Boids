using Microsoft.Xna.Framework;
using Boids.Shared;

namespace Boids.Boids
{
    internal static class BoidFlocking
    {
        // distanceSq and closeLenSq are squared lengths, so the hot loop needs no square root
        internal static void GatherNeighbour(ref Vector2 align, ref Vector2 center, ref Vector2 sep, Vector2 distance, float distanceSq, float closeLenSq, Vector2 otherPosition, Vector2 otherVelocity) {

            align += otherVelocity;
            center += otherPosition;

            if (distanceSq > Constants.ZeroCompare * Constants.ZeroCompare && distanceSq < closeLenSq) sep -= distance / distanceSq;
        }    
        internal static Vector2 FlockSteer(float neighbours, BoidEntity checkBoid, Vector2 align, Vector2 center, Vector2 sep, Vector2 steer)
        {
            align /= neighbours;
            center /= neighbours;

            Vector2 v = checkBoid.Velocity;
            Vector2 p = checkBoid.Position;
            float maxSpeed = BoidConstants.MaxSpeed;

            // ALIGNMENT: desired = normalize(avgVel) * maxSpeed, steer = desired - v  (tiny change)
            if (align.LengthSquared() > Constants.ZeroCompare)
            {
                Vector2 desiredAlign = Vector2.Normalize(align) * maxSpeed;
                steer += (desiredAlign - v) * BoidConstants.AlignFactor;
            }

            // COHESION: seek COM => desired = normalize(COM - pos) * maxSpeed, steer = desired - v  (tiny change)
            Vector2 toCOM = center - p;
            if (toCOM.LengthSquared() > Constants.ZeroCompare)
            {
                Vector2 desiredCoh = Vector2.Normalize(toCOM) * maxSpeed;
                steer += (desiredCoh - v) * BoidConstants.CoheFactor;
            }

            // SEPARATION: use accumulated repulsion; normalize late, desired - v  (tiny change)
            if (sep.LengthSquared() > Constants.ZeroCompare)
            {
                Vector2 desiredSep = Vector2.Normalize(sep) * maxSpeed;
                steer += (desiredSep - v) * BoidConstants.SepFactor;
            }

            // keep your little bit of randomness (unchanged)
            steer += Utils.RandomVector(BoidConstants.RandomSteer, BoidConstants.RandomSteer);

            return steer;
        }

    }
}


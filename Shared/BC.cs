using System;
using Microsoft.Xna.Framework;

namespace Boids.Shared
{
    public static class BC
    {
        public enum Edge {Left, Right,Top,Bottom}
        public static Vector2 TorusDistance(Vector2 a, Vector2 b, float width, float height)
        {
            float dx = MathF.Abs(b.X - a.X);
            float dy = MathF.Abs(b.Y - a.Y);

            if (dx > width / 2)
            {
                dx = width - dx;
            }
            if (dy > height / 2)
            {
                dy = height - dy;
            }

            return new Vector2(dx, dy);
        }

        internal const int EdgeCount = 4;

        // Fills edgeList (EdgeCount long, indexed by Edge) with the distance from the entity's rim to each wall.
        // Callers pass a stackalloc span: this runs a few times per boid per frame.
        internal static void PosEdge(Vector2 position, float radius, Span<float> edgeList)
        {
            edgeList[(int) Edge.Left] = position.X - radius;
            edgeList[(int) Edge.Right] = Constants.ActiveWidth - radius - position.X;
            edgeList[(int) Edge.Top] = position.Y - radius;
            edgeList[(int) Edge.Bottom] = Constants.ActiveHeight - radius - position.Y;
        }

        public static Edge? ClosestEdge(Vector2 position, float radius, float proxRadius, float proxTrigger=0.03f)
        {
            Span<float> edgeList = stackalloc float[EdgeCount];
            PosEdge(position, radius, edgeList);

            // Ties go to the first edge in Edge order
            int idx = 0;
            for (int i = 1; i < EdgeCount; i++)
                if (edgeList[i] < edgeList[idx]) idx = i;
            float minDist = edgeList[idx];
            Edge closest = (Edge)idx;

            if (proxTrigger <= 0f) return closest;
            else if (proxTrigger < MathHelper.Clamp(1f-(minDist/proxRadius),0f,1f)) 
                return closest;
            else
                return null;
        }

        public static Vector2 PosCheck(Vector2 position, float radius)
        {
            if (position.X-radius <= 0)
            {
                position.X = radius;
            }
            else if (position.X + radius >= Constants.ActiveWidth)
            {
                position.X = Constants.ActiveWidth - radius;        
            }
            if (position.Y - radius <= 0)
            {
                position.Y = radius;
            }
            else if (position.Y + radius >= Constants.ActiveHeight)
            {
                position.Y = Constants.ActiveHeight - radius;
            }
            return position;
        }
        public static Vector2 DistVect(Vector2 a, Vector2 b)
        {
            return b - a;
        }
    }
}

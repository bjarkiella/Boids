using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Boids.Player
{
    internal readonly record struct TerrainContact(bool InCloud, bool InTrees)
    {
        internal static TerrainContact From(Rectangle body, List<Rectangle> clouds, List<Rectangle> trees)
        {
            bool Touches(List<Rectangle> bounds) => bounds != null && bounds.Exists(r => body.Intersects(r));
            return new TerrainContact(Touches(clouds), Touches(trees));
        }
    }
}

using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Boids.Tests.Fuzz
{
    // Fixed cloud and tree layouts for the 1280x720 Player arena; the player starts at its centre (640, 360).
    internal sealed record FuzzTerrain(string Name, List<Rectangle> Clouds, List<Rectangle> Trees)
    {
        internal static readonly FuzzTerrain None = new(nameof(None), [], []);

        internal static readonly FuzzTerrain CloudAndTree = new(nameof(CloudAndTree), HeadlessRound.Clouds, HeadlessRound.Trees);

        internal static readonly FuzzTerrain ManyClouds = new(nameof(ManyClouds),
                [new(0, 0, 400, 120), new(500, 200, 250, 100), new(900, 50, 380, 200), new(100, 450, 300, 150), new(800, 500, 200, 220)],
                []);

        // Like the game's tree line along the bottom edge, with a cloud dipping into it
        internal static readonly FuzzTerrain TreeLine = new(nameof(TreeLine),
                [new(300, 500, 400, 120)],
                [new(0, 560, HeadlessRound.ArenaWidth, 160)]);

        // The player starts inside trees, so its first sprints are refused
        internal static readonly FuzzTerrain StartInTrees = new(nameof(StartInTrees),
                [new(560, 280, 160, 160)],
                [new(540, 260, 200, 200)]);

        internal static readonly FuzzTerrain Overcast = new(nameof(Overcast),
                [new(0, 0, HeadlessRound.ArenaWidth, HeadlessRound.ArenaHeight)],
                []);

        internal static readonly FuzzTerrain[] All = [None, CloudAndTree, ManyClouds, TreeLine, StartInTrees, Overcast];

        internal static FuzzTerrain ForSeed(int seed) => All[(seed % All.Length + All.Length) % All.Length];

        // Pastes into C#
        public override string ToString() => $"FuzzTerrain.{Name}";
    }
}

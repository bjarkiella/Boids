using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Boids.Boids;
using Boids.Player;
using Boids.Rounds;
using Boids.Shared;

namespace Boids.Tests
{
    // Builds and steps a Player-mode round without a window, at a fixed 1/60 s per frame.
    internal static class HeadlessRound
    {
        internal const int ArenaWidth = 1280;
        internal const int ArenaHeight = 720;
        internal static readonly TimeSpan FrameTime = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);

        internal static readonly List<Rectangle> Clouds = [new Rectangle(200, 100, 300, 150)];
        internal static readonly List<Rectangle> Trees = [new Rectangle(700, 520, 200, 200)];

        internal static PlayerRound Start(int seed, int boidCount = RoundConstants.PlayerModeBoidCount)
        {
            UsePlayerArena();
            Utils.Seed(seed);
            return new PlayerRound(PlayerResources.Headless(), BoidResources.Headless(), boidCount);
        }

        // The 1280x720 Player-mode arena (no panel), strict invariants and a 1/60 s frame
        internal static void UsePlayerArena() => UseArena(panelHeight: 0);

        // A 1280x720 window with a bottom panel (Simulation mode: Constants.DefaultPanelHeight)
        internal static void UseArena(int panelHeight)
        {
            Constants.SWidth = ArenaWidth;
            Constants.SHeight = ArenaHeight;
            Constants.PWidth = Constants.SWidth;
            Constants.PHeight = panelHeight;
            Invariants.Strict = true;
            Time.Update(new GameTime(TimeSpan.Zero, FrameTime));
        }

        internal static void Step(PlayerRound round, PredatorIntent intent) => Step(round, intent, Clouds, Trees);

        internal static void Step(PlayerRound round, PredatorIntent intent, List<Rectangle> clouds, List<Rectangle> trees)
        {
            Time.Update(new GameTime(FrameTime * (round.Frame + 1), FrameTime));
            round.Step(intent, clouds, trees);
        }

        // Flies a square, bites every 20 frames and sprints only 60 frames into each leg,
        // so the player never sprints from standstill.
        internal static PredatorIntent OrdinaryInput(int frame)
        {
            MoveKeys[] legs = [MoveKeys.Right, MoveKeys.Down, MoveKeys.Left, MoveKeys.Up];
            return new PredatorIntent(
                    legs[frame / 90 % legs.Length],
                    SprintPressed: frame % 90 == 60,
                    EatPressed: frame % 20 == 0,
                    ToggleDebugPressed: false);
        }
    }
}

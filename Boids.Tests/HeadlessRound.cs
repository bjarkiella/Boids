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
        private static readonly TimeSpan _frameTime = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);

        internal static readonly List<Rectangle> Clouds = [new Rectangle(200, 100, 300, 150)];
        internal static readonly List<Rectangle> Trees = [new Rectangle(700, 520, 200, 200)];

        internal static PlayerRound Start(int seed)
        {
            Constants.SWidth = 1280;
            Constants.SHeight = 720;
            Constants.PWidth = Constants.SWidth;
            Constants.PHeight = 0;
            Invariants.Strict = true;
            Utils.Seed(seed);
            Time.Update(new GameTime(TimeSpan.Zero, _frameTime));
            return new PlayerRound(PlayerResources.Headless(), BoidResources.Headless());
        }

        internal static void Step(PlayerRound round, PredatorIntent intent)
        {
            Time.Update(new GameTime(_frameTime * (round.Frame + 1), _frameTime));
            round.Step(intent, Clouds, Trees);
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

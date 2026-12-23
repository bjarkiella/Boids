using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using Xunit;
using Boids.Boids;
using Boids.Shared;

namespace Boids.Tests.Fuzz
{
    internal sealed record SimulationFailure(int Seed, int Frames, int Frame, string Message, Exception Error, IReadOnlyList<string> Log)
    {
        public override string ToString()
        {
            StringBuilder text = new();
            text.AppendLine($"Simulation fuzz seed {Seed} failed at frame {Frame}: {Message}");
            text.AppendLine(Error.StackTrace);
            text.AppendLine("Panel actions and tuning before the failure:");
            foreach (string line in Log) text.AppendLine($"  {line}");
            text.AppendLine("Repro (the seed sets every action):");
            text.AppendLine($"SimulationFuzz.AssertClean(seed: {Seed}, frames: {Frames});");
            return text.ToString();
        }
    }

    // Simulation mode without a window: no predator, the 200 px panel, and the panel's buttons and sliders
    // driven at random. Slider values stay inside the SimUI ranges, rounded to 0.1 like SimUI rounds them.
    internal static class SimulationFuzz
    {
        private static readonly TimeSpan _frameTime = HeadlessRound.FrameTime;
        private static readonly int[] _buttons = [1, 10, 100, -1, -10, -100];
        private const int MaxBoids = 200; // flocking is O(n²); keep the run quick

        internal static SimulationFailure Run(int seed, int frames)
        {
            Constants.SWidth = 1280;
            Constants.SHeight = 720;
            Constants.PWidth = Constants.SWidth;
            Constants.PHeight = Constants.DefaultPanelHeight;
            Invariants.Strict = true;
            Utils.Seed(seed);
            Random rng = new(seed);
            List<string> log = [];
            int frame = 0;
            try
            {
                Time.Update(new GameTime(TimeSpan.Zero, _frameTime));
                BoidManager boids = new(BoidResources.Headless());
                Tune(rng, log, frame, all: true);
                Press(boids, rng.Next(0, 151), log, frame);

                for (frame = 1; frame <= frames; frame++)
                {
                    if (rng.Next(30) == 0) Tune(rng, log, frame, all: false);
                    if (rng.Next(60) == 0) Press(boids, _buttons[rng.Next(_buttons.Length)], log, frame);

                    Time.Update(new GameTime(_frameTime * frame, _frameTime));
                    boids.Update();
                    for (int i = 0; i < boids.ListOfBoids.Count; i++)
                        Invariants.BoidInArena(boids.ListOfBoids[i].Position, i);
                }
            }
            catch (Exception e)
            {
                return new SimulationFailure(seed, frames, frame, e.Message, e, log);
            }
            return null;
        }

        internal static void AssertClean(int seed, int frames)
        {
            using GameStatics _ = new();
            SimulationFailure failure = Run(seed, frames);
            Assert.True(failure is null, failure?.ToString());
        }

        // SimUI: cohesion, separation, alignment 0..5; min and max speed 50..400, set apart, so min can pass max
        private static void Tune(Random rng, List<string> log, int frame, bool all)
        {
            int slider = all ? -1 : rng.Next(5);
            float Value(float min, float max) => MathF.Round(min + (float)rng.NextDouble() * (max - min), 1);
            if (slider is -1 or 0) BoidConstants.CoheFactor = Value(BoidConstants.boidMinFactor, BoidConstants.boidMaxFactor);
            if (slider is -1 or 1) BoidConstants.SepFactor = Value(BoidConstants.boidMinFactor, BoidConstants.boidMaxFactor);
            if (slider is -1 or 2) BoidConstants.AlignFactor = Value(BoidConstants.boidMinFactor, BoidConstants.boidMaxFactor);
            if (slider is -1 or 3) BoidConstants.MinSpeed = Value(50f, 400f);
            if (slider is -1 or 4) BoidConstants.MaxSpeed = Value(50f, 400f);
            log.Add($"frame {frame}: cohesion {BoidConstants.CoheFactor}, separation {BoidConstants.SepFactor}, " +
                    $"alignment {BoidConstants.AlignFactor}, speed {BoidConstants.MinSpeed}..{BoidConstants.MaxSpeed}");
        }

        // The panel's +1/+10/+100 and -1/-10/-100 buttons
        private static void Press(BoidManager boids, int change, List<string> log, int frame)
        {
            for (int i = 0; i < change && boids.ListOfBoids.Count < MaxBoids; i++) boids.SpawnBoid();
            for (int i = 0; i > change; i--) boids.RemoveBoid();
            log.Add($"frame {frame}: {change:+0;-0} boids -> {boids.ListOfBoids.Count}");
        }
    }
}

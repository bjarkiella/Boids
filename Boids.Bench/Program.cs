using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Boids.Boids;
using Boids.Shared;

namespace Boids.Bench
{
    // Times BoidManager.Update in the Simulation arena (1280x720 window, bottom panel) without a window.
    // Usage: dotnet run -c Release --project Boids.Bench [-- count1 count2 ...]
    internal static class Program
    {
        private static readonly TimeSpan _frameTime = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        private const int WarmupFrames = 30;
        private const int MinFrames = 60;
        private const double MinSeconds = 3.0;

        private static void Main(string[] args)
        {
            int[] counts = args.Length > 0 ? Array.ConvertAll(args, int.Parse) : [500, 1000, 2000, 5000];

            Constants.SWidth = Constants.DefaultSWidth;
            Constants.SHeight = Constants.DefaultSHeight;
            Constants.PWidth = Constants.SWidth;
            Constants.PHeight = Constants.DefaultPanelHeight;
            Invariants.Strict = true;

            // The median shrugs off frames slowed by other processes; compare it between runs on a busy machine
            Console.WriteLine($"{"boids",7} {"frames",7} {"ms/frame",9} {"p50 ms",8} {"p95 ms",8} {"alloc KB/frame",15}");
            foreach (int count in counts) Run(count);
        }

        private static void Run(int count)
        {
            Utils.Seed(1);
            int frame = 0;
            SetFrame(frame);
            BoidManager manager = new(BoidResources.Headless());
            for (int i = 0; i < count; i++) manager.SpawnBoid();

            for (int i = 0; i < WarmupFrames; i++)
            {
                SetFrame(++frame);
                manager.Update();
            }

            GC.Collect();
            // All threads: the neighbour pass runs on the thread pool
            long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
            List<double> samples = [];
            Stopwatch total = Stopwatch.StartNew();
            while (samples.Count < MinFrames || total.Elapsed.TotalSeconds < MinSeconds)
            {
                SetFrame(++frame);
                long start = Stopwatch.GetTimestamp();
                manager.Update();
                samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            long allocBytes = GC.GetTotalAllocatedBytes(precise: true) - allocBefore;

            samples.Sort();
            double mean = 0;
            foreach (double s in samples) mean += s;
            mean /= samples.Count;
            double p50 = samples[samples.Count / 2];
            double p95 = samples[(int)(samples.Count * 0.95)];
            Console.WriteLine($"{count,7} {samples.Count,7} {mean,9:F2} {p50,8:F2} {p95,8:F2} {allocBytes / 1024.0 / samples.Count,15:F1}");
        }

        private static void SetFrame(int frame) => Time.Update(new GameTime(_frameTime * frame, _frameTime));
    }
}

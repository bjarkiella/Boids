using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Xunit;
using Boids.Player;
using Boids.Rounds;
using Boids.Shared;

namespace Boids.Tests.Fuzz
{
    // Frame is the 1-based frame that threw (round.Frame + 1). Script runs up to and including that frame.
    internal sealed record FuzzFailure(int Seed, FuzzTerrain Terrain, int Boids, int Frame, Exception Error, IReadOnlyList<Hold> Script)
    {
        internal string Message => Error.Message;

        // Shrinking keeps a candidate only when it breaks the same rule
        internal string Rule => Error is InvariantViolationException
            ? Message[..Message.IndexOf(": ", "Invariant violated: ".Length, StringComparison.Ordinal)]
            : $"{Error.GetType().Name} at {Error.TargetSite}";

        // A call that reproduces this failure in a regression test
        internal string Repro() =>
            $"PlayerFuzz.AssertClean(seed: {Seed}, {Terrain}, boids: {Boids}, [{Environment.NewLine}{IntentScript.Format(Script)}{Environment.NewLine}]);";

        public override string ToString() =>
            $"Player fuzz seed {Seed} ({Terrain}, {Boids} boids) failed at frame {Frame}: {Message}{Environment.NewLine}{Repro()}";
    }

    // Plays key scripts through a seeded PlayerRound with strict invariants, and shrinks failing scripts.
    internal static class PlayerFuzz
    {
        internal static FuzzFailure Run(int seed, FuzzTerrain terrain, int boids, IReadOnlyList<Hold> script)
        {
            PlayerRound round = HeadlessRound.Start(seed, boids);
            try
            {
                foreach (PredatorIntent intent in IntentScript.Expand(script))
                    HeadlessRound.Step(round, intent, terrain.Clouds, terrain.Trees);
            }
            catch (Exception e)
            {
                int frame = round.Frame + 1;
                return new FuzzFailure(seed, terrain, boids, frame, e, IntentScript.Take(script, frame));
            }
            return null;
        }

        internal static void AssertClean(int seed, FuzzTerrain terrain, int boids, IReadOnlyList<Hold> script)
        {
            using RestoreStatics _ = new();
            FuzzFailure failure = Run(seed, terrain, boids, script);
            Assert.True(failure is null, failure?.ToString());
        }

        // Greedy shrink: fewer boids and no terrain first (later replays run faster), then drop runs of segments,
        // cut segment lengths and drop keys. Every candidate replays from the seed and counts only if it fails
        // with the same rule. Stops at the time budget with the best so far.
        internal static FuzzFailure Shrink(FuzzFailure failure, TimeSpan budget)
        {
            Stopwatch clock = Stopwatch.StartNew();
            FuzzFailure best = failure;

            bool TryRun(FuzzTerrain terrain, int boids, IReadOnlyList<Hold> candidate)
            {
                if (clock.Elapsed > budget || candidate.Count == 0) return false;
                FuzzFailure result = Run(best.Seed, terrain, boids, IntentScript.Normalize(candidate));
                if (result is null || result.Rule != best.Rule) return false;
                best = result;
                return true;
            }
            bool Try(List<Hold> candidate) => TryRun(best.Terrain, best.Boids, candidate);

            if (best.Boids > 0 && !TryRun(best.Terrain, 0, best.Script))
                TryRun(best.Terrain, best.Boids / 2, best.Script);
            if (best.Terrain != FuzzTerrain.None)
                TryRun(FuzzTerrain.None, best.Boids, best.Script);

            bool progress = true;
            while (progress && clock.Elapsed < budget)
            {
                progress = false;

                for (int chunk = Math.Max(1, best.Script.Count / 2); chunk >= 1; chunk /= 2)
                    for (int start = 0; start + chunk <= best.Script.Count;)
                    {
                        List<Hold> candidate = [.. best.Script];
                        candidate.RemoveRange(start, chunk);
                        if (Try(candidate)) progress = true;
                        else start += chunk;
                    }

                for (int i = 0; i < best.Script.Count; i++)
                    for (int cut = best.Script[i].Frames / 2; cut >= 1 && i < best.Script.Count; cut /= 2)
                        while (i < best.Script.Count && best.Script[i].Frames > cut)
                        {
                            List<Hold> candidate = [.. best.Script];
                            candidate[i] = candidate[i] with { Frames = candidate[i].Frames - cut };
                            if (Try(candidate)) progress = true;
                            else break;
                        }

                for (int i = 0; i < best.Script.Count; i++)
                    for (int k = best.Script[i].Held.Length - 1; k >= 0; k--)
                    {
                        // A kept candidate can end the script early or merge segments
                        if (i >= best.Script.Count || k >= best.Script[i].Held.Length) break;
                        List<Hold> candidate = [.. best.Script];
                        candidate[i] = candidate[i] with { Held = [.. candidate[i].Held.Where((_, j) => j != k)] };
                        if (Try(candidate)) progress = true;
                    }
            }
            return best;
        }

        // One block per broken rule: every seed that broke it, then the earliest failure shrunk to a repro.
        internal static string Report(IReadOnlyList<FuzzFailure> failures, int seedsRun, int framesPerSeed, TimeSpan shrinkBudget)
        {
            StringBuilder report = new();
            report.AppendLine($"Player fuzz: {failures.Count} of {seedsRun} seeds failed ({framesPerSeed} frames, {failures[0].Boids} boids each).");
            foreach (IGrouping<string, FuzzFailure> rule in failures.GroupBy(f => f.Rule))
            {
                FuzzFailure first = rule.MinBy(f => f.Frame);
                report.AppendLine();
                report.AppendLine($"== {rule.Key}");
                report.AppendLine($"Seeds: {string.Join(", ", rule.Select(f => $"{f.Seed} (frame {f.Frame})"))}");
                report.AppendLine($"Seed {first.Seed} ({first.Terrain}) failed at frame {first.Frame}: {first.Message}");
                report.AppendLine(first.Error.StackTrace);
                report.AppendLine($"Recorded script ({IntentScript.Frames(first.Script)} frames):");
                report.AppendLine(first.Repro());
                FuzzFailure shrunk = Shrink(first, shrinkBudget);
                report.AppendLine($"Shrunk repro, fails at frame {shrunk.Frame}: {shrunk.Message}");
                report.AppendLine(shrunk.Repro());
            }
            return report.ToString();
        }
    }
}

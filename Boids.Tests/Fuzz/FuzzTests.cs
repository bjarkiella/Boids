using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Boids.Tests.Fuzz
{
    // Level 1 fuzz: seeded random play with strict invariants. Budgets come from FuzzBudget (env vars).
    public class FuzzTests
    {
        [Fact]
        public void RandomPlayerModeKeysKeepTheInvariants()
        {
            using RestoreStatics _ = new();
            List<FuzzFailure> failures = [];
            foreach (int seed in FuzzBudget.Seeds)
            {
                List<Hold> script = IntentGenerator.Generate(seed, FuzzBudget.PlayerFrames);
                FuzzFailure failure = PlayerFuzz.Run(seed, FuzzTerrain.ForSeed(seed), FuzzBudget.PlayerBoids, script);
                if (failure != null) failures.Add(failure);
            }

            Assert.True(failures.Count == 0,
                    failures.Count == 0 ? "" : PlayerFuzz.Report(failures, FuzzBudget.SeedCount, FuzzBudget.PlayerFrames, FuzzBudget.ShrinkTime));
        }

        [Fact]
        public void RandomSimulationPanelUseKeepsTheInvariants()
        {
            using RestoreStatics _ = new();
            List<SimulationFailure> failures = [.. FuzzBudget.Seeds
                .Select(seed => SimulationFuzz.Run(seed, FuzzBudget.SimulationFrames))
                .Where(f => f != null)];

            Assert.True(failures.Count == 0,
                    $"Simulation fuzz: {failures.Count} of {FuzzBudget.SeedCount} seeds failed ({FuzzBudget.SimulationFrames} frames each).\n" +
                    string.Join("\n", failures));
        }
    }
}

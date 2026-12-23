using System;
using System.Collections.Generic;
using System.Linq;

namespace Boids.Tests.Fuzz
{
    // Fuzz budgets. The defaults keep `dotnet test` quick. Raise them for a long local run, e.g.
    //   BOIDS_FUZZ_SEEDS=400 BOIDS_FUZZ_FRAMES=7200 dotnet test --filter "FullyQualifiedName~Fuzz"
    //   BOIDS_FUZZ_SEEDS       seeds per fuzz test (default 16)
    //   BOIDS_FUZZ_FIRST_SEED  first seed (default 0); with BOIDS_FUZZ_SEEDS=1 it replays one seed
    //   BOIDS_FUZZ_FRAMES      Player-mode frames per seed at 1/60 s (default 3600, one minute)
    //   BOIDS_FUZZ_BOIDS       Player-mode flock size (default 30; the game uses 150, and flocking is O(n²))
    //   BOIDS_FUZZ_SIM_FRAMES  Simulation-mode frames per seed (default 300; up to 200 boids)
    //   BOIDS_FUZZ_SHRINK_SECONDS  time allowed to shrink each failure to a short repro (default 60)
    internal static class FuzzBudget
    {
        internal static int FirstSeed => Read("BOIDS_FUZZ_FIRST_SEED", 0);
        internal static int SeedCount => Read("BOIDS_FUZZ_SEEDS", 16);
        internal static int PlayerFrames => Read("BOIDS_FUZZ_FRAMES", 3600);
        internal static int PlayerBoids => Read("BOIDS_FUZZ_BOIDS", 30);
        internal static int SimulationFrames => Read("BOIDS_FUZZ_SIM_FRAMES", 300);
        internal static TimeSpan ShrinkTime => TimeSpan.FromSeconds(Read("BOIDS_FUZZ_SHRINK_SECONDS", 60));

        internal static IEnumerable<int> Seeds => Enumerable.Range(FirstSeed, SeedCount);

        private static int Read(string name, int fallback)
        {
            string value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            if (!int.TryParse(value, out int parsed) || parsed < 0)
                throw new ArgumentException($"{name} must be a whole number >= 0, got '{value}'");
            return parsed;
        }
    }
}

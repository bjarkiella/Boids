using System;
using System.IO;

namespace Boids.Agent
{
    // Limits for agent mode (docs/agent-mode.md). Flocking is O(n²), so frames per request and boid counts stay capped.
    internal static class AgentConstants
    {
        public const int ProtocolVersion = 1;
        public const int DefaultPort = 47800;

        public const int MaxLineBytes = 64 * 1024;
        public const int MaxFramesPerRequest = 3600;
        public const int MaxKeysPerRequest = 16;
        public const int MaxSimulationBoids = 1000;
        public const int MaxReproEntries = 100_000;

        // Per MonoGame Update tick: budgeted frames run without drawing until either cap is hit, so the window keeps redrawing
        public const int MaxFramesPerTick = 240;
        public const int TickBudgetMs = 12;
        public const int MaxRequestsPerTick = 32;

        // Every agent frame lasts exactly this long; the client never picks dt
        public static readonly TimeSpan FrameTime = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);

        public static string DefaultArtifactsDir => Path.Combine(Path.GetTempPath(), "boids-agent");
    }
}

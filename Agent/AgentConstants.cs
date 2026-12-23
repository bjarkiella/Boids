using System;

namespace Boids.Agent
{
    // Limits for agent mode (docs/agent-mode.md). Frames per request and boid counts stay capped so one request stays short.
    internal static class AgentConstants
    {
        // Raised when a command is added, so clients can tell what a build speaks
        public const int ProtocolVersion = 2;
        public const int DefaultPort = 47800;
        public const int MinPort = 1;
        public const int MaxPort = 65535;
        public const string Usage = "usage: Boids [--agent [--port <1-65535>] [--seed <int>] [--artifacts <dir>]]";

        public const int MaxLineBytes = 64 * 1024;
        public const int MaxFramesPerRequest = 3600;
        public const int MaxKeysPerRequest = 16;
        // The flocking target: Boids.Bench keeps 5000 boids well inside a 60 fps frame. playtest/runner.py mirrors it.
        public const int MaxSimulationBoids = 5000;
        public const int MaxReproEntries = 100_000;

        // Each screenshot renders and encodes on the game thread and lands in temp storage, which may be RAM
        public const int MaxScreenshots = 1000;
        public const int MaxScreenshotPathChars = 512;

        // Per MonoGame Update tick: budgeted frames run without drawing until either cap is hit, so the window keeps redrawing
        public const int MaxFramesPerTick = 240;
        public const int TickBudgetMs = 12;
        public const int MaxRequestsPerTick = 32;

        // Every agent frame lasts exactly this long; the client never picks dt
        public static readonly TimeSpan FrameTime = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);

        // Requests are flat objects holding at most arrays of key names
        public const int MaxJsonDepth = 4;

        // Socket: pending connections, the pause after a failed accept, and how long shutdown waits to flush the last reply
        public const int AcceptBacklog = 4;
        public static readonly TimeSpan AcceptRetryDelay = TimeSpan.FromMilliseconds(100);
        public static readonly TimeSpan FlushGrace = TimeSpan.FromSeconds(1);
        public const int ReadChunkBytes = 4096;
    }
}

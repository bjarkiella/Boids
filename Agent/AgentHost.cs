using System;
using System.Diagnostics;

namespace Boids.Agent
{
    // Agent mode inside the running game: the socket plus the session, ticked from Game1.Update.
    internal sealed class AgentHost : IDisposable
    {
        private readonly AgentServer _server;
        private readonly AgentSession _session;
        private readonly Stopwatch _tickClock = new();

        internal AgentHost(AgentOptions options, IAgentGame game, int seed)
        {
            System.IO.Directory.CreateDirectory(options.ArtifactsDir);
            _session = new AgentSession(game, seed, options.ArtifactsDir);
            _server = new AgentServer(options.Port, _session.Enqueue);
        }

        internal bool QuitRequested => _session.QuitRequested;

        // After LoadContent: puts the game in the same state a restart{seed, mode:"None"} would
        internal void Start() => _session.Start();

        // Wall-clock time only decides how frames split across ticks, never what a frame does
        internal void Tick()
        {
            _tickClock.Restart();
            _session.Tick(AgentConstants.MaxFramesPerTick, () => _tickClock.ElapsedMilliseconds >= AgentConstants.TickBudgetMs);
        }

        public void Dispose() => _server.Dispose();
    }
}

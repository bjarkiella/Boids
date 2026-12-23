using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Boids.Agent
{
    // Agent mode inside the running game: the socket plus the session, ticked from Game1.Update.
    internal sealed class AgentHost : System.IDisposable
    {
        private readonly AgentServer _server;
        private readonly AgentSession _session;
        private readonly Stopwatch _tickClock = new();

        // Set when the artifacts directory was made for this launch; removed at exit if nothing was saved in it
        private readonly string _ownArtifactsDir;

        internal AgentHost(AgentOptions options, IAgentGame game, int seed)
        {
            // A fixed name in the shared temp folder could be made beforehand by another user, who could then swap a
            // screenshot for a link; a fresh directory is private (0700 on Unix). hello reports the path.
            string artifacts;
            if (options.ArtifactsDir == null)
                artifacts = _ownArtifactsDir = Directory.CreateTempSubdirectory("boids-agent-").FullName;
            else
                artifacts = Directory.CreateDirectory(options.ArtifactsDir).FullName;

            _session = new AgentSession(game, seed, artifacts);
            try
            {
                _server = new AgentServer(options.Port, _session.Enqueue);
            }
            catch
            {
                RemoveEmptyArtifactsDir();
                throw;
            }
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

        public void Dispose()
        {
            _server.Dispose();
            RemoveEmptyArtifactsDir();
        }

        private void RemoveEmptyArtifactsDir()
        {
            if (_ownArtifactsDir != null && Directory.Exists(_ownArtifactsDir) && !Directory.EnumerateFileSystemEntries(_ownArtifactsDir).Any())
                Directory.Delete(_ownArtifactsDir);
        }
    }
}

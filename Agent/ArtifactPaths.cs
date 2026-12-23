using System;
using System.IO;

namespace Boids.Agent
{
    // Screenshot paths come from the client, so they must land inside the artifacts directory: no "..", no absolute
    // path elsewhere, no symbolic link below the root that points out of it.
    internal static class ArtifactPaths
    {
        private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        // Returns the full path of a PNG inside root, or throws AgentProtocolException
        internal static string Resolve(string root, string requested)
        {
            if (string.IsNullOrWhiteSpace(requested) || requested.Contains('\0'))
                throw new AgentProtocolException("screenshot path is empty or invalid");
            // The link check below walks every directory level, so a long path would stall the game thread
            if (requested.Length > AgentConstants.MaxScreenshotPathChars)
                throw new AgentProtocolException($"screenshot path is longer than {AgentConstants.MaxScreenshotPathChars} characters");
            if (!requested.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                throw new AgentProtocolException("screenshot path must end in .png");

            // A filesystem root keeps its separator after trimming
            string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            string prefix = Path.EndsInDirectorySeparator(fullRoot) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(fullRoot, requested));
            if (!full.StartsWith(prefix, PathComparison))
                throw new AgentProtocolException($"screenshot path must stay inside the artifacts directory {fullRoot}");

            for (string p = full; p.Length > fullRoot.Length; p = Path.GetDirectoryName(p))
                // LinkTarget also sees dangling links, which File.Exists and Directory.Exists report as absent
                if (new FileInfo(p).LinkTarget != null)
                    throw new AgentProtocolException($"screenshot path must not go through a symbolic link ({p})");

            return full;
        }
    }
}

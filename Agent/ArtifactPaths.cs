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
            if (!requested.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                throw new AgentProtocolException("screenshot path must end in .png");

            string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            string full = Path.GetFullPath(Path.Combine(fullRoot, requested));
            if (!full.StartsWith(fullRoot + Path.DirectorySeparatorChar, PathComparison))
                throw new AgentProtocolException($"screenshot path must stay inside the artifacts directory {fullRoot}");

            for (string p = full; p.Length > fullRoot.Length; p = Path.GetDirectoryName(p))
                // LinkTarget also sees dangling links, which File.Exists and Directory.Exists report as absent
                if (new FileInfo(p).LinkTarget != null)
                    throw new AgentProtocolException($"screenshot path must not go through a symbolic link ({p})");

            return full;
        }
    }
}

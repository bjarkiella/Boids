using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Boids.Agent
{
    // Command-line options. Without --agent the game starts exactly as a normal launch.
    // ArtifactsDir is null unless --artifacts was given; AgentHost then makes a private temp directory.
    internal sealed record AgentOptions(bool Agent, int Port, int? Seed, string ArtifactsDir)
    {
        internal const string Usage = "usage: Boids [--agent [--port <1-65535>] [--seed <int>] [--artifacts <dir>]]";

        internal static readonly AgentOptions Normal = new(false, AgentConstants.DefaultPort, null, null);

        internal static AgentOptions Parse(IReadOnlyList<string> args)
        {
            bool agent = false;
            int? port = null;
            int? seed = null;
            string artifacts = null;

            for (int i = 0; i < args.Count; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--agent":
                        if (agent) throw Twice(arg);
                        agent = true;
                        break;
                    case "--port":
                        if (port != null) throw Twice(arg);
                        port = ParseInt(arg, ValueOf(args, ref i), 1, 65535);
                        break;
                    case "--seed":
                        if (seed != null) throw Twice(arg);
                        seed = ParseInt(arg, ValueOf(args, ref i), int.MinValue, int.MaxValue);
                        break;
                    case "--artifacts":
                        if (artifacts != null) throw Twice(arg);
                        artifacts = ValueOf(args, ref i);
                        if (string.IsNullOrWhiteSpace(artifacts)) throw new ArgumentException("--artifacts needs a directory");
                        break;
                    default:
                        throw new ArgumentException($"unknown argument '{arg}'");
                }
            }

            if (!agent)
            {
                if (port != null || seed != null || artifacts != null)
                    throw new ArgumentException("--port, --seed and --artifacts need --agent");
                return Normal;
            }
            return new AgentOptions(true, port ?? AgentConstants.DefaultPort, seed,
                    artifacts == null ? null : Path.GetFullPath(artifacts));
        }

        private static string ValueOf(IReadOnlyList<string> args, ref int i)
        {
            if (i + 1 >= args.Count) throw new ArgumentException($"{args[i]} needs a value");
            return args[++i];
        }

        private static int ParseInt(string arg, string value, int min, int max)
        {
            if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int result) || result < min || result > max)
                throw new ArgumentException($"{arg} needs an integer from {min} to {max}, got '{value}'");
            return result;
        }

        private static ArgumentException Twice(string arg) => new($"{arg} given twice");
    }
}

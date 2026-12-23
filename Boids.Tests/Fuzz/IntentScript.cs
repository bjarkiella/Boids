using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework.Input;
using Boids.Player;

namespace Boids.Tests.Fuzz
{
    // One script segment: hold these keys for Frames frames. new(720) is a 12 s idle.
    // Press keys (LeftShift, Space, RightShift) fire on the first frame a segment holds them, unless the
    // previous segment already held them: release for a segment in between to press again.
    internal sealed record Hold(int Frames, params Keys[] Held)
    {
        public override string ToString() => Held.Length == 0
            ? $"new({Frames})"
            : $"new({Frames}, {string.Join(", ", Held.Select(k => $"Keys.{k}"))})";
    }

    internal static class IntentScript
    {
        internal static int Frames(IReadOnlyList<Hold> script) => script.Sum(h => h.Frames);

        // Per-frame intents, read through PlayerInput like the game reads the keyboard
        internal static IEnumerable<PredatorIntent> Expand(IReadOnlyList<Hold> script)
        {
            KeyboardState previous = new();
            foreach (Hold hold in script)
            {
                KeyboardState current = new(hold.Held);
                for (int i = 0; i < hold.Frames; i++)
                {
                    yield return PlayerInput.From(current, previous);
                    previous = current;
                }
            }
        }

        // The first frames of the script. Merges neighbours that hold the same keys: the frames stay the same.
        internal static List<Hold> Take(IReadOnlyList<Hold> script, int frames)
        {
            List<Hold> taken = [];
            foreach (Hold hold in script)
            {
                if (frames <= 0) break;
                int n = Math.Min(hold.Frames, frames);
                frames -= n;
                if (n <= 0) continue;
                if (taken.Count > 0 && SameKeys(taken[^1], hold))
                    taken[^1] = taken[^1] with { Frames = taken[^1].Frames + n };
                else
                    taken.Add(hold with { Frames = n });
            }
            return taken;
        }

        internal static List<Hold> Normalize(IReadOnlyList<Hold> script) => Take(script, int.MaxValue);

        // C# that pastes into a collection expression, one segment per line
        internal static string Format(IReadOnlyList<Hold> script, string indent = "    ") =>
            string.Join("," + Environment.NewLine, script.Select(h => indent + h));

        private static bool SameKeys(Hold a, Hold b) => a.Held.Order().SequenceEqual(b.Held.Order());
    }
}

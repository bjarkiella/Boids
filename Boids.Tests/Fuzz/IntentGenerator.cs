using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Input;

namespace Boids.Tests.Fuzz
{
    // Seeded key scripts for the Player-mode fuzz. Uses its own Random, so the game's Utils stream stays the same.
    // Plain random keys rarely leave the player still for long, so a fifth of the segments are an idle of
    // 12-20 s, while drag runs the velocity down toward zero, followed by a sprint. Mixed with the full
    // sprints elsewhere in the script, they reach bugs that need a sprint after a long idle.
    internal static class IntentGenerator
    {
        private static readonly Keys[] _arrows = [Keys.Up, Keys.Down, Keys.Left, Keys.Right];
        private static readonly Keys[] _pressKeys = [Keys.LeftShift, Keys.Space, Keys.RightShift];

        internal static List<Hold> Generate(int seed, int frames)
        {
            Random rng = new(seed);
            List<Hold> script = [];
            int total = 0;
            void Add(int n, List<Keys> keys)
            {
                script.Add(new Hold(n, [.. keys]));
                total += n;
            }

            while (total < frames)
            {
                int pick = rng.Next(100);
                if (pick < 35)
                {
                    // Held movement, sometimes with a press key from its first frame
                    List<Keys> keys = Arrows(rng);
                    if (rng.Next(3) == 0) keys.Add(_pressKeys[rng.Next(_pressKeys.Length)]);
                    Add(rng.Next(1, 181), keys);
                }
                else if (pick < 50)
                {
                    // A short tap, moving or not, then a release
                    List<Keys> keys = rng.Next(2) == 0 ? Arrows(rng) : [];
                    keys.Add(_pressKeys[rng.Next(_pressKeys.Length)]);
                    Add(rng.Next(1, 4), keys);
                    Add(rng.Next(1, 10), []);
                }
                else if (pick < 65)
                {
                    Add(rng.Next(1, 121), []);
                }
                else if (pick < 80)
                {
                    // A sprint runs one second unless it reaches trees; hold past it, then release the key
                    Add(rng.Next(55, 76), [.. Arrows(rng), Keys.LeftShift]);
                    Add(rng.Next(1, 30), []);
                }
                else
                {
                    Add(rng.Next(12 * 60, 20 * 60 + 1), []);
                    Add(rng.Next(1, 91), [.. Arrows(rng), Keys.LeftShift]);
                }
            }
            return IntentScript.Take(script, frames);
        }

        // One to four arrow keys, opposite pairs included
        private static List<Keys> Arrows(Random rng)
        {
            List<Keys> keys = [];
            int count = rng.Next(10) switch { < 6 => 1, < 9 => 2, _ => rng.Next(3, 5) };
            while (keys.Count < count)
            {
                Keys key = _arrows[rng.Next(_arrows.Length)];
                if (!keys.Contains(key)) keys.Add(key);
            }
            return keys;
        }
    }
}

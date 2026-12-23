using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;

using Boids.Player;

namespace Boids.Shared
{
    internal sealed class InvariantViolationException(string message) : Exception(message);

    // Game-state asserts. Strict throws InvariantViolationException so tests and agent playtests stop at the
    // frame the state went bad. Non-strict (Release default) writes each rule to stderr once and play goes on.
    // The checks run every frame for every boid: keep them to a few comparisons, and build strings only on failure.
    internal static class Invariants
    {
#if DEBUG
        internal static bool Strict { get; set; } = true;
#else
        internal static bool Strict { get; set; } = false;
#endif

        // A boid's frame ends in BoidEntity.Integrate, which runs BC.PosCheck whenever the boid is near or past
        // an edge, so its centre stays at least its radius inside the arena. The check lets the centre go
        // ArenaMargin past the edge before failing, well clear of float noise: a centre that far out means the
        // edge clamp was skipped.
        internal const float ArenaMargin = 32f;

        private static readonly HashSet<string> _reported = [];

        internal static void Finite(Vector2 value, object owner, string field)
        {
            if (!float.IsFinite(value.X) || !float.IsFinite(value.Y))
                Fail($"{owner.GetType().Name} {field} is not finite", value.ToString());
        }

        internal static void BoidInArena(Vector2 position, int index)
        {
            if (position.X < -ArenaMargin || position.X > Constants.ActiveWidth + ArenaMargin
                    || position.Y < -ArenaMargin || position.Y > Constants.ActiveHeight + ArenaMargin)
                Fail("boid left the arena", $"boid {index} at {position}, arena {Constants.ActiveWidth}x{Constants.ActiveHeight}, margin {ArenaMargin}");
        }

        internal static void BoidCountDidNotRise(int before, int after)
        {
            if (after > before)
                Fail("boid count rose during a round step", $"{before} -> {after}");
        }

        internal static void PlayerOpacityInRange(float opacity)
        {
            // NaN fails too: every comparison with NaN is false
            if (!(opacity >= PlayerFlight.MinOpacity && opacity <= PlayerFlight.MaxOpacity))
                Fail("player opacity out of range", $"{opacity}, expected {PlayerFlight.MinOpacity}..{PlayerFlight.MaxOpacity}");
        }

        // rule names the broken invariant and is the stderr dedupe key; detail carries this occurrence's values.
        internal static void Fail(string rule, string detail)
        {
            string message = $"Invariant violated: {rule}: {detail}";
            if (Strict) throw new InvariantViolationException(message);
            if (_reported.Add(rule))
                Console.Error.WriteLine($"{message}{Environment.NewLine}{new StackTrace(1, true)}");
        }
    }
}

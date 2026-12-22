using System;
using Microsoft.Xna.Framework.Input;

namespace Boids.Player
{
    [Flags]
    internal enum MoveKeys
    {
        None = 0,
        Up = 1,
        Down = 2,
        Right = 4,
        Left = 8
    }

    // Move keeps each direction apart: walls block single keys, so opposite keys must not cancel early.
    internal readonly record struct PredatorIntent(
            MoveKeys Move,
            bool SprintPressed,
            bool EatPressed,
            bool ToggleDebugPressed);

    internal static class PlayerInput
    {
        public static PredatorIntent From(KeyboardState current, KeyboardState previous)
        {
            MoveKeys move = MoveKeys.None;
            if (current.IsKeyDown(Keys.Up)) move |= MoveKeys.Up;
            if (current.IsKeyDown(Keys.Down)) move |= MoveKeys.Down;
            if (current.IsKeyDown(Keys.Right)) move |= MoveKeys.Right;
            if (current.IsKeyDown(Keys.Left)) move |= MoveKeys.Left;

            bool Pressed(Keys key) => current.IsKeyDown(key) && !previous.IsKeyDown(key);
            bool HeldBothFrames(Keys key) => current.IsKeyDown(key) && previous.IsKeyDown(key);

            return new PredatorIntent(
                    move,
                    SprintPressed: Pressed(Keys.LeftShift),
                    EatPressed: HeldBothFrames(Keys.Space),
                    ToggleDebugPressed: HeldBothFrames(Keys.RightShift));
        }
    }
}

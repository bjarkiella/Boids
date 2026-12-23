using System;
using System.Linq;
using Microsoft.Xna.Framework.Input;
using Xunit;
using Boids.Player;

namespace Boids.Tests
{
    public class PlayerInputTests
    {
        // pressed names the press flags expected set: "Sprint", "Eat", "Debug", comma-separated
        [Theory]
        [InlineData(Keys.LeftShift, true, false, "Sprint")]
        [InlineData(Keys.LeftShift, true, true, "")]       // held sprint key: no second sprint
        [InlineData(Keys.LeftShift, false, true, "")]      // released
        [InlineData(Keys.Space, true, false, "Eat")]
        [InlineData(Keys.Space, true, true, "")]
        [InlineData(Keys.RightShift, true, false, "Debug")]
        [InlineData(Keys.RightShift, true, true, "")]
        public void PressKeysCountOnTheirPressFrameOnly(Keys key, bool downNow, bool downBefore, string pressed)
        {
            KeyboardState current = downNow ? new KeyboardState(key) : new KeyboardState();
            KeyboardState previous = downBefore ? new KeyboardState(key) : new KeyboardState();

            PredatorIntent intent = PlayerInput.From(current, previous);

            string[] expected = pressed.Split(',', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(expected.Contains("Sprint"), intent.SprintPressed);
            Assert.Equal(expected.Contains("Eat"), intent.EatPressed);
            Assert.Equal(expected.Contains("Debug"), intent.ToggleDebugPressed);
        }

        // The expected flags are a string because a public test method cannot take the internal enum.
        [Theory]
        [InlineData(new[] { Keys.Up }, "Up")]
        [InlineData(new[] { Keys.Down }, "Down")]
        [InlineData(new[] { Keys.Left }, "Left")]
        [InlineData(new[] { Keys.Right }, "Right")]
        [InlineData(new[] { Keys.Up, Keys.Down }, "Up, Down")]           // opposite keys stay apart for wall blocking
        [InlineData(new[] { Keys.Left, Keys.Right }, "Right, Left")]
        [InlineData(new[] { Keys.Up, Keys.Down, Keys.Left, Keys.Right }, "Up, Down, Right, Left")]
        [InlineData(new[] { Keys.Space, Keys.LeftShift }, "None")]       // press keys do not move
        public void MoveReportsEveryHeldDirectionOnEveryFrame(Keys[] held, string move)
        {
            KeyboardState keys = new(held);

            Assert.Equal(move, PlayerInput.From(keys, new KeyboardState()).Move.ToString());
            Assert.Equal(move, PlayerInput.From(keys, keys).Move.ToString());
        }
    }
}

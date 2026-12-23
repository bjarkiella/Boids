using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

using Boids.Boids;
using Boids.Rounds;

namespace Boids.Agent
{
    internal readonly record struct UiButton(string Text, bool Enabled);
    internal readonly record struct UiSlider(string Name, double Value, double Min, double Max);
    internal sealed record UiSnapshot(IReadOnlyList<UiButton> Buttons, IReadOnlyList<UiSlider> Sliders);

    // What AgentSession needs from the game. Game1 implements it; tests use a headless PlayerRound.
    // Every member runs on the game thread.
    internal interface IAgentGame
    {
        Game1.GameMode Mode { get; }

        // The active Player-mode round, null in other modes
        PlayerRound Round { get; }

        // The flock of the active Player or Simulation mode, null in menus
        IReadOnlyList<BoidEntity> Boids { get; }

        // This frame's terrain bounds, empty in menus
        List<Rectangle> CloudBounds();
        List<Rectangle> TreeBounds();

        // Seeds gameplay randomness and rebuilds the world so the result matches a fresh launch followed by entering mode
        void Restart(int seed, Game1.GameMode mode);

        // One frame of the normal game loop with these keys held
        void AdvanceFrame(GameTime time, KeyboardState keys);

        UiSnapshot ReadUi();

        // Clicks the first visible button with this text. Returns null on success, else why nothing was clicked.
        string Click(string text);

        // Sets the first visible slider with this name (as ReadUi lists it) and runs its change handlers.
        // Returns null on success, else why nothing was set.
        string SetSlider(string name, double value);

        void SaveScreenshot(string path);
    }
}

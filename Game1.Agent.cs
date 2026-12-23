using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

using Boids.Agent;
using Boids.Boids;
using Boids.Rounds;
using Boids.Shared;

namespace Boids
{
    // Agent mode's view of the game (docs/agent-mode.md). AgentSession calls these on the game thread, from Update.
    public partial class Game1 : IAgentGame
    {
        private bool InWorld => _gamemode is GameMode.Player or GameMode.Simulation;

        GameMode IAgentGame.Mode => _gamemode;

        PlayerRound IAgentGame.Round => _gamemode == GameMode.Player ? _playerRound : null;

        IReadOnlyList<BoidEntity> IAgentGame.Boids => _gamemode switch
        {
            GameMode.Player => _playerRound.Boids,
            GameMode.Simulation => _boidManager.ListOfBoids,
            _ => null,
        };

        List<Rectangle> IAgentGame.CloudBounds() => InWorld ? _backgroundManager.GetCloudBounds() : [];

        List<Rectangle> IAgentGame.TreeBounds() => InWorld ? _backgroundManager.GetTreeBounds() : [];

        // Puts back everything a launch sets, then consumes the seeded random stream in the same order as a fresh
        // launch would on its way into mode: the background first, then the mode's setup.
        void IAgentGame.Restart(int seed, GameMode mode)
        {
            _soundManager.StopAmbient();
            Utils.Seed(seed);
            Invariants.Strict = true;
            Constants.SWidth = Constants.DefaultSWidth;
            Constants.SHeight = Constants.DefaultSHeight;
            Constants.PWidth = Constants.SWidth;
            Constants.PHeight = Constants.DefaultPanelHeight;
            BoidConstants.ResetTuning();
            Time.Update(new GameTime(TimeSpan.Zero, AgentConstants.FrameTime));
            _prevKeyboardState = default;
            _playerRound = null;
            _boidManager = null;
            // Options keeps popup state between visits; a fresh launch starts without it
            _optionsUI = null;
            LoadWorld();

            _gamemode = mode;
            switch (mode)
            {
                case GameMode.None:
                    SetupStartup();
                    break;
                case GameMode.Player:
                    SetupPlayerMode();
                    break;
                case GameMode.Simulation:
                    SetupSimulation();
                    break;
                default:
                    throw new ArgumentException($"agent restart cannot enter {mode}", nameof(mode));
            }
        }

        void IAgentGame.AdvanceFrame(GameTime time, KeyboardState keys) => UpdateFrame(time, keys);

        UiSnapshot IAgentGame.ReadUi() => GumUi.Read(Gum.Root);

        string IAgentGame.Click(string text) => GumUi.Click(Gum.Root, text);

        // Renders the current frame off screen at the arena size, whatever size the window has.
        // Writes a new file and renames it over path, so an existing link at path is replaced, never written through.
        void IAgentGame.SaveScreenshot(string path)
        {
            using RenderTarget2D target = new(GraphicsDevice, Constants.SWidth, Constants.SHeight);
            GraphicsDevice.SetRenderTarget(target);
            try
            {
                DrawScene();
            }
            finally
            {
                GraphicsDevice.SetRenderTarget(null);
            }

            string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (FileStream file = new(temporary, FileMode.CreateNew, FileAccess.Write))
                    target.SaveAsPng(file, target.Width, target.Height);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }
}

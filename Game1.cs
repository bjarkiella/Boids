using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MonoGameGum;
using Gum.Wireframe;

using Boids.Agent;
using Boids.Shared;
using Boids.Boids;
using Boids.Player;
using Boids.Rounds;
using Boids.ui;
using Boids.Background;
using Boids.Sound;

namespace Boids
{

    public partial class Game1 : Game
    {
        private readonly GraphicsDeviceManager _graphics;
        private SpriteBatch _spriteBatch;
        GumService Gum => GumService.Default;
        KeyboardState _prevKeyboardState;
        BoidManager _boidManager;
        PlayerRound _playerRound;

        BackgroundManager _backgroundManager;
        BackgroundResources _backgroundResources;
        BoidResources _boidResources;
        PlayerResources _playerResources;

        public static float BoidVisionRadius {get; private set;}
        // PlayerCamera _playerCamera;
        private SoundManager _soundManager;
        private SimUI _simUI;
        private StartupUI _startupUI;
        private OptionsUI _optionsUI;
        private TimerUI _timerUI = new();
        private BoidCountUI _boidCountUI = new();

        public enum GameMode { None, Simulation, Player, Options }
        private GameMode _gamemode = GameMode.None;

        // Null unless launched with --agent (docs/agent-mode.md)
        private readonly AgentHost _agent;

        internal Game1(AgentOptions options)
        {
            if (options.Agent)
            {
                // Strict before any round exists; the socket binds first, so a port in use fails before a window opens
                Invariants.Strict = true;
                _agent = new AgentHost(options, this, options.Seed ?? Random.Shared.Next());
            }

            _graphics = new GraphicsDeviceManager(this);
            _graphics.PreferredBackBufferHeight = Constants.SHeight;
            _graphics.PreferredBackBufferWidth = Constants.SWidth;
            Content.RootDirectory = "Content";
            IsMouseVisible = true;
            Window.AllowUserResizing = true;
            Window.ClientSizeChanged += OnResize;
            _soundManager = new SoundManager();

            if (_agent != null)
            {
                // The arena stays 1280x720 whatever the window does, and frames keep coming while it is hidden or unfocused
                Window.AllowUserResizing = false;
                _graphics.SynchronizeWithVerticalRetrace = false;
                InactiveSleepTime = TimeSpan.Zero;
            }
        }

        // The window size the game lays itself out for. Agent mode pins it, so seeded runs match on any window manager.
        private int ScreenWidth => _agent != null ? Constants.DefaultSWidth : Window.ClientBounds.Width;
        private int ScreenHeight => _agent != null ? Constants.DefaultSHeight : Window.ClientBounds.Height;

        private void OnResize(object sender, EventArgs e)
        {
            if (_agent != null) return;

            // Update dimension constants
            Constants.SWidth = Window.ClientBounds.Width;
            Constants.SHeight = Window.ClientBounds.Height;
            Constants.PWidth = Constants.SWidth;

            GumService.Default.Root.Width = Constants.SWidth;
            GumService.Default.Root.Height = Constants.SHeight;
            
            // Resize UI if in simulation mode
            if (_gamemode == GameMode.None && _startupUI != null)
            {
                _startupUI.ReSizeUI(Constants.SWidth, Constants.SHeight);
            }

            // Resize UI if in simulation mode
            if (_gamemode == GameMode.Simulation && _simUI != null)
            {
                _simUI.ReSizeUI(Constants.SWidth, Constants.SHeight);
            }
            // Resize timer UI if in player mode
            if (_gamemode == GameMode.Player && _timerUI != null)
            {
                _timerUI.ReSizeUI(Constants.SWidth, Constants.SHeight);
            }
            // Resize boid counter UI if in player mode
            if ((_gamemode == GameMode.Player || _gamemode == GameMode.Simulation) && _boidCountUI != null)
            {
                _boidCountUI.ReSizeUI(Constants.SWidth, Constants.SHeight);
            }
            // Resize UI if in options mode
            if (_gamemode == GameMode.Options && _optionsUI != null)
            {
                _optionsUI.ReSizeUI(Constants.SWidth, Constants.SHeight);
            }
        }
        protected override void Initialize()
        {
            Gum.Initialize(this);
            SetupStartup();
            base.Initialize();
        }

        protected override void LoadContent()
        {
            _spriteBatch = new SpriteBatch(GraphicsDevice);

            _backgroundResources = BackgroundResources.Load(Content);
            LoadWorld();

            // Loading sounds
            _soundManager.LoadContent(Content);

            _agent?.Start();
        }

        // Agent restarts call this again, so cloud positions and animation frames never carry over between runs.
        // Content caches the textures, so reloading only rebuilds frames and animations.
        private void LoadWorld()
        {
            // Background
            _backgroundManager = new BackgroundManager(_backgroundResources);

            // Resources (textures, frames and animations loaded by each domain)
            _boidResources = BoidResources.Load(Content);
            _playerResources = PlayerResources.Load(Content);

            // Some variable exposure, used for player detection
            BoidVisionRadius = BoidConstants.CalculateBoidVisionRadius(_boidResources.BoidAnimation);
        }

        protected override void Update(GameTime gameTime)
        {
            if (_agent != null)
            {
                // Frames advance only on agent commands, through UpdateFrame, at a fixed dt. Only quit (or the Exit button) ends the game.
                _agent.Tick();
                if (_agent.QuitRequested) Exit();
            }
            else
            {
                if (GamePad.GetState(PlayerIndex.One).Buttons.Back == ButtonState.Pressed)
                {
                    Exit();
                }
                UpdateFrame(gameTime, Keyboard.GetState());
            }

            base.Update(gameTime);
        }

        // One game frame. Every keyboard read in the frame goes through current, so agent mode can feed its own keys.
        private void UpdateFrame(GameTime gameTime, KeyboardState current)
        {
            Time.Update(gameTime);

            if (current.IsKeyDown(Keys.Escape))
            {
                _gamemode = GameMode.None;
                SetupStartup();
            }

            // Updating the boids and player movement
            switch (_gamemode)
            {
                case GameMode.None:
                    Gum.Update(gameTime);
                    break;
                case GameMode.Simulation:
                    _backgroundManager.Update();
                    _boidManager.Update();
                    if (_boidManager.ListOfBoids != null)
                    {
                        int boidsNumber = _boidManager.ListOfBoids.Count;
                        _boidCountUI.UpdateBoidCountDisplay(boidsNumber);
                    }
                    Gum.Update(gameTime);
                    break;
                case GameMode.Player:
                    _backgroundManager.Update();

                    List<Rectangle> cloudBounds = _backgroundManager.GetCloudBounds();
                    List<Rectangle> treeBounds = _backgroundManager.GetTreeBounds();
                    _playerRound.Step(PlayerInput.From(current, _prevKeyboardState),cloudBounds,treeBounds);
                    _boidCountUI.UpdateBoidCountDisplay(_playerRound.Boids.Count);

                    _timerUI.UpdateTimer();
                    break;
                case GameMode.Options:
                    Gum.Update(gameTime);
                    break;
            }
            _prevKeyboardState = current; // Used to keep track if key is pressed multiple times
        }
        private void SetupStartup()
        {
            _soundManager.StopAmbient();
            Gum.Root.Children.Clear();
            if (_startupUI == null)
            {
                _startupUI = new StartupUI();
                _startupUI.BuildUI(this);
                _startupUI.HookEvents();
            }
            _startupUI.ShowUI();
            _startupUI.OnSimulationModeClicked = () =>
            {
                _gamemode = GameMode.Simulation;
                SetupSimulation();
            };
            _startupUI.OnOptionClicked = () =>
            {
                _gamemode = GameMode.Options;
                SetupOptions();
            };
            _startupUI.OnPlayerModeClicked = () =>
            {
                _gamemode = GameMode.Player;
                SetupPlayerMode();

            };
            _startupUI.OnExitClicked = () =>
            {
                Exit();
            };
        }
        private void SetupSimulation()
        {
            _backgroundManager.InitializeStaticTrees();

            // Textures and boids created
            _boidManager = new BoidManager(_boidResources);

            // Window size resize 
            Constants.SWidth = ScreenWidth;
            Constants.SHeight = ScreenHeight;
            Constants.PWidth = Constants.SWidth;
            Constants.PHeight = Constants.DefaultPanelHeight;
            UIUtils.UpdateUISize(ScreenWidth,ScreenHeight);

            // New UI drawn
            Gum.Root.Children.Clear();
            if (_simUI == null)
            {
                _simUI = new SimUI();
                _simUI.BuildUI(_boidManager);
            }
            _simUI.RebuildAndShowUI(_boidManager);

            _boidCountUI.BuildBoidCountUI();
            _boidCountUI.ShowUI();
            _soundManager.StartAmbient();
        }
        private void SetupPlayerMode()
        {
            // UI cleared
            Gum.Root.Children.Clear();

            // Constants modified
            Constants.PHeight = 0;

            _backgroundManager.InitializeStaticTrees();

            // Player and boids initialized
            _playerRound = new PlayerRound(_playerResources, _boidResources);

            // Syncing Canvas to re-size
            UIUtils.UpdateUISize(ScreenWidth,ScreenHeight);

            // Adding overlay UI      
            _timerUI.BuildTimerUI();
            _timerUI.ResetTimer();
            _timerUI.ShowUI();
            _boidCountUI.BuildBoidCountUI();
            _boidCountUI.ShowUI();
            _soundManager.StartAmbient();
        }
        private void SetupOptions()
        {
            Gum.Root.Children.Clear();
            UIUtils.UpdateUISize(ScreenWidth, ScreenHeight);
            
            if (_optionsUI == null)
            {
                _optionsUI = new OptionsUI();
            }
            _optionsUI.RebuildAndShowUI();
            
            _optionsUI.OnBackClicked = () =>
            {
                _gamemode = GameMode.None;
                SetupStartup();
            };
        }
        protected override void Draw(GameTime gameTime)
        {
            DrawScene();

            // Drawing the game
            base.Draw(gameTime);
        }

        // Draws to the current render target: the back buffer, or an agent screenshot
        private void DrawScene()
        {
            GraphicsDevice.Clear(Color.CornflowerBlue);

            switch (_gamemode)
            {
                case GameMode.Simulation:
                    _backgroundManager.Draw(_spriteBatch);
                    _spriteBatch.Begin(
                            SpriteSortMode.Deferred,
                            BlendState.AlphaBlend,
                            SamplerState.PointClamp,  
                            depthStencilState: null,
                            rasterizerState: null
                            );
                    _boidManager.Draw(_spriteBatch);
                    _spriteBatch.End();
                    break;
                case GameMode.Player:
                    _backgroundManager.Draw(_spriteBatch);
                    _spriteBatch.Begin(
                            SpriteSortMode.Deferred,
                            BlendState.AlphaBlend,
                            SamplerState.PointClamp,   
                            depthStencilState: null,
                            rasterizerState: null,
                            effect: null
                            );
                    _playerRound.Draw(_spriteBatch);
                    _spriteBatch.End();
                    break;
            }
            switch (_gamemode)
            {
                case GameMode.None:
                case GameMode.Simulation:
                case GameMode.Player:
                case GameMode.Options:
                    _spriteBatch.Begin(
                            SpriteSortMode.Deferred,
                            BlendState.AlphaBlend,
                            SamplerState.PointClamp, 
                            depthStencilState: null,
                            rasterizerState: null
                            );
                    Gum.Draw();
                    _spriteBatch.End();
                    break;
            }
        }

        protected override void Dispose(bool disposing)
        {
            // Flushes the last agent reply before the socket closes
            if (disposing) _agent?.Dispose();
            base.Dispose(disposing);
        }
    }
}

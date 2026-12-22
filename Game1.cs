using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MonoGameGum;
using Gum.Wireframe;

using Boids.Shared;
using Boids.Boids;
using Boids.Player;
using Boids.ui;
using Boids.Background;
using Boids.Sound;

namespace Boids
{

    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager _graphics;
        private SpriteBatch _spriteBatch;
        GumService Gum => GumService.Default;
        KeyboardState _prevKeyboardState;
        BoidManager _boidManager;
        PlayerEntity _player;

        BackgroundManager _backgroundManager;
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
        public Game1()
        {
            _graphics = new GraphicsDeviceManager(this);
            _graphics.PreferredBackBufferHeight = Constants.SHeight;
            _graphics.PreferredBackBufferWidth = Constants.SWidth;
            Content.RootDirectory = "Content";
            IsMouseVisible = true;
            Window.AllowUserResizing = true;
            Window.ClientSizeChanged += OnResize;
            _soundManager = new SoundManager();
        }
        private void OnResize(object sender, EventArgs e)
        {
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

            // Background
            _backgroundManager = new BackgroundManager(BackgroundResources.Load(Content));

            // Resources (textures, frames and animations loaded by each domain)
            _boidResources = BoidResources.Load(Content);
            _playerResources = PlayerResources.Load(Content);

            // Loading sounds
            _soundManager.LoadContent(Content);

            // Some variable exposure, used for player detection
            BoidVisionRadius = BoidConstants.CalculateBoidVisionRadius(_boidResources.BoidAnimation);
        }

        protected override void Update(GameTime gameTime)
        {
            Time.Update(gameTime);

            KeyboardState current = Keyboard.GetState();

            if (GamePad.GetState(PlayerIndex.One).Buttons.Back == ButtonState.Pressed)
            {
                Exit();
            }
            if (Keyboard.GetState().IsKeyDown(Keys.Escape))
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
                    _player.Update(PlayerInput.From(current, _prevKeyboardState),cloudBounds,treeBounds);
                    PredatorSnapshot predator = new(_player.Position, _player.EatRadius, _player.EatBoid, _player.OpacityFactor);
                    _boidManager.Update(predator);
                    
                    if (_boidManager.ListOfBoids != null)
                    {
                        int boidsNumber = _boidManager.ListOfBoids.Count;
                        _boidCountUI.UpdateBoidCountDisplay(boidsNumber);
                    }

                    _timerUI.UpdateTimer();
                    break;
                case GameMode.Options:
                    Gum.Update(gameTime);
                    break;
            }
            _prevKeyboardState = current; // Used to keep track if key is pressed multiple times

            base.Update(gameTime);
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
            Constants.SWidth = Window.ClientBounds.Width;
            Constants.SHeight = Window.ClientBounds.Height;
            Constants.PWidth = Constants.SWidth;
            Constants.PHeight = Constants.DefaultPanelHeight;
            UIUtils.UpdateUISize(Window.ClientBounds.Width,Window.ClientBounds.Height);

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

            // Textures, boids and player initialized
            _player = new PlayerEntity(_playerResources, new Vector2(Constants.ActiveWidth / 2, Constants.ActiveHeight / 2), new Vector2(0, 0),PlayerConstants.eatRadiusFactor);
            _boidManager = new BoidManager(_boidResources);
            for (int i = 0; i < 150; i++) _boidManager.SpawnBoid();

            // Syncing Canvas to re-size
            UIUtils.UpdateUISize(Window.ClientBounds.Width,Window.ClientBounds.Height);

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
            UIUtils.UpdateUISize(Window.ClientBounds.Width, Window.ClientBounds.Height);
            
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
                    _player.Draw(_spriteBatch);
                    _boidManager.Draw(_spriteBatch);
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

            // Drawing the game
            base.Draw(gameTime);
        }
    }
}

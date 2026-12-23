using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;
using Boids.Agent;
using Boids.Boids;
using Boids.Player;
using Boids.Rounds;
using Boids.Shared;

namespace Boids.Tests
{
    // IAgentGame without a window: a real headless PlayerRound (or a bare flock for Simulation), the same
    // PlayerInput path as Game1, and hooks to watch frames and inject failures.
    internal sealed class HeadlessAgentGame : IAgentGame
    {
        private KeyboardState _previous;
        private BoidManager _simulation;

        internal List<PredatorIntent> Intents { get; } = [];
        internal List<float> Deltas { get; } = [];
        internal List<string> Screenshots { get; } = [];
        internal List<Rectangle> Clouds { get; set; } = HeadlessRound.Clouds;
        internal List<Rectangle> Trees { get; set; } = HeadlessRound.Trees;
        internal int SimulationBoids { get; set; } = 10;

        // Called with the 1-based frame number before the frame runs; a returned exception is thrown from AdvanceFrame
        internal Func<int, Exception> FailAt { get; set; } = _ => null;

        public Game1.GameMode Mode { get; private set; }
        public PlayerRound Round { get; private set; }
        public IReadOnlyList<BoidEntity> Boids => Mode switch
        {
            Game1.GameMode.Player => Round.Boids,
            Game1.GameMode.Simulation => _simulation.ListOfBoids,
            _ => null,
        };

        public List<Rectangle> CloudBounds() => Mode == Game1.GameMode.Player ? [.. Clouds] : [];
        public List<Rectangle> TreeBounds() => Mode == Game1.GameMode.Player ? [.. Trees] : [];

        public void Restart(int seed, Game1.GameMode mode)
        {
            Constants.SWidth = 1280;
            Constants.SHeight = 720;
            Constants.PWidth = Constants.SWidth;
            Constants.PHeight = 0;
            Invariants.Strict = true;
            Utils.Seed(seed);
            Time.Update(new GameTime(TimeSpan.Zero, AgentConstants.FrameTime));
            _previous = default;
            Music = MusicStart;
            _musicHidden = false;
            Enter(mode);
        }

        private void Enter(Game1.GameMode mode)
        {
            Mode = mode;
            Round = mode == Game1.GameMode.Player ? new PlayerRound(PlayerResources.Headless(), BoidResources.Headless()) : null;
            _simulation = null;
            if (mode == Game1.GameMode.Simulation)
            {
                _simulation = new BoidManager(BoidResources.Headless());
                for (int i = 0; i < SimulationBoids; i++) _simulation.SpawnBoid();
            }
        }

        public void AdvanceFrame(GameTime time, KeyboardState keys)
        {
            Time.Update(time);
            Deltas.Add(Time.Delta);
            Exception failure = FailAt(Intents.Count + 1);
            PredatorIntent intent = PlayerInput.From(keys, _previous);
            Intents.Add(intent);
            _previous = keys;
            if (failure != null) throw failure;
            Round?.Step(intent, Clouds, Trees);
        }

        public UiSnapshot ReadUi() => new(
                Mode == Game1.GameMode.None ? [new UiButton("Player Mode", true), new UiButton("Exit", false)] : [],
                _musicHidden ? [] : [new UiSlider("Music", Music, 0, MusicMax)]);

        // The one slider the fake shows, like Options' Music: 0..100, starting at 50
        internal const double MusicStart = 50;
        private const double MusicMax = 100;

        internal double Music { get; private set; } = MusicStart;

        // Thrown from SetSlider instead of setting the value, when set
        internal Exception SliderFailure { get; set; }
        internal double? MusicResetsTo { get; set; }

        // Hidden from ReadUi once set, as a handler that leaves the screen would hide it
        internal bool HidesMusicOnSet { get; set; }
        private bool _musicHidden;

        public string SetSlider(string name, double value)
        {
            if (name != "Music") return $"no visible slider '{name}'";
            if (value < 0 || value > MusicMax) return $"slider 'Music' takes 0..{MusicMax}, not {value}";
            if (SliderFailure != null) throw SliderFailure;
            // Like Options' volume handler, which shows a popup and puts the slider back
            Music = MusicResetsTo ?? value;
            _musicHidden = HidesMusicOnSet;
            return null;
        }

        public string Click(string text)
        {
            if (Mode == Game1.GameMode.None && text == "Player Mode")
            {
                Enter(Game1.GameMode.Player);
                return null;
            }
            if (Mode == Game1.GameMode.Simulation && text.StartsWith('+')) return null;
            return $"no visible button '{text}'";
        }

        // Thrown instead of writing the file, when set
        internal Exception ScreenshotFailure { get; set; }

        public void SaveScreenshot(string path)
        {
            if (ScreenshotFailure != null) throw ScreenshotFailure;
            File.WriteAllBytes(path, [0x89]);
            Screenshots.Add(path);
        }
    }

    // Drives an AgentSession the way the socket does: parse a line, queue it, tick until it is answered
    internal sealed class AgentDriver
    {
        internal HeadlessAgentGame Game { get; } = new();
        internal AgentSession Session { get; }
        internal string ArtifactsDir { get; }

        internal AgentDriver(int seed = 1234)
        {
            ArtifactsDir = TestTemp.NewDir();
            Session = new AgentSession(Game, seed, ArtifactsDir);
            Session.Start();
        }

        internal AgentCall Queue(string line)
        {
            AgentCall call = new(AgentProtocol.Parse(line));
            Session.Enqueue(call);
            return call;
        }

        internal JsonObject Send(string line)
        {
            AgentCall call = Queue(line);
            for (int tick = 0; tick < 10_000 && !call.Response.IsCompleted; tick++)
                Session.Tick(AgentConstants.MaxFramesPerTick, () => false);
            Assert.True(call.Response.IsCompleted, $"no reply to {line}");
            return JsonNode.Parse(call.Response.Result).AsObject();
        }

        internal string[] Repro(JsonObject reply) => [.. reply["repro"].AsArray().Select(n => n.ToJsonString())];
    }
}

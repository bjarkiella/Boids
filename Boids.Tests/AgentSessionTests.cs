using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Xunit;
using Boids.Agent;
using Boids.Player;
using Boids.Shared;

namespace Boids.Tests
{
    public class AgentSessionTests
    {
        private static InvariantViolationException Violation() => new("Invariant violated: test rule: detail");

        [Fact]
        public void HelloReportsVersionSeedModeAndFrame()
        {
            JsonObject hello = new AgentDriver(seed: 99).Send("""{"cmd":"hello"}""");

            Assert.True((bool)hello["ok"]);
            Assert.Equal(2, (int)hello["version"]);
            Assert.Equal(99, (int)hello["seed"]);
            Assert.Equal("None", (string)hello["mode"]);
            Assert.Equal(0, (int)hello["frame"]);
        }

        [Fact]
        public void HoldRunsExactlyItsFramesWithItsKeysAtOneSixtiethOfASecond()
        {
            AgentDriver driver = new();
            driver.Send("""{"cmd":"click","target":"Player Mode"}""");

            JsonObject reply = driver.Send("""{"cmd":"hold","keys":["Up","Left"],"frames":5}""");

            Assert.Equal(5, (int)reply["frame"]);
            Assert.Equal(5, driver.Game.Intents.Count);
            Assert.All(driver.Game.Intents, i => Assert.Equal(MoveKeys.Up | MoveKeys.Left, i.Move));
            Assert.All(driver.Game.Deltas, d => Assert.Equal(1f / 60f, d, 1e-6f));
        }

        [Fact]
        public void PressFirstKeysAreDownOnTheFirstFrameOnly()
        {
            AgentDriver driver = new();
            driver.Send("""{"cmd":"click","target":"Player Mode"}""");

            driver.Send("""{"cmd":"hold","keys":["Right"],"frames":3,"pressFirst":["Up","LeftShift"]}""");

            Assert.Equal([MoveKeys.Up | MoveKeys.Right, MoveKeys.Right, MoveKeys.Right], driver.Game.Intents.Select(i => i.Move));
            Assert.Equal([true, false, false], driver.Game.Intents.Select(i => i.SprintPressed));
            Assert.Equal("Sprint", (string)driver.Send("""{"cmd":"state"}""")["player"]["flight"]);
        }

        [Fact]
        public void StepHoldsNoKeys()
        {
            AgentDriver driver = new();
            driver.Send("""{"cmd":"hold","keys":["Up","Space"],"frames":1}""");

            driver.Send("""{"cmd":"step","frames":2}""");

            Assert.Equal(MoveKeys.None, driver.Game.Intents[1].Move);
            Assert.False(driver.Game.Intents[2].EatPressed);
        }

        [Fact]
        public async Task AFrameCommandSpreadsOverTicksAndRepliesWhenItsLastFrameIsDone()
        {
            AgentDriver driver = new();
            AgentCall call = driver.Queue("""{"cmd":"step","frames":10}""");

            driver.Session.Tick(maxFrames: 4, () => false);
            driver.Session.Tick(maxFrames: 4, () => false);
            Assert.Equal(8, driver.Session.Frame);
            Assert.False(call.Response.IsCompleted);

            driver.Session.Tick(maxFrames: 4, () => false);
            Assert.True(call.Response.IsCompleted);
            Assert.Equal(10, (int)JsonNode.Parse(await call.Response)["frame"]);
        }

        [Fact]
        public void AnExhaustedTimeBudgetStillRunsOneFramePerTick()
        {
            AgentDriver driver = new();
            driver.Queue("""{"cmd":"step","frames":3}""");

            driver.Session.Tick(maxFrames: 100, () => true);

            Assert.Equal(1, driver.Session.Frame);
        }

        [Fact]
        public void AnAssertRepliesWithMessageFrameStackAndTheCommandsSinceTheLastRestart()
        {
            AgentDriver driver = new(seed: 5);
            driver.Send("""{"cmd":"hello"}""");
            driver.Send("""{"cmd":"restart","seed":42,"mode":"None"}""");
            driver.Send("""{"cmd":"click","target":"Player Mode"}""");
            driver.Send("""{"cmd":"click","target":"No Such Button"}""");
            driver.Send("""{"cmd":"step","frames":2}""");
            driver.Game.FailAt = frame => frame == 4 ? Violation() : null;

            JsonObject reply = driver.Send("""{"cmd":"hold","keys":["Up"],"frames":5,"pressFirst":["Space"]}""");

            Assert.False((bool)reply["ok"]);
            Assert.Equal("assert", (string)reply["event"]);
            Assert.Equal("Invariant violated: test rule: detail", (string)reply["msg"]);
            Assert.Equal(42, (int)reply["seed"]);
            Assert.Equal(4, (int)reply["frame"]);
            Assert.Contains(nameof(HeadlessAgentGame.AdvanceFrame), (string)reply["stack"]);
            Assert.Equal(
                [
                    """{"cmd":"restart","seed":42,"mode":"None"}""",
                    """{"cmd":"click","target":"Player Mode"}""",
                    """{"cmd":"step","frames":2}""",
                    """{"cmd":"hold","keys":["Up"],"frames":5,"pressFirst":["Space"]}""",
                ],
                driver.Repro(reply));
        }

        [Fact]
        public void TheLaunchCountsAsARestartIntoTheStartupMenu()
        {
            AgentDriver driver = new(seed: 7);
            driver.Game.FailAt = _ => Violation();

            JsonObject reply = driver.Send("""{"cmd":"press","keys":["Space"]}""");

            Assert.Equal(["""{"cmd":"restart","seed":7,"mode":"None"}""", """{"cmd":"press","keys":["Space"]}"""], driver.Repro(reply));
        }

        [Fact]
        public void AnyOtherExceptionIsACrashWithItsType()
        {
            AgentDriver driver = new();
            driver.Game.FailAt = _ => new InvalidOperationException("boom");

            JsonObject reply = driver.Send("""{"cmd":"step","frames":1}""");

            Assert.Equal("crash", (string)reply["event"]);
            Assert.Equal("boom", (string)reply["msg"]);
            Assert.Equal("System.InvalidOperationException", (string)reply["type"]);
        }

        [Theory]
        [InlineData("""{"cmd":"hello"}""")]
        [InlineData("""{"cmd":"ui"}""")]
        [InlineData("""{"cmd":"click","target":"Player Mode"}""")]
        [InlineData("""{"cmd":"slider","name":"Music","value":10}""")]
        [InlineData("""{"cmd":"hold","keys":["Up"],"frames":1}""")]
        [InlineData("""{"cmd":"press","keys":["Up"]}""")]
        [InlineData("""{"cmd":"step","frames":1}""")]
        [InlineData("""{"cmd":"screenshot","path":"a.png"}""")]
        public void AFaultedSessionRefusesEverythingButStateRestartAndQuit(string line)
        {
            AgentDriver driver = new();
            driver.Game.FailAt = frame => frame == 1 ? Violation() : null;
            driver.Send("""{"cmd":"step","frames":1}""");

            JsonObject reply = driver.Send(line);

            Assert.False((bool)reply["ok"]);
            Assert.True((bool)reply["faulted"]);
            Assert.Single(driver.Game.Intents);
            Assert.Empty(driver.Game.Screenshots);
            Assert.Equal(HeadlessAgentGame.MusicStart, driver.Game.Music);
        }

        [Fact]
        public void AFaultedSessionStillAnswersStateAndQuit()
        {
            AgentDriver driver = new();
            driver.Game.FailAt = _ => Violation();
            driver.Send("""{"cmd":"step","frames":1}""");

            JsonObject state = driver.Send("""{"cmd":"state"}""");
            JsonObject quit = driver.Send("""{"cmd":"quit"}""");

            Assert.True((bool)state["ok"]);
            Assert.True((bool)state["faulted"]);
            Assert.Equal("assert", (string)state["fault"]["event"]);
            Assert.True((bool)quit["ok"]);
            Assert.True(driver.Session.QuitRequested);
        }

        [Fact]
        public void RestartClearsTheFaultAndKeepsTheSeedWhenNoneIsGiven()
        {
            AgentDriver driver = new(seed: 11);
            driver.Game.FailAt = frame => frame == 1 ? Violation() : null;
            driver.Send("""{"cmd":"step","frames":1}""");

            JsonObject restart = driver.Send("""{"cmd":"restart","mode":"Player"}""");
            JsonObject step = driver.Send("""{"cmd":"step","frames":3}""");

            Assert.Equal(11, (int)restart["seed"]);
            Assert.Equal("Player", (string)restart["mode"]);
            Assert.True((bool)step["ok"]);
            Assert.Equal(3, (int)step["frame"]);
            Assert.Equal(3, driver.Game.Round.Frame);
        }

        [Fact]
        public void SameSeedAndCommandsGiveTheSameFullStateAndAnotherSeedDoesNot()
        {
            string Run(int seed)
            {
                AgentDriver driver = new(seed);
                driver.Send("""{"cmd":"click","target":"Player Mode"}""");
                driver.Send("""{"cmd":"hold","keys":["Right","Down"],"frames":90,"pressFirst":["LeftShift"]}""");
                driver.Send("""{"cmd":"press","keys":["Space"]}""");
                driver.Send("""{"cmd":"step","frames":30}""");
                JsonObject state = driver.Send("""{"cmd":"state","detail":"full"}""");
                state.Remove("seed");
                return state.ToJsonString();
            }

            Assert.Equal(Run(3), Run(3));
            Assert.NotEqual(Run(3), Run(4));
        }

        [Fact]
        public void StateDescribesThePlayerAgainstThisFramesTerrain()
        {
            AgentDriver driver = new();
            driver.Game.Clouds = [new Rectangle(600, 300, 100, 100)];
            driver.Game.Trees = [new Rectangle(0, 0, 10, 10)];
            driver.Send("""{"cmd":"restart","mode":"Player"}""");

            JsonObject state = driver.Send("""{"cmd":"state"}""");

            Assert.Equal(1280, (int)state["arena"]["w"]);
            Assert.Equal(720, (int)state["arena"]["h"]);
            JsonNode player = state["player"];
            Assert.Equal(640f, (float)player["x"]);
            Assert.Equal(360f, (float)player["y"]);
            Assert.Equal("Cruise", (string)player["flight"]);
            Assert.Equal(1f, (float)player["opacity"]);
            Assert.True((bool)player["inCloud"]);
            Assert.False((bool)player["inTrees"]);
            Assert.Equal("""[{"x":600,"y":300,"w":100,"h":100}]""", state["clouds"].ToJsonString());
            Assert.Equal(0.0, (double)state["timer"]);
        }

        [Fact]
        public void TheTimerCountsRoundFramesInFrameTimes()
        {
            AgentDriver driver = new();
            driver.Send("""{"cmd":"step","frames":5}""");
            driver.Send("""{"cmd":"click","target":"Player Mode"}""");
            driver.Send("""{"cmd":"step","frames":60}""");

            Assert.Equal(0.999996, (double)driver.Send("""{"cmd":"state"}""")["timer"], 1e-9);
        }

        [Fact]
        public void StateCountsTheBoidsWithinSightOfThePlayerAsFleeing()
        {
            AgentDriver driver = new();
            driver.Send("""{"cmd":"restart","mode":"Player"}""");
            var boids = driver.Game.Round.Boids;
            foreach (var b in boids) b.Position = new Vector2(20, 20);
            boids[0].Position = new Vector2(650, 360);
            boids[1].Position = new Vector2(630, 370);

            JsonObject state = driver.Send("""{"cmd":"state"}""");

            Assert.Equal(150, (int)state["boids"]["count"]);
            Assert.Equal(2, (int)state["boids"]["fleeing"]);
        }

        [Fact]
        public void AFadedPlayerIsSeenFromCloserSoFewerBoidsFlee()
        {
            AgentDriver driver = new();
            driver.Game.Clouds = [new Rectangle(0, 0, 1280, 720)];
            driver.Send("""{"cmd":"restart","mode":"Player"}""");
            driver.Send("""{"cmd":"step","frames":120}""");
            var boids = driver.Game.Round.Boids;
            Vector2 player = driver.Game.Round.Player.Position;
            foreach (var b in boids) b.Position = new Vector2(20, 20);
            boids[0].Position = player + new Vector2(5, 0);
            // In sight of a fully visible player, out of sight of one faded to cloud opacity (0.4)
            boids[1].Position = player + new Vector2(boids[1].BoidVisionRadius() * 0.7f, 0);

            JsonObject state = driver.Send("""{"cmd":"state"}""");

            Assert.Equal(0.4f, (float)state["player"]["opacity"], 1e-5f);
            Assert.Equal(1, (int)state["boids"]["fleeing"]);
        }

        [Fact]
        public void FullDetailAddsEveryBoidAndBaseDetailNone()
        {
            AgentDriver driver = new();
            driver.Send("""{"cmd":"restart","mode":"Player"}""");
            driver.Game.Round.Boids[3].Position = new Vector2(100.5f, 200.25f);

            JsonObject full = driver.Send("""{"cmd":"state","detail":"full"}""");
            JsonObject baseState = driver.Send("""{"cmd":"state"}""");

            JsonArray list = full["boids"]["list"].AsArray();
            Assert.Equal(150, list.Count);
            Assert.Equal(100.5f, (float)list[3]["x"]);
            Assert.Equal(200.25f, (float)list[3]["y"]);
            Assert.Null(baseState["boids"]["list"]);
        }

        [Theory]
        [InlineData(1.5f, "1.5")]
        [InlineData(float.NaN, "\"NaN\"")]
        [InlineData(float.PositiveInfinity, "\"Infinity\"")]
        [InlineData(float.NegativeInfinity, "\"-Infinity\"")]
        public void StateNumbersThatJsonCannotHoldBecomeStrings(float value, string json)
        {
            Assert.Equal(json, AgentState.FloatOrName(value).ToJsonString());
        }

        [Fact]
        public void StateInTheMenuHasNoPlayerAndNoBoids()
        {
            JsonObject state = new AgentDriver().Send("""{"cmd":"state"}""");

            Assert.Equal("None", (string)state["mode"]);
            Assert.Null(state["player"]);
            Assert.Equal(0, (int)state["boids"]["count"]);
            Assert.Null(state["timer"]);
        }

        [Fact]
        public void ASliderSetsItsValueRunsNoFrameAndIsInTheRepro()
        {
            AgentDriver driver = new(seed: 3);

            JsonObject reply = driver.Send("""{"cmd":"slider","name":"Music","value":12.5}""");
            JsonObject refused = driver.Send("""{"cmd":"slider","name":"Music","value":101}""");
            JsonObject unknown = driver.Send("""{"cmd":"slider","name":"Bass","value":1}""");
            driver.Game.FailAt = _ => Violation();
            JsonObject fault = driver.Send("""{"cmd":"step","frames":1}""");

            Assert.Equal("""{"ok":true,"mode":"None","name":"Music","value":12.5}""", reply.ToJsonString());
            Assert.Contains("0..100", (string)refused["error"]);
            Assert.Contains("no visible slider 'Bass'", (string)unknown["error"]);
            Assert.Equal(12.5, driver.Game.Music);
            Assert.Equal(1, (int)fault["frame"]);
            Assert.Equal(
                [
                    """{"cmd":"restart","seed":3,"mode":"None"}""",
                    """{"cmd":"slider","name":"Music","value":12.5}""",
                    """{"cmd":"step","frames":1}""",
                ],
                driver.Repro(fault));
        }

        [Fact]
        public void ASliderRepliesWithTheValueItHasAfterItsHandlerRan()
        {
            AgentDriver driver = new();
            driver.Game.MusicResetsTo = 50;

            JsonObject reply = driver.Send("""{"cmd":"slider","name":"Music","value":80}""");

            Assert.Equal(50, (double)reply["value"]);
        }

        [Fact]
        public void ASliderWhoseHandlerHidItRepliesWithANullValue()
        {
            AgentDriver driver = new();
            driver.Game.HidesMusicOnSet = true;

            JsonObject reply = driver.Send("""{"cmd":"slider","name":"Music","value":80}""");

            Assert.True((bool)reply["ok"]);
            Assert.True(reply.ContainsKey("value"));
            Assert.Null(reply["value"]);
        }

        [Fact]
        public void ASliderHandlerThatThrowsFaultsWithTheSliderInTheRepro()
        {
            AgentDriver driver = new(seed: 3);
            driver.Game.SliderFailure = Violation();

            JsonObject reply = driver.Send("""{"cmd":"slider","name":"Music","value":7}""");

            Assert.Equal("assert", (string)reply["event"]);
            Assert.Equal(0, (int)reply["frame"]);
            Assert.Equal("""{"cmd":"slider","name":"Music","value":7}""", driver.Repro(reply)[^1]);
        }

        [Fact]
        public void SimulationAddButtonsStopAtTheBoidCap()
        {
            AgentDriver driver = new();
            driver.Game.SimulationBoids = 4995;
            driver.Send("""{"cmd":"restart","mode":"Simulation"}""");

            JsonObject withinCap = driver.Send("""{"cmd":"click","target":"+1"}""");
            JsonObject overCap = driver.Send("""{"cmd":"click","target":"+10"}""");

            Assert.True((bool)withinCap["ok"]);
            Assert.False((bool)overCap["ok"]);
            Assert.Contains("5000 boids", (string)overCap["error"]);
        }

        [Fact]
        public void UiListsButtonsAndSliders()
        {
            JsonObject ui = new AgentDriver().Send("""{"cmd":"ui"}""");

            Assert.Equal("""[{"text":"Player Mode","enabled":true},{"text":"Exit","enabled":false}]""", ui["buttons"].ToJsonString());
            Assert.Equal("""[{"name":"Music","value":50,"min":0,"max":100}]""", ui["sliders"].ToJsonString());
        }

        [Fact]
        public void ScreenshotWritesInsideTheArtifactsDirectoryAndRefusesPathsOutsideIt()
        {
            AgentDriver driver = new();

            JsonObject saved = driver.Send("""{"cmd":"screenshot","path":"run1/shot.png"}""");
            JsonObject escaped = driver.Send("""{"cmd":"screenshot","path":"../shot.png"}""");

            Assert.Equal(Path.Combine(driver.ArtifactsDir, "run1", "shot.png"), (string)saved["path"]);
            Assert.True(File.Exists((string)saved["path"]));
            Assert.False((bool)escaped["ok"]);
            Assert.Single(driver.Game.Screenshots);
        }

        [Fact]
        public void AScreenshotFileErrorIsAnErrorAndADrawingExceptionACrash()
        {
            AgentDriver driver = new();
            driver.Game.ScreenshotFailure = new IOException("disk full");
            JsonObject fileError = driver.Send("""{"cmd":"screenshot","path":"a.png"}""");
            driver.Game.ScreenshotFailure = new InvalidOperationException("bad draw");
            JsonObject drawError = driver.Send("""{"cmd":"screenshot","path":"a.png"}""");

            Assert.Equal("disk full", (string)fileError["error"]);
            Assert.Equal("crash", (string)drawError["event"]);
            Assert.True(driver.Session.Faulted);
            // The failing draw replays; the screenshot that only hit a file error does not
            Assert.Equal(["""{"cmd":"restart","seed":1234,"mode":"None"}""", """{"cmd":"screenshot","path":"a.png"}"""], driver.Repro(drawError));
        }

        [Fact]
        public void ScreenshotAttemptsStopAtThePerLaunchCapAcrossRestarts()
        {
            AgentDriver driver = new();
            for (int i = 0; i < 998; i++)
                driver.Send($$"""{"cmd":"screenshot","path":"{{i}}.png"}""");
            driver.Game.ScreenshotFailure = new IOException("disk full");
            driver.Send("""{"cmd":"screenshot","path":"failed.png"}""");
            driver.Game.ScreenshotFailure = null;
            driver.Send("""{"cmd":"restart"}""");

            JsonObject last = driver.Send("""{"cmd":"screenshot","path":"last.png"}""");
            JsonObject over = driver.Send("""{"cmd":"screenshot","path":"over.png"}""");

            Assert.True((bool)last["ok"]);
            Assert.False((bool)over["ok"]);
            Assert.Contains("at most 1000 screenshot attempts", (string)over["error"]);
        }
    }
}

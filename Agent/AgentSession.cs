using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

using Boids.Shared;

namespace Boids.Agent
{
    // A request waiting for its reply. The socket thread waits on Response; the game thread completes it.
    internal sealed class AgentCall(AgentRequest request)
    {
        private readonly TaskCompletionSource<string> _response = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal AgentRequest Request { get; } = request;
        internal Task<string> Response => _response.Task;

        internal void Reply(JsonObject reply) => _response.TrySetResult(AgentProtocol.Serialize(reply));
    }

    // The agent-mode rules: which commands run, how frames advance, repro recording and the faulted state.
    // Enqueue is thread-safe; everything else runs on the game thread, because the game's statics are process-wide.
    internal sealed class AgentSession(IAgentGame game, int seed, string artifactsDir)
    {
        private sealed class FrameJob(AgentCall call, Keys[] firstFrameKeys, Keys[] keys, int frames)
        {
            internal AgentCall Call { get; } = call;
            internal Keys[] FirstFrameKeys { get; } = firstFrameKeys;
            internal Keys[] Keys { get; } = keys;
            internal int Frames { get; } = frames;
            internal int Done { get; set; }
        }

        private readonly ConcurrentQueue<AgentCall> _inbox = new();
        private readonly List<JsonObject> _repro = [];
        private bool _reproTruncated;
        private FrameJob _job;
        private JsonObject _fault;

        // Per launch: a restart does not reset it
        private int _screenshots;

        internal int Seed { get; private set; } = seed;

        // Frames completed since the last restart, in every mode
        internal int Frame { get; private set; }

        internal bool Faulted => _fault != null;
        internal bool QuitRequested { get; private set; }

        internal void Enqueue(AgentCall call) => _inbox.Enqueue(call);

        // The launch is a restart into the startup menu, so a repro list always starts with a restart
        internal void Start() => Restart(null, Seed, Game1.GameMode.None);

        // Runs queued requests and budgeted frames until the frame cap or outOfTime stops it. Called once per Update tick.
        internal void Tick(int maxFrames, Func<bool> outOfTime)
        {
            int frames = 0;
            int requests = 0;
            while (!QuitRequested)
            {
                if (_job != null)
                {
                    // At least one frame per tick, so a slow frame cannot stall a command
                    if (frames >= maxFrames || (frames > 0 && outOfTime())) return;
                    AdvanceFrame();
                    frames++;
                    continue;
                }
                if (requests >= AgentConstants.MaxRequestsPerTick || !_inbox.TryDequeue(out AgentCall call)) return;
                requests++;
                Handle(call);
            }
        }

        private void Handle(AgentCall call)
        {
            AgentRequest request = call.Request;
            if (Faulted && request.Command is not (AgentCommand.State or AgentCommand.Restart or AgentCommand.Quit))
            {
                call.Reply(new JsonObject
                {
                    ["ok"] = false,
                    ["error"] = $"session faulted ({_fault["event"]} at frame {_fault["frame"]}); only state, restart and quit are accepted",
                    ["faulted"] = true,
                });
                return;
            }

            switch (request.Command)
            {
                case AgentCommand.Hello:
                    call.Reply(Hello());
                    break;
                case AgentCommand.Ui:
                    call.Reply(Ui());
                    break;
                case AgentCommand.Click:
                    Click(call);
                    break;
                case AgentCommand.Slider:
                    Slider(call);
                    break;
                case AgentCommand.Hold:
                case AgentCommand.Press:
                case AgentCommand.Step:
                    Record(request);
                    _job = new FrameJob(call, [.. request.FirstFrameKeys], [.. request.Keys], request.Frames);
                    break;
                case AgentCommand.State:
                    JsonObject state = AgentState.Build(game, Frame, Seed, request.FullDetail);
                    if (Faulted)
                    {
                        state["faulted"] = true;
                        state["fault"] = _fault.DeepClone();
                    }
                    call.Reply(state);
                    break;
                case AgentCommand.Restart:
                    Restart(call, request.Seed ?? Seed, request.Mode ?? Game1.GameMode.None);
                    break;
                case AgentCommand.Screenshot:
                    Screenshot(call);
                    break;
                case AgentCommand.Quit:
                    call.Reply(new JsonObject { ["ok"] = true });
                    QuitRequested = true;
                    break;
            }
        }

        private JsonObject Hello() => new()
        {
            ["ok"] = true,
            ["version"] = AgentConstants.ProtocolVersion,
            ["seed"] = Seed,
            ["mode"] = game.Mode.ToString(),
            ["frame"] = Frame,
            ["artifacts"] = artifactsDir,
            ["caps"] = new JsonObject
            {
                ["frameSeconds"] = AgentConstants.FrameTime.TotalSeconds,
                ["maxFramesPerRequest"] = AgentConstants.MaxFramesPerRequest,
                ["maxKeysPerRequest"] = AgentConstants.MaxKeysPerRequest,
                ["maxLineBytes"] = AgentConstants.MaxLineBytes,
                ["maxSimulationBoids"] = AgentConstants.MaxSimulationBoids,
            },
        };

        private JsonObject Ui()
        {
            UiSnapshot ui = game.ReadUi();
            return new JsonObject
            {
                ["ok"] = true,
                ["mode"] = game.Mode.ToString(),
                ["buttons"] = new JsonArray([.. ui.Buttons.Select(b => new JsonObject { ["text"] = b.Text, ["enabled"] = b.Enabled })]),
                ["sliders"] = new JsonArray([.. ui.Sliders.Select(s => new JsonObject { ["name"] = s.Name, ["value"] = s.Value, ["min"] = s.Min, ["max"] = s.Max })]),
            };
        }

        private void Click(AgentCall call)
        {
            string target = call.Request.Target;
            string capError = SimulationBoidCap(target);
            if (capError != null)
            {
                call.Reply(Error(capError));
                return;
            }

            if (!RunRecorded(call, () => game.Click(target))) return;
            call.Reply(new JsonObject { ["ok"] = true, ["mode"] = game.Mode.ToString() });
        }

        // For a UI action that runs no frame and returns null or why the game refused it. Recorded first, so an
        // action that trips an invariant is in its own repro; a refused one is dropped again and gets the error.
        // Returns true only when the action ran; otherwise the call has its reply.
        private bool RunRecorded(AgentCall call, Func<string> action)
        {
            bool recorded = Record(call.Request);
            string error = null;
            if (!RunGuarded(call, () => error = action(), failingFrame: Frame)) return false;
            if (error == null) return true;
            if (recorded) _repro.RemoveAt(_repro.Count - 1);
            call.Reply(Error(error));
            return false;
        }

        // Sets a slider as a drag would, through its ValueChanged handlers. Like a click, it runs no frame.
        // The reply's value is the slider's value afterwards: a handler may change it again (Options resets volume),
        // or hide the slider, which leaves it null.
        private void Slider(AgentCall call)
        {
            AgentRequest request = call.Request;
            if (!RunRecorded(call, () => game.SetSlider(request.Name, request.Value))) return;
            double? valueAfter = game.ReadUi().Sliders.Where(s => s.Name == request.Name).Select(s => (double?)s.Value).FirstOrDefault();
            call.Reply(new JsonObject
            {
                ["ok"] = true,
                ["mode"] = game.Mode.ToString(),
                ["name"] = request.Name,
                ["value"] = valueAfter,
            });
        }

        // Simulation's "+N" buttons add boids without limit; flocking is O(n²), so agent mode stops at a cap
        private string SimulationBoidCap(string target)
        {
            if (game.Mode != Game1.GameMode.Simulation || target.Length < 2 || target[0] != '+'
                    || !int.TryParse(target.AsSpan(1), out int added))
                return null;
            int count = game.Boids?.Count ?? 0;
            return count + added > AgentConstants.MaxSimulationBoids
                ? $"agent mode caps Simulation at {AgentConstants.MaxSimulationBoids} boids; {count} now, '{target}' would exceed it"
                : null;
        }

        private void Restart(AgentCall call, int seed, Game1.GameMode mode)
        {
            _job = null;
            _fault = null;
            _repro.Clear();
            _reproTruncated = false;
            Frame = 0;
            Seed = seed;
            Record(new AgentRequest(AgentCommand.Restart) { Seed = seed, Mode = mode });

            if (!RunGuarded(call, () => game.Restart(seed, mode), failingFrame: 0)) return;
            call?.Reply(new JsonObject { ["ok"] = true, ["seed"] = seed, ["mode"] = game.Mode.ToString(), ["frame"] = Frame });
        }

        private void AdvanceFrame()
        {
            FrameJob job = _job;
            Keys[] keys = job.Done == 0 ? job.FirstFrameKeys : job.Keys;
            GameTime time = new(AgentConstants.FrameTime * (Frame + 1), AgentConstants.FrameTime);

            if (!RunGuarded(job.Call, () => game.AdvanceFrame(time, new KeyboardState(keys)), failingFrame: Frame + 1))
            {
                _job = null;
                return;
            }
            Frame++;
            job.Done++;
            if (job.Done < job.Frames) return;

            _job = null;
            job.Call.Reply(new JsonObject { ["ok"] = true, ["frame"] = Frame, ["mode"] = game.Mode.ToString() });
        }

        // A file-system failure is the client's problem and gets an error; anything else is a drawing bug and faults
        private void Screenshot(AgentCall call)
        {
            if (_screenshots >= AgentConstants.MaxScreenshots)
            {
                call.Reply(Error($"agent mode takes at most {AgentConstants.MaxScreenshots} screenshot attempts per launch"));
                return;
            }

            // Recorded only for the fault reply, so a drawing crash replays; a finished screenshot leaves the repro alone
            bool recorded = Record(call.Request);
            string path = null;
            string error = null;
            bool drawn = RunGuarded(call, () =>
            {
                try
                {
                    path = ArtifactPaths.Resolve(artifactsDir, call.Request.Path);
                    // Counted once the path is accepted: a failed save still renders and may leave directories behind
                    _screenshots++;
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    game.SaveScreenshot(path);
                }
                catch (Exception ex) when (ex is AgentProtocolException or System.IO.IOException or UnauthorizedAccessException)
                {
                    error = ex.Message;
                }
            }, failingFrame: Frame);
            if (!drawn) return;
            if (recorded) _repro.RemoveAt(_repro.Count - 1);
            if (error != null)
            {
                call.Reply(Error(error));
                return;
            }
            call.Reply(new JsonObject { ["ok"] = true, ["path"] = path });
        }

        // Game work that can throw. Any exception leaves the world half-updated, so the session faults:
        // nothing steps it again until a restart.
        private bool RunGuarded(AgentCall call, Action work, int failingFrame)
        {
            try
            {
                work();
                return true;
            }
            catch (Exception ex)
            {
                bool assert = ex is InvariantViolationException;
                string eventName = assert ? "assert" : "crash";
                _fault = new JsonObject { ["event"] = eventName, ["msg"] = ex.Message, ["frame"] = failingFrame };

                JsonObject reply = new()
                {
                    ["ok"] = false,
                    ["event"] = eventName,
                    ["msg"] = ex.Message,
                    ["seed"] = Seed,
                    ["frame"] = failingFrame,
                    ["stack"] = ex.StackTrace,
                    ["repro"] = new JsonArray([.. _repro.Select(r => r.DeepClone())]),
                };
                if (!assert) reply["type"] = ex.GetType().FullName;
                if (_reproTruncated) reply["reproTruncated"] = true;
                call?.Reply(reply);
                return false;
            }
        }

        private bool Record(AgentRequest request)
        {
            if (_repro.Count >= AgentConstants.MaxReproEntries)
            {
                _reproTruncated = true;
                return false;
            }
            _repro.Add(request.ToJson());
            return true;
        }

        internal static JsonObject Error(string message) => new() { ["ok"] = false, ["error"] = message };
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Xna.Framework.Input;

namespace Boids.Agent
{
    internal enum AgentCommand { Hello, Ui, Click, Slider, Hold, Press, Step, State, Restart, Screenshot, Quit }

    // One validated agent-mode request (see AgentProtocol.Parse). Fields a command does not use keep their defaults.
    internal sealed record AgentRequest(AgentCommand Command)
    {
        internal IReadOnlyList<Keys> Keys { get; init; } = [];
        internal IReadOnlyList<Keys> PressFirst { get; init; } = [];

        // Held on a frame command's first frame
        internal IReadOnlyList<Keys> FirstFrameKeys => [.. Keys.Union(PressFirst)];
        internal int Frames { get; init; }
        internal string Target { get; init; }
        internal bool FullDetail { get; init; }
        internal int? Seed { get; init; }
        internal Game1.GameMode? Mode { get; init; }
        internal string Path { get; init; }

        // slider: the name `ui` lists (the label before the slider) and the value to set
        internal string Name { get; init; }
        internal double Value { get; init; }

        // Canonical request JSON, used for the repro list: replaying these lines replays the session
        internal JsonObject ToJson()
        {
            JsonObject json = new() { ["cmd"] = AgentProtocol.CommandName(Command) };
            static JsonArray Names(IReadOnlyList<Keys> keys) => new(keys.Select(k => (JsonNode)k.ToString()).ToArray());
            switch (Command)
            {
                case AgentCommand.Click:
                    json["target"] = Target;
                    break;
                case AgentCommand.Slider:
                    json["name"] = Name;
                    json["value"] = Value;
                    break;
                case AgentCommand.Hold:
                    json["keys"] = Names(Keys);
                    json["frames"] = Frames;
                    if (PressFirst.Count > 0) json["pressFirst"] = Names(PressFirst);
                    break;
                case AgentCommand.Press:
                    json["keys"] = Names(Keys);
                    break;
                case AgentCommand.Step:
                    json["frames"] = Frames;
                    break;
                case AgentCommand.State:
                    if (FullDetail) json["detail"] = "full";
                    break;
                case AgentCommand.Restart:
                    if (Seed != null) json["seed"] = Seed.Value;
                    if (Mode != null) json["mode"] = Mode.Value.ToString();
                    break;
                case AgentCommand.Screenshot:
                    json["path"] = Path;
                    break;
            }
            return json;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Xna.Framework.Input;

namespace Boids.Agent
{
    internal sealed class AgentProtocolException(string message) : Exception(message);

    // Turns one request line into an AgentRequest. Pure and thread-safe: the socket thread calls it, and
    // anything malformed is answered there without reaching the game thread.
    internal static class AgentProtocol
    {
        private static readonly Dictionary<string, AgentCommand> _commands =
            Enum.GetValues<AgentCommand>().ToDictionary(CommandName);

        // Exact MonoGame Keys names only: Enum.TryParse would also take numbers and comma lists
        private static readonly Dictionary<string, Keys> _keys =
            Enum.GetValues<Keys>().Where(k => k != Keys.None).Distinct().ToDictionary(k => k.ToString());

        private static readonly Dictionary<string, Game1.GameMode> _restartModes = new()
        {
            ["None"] = Game1.GameMode.None,
            ["Player"] = Game1.GameMode.Player,
            ["Simulation"] = Game1.GameMode.Simulation,
        };

        private static readonly JsonDocumentOptions _jsonOptions = new() { MaxDepth = AgentConstants.MaxJsonDepth };

        // Replies are never embedded in HTML, so keep "+10" and "∞" readable instead of \u-escaping them
        private static readonly JsonSerializerOptions _replyOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        internal static string CommandName(AgentCommand command) => command.ToString().ToLowerInvariant();

        // One reply line: compact JSON, so it never contains a newline
        internal static string Serialize(JsonObject reply) => reply.ToJsonString(_replyOptions);

        internal static AgentRequest Parse(string line)
        {
            try
            {
                return ParseObject(line);
            }
            catch (InvalidOperationException)
            {
                // JsonDocument accepts an escaped lone surrogate such as "\ud800"; reading it as a string throws
                throw new AgentProtocolException("request holds a string that is not valid Unicode");
            }
        }

        private static AgentRequest ParseObject(string line)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(line, _jsonOptions);
            }
            catch (JsonException ex)
            {
                throw new AgentProtocolException($"request is not valid JSON: {ex.Message}");
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    throw new AgentProtocolException("request must be a JSON object");

                Dictionary<string, JsonElement> fields = [];
                foreach (JsonProperty property in root.EnumerateObject())
                    if (!fields.TryAdd(property.Name, property.Value.Clone()))
                        throw new AgentProtocolException($"field '{property.Name}' given twice");

                if (!fields.Remove("cmd", out JsonElement cmd) || cmd.ValueKind != JsonValueKind.String)
                    throw new AgentProtocolException("request needs a string field 'cmd'");
                if (!_commands.TryGetValue(cmd.GetString(), out AgentCommand command))
                    throw new AgentProtocolException($"unknown cmd '{cmd.GetString()}'; expected one of {string.Join(", ", _commands.Keys)}");

                AgentRequest request = Build(command, new Fields(command, fields));
                string unknown = fields.Keys.FirstOrDefault();
                if (unknown != null)
                    throw new AgentProtocolException($"{CommandName(command)} does not take field '{unknown}'");
                return request;
            }
        }

        private static AgentRequest Build(AgentCommand command, Fields f) => command switch
        {
            AgentCommand.Click => new(command) { Target = f.String("target", required: true) },
            AgentCommand.Slider => new(command) { Name = f.String("name", required: true), Value = f.Number("value") },
            AgentCommand.Hold => Hold(f),
            AgentCommand.Press => new(command) { Keys = f.Keys("keys", required: true, allowEmpty: false), Frames = 1 },
            AgentCommand.Step => new(command) { Frames = f.Frames() },
            AgentCommand.State => new(command) { FullDetail = f.Detail() },
            AgentCommand.Restart => new(command) { Seed = f.Seed(), Mode = f.RestartMode() },
            AgentCommand.Screenshot => new(command) { Path = f.String("path", required: true) },
            _ => new(command),
        };

        private static AgentRequest Hold(Fields f)
        {
            AgentRequest request = new(AgentCommand.Hold)
            {
                Keys = f.Keys("keys", required: true),
                Frames = f.Frames(),
                PressFirst = f.Keys("pressFirst", required: false),
            };
            // The first frame holds both lists
            if (request.FirstFrameKeys.Count > AgentConstants.MaxKeysPerRequest)
                throw new AgentProtocolException($"hold takes at most {AgentConstants.MaxKeysPerRequest} distinct keys across 'keys' and 'pressFirst'");
            return request;
        }

        // Reads and removes fields, so whatever is left afterwards is unknown
        private sealed class Fields(AgentCommand command, Dictionary<string, JsonElement> fields)
        {
            private string Cmd => CommandName(command);

            private bool Take(string name, out JsonElement value, bool required)
            {
                if (fields.Remove(name, out value)) return true;
                if (required) throw new AgentProtocolException($"{Cmd} needs field '{name}'");
                return false;
            }

            internal string String(string name, bool required)
            {
                if (!Take(name, out JsonElement value, required)) return null;
                if (value.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(value.GetString()))
                    throw new AgentProtocolException($"{Cmd} field '{name}' must be a non-empty string");
                return value.GetString();
            }

            internal IReadOnlyList<Keys> Keys(string name, bool required, bool allowEmpty = true)
            {
                if (!Take(name, out JsonElement value, required)) return [];
                if (value.ValueKind != JsonValueKind.Array)
                    throw new AgentProtocolException($"{Cmd} field '{name}' must be an array of key names");
                int count = value.GetArrayLength();
                if (count == 0 && !allowEmpty)
                    throw new AgentProtocolException($"{Cmd} field '{name}' needs at least one key");
                if (count > AgentConstants.MaxKeysPerRequest)
                    throw new AgentProtocolException($"{Cmd} field '{name}' takes at most {AgentConstants.MaxKeysPerRequest} keys");

                List<Keys> keys = [];
                foreach (JsonElement element in value.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.String || !_keys.TryGetValue(element.GetString(), out Keys key))
                        throw new AgentProtocolException($"{Cmd} field '{name}' has unknown key {element.GetRawText()}; use MonoGame Keys names such as Up, LeftShift, Space");
                    if (!keys.Contains(key)) keys.Add(key);
                }
                return keys;
            }

            internal int Frames()
            {
                Take("frames", out JsonElement value, required: true);
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int frames)
                        || frames < 1 || frames > AgentConstants.MaxFramesPerRequest)
                    throw new AgentProtocolException($"{Cmd} field 'frames' must be an integer from 1 to {AgentConstants.MaxFramesPerRequest}");
                return frames;
            }

            internal double Number(string name)
            {
                Take(name, out JsonElement value, required: true);
                // A literal such as 1e400 parses as infinity; only finite values reach the game
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double number) || !double.IsFinite(number))
                    throw new AgentProtocolException($"{Cmd} field '{name}' must be a finite number");
                return number;
            }

            internal bool Detail()
            {
                if (!Take("detail", out JsonElement value, required: false)) return false;
                string detail = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                return detail switch
                {
                    "full" => true,
                    "base" => false,
                    _ => throw new AgentProtocolException($"{Cmd} field 'detail' must be \"full\" or \"base\""),
                };
            }

            internal int? Seed()
            {
                if (!Take("seed", out JsonElement value, required: false)) return null;
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int seed))
                    throw new AgentProtocolException($"{Cmd} field 'seed' must be a 32-bit integer");
                return seed;
            }

            internal Game1.GameMode? RestartMode()
            {
                if (!Take("mode", out JsonElement value, required: false)) return null;
                if (value.ValueKind != JsonValueKind.String || !_restartModes.TryGetValue(value.GetString(), out Game1.GameMode mode))
                    throw new AgentProtocolException($"{Cmd} field 'mode' must be one of {string.Join(", ", _restartModes.Keys)}");
                return mode;
            }
        }
    }
}

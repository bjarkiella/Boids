using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Microsoft.Xna.Framework;

using Boids.Boids;
using Boids.Player;
using Boids.Rounds;
using Boids.Shared;

namespace Boids.Agent
{
    // Builds the reply to `state`. Reads the game only; never touches the gameplay random stream.
    internal static class AgentState
    {
        internal static JsonObject Build(IAgentGame game, int frame, int seed, bool full)
        {
            List<Rectangle> clouds = game.CloudBounds();
            List<Rectangle> trees = game.TreeBounds();
            PlayerRound round = game.Round;
            IReadOnlyList<BoidEntity> boids = game.Boids ?? [];

            JsonObject boidsJson = new()
            {
                ["count"] = boids.Count,
                ["fleeing"] = round == null ? 0 : CountInSight(round.Player, boids),
                ["eatenTotal"] = round?.EatenTotal ?? 0,
            };
            if (full)
            {
                JsonArray list = [];
                foreach (BoidEntity b in boids)
                    list.Add(new JsonObject { ["x"] = Num(b.Position.X), ["y"] = Num(b.Position.Y), ["vx"] = Num(b.Velocity.X), ["vy"] = Num(b.Velocity.Y) });
                boidsJson["list"] = list;
            }

            return new JsonObject
            {
                ["ok"] = true,
                ["frame"] = frame,
                ["seed"] = seed,
                ["mode"] = game.Mode.ToString(),
                ["arena"] = new JsonObject { ["w"] = Constants.ActiveWidth, ["h"] = Constants.ActiveHeight },
                ["player"] = round == null ? null : PlayerJson(round.Player, clouds, trees),
                ["boids"] = boidsJson,
                ["clouds"] = Rects(clouds),
                ["trees"] = Rects(trees),
                // Seconds on the round clock: completed round frames times the frame time. The timer UI shows it rounded down.
                ["timer"] = round == null ? null : round.Frame * AgentConstants.FrameTime.TotalSeconds,
            };
        }

        private static JsonObject PlayerJson(PlayerEntity player, List<Rectangle> clouds, List<Rectangle> trees)
        {
            TerrainContact terrain = TerrainContact.From(player.PlayerBox, clouds, trees);
            return new JsonObject
            {
                ["x"] = Num(player.Position.X),
                ["y"] = Num(player.Position.Y),
                ["vx"] = Num(player.Velocity.X),
                ["vy"] = Num(player.Velocity.Y),
                ["flight"] = player.FlightMode.ToString(),
                ["opacity"] = Num(player.OpacityFactor),
                ["inCloud"] = terrain.InCloud,
                ["inTrees"] = terrain.InTrees,
            };
        }

        // Boids that would flee if the frame ran now: within their sight, scaled by the player's opacity
        private static int CountInSight(PlayerEntity player, IReadOnlyList<BoidEntity> boids)
        {
            PredatorSnapshot predator = new(player.Position, player.EatRadius, WantsToEat: false, player.OpacityFactor);
            int count = 0;
            foreach (BoidEntity b in boids)
                if (Encounter.Decide(b.Position, b.BoidVisionRadius(), predator) == BoidReaction.Flee) count++;
            return count;
        }

        private static JsonArray Rects(List<Rectangle> rects)
        {
            JsonArray array = [];
            foreach (Rectangle r in rects)
                array.Add(new JsonObject { ["x"] = r.X, ["y"] = r.Y, ["w"] = r.Width, ["h"] = r.Height });
            return array;
        }

        // JSON has no NaN or infinity; send those as strings that Python's float() reads, so a state read after a fault still serialises
        internal static JsonNode Num(float value) =>
            float.IsFinite(value) ? JsonValue.Create(value)
            : JsonValue.Create(float.IsNaN(value) ? "NaN" : value > 0 ? "Infinity" : "-Infinity");
    }
}

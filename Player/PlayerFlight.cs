using System;
using Microsoft.Xna.Framework;
using Boids.Shared;

namespace Boids.Player
{
    internal enum FlightMode { Cruise, Sprint }

    // Move: the directions left after wall blocking. SprintedThisFrame includes the frame a sprint ends.
    internal readonly record struct FlightStep(MoveKeys Move, bool SprintedThisFrame);

    internal class PlayerFlight
    {
        private float _sprintTimeLeft = 0f;
        private float _sprintCoolDown = 0f;

        public FlightMode Mode { get; private set; } = FlightMode.Cruise;
        public float Opacity { get; private set; } = PlayerConstants.openOpacity;

        // Opacity eases toward one of the terrain targets, so it never leaves their range
        internal static float MinOpacity => MathF.Min(PlayerConstants.openOpacity, MathF.Min(PlayerConstants.treeOpacity, PlayerConstants.cloudOpacity));
        internal static float MaxOpacity => MathF.Max(PlayerConstants.openOpacity, MathF.Max(PlayerConstants.treeOpacity, PlayerConstants.cloudOpacity));

        private float AccFactor => Mode == FlightMode.Sprint ? PlayerConstants.sprintAcc : 1f;
        private float SpeedFactor => Mode == FlightMode.Sprint ? PlayerConstants.sprintSpeed : 1f;

        // Call once per frame, after Time.Update. Moves the body.
        internal FlightStep Step(BaseEntity body, float radius, PredatorIntent intent, TerrainContact terrain)
        {
            // Wall blocking uses the position from before this frame's movement
            MoveKeys allowed = BlockAtWalls(intent.Move, BC.ClosestEdge(body.Position, radius, radius*2, PlayerConstants.wallProx));
            Vector2 move = Direction(allowed);

            UpdateOpacity(terrain);

            if (intent.SprintPressed && move != Vector2.Zero)
                TryStartSprint(terrain);

            bool sprinted = Mode == FlightMode.Sprint;
            TickMode(terrain);
            Integrate(body, radius, move, terrain);

            return new FlightStep(allowed, sprinted);
        }

        private void TryStartSprint(TerrainContact terrain)
        {
            if (Mode != FlightMode.Cruise || _sprintCoolDown > 0f || terrain.InTrees) return;

            Mode = FlightMode.Sprint;
            _sprintTimeLeft = PlayerConstants.sprintTime;
        }

        private void TickMode(TerrainContact terrain)
        {
            switch (Mode)
            {
                case FlightMode.Sprint:
                    _sprintTimeLeft -= Time.Delta;
                    if (terrain.InTrees || _sprintTimeLeft <= 0f)
                        EndSprint();
                    break;
                case FlightMode.Cruise:
                    _sprintCoolDown = MathF.Max(0f, _sprintCoolDown - Time.Delta);
                    break;
            }
        }

        private void EndSprint()
        {
            Mode = FlightMode.Cruise;
            _sprintCoolDown = PlayerConstants.sprintCoolDown;
        }

        private void Integrate(BaseEntity body, float radius, Vector2 move, TerrainContact terrain)
        {
            if (move != Vector2.Zero)
            {
                body.ApplyAccel(Vector2.Normalize(move), PlayerConstants.maxAccel, AccFactor);
                body.UpdateVelocity(body.Velocity.Length(), 0f, PlayerConstants.maxSpeed, SpeedFactor);
            }
            else
            {
                body.ApplyDrag(PlayerConstants.drag);
            }
            body.Position = BC.PosCheck(body.Position + body.Velocity * Time.Delta, radius);
            if (terrain.InTrees && move != Vector2.Zero)
                body.ApplyDrag(PlayerConstants.treeDrag);
        }

        private void UpdateOpacity(TerrainContact terrain)
        {
            float targetOpacity = PlayerConstants.openOpacity;
            if (terrain.InTrees)
                targetOpacity = PlayerConstants.treeOpacity;
            else if (terrain.InCloud)
                targetOpacity = PlayerConstants.cloudOpacity;
            float maxChange = PlayerConstants.cloudTransSpeed * Time.Delta;
            Opacity = Math.Clamp(targetOpacity, Opacity - maxChange, Opacity + maxChange);
        }

        private static MoveKeys BlockAtWalls(MoveKeys keys, BC.Edge? edge) => edge switch
        {
            BC.Edge.Top => keys & ~MoveKeys.Up,
            BC.Edge.Bottom => keys & ~MoveKeys.Down,
            BC.Edge.Right => keys & ~MoveKeys.Right,
            BC.Edge.Left => keys & ~MoveKeys.Left,
            _ => keys
        };

        private static Vector2 Direction(MoveKeys keys)
        {
            Vector2 move = Vector2.Zero;
            if (keys.HasFlag(MoveKeys.Up)) move.Y -= 1;
            if (keys.HasFlag(MoveKeys.Down)) move.Y += 1;
            if (keys.HasFlag(MoveKeys.Right)) move.X += 1;
            if (keys.HasFlag(MoveKeys.Left)) move.X -= 1;
            return move;
        }
    }
}

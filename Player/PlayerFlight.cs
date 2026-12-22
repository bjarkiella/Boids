using System;
using Microsoft.Xna.Framework;
using Boids.Shared;

namespace Boids.Player
{
    internal enum FlightMode { Cruise, Sprint }

    // Move: the directions left after wall blocking. SprintTick: sprint ran this frame, including the frame it ends.
    internal readonly record struct FlightStep(MoveKeys Move, bool SprintTick);

    internal class PlayerFlight
    {
        private float _sprintTimeLeft = 0f;
        private float _sprintCoolDown = 0f;
        private bool _inCloud = false;
        private bool _inTrees = false;

        public FlightMode Mode { get; private set; } = FlightMode.Cruise;
        public float Opacity { get; private set; } = 1.0f;

        private float AccFactor => Mode == FlightMode.Sprint ? PlayerConstants.sprintAcc : 1f;
        private float SpeedFactor => Mode == FlightMode.Sprint ? PlayerConstants.sprintSpeed : 1f;

        // Call once per frame, after Time.Update. Moves the body.
        public FlightStep Step(BaseEntity body, float radius, PredatorIntent intent, TerrainContact terrain)
        {
            // Wall blocking uses the position from before this frame's movement
            MoveKeys allowed = BlockAtWalls(intent.Move, BC.ClosestEdge(body.Position, radius, radius*2, PlayerConstants.wallProx));
            Vector2 move = Direction(allowed);

            // Opacity is updated once per terrain kind; the first pass still sees last frame's trees
            _inCloud = terrain.InCloud;
            UpdateOpacity();
            _inTrees = terrain.InTrees;
            UpdateOpacity();

            if (intent.SprintPressed && move != Vector2.Zero)
                TryStartSprint();

            bool sprintTick = Mode == FlightMode.Sprint;
            TickMode();
            Integrate(body, radius, move);

            return new FlightStep(allowed, sprintTick);
        }

        private void TryStartSprint()
        {
            if (Mode != FlightMode.Cruise || _sprintCoolDown > 0f || _inTrees) return;

            Mode = FlightMode.Sprint;
            _sprintTimeLeft = PlayerConstants.sprintTime;
        }

        private void TickMode()
        {
            switch (Mode)
            {
                case FlightMode.Sprint:
                    _sprintTimeLeft -= Time.Delta;
                    if (_inTrees || _sprintTimeLeft <= 0f)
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

        private void Integrate(BaseEntity body, float radius, Vector2 move)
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
            body.Position += body.Velocity * Time.Delta;

            body.Position = BC.PosCheck(body.Position, radius);
            if (_inTrees && move != Vector2.Zero)
                body.ApplyDrag(PlayerConstants.treeDrag);
        }

        private void UpdateOpacity()
        {
            // Smoothly transition opacity
            float targetOpacity = 1.0f;
            if (_inTrees)
                targetOpacity = 0.7f;
            else if (_inCloud)
                targetOpacity = 0.4f;
            float transitionSpeed = PlayerConstants.cloudTransSpeed;

            if (Opacity < targetOpacity)
                Opacity = Math.Min(Opacity + transitionSpeed * Time.Delta, targetOpacity);
            else if (Opacity > targetOpacity)
                Opacity = Math.Max(Opacity - transitionSpeed * Time.Delta, targetOpacity);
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

using System;
using System.Collections.Generic;
using MonoGame.Extended;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Boids.Shared;
using Boids.Particles;

namespace Boids.Player
{
    internal class PlayerEntity(
            PlayerResources resources,
            Vector2 position,
            Vector2 velocity,
            float eatRadiusFactor):
        BaseEntity(resources.PlayerAnimation.Texture, position, velocity, eatRadiusFactor,resources.PlayerAnimation)
    {
        private readonly ParticleManager _sprintParticles = new (resources.SprintParticleAnimation);
        private readonly PlayerFlight _flight = new();

        private float _sprintParticleTimer = 0.05f;
        private readonly Animation _animation = resources.PlayerAnimation;
        private enum DirFace {Right,Left}
        private DirFace _currentFace = DirFace.Right;

        private bool _showDebugCircle = false;

        public float EatRadius => VisionRadius;
        public float OpacityFactor => _flight.Opacity;
        internal FlightMode FlightMode => _flight.Mode;
        public bool EatBoid { get; private set; } = false;
        public Rectangle PlayerBox => new (
                (int)(Position.X - Radius),
                (int)(Position.Y - Radius),
                (int)(Radius*2),
                (int)(Radius*2));

        private readonly float _textureScale = 2f;

        internal void SteerTowards(Vector2 desiredDir, float maxTurnRate) => RotateTowardsDir(desiredDir,maxTurnRate); 

        internal void Update(PredatorIntent intent, List<Rectangle> cloudBounds, List<Rectangle> treeBounds)
        {
            _animation.Update();
            TerrainContact terrain = TerrainContact.From(PlayerBox, cloudBounds, treeBounds);

            // Sprint particles trail from where the player was before this frame's movement
            Vector2 startPosition = Position;
            Vector2 startVelocity = Velocity;
            // Heading falls back to the last real direction when the speed is near zero. After a long idle, drag
            // shrinks the velocity until its squared length underflows, and normalizing it would divide by zero.
            Vector2 startHeading = Heading;
            FlightStep step = _flight.Step(this, Radius, intent, terrain);

            // Left wins when both are held
            if (step.Move.HasFlag(MoveKeys.Right))
                _currentFace = DirFace.Right;
            if (step.Move.HasFlag(MoveKeys.Left))
                _currentFace = DirFace.Left;

            if (intent.ToggleDebugPressed)
                _showDebugCircle = !_showDebugCircle;
            EatBoid = intent.EatPressed;

            if (step.SprintedThisFrame)
                EmitSprintParticles(startPosition, startVelocity, startHeading);
            _sprintParticles.Update();
        }

        private void EmitSprintParticles(Vector2 startPosition, Vector2 startVelocity, Vector2 startHeading)
        {
            _sprintParticleTimer -= Dt;
            if (_sprintParticleTimer > 0f) return;

            Vector2 spawnPos = startPosition - startHeading * 10f;
            Vector2 particleVel = new (Utils.RandomFloatRange(-20f, 20f), Utils.RandomFloatRange(-20f, 20f));
            float rotation = MathF.Atan2(startVelocity.Y, startVelocity.X) - MathF.PI/2f;

            _sprintParticles.SpawnParticles(spawnPos, particleVel, lifetime: 0.5f, false, rotation);
            _sprintParticleTimer = 0.08f;
        }

        public void Draw(SpriteBatch sb)
        {
            _sprintParticles.Draw(sb);
            float opacity = _flight.Opacity;
            Color drawColor = Color.White * opacity; 
            Vector2 origin = new (_animation.FrameWidth/2f, _animation.FrameHeight/2f);
            if (_showDebugCircle)
                sb.DrawCircle(Position,Game1.BoidVisionRadius * opacity, 32, Color.Red *0.3f,2f);
            if (_currentFace == DirFace.Right)
                sb.Draw(_animation.Texture, Position,_animation.CurrentFrame, drawColor,0f,origin ,_textureScale,SpriteEffects.None, 0f);
            else if (_currentFace == DirFace.Left)
                sb.Draw(_animation.Texture, Position,_animation.CurrentFrame, drawColor, 0f,origin ,_textureScale,SpriteEffects.FlipHorizontally, 0f);
            else {
                throw new InvalidOperationException ("The Player direction face could not be determined");
            }
        }
    }
}

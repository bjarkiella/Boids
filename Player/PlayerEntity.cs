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
        private DirFace currentFace = DirFace.Right;

        private bool _showDebugCircle = false;

        public float EatRadius => VisionRadius;
        public float OpacityFactor => _flight.Opacity;
        public bool EatBoid { get; private set; } = false;
        public Rectangle PlayerBox => new (
                (int)(Position.X - Radius),
                (int)(Position.Y - Radius),
                (int)(Radius*2),
                (int)(Radius*2));

        private readonly float _textureScale = 2f;

        internal void SteerTowards(Vector2 desiredDir, float maxTurnRate) => RotateTowardsDir(desiredDir,maxTurnRate); 

        public void Update(PredatorIntent intent, List<Rectangle> hideEntity, List<Rectangle> slowDownEntity)
        {
            _animation.Update();
            TerrainContact terrain = TerrainContact.From(PlayerBox, hideEntity, slowDownEntity);

            // Sprint particles trail from where the player was before this frame's movement
            Vector2 startPosition = Position;
            Vector2 startVelocity = Velocity;
            FlightStep step = _flight.Step(this, Radius, intent, terrain);

            // Left wins when both are held
            if (step.Move.HasFlag(MoveKeys.Right))
                currentFace = DirFace.Right;
            if (step.Move.HasFlag(MoveKeys.Left))
                currentFace = DirFace.Left;

            if (intent.ToggleDebugPressed)
                _showDebugCircle = !_showDebugCircle;
            EatBoid = intent.EatPressed;

            if (step.SprintTick)
                EmitSprintParticles(startPosition, startVelocity);
            _sprintParticles.Update();
        }

        private void EmitSprintParticles(Vector2 from, Vector2 heading)
        {
            _sprintParticleTimer -= Dt;
            if (_sprintParticleTimer > 0f) return;

            // Calculate spawn position (behind player)
            Vector2 spawnPos = from - Vector2.Normalize(heading) * 10f;

            // Spawn with slight random variation
            Vector2 particleVel = new (Utils.RandomFloatRange(-20f, 20f), Utils.RandomFloatRange(-20f, 20f));
            float rotation = MathF.Atan2(heading.Y, heading.X) - MathF.PI/2f;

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
            if (currentFace == DirFace.Right)
                sb.Draw(_animation.Texture, Position,_animation.CurrentFrame, drawColor,0f,origin ,_textureScale,SpriteEffects.None, 0f);
            else if (currentFace == DirFace.Left)
                sb.Draw(_animation.Texture, Position,_animation.CurrentFrame, drawColor, 0f,origin ,_textureScale,SpriteEffects.FlipHorizontally, 0f);
            else {
                throw new InvalidOperationException ("The Player direction face could not be determined");
            }
        }
    }
}

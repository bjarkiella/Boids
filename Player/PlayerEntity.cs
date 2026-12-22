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

        private float _sprintTimeLeft = 0f;
        private float _coolDown = 0f;
        private bool _sprinting = false;
        private float _sprintAcc = 1f;
        private float _sprintSpeed = 1f;
        private float _sprintParticleTimer = 0.05f;
        private BC.Edge? _edge;
        private readonly Animation _animation = resources.PlayerAnimation;
        private enum DirFace {Right,Left}
        private DirFace currentFace = DirFace.Right;

        private float _opacity = 1.0f; 


        private bool _showDebugCircle = false;
        private bool _playerInTrees = false;
        private bool _playerInCloud = false;

        public float EatRadius => VisionRadius;
        public float OpacityFactor => _opacity;
        public bool EatBoid { get; private set; } = false;
        public Rectangle PlayerBox => new (
                (int)(Position.X - Radius),
                (int)(Position.Y - Radius),
                (int)(Radius*2),
                (int)(Radius*2));
        private float Rotation => MathF.Atan2(Velocity.Y,Velocity.X);

        private readonly float _textureScale = 2f;

        internal void SteerTowards(Vector2 desiredDir, float maxTurnRate) => RotateTowardsDir(desiredDir,maxTurnRate); 

        internal void Integrate() 
        {
            Position += Velocity * Dt;
        }

        public void Update(PredatorIntent intent, List<Rectangle> hideEntity, List<Rectangle> slowDownEntity)
        {
            _animation.Update();
            _edge = BC.ClosestEdge(Position, Radius,Radius*2,PlayerConstants.wallProx);

            // Opacity is updated once per terrain kind; the first pass still sees last frame's trees
            TerrainContact terrain = TerrainContact.From(PlayerBox, hideEntity, slowDownEntity);
            _playerInCloud = terrain.InCloud;
            UpdateOpacity();
            _playerInTrees = terrain.InTrees;
            UpdateOpacity();

            // Edge is used to stop pushing beyond edge
            MoveKeys held = intent.Move;
            Vector2 move = Vector2.Zero;
            if (held.HasFlag(MoveKeys.Up) && _edge != BC.Edge.Top)
            {
                move.Y -= 1;
            }
            if (held.HasFlag(MoveKeys.Down) && _edge != BC.Edge.Bottom)
            {
                move.Y += 1;
            }
            if (held.HasFlag(MoveKeys.Right) && _edge != BC.Edge.Right) 
            {
                currentFace = DirFace.Right;
                move.X += 1;
            }
            if (held.HasFlag(MoveKeys.Left) && _edge != BC.Edge.Left) 
            {
                currentFace = DirFace.Left;
                move.X -= 1;
            }
            if (intent.SprintPressed &&
                    !_sprinting &&
                    _coolDown <= 0f &&
                    move.Length() > 0 &&
                    !_playerInTrees)
            {
                _sprinting = true;
                _sprintTimeLeft = PlayerConstants.sprintTime;
                _sprintAcc = PlayerConstants.sprintAcc;
                _sprintSpeed = PlayerConstants.sprintSpeed;
            }
            if (intent.ToggleDebugPressed) 
            {
               _showDebugCircle = !_showDebugCircle; 
            }
            EatBoid = intent.EatPressed;

            // Sprinting conditions 
            if (_sprinting)
            {

                // Cancel sprint if entering trees
                if (_playerInTrees)
                {
                    _sprinting = false;
                    _sprintTimeLeft = 0f;
                    _sprintAcc = 1f;
                    _sprintSpeed = 1f;
                    _coolDown = PlayerConstants.sprintCoolDown;
                }
                _sprintParticleTimer-= Dt;
                _sprintTimeLeft -= Dt;
                _sprintTimeLeft = MathF.Max(0f, _sprintTimeLeft);

                if (_sprintParticleTimer<= 0f)
                {
                    // Calculate spawn position (behind player)
                    Vector2 offset = -Vector2.Normalize(Velocity) * 10f;
                    Vector2 spawnPos = Position + offset;

                    // Spawn with slight random variation
                    Vector2 particleVel = new (Utils.RandomFloatRange(-20f, 20f), Utils.RandomFloatRange(-20f, 20f));

                    _sprintParticles.SpawnParticles(spawnPos, particleVel, lifetime: 0.5f,false,Rotation-MathF.PI/2f);

                    // Reset timer
                    _sprintParticleTimer = 0.08f; // spawn every 500ms
                }
                if (_sprintTimeLeft <= 0f)
                {
                    _sprinting = false;
                    _sprintTimeLeft = 0f;
                    _sprintAcc = 1f;
                    _sprintSpeed = 1f;
                    _coolDown = PlayerConstants.sprintCoolDown;
                }
            }
            else if (_coolDown >= 0f)
            {
                _coolDown -= Dt;
                _coolDown = MathF.Max(0f, _coolDown);
            }

            // Movement of player set 
            if (move != Vector2.Zero)
            {
                Vector2 heading = Vector2.Normalize(move);
                ApplyAccel(heading,PlayerConstants.maxAccel,_sprintAcc);
                UpdateVelocity(Speed,0f,PlayerConstants.maxSpeed,_sprintSpeed);
            }

            else
            {
                ApplyDrag(PlayerConstants.drag);
            }
            Integrate();

            Position = BC.PosCheck(Position, Radius);
            if (_playerInTrees && move != Vector2.Zero)
                ApplyDrag(PlayerConstants.treeDrag);

            _sprintParticles.Update();

        }

        public void UpdateOpacity()
        {
            // Smoothly transition opacity
            float targetOpacity = 1.0f;
            if (_playerInTrees)
                targetOpacity = 0.7f;
            else if (_playerInCloud)
                targetOpacity = 0.4f;
            float transitionSpeed = PlayerConstants.cloudTransSpeed;

            if (_opacity < targetOpacity)
                _opacity = Math.Min(_opacity + transitionSpeed * Dt, targetOpacity);
            else if (_opacity > targetOpacity)
                _opacity = Math.Max(_opacity - transitionSpeed * Dt, targetOpacity);
        }
        public void Draw(SpriteBatch sb)
        {
            _sprintParticles.Draw(sb);
            Color drawColor = Color.White * _opacity; 
            Vector2 origin = new (_animation.FrameWidth/2f, _animation.FrameHeight/2f);
            if (_showDebugCircle)
                sb.DrawCircle(Position,Game1.BoidVisionRadius * _opacity, 32, Color.Red *0.3f,2f);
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

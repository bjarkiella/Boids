using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Boids.Shared;
using Boids.Particles;

namespace Boids.Boids
{
    internal class BoidManager(BoidResources resources)
    {
        private readonly List<BoidEntity> _boids = []; 
        public IReadOnlyList<BoidEntity> ListOfBoids => _boids;

        private readonly Texture2D _boidTexture = resources.BoidAnimation.Texture;
        private readonly List<Rectangle> _frames = resources.BoidAnimation.Frames;
        private readonly float _frameDuration = resources.BoidAnimation.FrameDuration;
        private readonly ParticleManager _bloodParticles = new(resources.BloodParticleAnimation);
        private readonly ParticleManager _alertParticles = new(resources.AlertParticleAnimation);
        private readonly float _flockRadius = BoidConstants.CalculateFlockRadius(resources.BoidAnimation);
        private readonly BoidGrid _grid = new();

        // Per-boid scratch for one Update, indexed like _boids; grown on demand and reused
        private BoidReaction[] _reactions = [];
        private FlockSums[] _sums = [];

        protected static float Dt => Time.Delta;

        public void SpawnBoid()
        {
            Vector2 spawnPoint = Utils.RandomSpawnPosition();
            Vector2 spawnVel = Utils.InitialVelocity(Utils.RandomAngle(), Utils.RandomSpeed());
            int randomStart = Utils.RandomIntRange(0, _frames.Count);
            Animation boidAnimation = new (_boidTexture,_frames,_frameDuration,true,randomStart);
            BoidEntity newBoid = new (boidAnimation, spawnPoint, spawnVel, BoidConstants.visionFactor);
            _boids.Add(newBoid);
        }
        public void RemoveBoid()
        {
            if (_boids.Count > 0)
            {
                _boids.RemoveAt(_boids.Count - 1);
            }
        }
        
        internal void Update(PredatorSnapshot? predator = null)
        {
            int count = _boids.Count;
            if (_reactions.Length < count)
            {
                int capacity = Math.Max(count, _reactions.Length * 2);
                _reactions = new BoidReaction[capacity];
                _sums = new FlockSums[capacity];
            }
            _grid.Build(_boids, _flockRadius, Constants.ActiveWidth, Constants.ActiveHeight);

            // Encounters depend only on frame-start positions, so they are settled first and an eaten boid drops out
            // of every neighbourhood this frame
            bool anyEaten = false;
            for (int i = 0; i < count; i++)
            {
                BoidEntity b = _boids[i];
                _reactions[i] = predator is { } p ? Encounter.Decide(b.Position, b.BoidVisionRadius(), p) : BoidReaction.Unaware;
                if (_reactions[i] == BoidReaction.Eaten)
                {
                    _grid.Exclude(i);
                    anyEaten = true;
                }
            }

            // Neighbour sums read only the grid snapshot and write only their own slot, so they run in parallel and give
            // the same result on any thread count. Everything that draws random numbers stays in the sequential loop below.
            // Partitioner.Create refuses an empty range
            float flockRadiusSq = _flockRadius * _flockRadius;
            if (count > 0)
            {
                Parallel.ForEach(Partitioner.Create(0, count), range =>
                {
                    for (int i = range.Item1; i < range.Item2; i++)
                    {
                        if (_reactions[i] != BoidReaction.Unaware) continue;
                        float separation = _boids[i].SeparationDistance();
                        _sums[i] = _grid.Gather(i, flockRadiusSq, separation * separation);
                    }
                });
            }

            for (int i = 0; i < count; i++)
            {
                BoidEntity b = _boids[i];
                BoidReaction reaction = _reactions[i];
                if (reaction != BoidReaction.Unaware)
                {
                    b.Alert(_alertParticles);
                    b.SteerFromPlayer(predator.Value.Position);

                    if (reaction == BoidReaction.Eaten)
                    {
                        Vector2 deathPos = b.DeathByCake();
                        _bloodParticles.SpawnParticles(deathPos, Vector2.Zero, lifetime: 1.0f, isGravity: true, rotation: 0f);
                    }
                    b.Animation?.Update();
                    if (!b.IsFleeing)
                        b.ApplyBC();
                    b.Integrate();
                    b.Update();
                    continue; // A boid that flees or is eaten does no flocking this frame.
                }

                FlockSums sums = _sums[i];
                if (sums.Count > 0)
                {
                    Vector2 nSteer = BoidFlocking.FlockSteer(sums.Count, b, sums.Align, sums.Center, sums.Sep, Vector2.Zero);
                    b.UpdateSteerVelocity(nSteer);
                }

                b.Animation?.Update();
                b.Update();
                b.ApplyBC();
                b.Integrate();
            }
            
            // Particles persist after boids die
            _bloodParticles.Update();
            _alertParticles.Update();
            
            if (anyEaten) _boids.RemoveAll(b => b.IsEaten);
        }

        public void Draw(SpriteBatch sb)
        {
            _bloodParticles.Draw(sb);  // Draw blood particles first (behind boids)
            foreach (BoidEntity b in _boids)
            {
                b.Draw(sb);
            }
            _alertParticles.Draw(sb);  // Alert marks over the boids
        }
    }
}

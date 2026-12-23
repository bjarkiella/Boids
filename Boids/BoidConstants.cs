using System;
using Microsoft.Xna.Framework.Graphics;
using Boids.Shared;

namespace Boids.Boids
{
    public static class BoidConstants
{
        public const float visionFactor = 20f; // If this is below 20, then boids get stuck to walls, relats to wallProx and wallTurn 
        // Flocking neighbourhood in body radii. Kept apart from visionFactor, which also sets wall sensing and predator
        // sight: a 20-radius neighbourhood spans about a fifth of the arena, so each boid would check a fifth of the flock.
        public const float FlockRadiusFactor = 6f;
        public const float DrawScale = 2f;
        // Separation starts this many drawn radii from a neighbour: at 1, a neighbour's centre reaching this boid's drawn rim.
        // The push is full strength as soon as one neighbour is inside, so 1.5 and up beats cohesion and the flocks
        // spread into an even sheet; the old range of one undrawn radius let sprites pile on top of each other.
        public const float SeparationFactor = 1f;
        public const float boidMinFactor = 0f;
        public const float boidMaxFactor = 5f;
        public const float accFactor = 2f;
        // Tuning the Simulation sliders change at runtime; ResetTuning puts back these values
        private const float DefaultMaxSpeed = 200f;
        private const float DefaultMinSpeed = 100f;
        private const float DefaultSepFactor = 1.8f;
        private const float DefaultAlignFactor = 0.7f;
        private const float DefaultCoheFactor = 0.7f;

        public static float MaxSpeed { get; set; } = DefaultMaxSpeed;
        public static float MinSpeed { get; set; } = DefaultMinSpeed;
        public const float RandomSteer = 10f;
        public const float RandomVel = 1.1f;
        public const float steerWeight = 0.7f;
        public const float MaxTurn = MathF.PI * 0.75f;
        public const float speedDown = 0.75f;
        public const float speedUp = 1.5f;
        public const float wallProx = 0.35f; // When the boid should start seeing the wall (0<wallprox<1)
        public const float wallTurn = 0.8f; // When the boid should start turning (higher = closer) (0<wallTurn<1)
        public const float boidAccel = 20.0f;
        public const int maxStuck = 5;
        public const float MaxWiggleAngle = 25f;
        public const float MaxWiggleSpeed = 5f;

        public static float SepFactor {get; set;} = DefaultSepFactor;
        public static float AlignFactor {get; set;} = DefaultAlignFactor;
        public static float CoheFactor {get; set;} = DefaultCoheFactor;

        internal static void ResetTuning()
        {
            MaxSpeed = DefaultMaxSpeed;
            MinSpeed = DefaultMinSpeed;
            SepFactor = DefaultSepFactor;
            AlignFactor = DefaultAlignFactor;
            CoheFactor = DefaultCoheFactor;
        }

        // Undrawn, like BaseEntity.Radius
        private static float BodyRadius(Animation boidAnimation) => MathF.Max(boidAnimation.FrameWidth / 2f, boidAnimation.FrameHeight / 2f);

        internal static float CalculateBoidVisionRadius(Animation boidAnimation)
        {
            float visionRadius = BodyRadius(boidAnimation) * visionFactor;
            float visionCap = MathF.Min(Constants.ActiveWidth, Constants.ActiveHeight) / 2f;
            return MathF.Min(visionRadius, visionCap);
        }

        // Depends on the sprite only, not the arena: BoidManager keeps it for its lifetime while the window can resize,
        // and BoidGrid needs it positive even when the window is shorter than the panel
        internal static float CalculateFlockRadius(Animation boidAnimation) => BodyRadius(boidAnimation) * FlockRadiusFactor;
}
}

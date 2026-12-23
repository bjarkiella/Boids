using System;
using Boids.Boids;
using Microsoft.Xna.Framework;

namespace Boids.Shared
{
    public static class Utils
    {
        // Gameplay randomness: unseeded unless Seed is called, so the same seed and inputs replay the same run.
        private static Random _random = new();

        // Draw can run a varying number of times per Update, so draw-only randomness must not use the gameplay stream.
        private static readonly Random _cosmeticRandom = new();

        internal static void Seed(int seed) => _random = new Random(seed);

        public static float RandomFloatRange(float a, float b) => FloatRange(_random, a, b);
        internal static float CosmeticFloatRange(float a, float b) => FloatRange(_cosmeticRandom, a, b);

        private static float FloatRange(Random random, float a, float b)
        {
            return (float)random.NextDouble() * (MathF.Max(a, b) - MathF.Min(a, b)) + MathF.Min(a, b);
        }
        public static int RandomIntRange(int a, int b)
        {
            return _random.Next(Math.Min(a,b), Math.Max(a,b));
        }

        public static Vector2 RandomVector(float a, float b)
        {
            return new Vector2(RandomFloatRange(a, b), RandomFloatRange(a, b));
        }
        public static Vector2 RandomSpawnPosition()
        {
            float wCons = 1f - Constants.warnOutPerc;
            return new Vector2(RandomFloatRange(Constants.ActiveWidth*Constants.warnOutPerc, Constants.ActiveWidth*wCons),
                    RandomFloatRange(Constants.ActiveHeight*Constants.warnOutPerc, Constants.ActiveHeight*wCons));
        }
        public static Vector2 NewDirection(float radAngle)
        {
            return new Vector2(MathF.Cos(radAngle),MathF.Sin(radAngle));
        }
        public static Vector2 InitialVelocity(float spawnAngle, float spawnSpeed)
        {
            return new Vector2(MathF.Cos(spawnAngle),MathF.Sin(spawnAngle)) * spawnSpeed; 
        }
        public static float RadToDeg(float rad) => 180f/MathF.PI * rad;

        public static float DegToRad(float deg) => MathF.PI/180f * deg;

        public static float RandomSpeed()
        {
            return RandomFloatRange(MathF.Max(1f,BoidConstants.MinSpeed),BoidConstants.MaxSpeed);
        }
        public static float RandomAngle()
        {
            return RandomFloatRange(0f, 2 * MathF.PI); 
        }
        public static float MinValueArray(float[] arrayList)
        {
            float minDist = float.MaxValue;
            for (int i = 0; i < arrayList.Length; i++)
                if (arrayList[i] < minDist) minDist = arrayList[i];
            return minDist;
        }


    }
}

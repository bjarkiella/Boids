using Boids.Shared;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using System.Collections.Generic;

namespace Boids.Boids
{
    internal class BoidResources
    {
        public Animation BoidAnimation { get; private set; }
        public Animation BloodParticleAnimation { get; private set; }
        public Animation AlertParticleAnimation { get; private set; }

        public static BoidResources Load(ContentManager content) =>
            Build(content.Load<Texture2D>("Birdies"), content.Load<Texture2D>("effects"));

        // Same frames with null textures: gameplay reads only frame rectangles, textures matter only in Draw.
        internal static BoidResources Headless() => Build(birdiesSheet: null, particleSheet: null);

        private static BoidResources Build(Texture2D birdiesSheet, Texture2D particleSheet)
        {
            // Boid animation
            int frameCount = 5;
            int frameWidth = 15;
            int frameHeight = 21;
            int startColumn = 12;
            int startRow = 0;
            List<Rectangle> boidFrames = Animation.LoadAnimation(frameCount, frameWidth, frameHeight, startColumn * frameWidth, startRow * frameHeight);
            Animation boidAnimation = new(birdiesSheet, boidFrames, 0.1f, true);

            // Particles - Blood
            List<Rectangle> bloodParticles = [
                new Rectangle(x:107,y:175,width:10,height:6),
                new Rectangle(x:135,y:173,width:18,height:8),
                new Rectangle(x:164,y:169,width:11,height:15),
                new Rectangle(x:178,y:170,width:10,height:16)];
            Animation bloodAnimation = new(particleSheet, bloodParticles, 0.1f, true);

            // Particles - Alert
            List<Rectangle> alertParticles = [
                new Rectangle(x:525,y:164,width:4,height:13),
                new Rectangle(x:589,y:165,width:4,height:13)];
            Animation alertAnimation = new(particleSheet, alertParticles, 0.1f, true);

            return new BoidResources
            {
                BoidAnimation = boidAnimation,
                BloodParticleAnimation = bloodAnimation,
                AlertParticleAnimation = alertAnimation
            };
        }
    }
}

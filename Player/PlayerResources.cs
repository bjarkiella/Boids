using Boids.Shared;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using System.Collections.Generic;

namespace Boids.Player
{
    internal class PlayerResources
    {
        public Animation PlayerAnimation { get; private set; }
        public Animation SprintParticleAnimation { get; private set; }

        public static PlayerResources Load(ContentManager content) =>
            Build(content.Load<Texture2D>("Birdies"), content.Load<Texture2D>("effects"));

        // Same frames with null textures: gameplay reads only frame rectangles, textures matter only in Draw.
        internal static PlayerResources Headless() => Build(birdiesSheet: null, particleSheet: null);

        private static PlayerResources Build(Texture2D birdiesSheet, Texture2D particleSheet)
        {
            // Player animation
            int frameCount = 5;
            int frameWidth = 28;
            int frameHeight = 25;
            int startColumn = 1;
            int startRow = 3;
            List<Rectangle> playerFrames = Animation.LoadAnimation(frameCount, frameWidth, frameHeight, startColumn * frameWidth, startRow * frameHeight);
            Animation playerAnimation = new(birdiesSheet, playerFrames, 0.1f, true);

            // Particles - Sprint
            List<Rectangle> sprintParticles = [
                new Rectangle(x:131,y:130,width:26,height:28),
                new Rectangle(x:164,y:130,width:26,height:28),
                new Rectangle(x:196,y:130,width:26,height:28),
                new Rectangle(x:226,y:130,width:26,height:28),
                new Rectangle(x:258,y:130,width:26,height:28),
                new Rectangle(x:291,y:130,width:26,height:28),
                new Rectangle(x:323,y:130,width:26,height:28)];
            Animation sprintAnimation = new(particleSheet, sprintParticles, 0.1f, true);

            return new PlayerResources
            {
                PlayerAnimation = playerAnimation,
                SprintParticleAnimation = sprintAnimation
            };
        }
    }
}

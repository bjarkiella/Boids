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

        public static PlayerResources Load(ContentManager content)
        {
            // Player animation
            Texture2D birdiesSheet = content.Load<Texture2D>("Birdies");
            int frameCount = 5;
            int frameWidth = 28;
            int frameHeight = 25;
            int startColumn = 1;
            int startRow = 3;
            List<Rectangle> playerFrames = Animation.LoadAnimation(frameCount, frameWidth, frameHeight, startColumn * frameWidth, startRow * frameHeight);
            Animation playerAnimation = new(birdiesSheet, playerFrames, 0.1f, true);

            // Particles - Sprint
            Texture2D particleSheet = content.Load<Texture2D>("effects");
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

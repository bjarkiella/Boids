using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace Boids.Background
{
    internal class BackgroundResources
    {
        public Texture2D Sky { get; private set; }
        public Texture2D TreeSheet { get; private set; }
        public List<Rectangle> TreeFrames { get; private set; }
        public Texture2D TreeBackground { get; private set; }
        public Texture2D TreeDarkBackground { get; private set; }
        public Texture2D LargeCloudSheet { get; private set; }
        public Texture2D SmallCloudSheet { get; private set; }
        public List<Rectangle> LargeCloudFrames { get; private set; }
        public List<Rectangle> SmallCloudFrames { get; private set; }

        public static BackgroundResources Load(ContentManager content)
        {
            // Static background - Sky
            Texture2D skyBackground = content.Load<Texture2D>("sky");
            Texture2D treeBackground = content.Load<Texture2D>("Tlayer2");
            Texture2D treeDarkBackground = content.Load<Texture2D>("Tlayer3");

            // Static background - Trees
            int frameCount = 5;
            int frameWidth = 28;
            int frameHeight = 64;
            int startX = 21;
            int startY = 0;
            int spacingX = 3;
            int spacingY = 0;
            Texture2D treeSheet = content.Load<Texture2D>("Textures&trees");
            List<Rectangle> treeFrames = BackgroundUtils.LoadSprites(frameCount, frameWidth, frameHeight, startX, startY, spacingX, spacingY);

            // Moving background
            Texture2D largeCloudSheet = content.Load<Texture2D>("clouds_big");
            Texture2D smallCloudSheet = content.Load<Texture2D>("clouds_small");

            // Moving background - Large Clouds
            int[] cloudWidth = [36, 40];
            int[] cloudHeight = [24, 24];
            int[] cloudOffX = [15, 45];
            int[] cloudOffY = [6, 11];
            List<Rectangle> largeClouds = BackgroundUtils.LoadCloudFrames(cloudWidth, cloudHeight, cloudOffX, cloudOffY);

            // Moving background - Small Clouds
            cloudWidth = [16, 20, 20];
            cloudHeight = [10, 16, 16];
            cloudOffX = [0, 16, 11];
            cloudOffY = [0, 0, 6];
            List<Rectangle> smallClouds = BackgroundUtils.LoadCloudFrames(cloudWidth, cloudHeight, cloudOffX, cloudOffY);

            return new BackgroundResources
            {
                Sky = skyBackground,
                TreeSheet = treeSheet,
                TreeFrames = treeFrames,
                TreeBackground = treeBackground,
                TreeDarkBackground = treeDarkBackground,
                LargeCloudSheet = largeCloudSheet,
                SmallCloudSheet = smallCloudSheet,
                LargeCloudFrames = largeClouds,
                SmallCloudFrames = smallClouds
            };
        }
    }
}

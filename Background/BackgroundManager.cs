using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Boids.Shared;
using System.Collections.Generic;

namespace Boids.Background
{
    internal class BackgroundManager(BackgroundResources resources)
    {
        private readonly BackgroundResources _resources = resources;
        private readonly ParallaxManager _largeCloudPLManager = new(resources.LargeCloudSheet, resources.LargeCloudFrames);
        private readonly ParallaxManager _smallCloudPLManager = new(resources.SmallCloudSheet, resources.SmallCloudFrames);

        private List<(Rectangle frame, Vector2 position)> _staticTrees = [];
        private readonly float _treeScale = 4.0f;

        public void InitializeStaticTrees()
        {
            // Placed here due to re-size availability
            _staticTrees = BackgroundUtils.SpritePosition(BackgroundConstants.treeCount, _resources.TreeFrames, _treeScale);
        }

        public void Update()
        {
            _largeCloudPLManager.Update();
            _smallCloudPLManager.Update();
        }

        /// <summary>
        /// Cloud collision bounds, used for player detection.
        /// </summary>
        public List<Rectangle> GetCloudBounds()
        {
            List<Rectangle> cloudBounds = _largeCloudPLManager.GetEntityBounds();
            cloudBounds.AddRange(_smallCloudPLManager.GetEntityBounds());
            return cloudBounds;
        }

        public List<Rectangle> GetTreeBounds()
        {
            return BackgroundUtils.GetTreeBounds(_staticTrees, _treeScale);
        }

        public void Draw(SpriteBatch sb)
        {
            // Background setup here to align with window re-size
            Rectangle aspectBackground = BackgroundUtils.AspectBackground(_resources.Sky);
            float widthScale = 2f;
            float heightScale = 2f;
            List<Rectangle> tileTrees = BackgroundUtils.TileBackground(
                    _resources.TreeBackground,
                    widthScale: widthScale,
                    heightScale: heightScale,
                    tileX: true,       // tile horizontally
                    tileY: false,      // don't tile vertically (since it's at the bottom)
                    xPos: 0,           // start at left edge
                    yPos: Constants.SHeight - _resources.TreeBackground.Height * heightScale
                    );
            widthScale = 1.5f;
            heightScale = 1.5f;
            List<Rectangle> tileDarkTrees = BackgroundUtils.TileBackground(
                    _resources.TreeDarkBackground,
                    widthScale: widthScale,
                    heightScale: heightScale,
                    tileX: true,       // tile horizontally
                    tileY: false,      // don't tile vertically (since it's at the bottom)
                    xPos: 0,           // start at left edge
                    yPos: Constants.SHeight - _resources.TreeDarkBackground.Height * heightScale
                    );

            sb.Begin(
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.PointClamp,
                    depthStencilState: null,
                    rasterizerState: null
                    );
            sb.Draw(_resources.Sky, aspectBackground, Color.White);
            foreach (Rectangle tile in tileTrees)
            {
                sb.Draw(_resources.TreeBackground, tile, Color.White);
            }
            foreach (Rectangle tile in tileDarkTrees)
            {
                sb.Draw(_resources.TreeDarkBackground, tile, Color.White);
            }
            foreach (var (frame, pos) in _staticTrees)
            {
                sb.Draw(_resources.TreeSheet, pos, frame, Color.White, 0f, Vector2.Zero, _treeScale, SpriteEffects.None, 0f);
            }
            _largeCloudPLManager.Draw(sb);
            _smallCloudPLManager.Draw(sb);
            sb.End();
        }
    }
}

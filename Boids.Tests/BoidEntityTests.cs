using Microsoft.Xna.Framework;
using Xunit;
using Boids.Boids;

namespace Boids.Tests
{
    public class BoidEntityTests
    {
        // A 15x21 frame drawn at 2x is 30x42 on screen; its drawn radius is 21
        [Fact]
        public void SeparationStartsAtTheDrawnRadius()
        {
            using RestoreStatics _ = new();
            HeadlessRound.UseArena(panelHeight: 0);
            BoidResources resources = BoidResources.Headless();
            BoidEntity boid = new(resources.BoidAnimation, resources, new Vector2(100f, 100f), new Vector2(1f, 0f), BoidConstants.visionFactor);

            Assert.Equal(21f, boid.SeparationDistance());
        }
    }
}

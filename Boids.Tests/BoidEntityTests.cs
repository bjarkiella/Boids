using Microsoft.Xna.Framework;
using Xunit;
using Boids.Boids;
using Boids.Shared;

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
            BoidEntity boid = new(resources.BoidAnimation, new Vector2(100f, 100f), new Vector2(1f, 0f), BoidConstants.visionFactor);

            Assert.Equal(21f, boid.SeparationDistance());
        }

        // Body radius 10.5 (the 21 px frame height) times 6, whatever the window size
        [Theory]
        [InlineData(720, 200)]
        [InlineData(150, 200)] // window shorter than the Simulation panel
        public void FlockRadiusIsSixBodyRadiiForAnyArena(int windowHeight, int panelHeight)
        {
            using RestoreStatics _ = new();
            HeadlessRound.UseArena(panelHeight);
            Constants.SHeight = windowHeight;

            Assert.Equal(63f, BoidConstants.CalculateFlockRadius(BoidResources.Headless().BoidAnimation));
        }
    }
}

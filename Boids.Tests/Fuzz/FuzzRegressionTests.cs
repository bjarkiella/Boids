using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Boids.Tests.Fuzz
{
    // Shrunk repros of failures the fuzz found, pasted from its report.
    public class FuzzRegressionTests
    {
        // Three sprints leave the sprint-particle timer one frame from its next emit. A 10.6 s idle lets drag run
        // the velocity down until its square underflows to zero, and the next sprint emits on its first frame,
        // behind that near-zero velocity.
        [Fact]
        public void SprintAfterALongIdleSpawnsItsParticleAtAFinitePosition()
        {
            PlayerFuzz.AssertClean(seed: 11, FuzzTerrain.None, boids: 0, [
                new(1, Keys.Right, Keys.LeftShift),
                new(361),
                new(1, Keys.Up, Keys.LeftShift),
                new(361),
                new(1, Keys.Left, Keys.LeftShift),
                new(638),
                new(1, Keys.Down, Keys.LeftShift)
            ]);
        }
    }
}

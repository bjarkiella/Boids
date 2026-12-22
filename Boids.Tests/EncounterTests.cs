using Boids.Boids;
using Microsoft.Xna.Framework;
using Xunit;

namespace Boids.Tests
{
    public class EncounterTests
    {
        private const float BoidSight = 210f;
        private const float EatReach = 28f;

        // The expected reaction is a string because a public test method cannot take the internal enum.
        [Theory]
        [InlineData(300f, 1.0f, false, nameof(BoidReaction.Unaware))] // far away
        [InlineData(100f, 1.0f, false, nameof(BoidReaction.Flee))]    // in sight
        [InlineData(20f, 1.0f, false, nameof(BoidReaction.Flee))]     // in reach, not eating
        [InlineData(20f, 1.0f, true, nameof(BoidReaction.Eaten))]     // in reach, eating
        [InlineData(100f, 0.4f, false, nameof(BoidReaction.Unaware))] // cloud: sight 84
        [InlineData(25f, 0.1f, true, nameof(BoidReaction.Eaten))]     // sight 21: eaten without seeing
        public void Decide_returns_the_boids_reaction(float distance, float visibility, bool wantsToEat, string expected)
        {
            Vector2 predatorPosition = new(500f, 300f);
            PredatorSnapshot predator = new(predatorPosition, EatReach, wantsToEat, visibility);

            BoidReaction reaction = Encounter.Decide(predatorPosition + new Vector2(distance, 0f), BoidSight, predator);

            Assert.Equal(expected, reaction.ToString());
        }
    }
}

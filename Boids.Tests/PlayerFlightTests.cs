using System;
using Microsoft.Xna.Framework;
using Xunit;
using Boids.Player;
using Boids.Shared;

namespace Boids.Tests
{
    // Flight runs at 1/60 s per frame in the 1280x720 Player arena. Move flags are strings because a public
    // test method cannot take the internal enum.
    public class PlayerFlightTests : IDisposable
    {
        private const float Radius = 14f; // the player sprite is 28x25
        private readonly RestoreStatics _statics = new(); // xUnit builds and disposes the class per test
        private static readonly TerrainContact _open = new(InCloud: false, InTrees: false);
        private static readonly TerrainContact _trees = new(InCloud: false, InTrees: true);

        public void Dispose() => _statics.Dispose();

        private sealed class Flyer
        {
            internal PlayerFlight Flight { get; } = new();
            internal BaseEntity Body { get; }

            internal Flyer(float x, float y)
            {
                HeadlessRound.UsePlayerArena();
                Body = new BaseEntity(texture: null, new Vector2(x, y), Vector2.Zero, visionFactor: 1f, animation: null);
            }

            internal FlightStep Step(string move, bool sprint = false, TerrainContact? terrain = null) =>
                Flight.Step(Body, Radius, new PredatorIntent(Enum.Parse<MoveKeys>(move), sprint, false, false), terrain ?? _open);

            internal void Run(int frames, string move, TerrainContact? terrain = null)
            {
                for (int i = 0; i < frames; i++) Step(move, terrain: terrain);
            }
        }

        [Theory]
        [InlineData("Right", true, false, 640f, true)]
        [InlineData("Right", false, false, 640f, false)]  // no press
        [InlineData("None", true, false, 640f, false)]    // standing still
        [InlineData("Left, Right", true, false, 640f, false)] // opposite keys cancel: not moving
        [InlineData("Right", true, true, 640f, false)]    // in trees
        [InlineData("Left", true, false, 14f, false)]     // the wall blocks the only key
        public void SprintStartsOnAPressWhileMovingOutsideTrees(string move, bool sprint, bool inTrees, float x, bool sprints)
        {
            Flyer flyer = new(x, 360f);

            FlightStep step = flyer.Step(move, sprint, new TerrainContact(InCloud: false, InTrees: inTrees));

            Assert.Equal(sprints ? FlightMode.Sprint : FlightMode.Cruise, flyer.Flight.Mode);
            Assert.Equal(sprints, step.SprintedThisFrame);
        }

        [Fact]
        public void SprintStartsInsideACloud()
        {
            Flyer flyer = new(640f, 360f);

            flyer.Step("Right", sprint: true, new TerrainContact(InCloud: true, InTrees: false));

            Assert.Equal(FlightMode.Sprint, flyer.Flight.Mode);
        }

        [Fact]
        public void SprintEndsAfterOneSecondAndReportsItsLastFrame()
        {
            Flyer flyer = new(200f, 360f);
            flyer.Step("Right", sprint: true);

            flyer.Run(57, "Right"); // 0.97 s
            Assert.Equal(FlightMode.Sprint, flyer.Flight.Mode);

            bool sawLastFrame = false;
            for (int i = 0; i < 5 && flyer.Flight.Mode == FlightMode.Sprint; i++)
                sawLastFrame = flyer.Step("Right").SprintedThisFrame;
            Assert.Equal(FlightMode.Cruise, flyer.Flight.Mode); // by 1.05 s
            Assert.True(sawLastFrame, "the frame a sprint ends should count as sprinted");
            Assert.False(flyer.Step("Right").SprintedThisFrame);
        }

        [Fact]
        public void EnteringTreesEndsASprint()
        {
            Flyer flyer = new(200f, 360f);
            flyer.Step("Right", sprint: true);

            FlightStep step = flyer.Step("Right", terrain: _trees);

            Assert.Equal(FlightMode.Cruise, flyer.Flight.Mode);
            Assert.True(step.SprintedThisFrame);
        }

        // The 5 s cooldown starts when the sprint ends and runs while the player cruises or stands still.
        [Theory]
        [InlineData(false, 4.8f, false)]
        [InlineData(false, 5.1f, true)]
        [InlineData(true, 4.5f, false)] // 5.5 s after the sprint started: the cooldown counts from its end
        [InlineData(true, 5.1f, true)]
        public void CooldownBlocksSprintingForFiveSecondsAfterASprintEnds(bool fullSprint, float secondsAfterEnd, bool sprints)
        {
            Flyer flyer = new(200f, 360f);
            flyer.Step("Right", sprint: true);
            if (fullSprint)
                while (flyer.Flight.Mode == FlightMode.Sprint) flyer.Step("Right");
            else
                flyer.Step("Right", terrain: _trees);

            flyer.Run((int)MathF.Round(secondsAfterEnd * 60f) - 1, "None");
            flyer.Step("Right", sprint: true);

            Assert.Equal(sprints ? FlightMode.Sprint : FlightMode.Cruise, flyer.Flight.Mode);
        }

        // Opacity moves 6 per second (0.1 per frame) toward open 1.0, trees 0.7 or cloud 0.4; trees win over clouds.
        [Theory]
        [InlineData(true, false, 1, 0.9f)]
        [InlineData(true, false, 3, 0.7f)]
        [InlineData(true, false, 30, 0.4f)]
        [InlineData(false, true, 30, 0.7f)]
        [InlineData(true, true, 30, 0.7f)]
        [InlineData(false, false, 30, 1.0f)]
        public void OpacityEasesTowardTheTerrainTarget(bool inCloud, bool inTrees, int frames, float opacity)
        {
            Flyer flyer = new(640f, 360f);

            flyer.Run(frames, "None", new TerrainContact(inCloud, inTrees));

            Assert.Equal(opacity, flyer.Flight.Opacity, precision: 4);
        }

        [Fact]
        public void OpacityEasesBackToOpenSkyAfterACloud()
        {
            Flyer flyer = new(640f, 360f);
            flyer.Run(30, "None", new TerrainContact(InCloud: true, InTrees: false));

            flyer.Run(2, "None");

            Assert.Equal(0.6f, flyer.Flight.Opacity, precision: 4);
        }

        // A key toward the closest wall drops out once the player is within about two radii of it.
        [Theory]
        [InlineData(14f, 360f, "Up, Down, Right")]
        [InlineData(40f, 360f, "Up, Down, Right")]
        [InlineData(45f, 360f, "Up, Down, Right, Left")]
        [InlineData(1266f, 360f, "Up, Down, Left")]
        [InlineData(640f, 14f, "Down, Right, Left")]
        [InlineData(640f, 706f, "Up, Right, Left")]
        [InlineData(640f, 360f, "Up, Down, Right, Left")]
        public void KeysTowardTheClosestWallAreBlocked(float x, float y, string allowed)
        {
            Flyer flyer = new(x, y);

            FlightStep step = flyer.Step("Up, Down, Right, Left");

            Assert.Equal(allowed, step.Move.ToString());
        }
    }
}

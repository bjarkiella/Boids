using System;
using System.IO;
using Xunit;
using Boids.Agent;

namespace Boids.Tests
{
    public class AgentOptionsTests
    {
        [Fact]
        public void NoArgumentsIsANormalLaunch()
        {
            Assert.False(AgentOptions.Parse([]).Agent);
        }

        [Fact]
        public void AgentFlagAloneUsesDefaultPortRandomSeedAndTempArtifacts()
        {
            AgentOptions options = AgentOptions.Parse(["--agent"]);

            Assert.True(options.Agent);
            Assert.Equal(47800, options.Port);
            Assert.Null(options.Seed);
            Assert.Equal(Path.Combine(Path.GetTempPath(), "boids-agent"), options.ArtifactsDir);
        }

        [Fact]
        public void AgentValuesAreRead()
        {
            AgentOptions options = AgentOptions.Parse(["--agent", "--port", "5000", "--seed", "-12", "--artifacts", "/tmp/run1"]);

            Assert.Equal(5000, options.Port);
            Assert.Equal(-12, options.Seed);
            Assert.Equal("/tmp/run1", options.ArtifactsDir);
        }

        [Theory]
        [InlineData("unknown argument", "--bogus")]
        [InlineData("unknown argument", "--agent", "--frames", "3")]
        [InlineData("need --agent", "--seed", "1")]
        [InlineData("needs a value", "--agent", "--port")]
        [InlineData("integer from 1 to 65535", "--agent", "--port", "0")]
        [InlineData("integer from 1 to 65535", "--agent", "--port", "70000")]
        [InlineData("integer from", "--agent", "--seed", "1.5")]
        [InlineData("given twice", "--agent", "--seed", "1", "--seed", "2")]
        [InlineData("given twice", "--agent", "--agent")]
        public void InvalidArgumentsFailWithAReason(string reason, params string[] args)
        {
            ArgumentException ex = Assert.Throws<ArgumentException>(() => AgentOptions.Parse(args));
            Assert.Contains(reason, ex.Message);
        }
    }
}

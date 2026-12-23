using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Xna.Framework.Input;
using Xunit;
using Boids.Agent;

namespace Boids.Tests
{
    public class AgentProtocolTests
    {
        [Fact]
        public void HoldReadsKeysFramesAndPressFirst()
        {
            AgentRequest request = AgentProtocol.Parse("""{"cmd":"hold","keys":["Up","LeftShift"],"frames":30,"pressFirst":["Space"]}""");

            Assert.Equal(AgentCommand.Hold, request.Command);
            Assert.Equal([Keys.Up, Keys.LeftShift], request.Keys);
            Assert.Equal(30, request.Frames);
            Assert.Equal([Keys.Space], request.PressFirst);
        }

        [Fact]
        public void PressIsOneFrame()
        {
            Assert.Equal(1, AgentProtocol.Parse("""{"cmd":"press","keys":["Space"]}""").Frames);
        }

        [Fact]
        public void RestartReadsSeedAndMode()
        {
            AgentRequest request = AgentProtocol.Parse("""{"cmd":"restart","seed":-3,"mode":"Simulation"}""");

            Assert.Equal(-3, request.Seed);
            Assert.Equal(Game1.GameMode.Simulation, request.Mode);
        }

        [Theory]
        [InlineData("not valid JSON", "hold")]
        [InlineData("must be a JSON object", """[1]""")]
        [InlineData("needs a string field 'cmd'", """{"frames":1}""")]
        [InlineData("unknown cmd 'jump'", """{"cmd":"jump"}""")]
        [InlineData("does not take field 'frames'", """{"cmd":"state","frames":1}""")]
        [InlineData("does not take field 'dt'", """{"cmd":"step","frames":1,"dt":0.5}""")]
        [InlineData("given twice", """{"cmd":"step","frames":1,"frames":2}""")]
        [InlineData("needs field 'target'", """{"cmd":"click"}""")]
        [InlineData("non-empty string", """{"cmd":"click","target":""}""")]
        [InlineData("unknown key \"up\"", """{"cmd":"hold","keys":["up"],"frames":1}""")]
        [InlineData("unknown key \"38\"", """{"cmd":"hold","keys":["38"],"frames":1}""")]
        [InlineData("unknown key \"None\"", """{"cmd":"press","keys":["None"]}""")]
        [InlineData("at least one key", """{"cmd":"press","keys":[]}""")]
        [InlineData("at most 16 keys", """{"cmd":"press","keys":["A","B","C","D","E","F","G","H","I","J","K","L","M","N","O","P","Q"]}""")]
        [InlineData("16 distinct keys across", """{"cmd":"hold","frames":1,"keys":["A","B","C","D","E","F","G","H","I","J","K","L","M","N","O","P"],"pressFirst":["Q"]}""")]
        [InlineData("from 1 to 3600", """{"cmd":"step","frames":0}""")]
        [InlineData("from 1 to 3600", """{"cmd":"step","frames":3601}""")]
        [InlineData("from 1 to 3600", """{"cmd":"step","frames":1.5}""")]
        [InlineData("from 1 to 3600", """{"cmd":"step","frames":"10"}""")]
        [InlineData("needs field 'frames'", """{"cmd":"hold","keys":["Up"]}""")]
        [InlineData("'mode' must be one of None, Player, Simulation", """{"cmd":"restart","mode":"Options"}""")]
        [InlineData("32-bit integer", """{"cmd":"restart","seed":4294967296}""")]
        [InlineData("\"full\" or \"base\"", """{"cmd":"state","detail":"all"}""")]
        [InlineData("needs field 'name'", """{"cmd":"slider","value":1}""")]
        [InlineData("needs field 'value'", """{"cmd":"slider","name":"Music"}""")]
        [InlineData("finite number", """{"cmd":"slider","name":"Music","value":"5"}""")]
        [InlineData("finite number", """{"cmd":"slider","name":"Music","value":1e400}""")]
        [InlineData("non-empty string", """{"cmd":"slider","name":"","value":1}""")]
        [InlineData("does not take field 'target'", """{"cmd":"slider","name":"Music","value":1,"target":"x"}""")]
        [InlineData("not valid Unicode", """{"cmd":"\ud800"}""")]
        [InlineData("not valid Unicode", """{"cmd":"click","target":"\ud800"}""")]
        [InlineData("not valid Unicode", """{"cmd":"hello","\ud800":1}""")]
        public void InvalidRequestsFailWithAReason(string reason, string line)
        {
            AgentProtocolException ex = Assert.Throws<AgentProtocolException>(() => AgentProtocol.Parse(line));
            Assert.Contains(reason, ex.Message);
        }

        [Fact]
        public void AReplyIsOneLineWithReadableText()
        {
            JsonObject reply = new() { ["text"] = "+10", ["stack"] = "at A\nat B", ["msg"] = "{X:∞}" };

            Assert.Equal("""{"text":"+10","stack":"at A\nat B","msg":"{X:∞}"}""", AgentProtocol.Serialize(reply));
        }

        [Theory]
        [InlineData("""{"cmd":"hello"}""")]
        [InlineData("""{"cmd":"click","target":"Player Mode"}""")]
        [InlineData("""{"cmd":"slider","name":"Cohesion","value":1.2}""")]
        [InlineData("""{"cmd":"slider","name":"Max","value":400}""")]
        [InlineData("""{"cmd":"hold","keys":["Up","LeftShift"],"frames":30,"pressFirst":["Space"]}""")]
        [InlineData("""{"cmd":"press","keys":["Space"]}""")]
        [InlineData("""{"cmd":"step","frames":5}""")]
        [InlineData("""{"cmd":"state","detail":"full"}""")]
        [InlineData("""{"cmd":"restart","seed":9,"mode":"Player"}""")]
        [InlineData("""{"cmd":"screenshot","path":"a/b.png"}""")]
        public void CanonicalJsonParsesBackToTheSameRequest(string line)
        {
            Assert.Equal(line, AgentProtocol.Parse(line).ToJson().ToJsonString());
        }
    }

    public class BoundedLineReaderTests
    {
        private static BoundedLineReader Reader(string text, int maxBytes = 10) =>
            new(new MemoryStream(Encoding.UTF8.GetBytes(text)), maxBytes);

        [Fact]
        public void SplitsOnNewlinesAndStripsCarriageReturns()
        {
            BoundedLineReader reader = Reader("ab\r\ncd\n");

            Assert.Equal(new RequestLine("ab", false), reader.ReadLine());
            Assert.Equal(new RequestLine("cd", false), reader.ReadLine());
            Assert.Null(reader.ReadLine());
        }

        [Fact]
        public void ALineOverTheLimitIsReportedAndTheNextLineReadsCleanly()
        {
            BoundedLineReader reader = Reader("0123456789A\nok\n");

            Assert.Equal(new RequestLine(null, true), reader.ReadLine());
            Assert.Equal(new RequestLine("ok", false), reader.ReadLine());
        }

        [Fact]
        public void ALineExactlyAtTheLimitIsAccepted()
        {
            Assert.Equal(new RequestLine("0123456789", false), Reader("0123456789\n").ReadLine());
        }

        [Fact]
        public void ALineLongerThanOneReadChunkIsJoined()
        {
            string line = new('x', 10_000);

            Assert.Equal(line, Reader(line + "\n", maxBytes: 20_000).ReadLine()?.Text);
        }

        [Fact]
        public void AnUnterminatedLastLineIsDropped()
        {
            Assert.Null(Reader("partial").ReadLine());
        }
    }

    public class ArtifactPathsTests
    {
        private static readonly string _root = Path.Combine(Path.GetTempPath(), "boids-artifact-tests");

        [Theory]
        [InlineData("shot.png", "shot.png")]
        [InlineData("run1/a/shot.PNG", "run1/a/shot.PNG")]
        [InlineData("run1/../shot.png", "shot.png")]
        public void PngPathsInsideTheRootResolveToFullPaths(string requested, string expected)
        {
            Assert.Equal(Path.Combine(_root, expected), ArtifactPaths.Resolve(_root, requested));
        }

        [Fact]
        public void AFilesystemRootWorksAsTheRoot()
        {
            string root = Path.GetPathRoot(Path.GetTempPath());
            Assert.Equal(Path.Combine(root, "shot.png"), ArtifactPaths.Resolve(root, "shot.png"));
        }

        [Fact]
        public void AnAbsolutePathInsideTheRootIsAccepted()
        {
            string inside = Path.Combine(_root, "x.png");
            Assert.Equal(inside, ArtifactPaths.Resolve(_root, inside));
        }

        [Theory]
        [InlineData("../shot.png")]
        [InlineData("run1/../../shot.png")]
        [InlineData("/etc/shot.png")]
        [InlineData("../boids-artifact-tests-sibling/shot.png")]
        public void PathsOutsideTheRootAreRefused(string requested)
        {
            AgentProtocolException ex = Assert.Throws<AgentProtocolException>(() => ArtifactPaths.Resolve(_root, requested));
            Assert.Contains("inside the artifacts directory", ex.Message);
        }

        [Theory]
        [InlineData("shot.jpg")]
        [InlineData("shot")]
        [InlineData("")]
        public void OnlyPngPathsAreAccepted(string requested)
        {
            Assert.Throws<AgentProtocolException>(() => ArtifactPaths.Resolve(_root, requested));
        }

        [Fact]
        public void PathsLongerThan512CharactersAreRefused()
        {
            string atLimit = new string('a', 508) + ".png";

            Assert.Equal(Path.Combine(_root, atLimit), ArtifactPaths.Resolve(_root, atLimit));
            AgentProtocolException ex = Assert.Throws<AgentProtocolException>(() => ArtifactPaths.Resolve(_root, "a" + atLimit));
            Assert.Contains("longer than 512", ex.Message);
        }

        [Fact]
        public void ASymbolicLinkBelowTheRootIsRefused()
        {
            string root = TestTemp.NewDir();
            Directory.CreateSymbolicLink(Path.Combine(root, "out"), Path.GetTempPath());
            File.CreateSymbolicLink(Path.Combine(root, "dangling.png"), Path.Combine(Path.GetTempPath(), "nowhere", "x.png"));

            Assert.Throws<AgentProtocolException>(() => ArtifactPaths.Resolve(root, "out/shot.png"));
            Assert.Throws<AgentProtocolException>(() => ArtifactPaths.Resolve(root, "dangling.png"));
        }
    }
}

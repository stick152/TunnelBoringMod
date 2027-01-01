using Tbm = TunnelBoringMod;
using Xunit;
using Piece = TunnelBoringMod.Truck4x4Engine.Piece;

namespace Fieldbook.Tests
{
    // bounds are the model's own, as measured from its pieces
    public class Truck4x4EngineTests
    {
        [Theory]
        [InlineData(-0.609f, 1.651f, 0.822f, 0.609f, 1.885f, 2.116f)]   // the hood panel
        [InlineData(-0.404f, 1.822f, 1.489f, -0.324f, 1.851f, 1.604f)]  // a hinge plate on it
        [InlineData(0.247f, 1.823f, 1.103f, 0.383f, 1.947f, 1.655f)]    // a flap
        [InlineData(-0.39f, 1.832f, 1.542f, -0.379f, 1.837f, 1.553f)]   // a screw
        public void HoodPiecesGoWithTheHood(float x0, float y0, float z0, float x1, float y1, float z1) =>
            Assert.Equal(Piece.Hood, Tbm.Truck4x4Engine.Match(x0, y0, z0, x1, y1, z1));

        [Theory]
        [InlineData(0.211f, 1.701f, 1.18f, 0.414f, 1.865f, 1.431f)]     // an exhaust header
        [InlineData(0.198f, 1.796f, 1.256f, 0.212f, 1.878f, 1.339f)]    // a bolt on the engine
        [InlineData(-0.207f, 2.166f, 1.143f, 0.205f, 2.337f, 1.572f)]   // the intake
        [InlineData(-0.15f, 1.751f, 1.58f, 0.186f, 2.067f, 1.621f)]     // the drive cover
        [InlineData(-0.244f, 2.129f, 1.503f, 0.242f, 2.136f, 1.512f)]   // the lower rod
        public void TheEngineStays(float x0, float y0, float z0, float x1, float y1, float z1) =>
            Assert.Equal(Piece.Still, Tbm.Truck4x4Engine.Match(x0, y0, z0, x1, y1, z1));

        [Fact]
        public void MovingPiecesAreFound()
        {
            Assert.Equal(Piece.Butterfly, Tbm.Truck4x4Engine.Match(-0.17f, 2.235f, 1.463f, -0.069f, 2.268f, 1.56f));
            Assert.Equal(Piece.Butterfly, Tbm.Truck4x4Engine.Match(0.173f, 2.241f, 1.507f, 0.188f, 2.27f, 1.522f));
            Assert.Equal(Piece.BlowerPulley, Tbm.Truck4x4Engine.Match(-0.14f, 1.873f, 1.61f, 0.044f, 2.056f, 1.8f));
            Assert.Equal(Piece.BeltAndPulley, Tbm.Truck4x4Engine.Match(-0.13f, 1.77f, 1.618f, 0.167f, 2.047f, 1.783f));
        }
    }
}

using Tbm = TunnelBoringMod;
using Xunit;
using Piece = TunnelBoringMod.Truck4x4PlowShape.Piece;

namespace Fieldbook.Tests
{
    // bounds are the model's own, as measured from its pieces
    public class Truck4x4PlowShapeTests
    {
        private static Piece Match(float x0, float y0, float z0, float x1, float y1, float z1) => Tbm.Truck4x4PlowShape.Match(x0, y0, z0, x1, y1, z1);

        [Theory]
        [InlineData(-1.653f, 0.096f, 2.466f, -0.087f, 1.228f, 3.406f)]  // the blade
        [InlineData(-1.317f, 0.313f, 2.56f, -0.03f, 0.388f, 3.101f)]    // a rail along its back
        [InlineData(-0.179f, 0.273f, 3.293f, -0.133f, 0.311f, 3.336f)]  // the innermost bolt on the edge
        [InlineData(-0.878f, 0.86f, 2.53f, -0.849f, 0.953f, 2.559f)]    // a ram's eye on the wing
        public void LeftWingPiecesSwingLeft(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            Assert.Equal(Piece.LeftBlade, Match(x0, y0, z0, x1, y1, z1));
            Assert.Equal(Piece.RightBlade, Match(-x1, y0, z0, -x0, y1, z1));
        }

        [Theory]
        [InlineData(-0.766f, 0.329f, 2.425f, -0.223f, 0.392f, 2.736f)]  // lower
        [InlineData(0.234f, 0.828f, 2.298f, 0.879f, 0.933f, 2.559f)]    // upper
        public void RamsAreRams(float x0, float y0, float z0, float x1, float y1, float z1) => Assert.Equal(Piece.Ram, Match(x0, y0, z0, x1, y1, z1));

        [Theory]
        [InlineData(-0.212f, 0.272f, 2.425f, 0.212f, 1.05f, 2.956f)]    // the push frame
        [InlineData(-0.089f, 0.208f, 2.982f, 0.089f, 1.045f, 3.161f)]   // the post
        [InlineData(-0.29f, 0.995f, 2.962f, 0.29f, 1.055f, 3.271f)]     // the plate over it
        [InlineData(0.163f, 0.619f, 2.142f, 0.208f, 0.727f, 2.25f)]     // a pin on the truck
        [InlineData(0.17f, 0.326f, 2.162f, 0.202f, 0.699f, 2.428f)]     // a brace
        [InlineData(0.165f, 0.325f, 2.416f, 0.257f, 0.396f, 2.464f)]    // a ram's eye on the frame
        public void TheRestStaysWithTheFrame(float x0, float y0, float z0, float x1, float y1, float z1) => Assert.Equal(Piece.Frame, Match(x0, y0, z0, x1, y1, z1));

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RamsStayWithinWhatTheyCanOpenTo(bool upper)
        {
            float inV = Tbm.Truck4x4PlowShape.RamLength(upper, 30f), straight = Tbm.Truck4x4PlowShape.RamLength(upper, 0f), forward = Tbm.Truck4x4PlowShape.RamLength(upper, -20f);
            Assert.True(inV < straight && straight < forward);
            // three sliding stages of about 22 cm
            Assert.InRange(forward - inV, 0f, 0.66f);
            var foot = Tbm.Truck4x4PlowShape.Foot(upper);
            var eye = Tbm.Truck4x4PlowShape.Eye(upper);
            var modelled = System.Math.Sqrt(System.Math.Pow(eye.x - foot.x, 2) + System.Math.Pow(eye.y - foot.y, 2) + System.Math.Pow(eye.z - foot.z, 2));
            Assert.Equal(modelled, Tbm.Truck4x4PlowShape.RamLength(upper, Tbm.Truck4x4PlowShape.Modelled), 3);
            Assert.InRange(inV / (float)modelled, 0.85f, 1f);
        }

        [Fact]
        public void TheEdgeIsStraightAcrossWithBothWingsAtNothing()
        {
            var right = Tbm.Truck4x4PlowShape.Edge(true, 0f);
            var left = Tbm.Truck4x4PlowShape.Edge(false, 0f);
            Assert.InRange(right.tip.z - right.inner.z, -0.05f, 0.05f);
            Assert.InRange(right.tip.x, 1.45f, 1.65f);
            Assert.Equal(-right.tip.x, left.tip.x, 4);
            Assert.True(Tbm.Truck4x4PlowShape.Edge(true, 30f).tip.z < right.tip.z);
        }

        [Theory]
        [InlineData(30f, -30f, -1)]
        [InlineData(-30f, 30f, 1)]
        [InlineData(30f, 30f, 2)]
        [InlineData(25.6f, 25.6f, 2)]
        [InlineData(0f, 0f, 0)]
        public void TheLoadLeavesByTheTrailingEnd(float left, float right, int way) => Assert.Equal(way, Tbm.Truck4x4PlowShape.Throws(left, right));

        [Fact]
        public void TheWingsAreNeverBothForwardOnTheWayBetweenPoses()
        {
            var words = new[] { "straight", "v", "left", "right" };
            var starts = new System.Collections.Generic.List<(float left, float right)> { (Tbm.Truck4x4PlowShape.Modelled, Tbm.Truck4x4PlowShape.Modelled) };
            foreach (var word in words) starts.Add(Tbm.Truck4x4PlowShape.Wings(word).Value);
            foreach (var from in starts)
            foreach (var word in words)
            {
                var to = Tbm.Truck4x4PlowShape.Wings(word).Value;
                float left = from.left, right = from.right;
                while (left != to.left || right != to.right)
                {
                    left += System.Math.Max(-1f, System.Math.Min(1f, to.left - left));
                    right += System.Math.Max(-1f, System.Math.Min(1f, to.right - right));
                    Assert.True(left + right > -0.01f, $"{from} to {word}");
                }
            }
        }

        [Fact]
        public void TheMitreKeepsEachWingOnItsSideWhenStraightAndLeavesTheRest()
        {
            Assert.Equal((1.5f, 2.7f), Tbm.Truck4x4PlowShape.Mitre(true, 1.5f, 2.7f));
            var cut = Tbm.Truck4x4PlowShape.Mitre(true, 0.087f, 3.41f);
            var a = Tbm.Truck4x4PlowShape.Modelled * System.Math.PI / 180;
            var straight = cut.x * System.Math.Cos(a) - (cut.z - Tbm.Truck4x4PlowShape.PostZ) * System.Math.Sin(a);
            Assert.Equal(0.004, straight, 4);
            var mirrored = Tbm.Truck4x4PlowShape.Mitre(false, -0.087f, 3.41f);
            Assert.Equal(-cut.x, mirrored.x, 4);
            Assert.Equal(cut.z, mirrored.z, 4);
        }

        [Fact]
        public void TheBumperGoesAndTheBarThePlowHangsOnStays()
        {
            Assert.True(Tbm.Truck4x4PlowShape.Bumper(0.41f, 0.6f, 2.01f, 0.46f, 1.34f, 2.58f));      // a side plate
            Assert.True(Tbm.Truck4x4PlowShape.Bumper(-0.45f, 0.73f, 2.36f, 0.45f, 0.79f, 2.42f));    // a crossbar
            Assert.False(Tbm.Truck4x4PlowShape.Bumper(-0.45f, 0.64f, 2.17f, 0.45f, 0.7f, 2.22f));    // the plow's bar
            Assert.False(Tbm.Truck4x4PlowShape.Bumper(0.3f, 1.28f, 2.2f, 0.34f, 1.7f, 2.41f));       // a tube of the front cage
        }

        [Fact]
        public void FromTheVAnglingMovesOnlyTheFarWing()
        {
            var v = Tbm.Truck4x4PlowShape.Wings("v").Value;
            Assert.Equal(v.left, Tbm.Truck4x4PlowShape.Wings("left").Value.left);
            Assert.Equal(v.right, Tbm.Truck4x4PlowShape.Wings("right").Value.right);
        }

        [Fact]
        public void AngledLeftTrailsTheLeftEnd()
        {
            var pose = Tbm.Truck4x4PlowShape.Wings("left").Value;
            Assert.True(pose.left > 0f && pose.right < 0f);
            Assert.Null(Tbm.Truck4x4PlowShape.Wings("up"));
        }
    }
}

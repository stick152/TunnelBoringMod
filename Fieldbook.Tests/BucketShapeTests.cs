using System.Linq;
using TunnelBoringMod;
using Xunit;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace Fieldbook.Tests
{
    public class BucketShapeTests
    {
        // the pin up top, the teeth straight down, the mouth facing back up the arm (-Z), the floor and heel forward
        private static readonly Point Pin = new Point(0, 0);
        private static readonly Point[] Outline = { Pin, new Point(-0.6, -0.4), new Point(0, -1.7), new Point(0.7, -1.3), new Point(0.9, -0.6), new Point(0.3, 0.1) };

        private static BucketShape.Sample[] Shape() => BucketShape.Of(Outline, Pin, 0.15);

        [Fact]
        public void TheTeethAreThePointFurthestFromThePin()
        {
            var teeth = Shape().Where(s => s.Face == BucketShape.Face.Teeth).ToArray();
            Assert.NotEmpty(teeth);
            Assert.All(teeth, s => Assert.InRange(s.At.Y, -1.75, -1.4));
            Assert.All(teeth, s => Assert.True(s.Out.Y < -0.5 && s.Out.Z < 0));   // pointing down, and towards the mouth
        }

        [Fact]
        public void TheMouthFacesTheArmAndTheBackAwayFromIt()
        {
            var shape = Shape();
            Assert.All(shape.Where(s => s.Face == BucketShape.Face.Mouth), s => Assert.True(s.Out.Z < 0));
            var back = shape.Where(s => s.Face == BucketShape.Face.Back).ToArray();
            Assert.Contains(back, s => s.Out.Y < -0.8);   // the floor
            Assert.Contains(back, s => s.Out.Z > 0.8);    // the heel
        }

        [Fact]
        public void TheFlatBearsMoreTheDeeperAndLongerItIsInTheGround()
        {
            var shallow = SoilForce.Bearing(SoilForce.Sand, 0.02, 1.2, 0.15);
            Assert.True(SoilForce.Bearing(SoilForce.Sand, 0.2, 1.2, 0.15) > shallow);
            Assert.True(SoilForce.Bearing(SoilForce.Sand, 0.02, 1.2, 0.6) > 4 * shallow);
        }

        [Fact]
        public void TheFlatDoesNotSinkIntoTopsoilButSinksIntoSand()
        {
            Assert.True(SoilForce.Bearing(SoilForce.Topsoil, 0.02, 1.2, 0.6) > SoilForce.BucketForce);
            Assert.True(SoilForce.Bearing(SoilForce.Sand, 0.02, 1.2, 0.15) < 40);
            Assert.True(SoilForce.Bearing(SoilForce.Topsoil, 0.02, 1.2, 0.6) > 20 * SoilForce.Cut(SoilForce.Topsoil, 0.02, 1.2));
        }
    }
}

using System;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class FireAnchorMathTests
    {
        private static readonly (int, int)[] None = Array.Empty<(int, int)>();

        [Fact]
        public void OneHouseTakesOneSpot()
        {
            var spots = FireAnchorMath.Plan(None, new[] { (100, 100), (108, 96), (90, 110) });
            Assert.Equal(new[] { (100, 100) }, spots);
        }

        [Fact]
        public void AHeldSpotStaysPutWhileFireIsNearIt()
        {
            var spots = FireAnchorMath.Plan(new[] { (100, 100) }, new[] { (120, 100) });
            Assert.Equal(new[] { (100, 100) }, spots);
        }

        [Fact]
        public void FireMovingOnIsFollowedAndWhatIsOutIsLetGo()
        {
            Assert.Equal(new[] { (100, 100), (140, 100) }, FireAnchorMath.Plan(new[] { (100, 100) }, new[] { (110, 100), (140, 100) }));
            Assert.Equal(new[] { (140, 100) }, FireAnchorMath.Plan(new[] { (100, 100) }, new[] { (140, 100) }));
            Assert.Empty(FireAnchorMath.Plan(new[] { (100, 100) }, None));
        }

        [Fact]
        public void OnlySoManyAreHeld()
        {
            var fires = new[] { (0, 0), (100, 0), (200, 0), (300, 0), (400, 0), (500, 0) };
            Assert.Equal(FireAnchorMath.Most, FireAnchorMath.Plan(None, fires).Count);
        }
    }
}

using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class AreaFootprintTests
    {
        private static bool Fit(double[] x, double[] z, double cx, double cz, double heading, double length, bool lanes)
        {
            return SiteMath.FootprintInside((px, pz) => SurveyPolygon.Inside(x, z, px, pz), x, z, cx, cz, heading, length, 9, lanes);
        }

        private static readonly double[] BigX = { 0, 1000, 1000, 0 };
        private static readonly double[] BigZ = { 0, 0, 1000, 1000 };

        [Fact]
        public void AStripWithItsLanesFitsInALargeBox()
        {
            Assert.True(Fit(BigX, BigZ, 500, 500, 0, 300, true));
        }

        [Fact]
        public void TheLanesDoNotFitWhereTheStripDoes()
        {
            // a 600 m long box: a 200 m strip fits, but 250 m lanes at both ends need 700 m
            double[] x = { 0, 100, 100, 0 }, z = { 0, 0, 600, 600 };
            Assert.True(Fit(x, z, 50, 300, 0, 200, false));
            Assert.False(Fit(x, z, 50, 300, 0, 200, true));
        }

        [Fact]
        public void AStripPastTheEdgeIsRefused()
        {
            Assert.False(Fit(BigX, BigZ, 500, 100, 0, 300, false));
        }

        [Fact]
        public void ANotchPokingIntoTheFootprintRefusesIt()
        {
            // a U shape: the notch (x 40 to 60, z 0 to 150) lies across a strip along x at z 100
            double[] x = { 0, 40, 40, 60, 60, 100, 100, 0 };
            double[] z = { 0, 0, 150, 150, 0, 0, 200, 200 };
            Assert.False(Fit(x, z, 50, 100, 90, 80, false));
            Assert.True(Fit(x, z, 50, 180, 90, 80, false));
        }
    }
}

using System;
using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class RoundedPathTests
    {
        // two lanes 112 m apart: north 300 m, across, back south
        private static readonly ISurveyArea Square = new LanePath(new List<LaneLine>
        {
            new LaneLine { X0 = 0, Z0 = 0, X1 = 0, Z1 = 300 },
            new LaneLine { X0 = 112, Z0 = 0, X1 = 112, Z1 = 300 },
        });

        [Fact]
        public void StraightsAndEndsAreLeftAlone()
        {
            var p = new RoundedPath(Square);
            double x, z;
            p.PathPoint(150, out x, out z);
            Assert.Equal(0.0, x, 3);
            Assert.Equal(150.0, z, 3);
            p.PathPoint(0, out x, out z);
            Assert.Equal(0.0, z, 3);
        }

        [Fact]
        public void NoTurnIsTighterThanTheGyrocopterCanFly()
        {
            var p = new RoundedPath(Square);
            double px = 0, pz = 0, heading = 0, run = 0;
            for (var a = 200.0; a <= 510.0; a += 5.0)
            {
                double x, z;
                p.PathPoint(a, out x, out z);
                if (a > 200.0)
                {
                    var h = Math.Atan2(x - px, z - pz);
                    var d = Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
                    if (a > 205.0)
                    {
                        var turn = Math.Abs(Math.IEEERemainder(h - heading, 2 * Math.PI));
                        Assert.True(turn < 1e-6 || (d + run) / 2 / turn > 27.0, "radius " + ((d + run) / 2 / turn) + " at " + a);
                    }

                    heading = h;
                    run = d;
                }

                px = x;
                pz = z;
            }
        }
    }
}

using System.Linq;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class LayoutMathTests
    {
        [Fact]
        public void HeadingAndLengthComeFromTheTwoPoints()
        {
            float h, l;
            LayoutMath.Geometry(0f, 0f, 0f, 80f, out h, out l);        // north along +Z
            Assert.Equal(0f, h, 3);
            Assert.Equal(80f, l, 3);
            LayoutMath.Geometry(10f, 10f, 10f - 50f, 10f, out h, out l); // west
            Assert.Equal(270f, h, 3);
            Assert.Equal(50f, l, 3);
            LayoutMath.Geometry(0f, 0f, 30f, 30f, out h, out l);
            Assert.Equal(45f, h, 3);
        }

        [Fact]
        public void TheLengthLimitsAreSaidInMetres()
        {
            Assert.Null(LayoutMath.LengthProblem(80f));
            Assert.Null(LayoutMath.LengthProblem(30f));
            Assert.Null(LayoutMath.LengthProblem(1000f));
            Assert.Equal("short by 6 m", LayoutMath.LengthProblem(24f));
            Assert.Equal("over by 11 m", LayoutMath.LengthProblem(1010.5f));
        }

        [Fact]
        public void TheSiteIsEightByEightCellsAroundTheStripAndItsFalloff()
        {
            var cells = LayoutMath.SiteCells(100.5f, 200.5f, 100.5f, 280.5f, 9f);
            Assert.Equal(cells.Count, cells.Distinct().Count());
            // 80 m + 2 x 43 m long, 9 m + 2 x 43 m wide (rounded corners): about 21 x 12 cells
            Assert.InRange(cells.Count, 200, 300);
            Assert.Contains(LayoutMath.Key(100 >> 3, 240 >> 3), cells);                // the middle of the strip
            Assert.DoesNotContain(LayoutMath.Key(100 >> 3, (200 - 60) >> 3), cells);  // well before the start
        }

        [Fact]
        public void NegativeCoordinatesFallInTheSameCellsAsTheSurveyUses()
        {
            Assert.Equal(-1, -1 >> 3);
            Assert.Equal(-1, LayoutMath.CellOf(-0.5f));
            Assert.Equal(-2, LayoutMath.CellOf(-8.5f));
            Assert.Equal(12, LayoutMath.CellOf(100.5f));
        }

        [Fact]
        public void TheFractionCountsTheCellsRead()
        {
            var cells = LayoutMath.SiteCells(0.5f, 0.5f, 0.5f, 80.5f, 9f);
            var half = cells.Take(cells.Count / 2).ToList();
            Assert.Equal(0f, LayoutMath.Fraction(cells, k => false));
            Assert.Equal(1f, LayoutMath.Fraction(cells, k => true));
            Assert.Equal(0.5f, LayoutMath.Fraction(cells, k => half.Contains(k)), 1);
            Assert.Equal(0f, LayoutMath.Fraction(new long[0], k => true));
        }

        [Fact]
        public void TheSpotsRunFromEndToEndAboutTwentyMetresApart()
        {
            var spots = LayoutMath.Spots(0.5f, 0.5f, 0.5f, 198.5f);
            Assert.Equal(11, spots.Count);
            Assert.Equal(0.5f, spots[0][1], 3);
            Assert.Equal(198.5f, spots[spots.Count - 1][1], 3);
            for (var i = 1; i < spots.Count; i++)
            {
                Assert.InRange(spots[i][1] - spots[i - 1][1], 15f, 20.01f);
            }

            Assert.Equal(3, LayoutMath.Spots(0f, 0f, 30f, 0f).Count);
        }

        [Fact]
        public void TheSpotsTogetherReadEveryCellOfTheSite()
        {
            foreach (var heading in new[] { 0f, 33f, 90f, 217f })
            {
                var r = heading * 3.14159265 / 180.0;
                float x1 = 500f + (float)System.Math.Sin(r) * 198f, z1 = -300f + (float)System.Math.Cos(r) * 198f;
                var cells = LayoutMath.SiteCells(500.5f, -299.5f, x1, z1, 9f);
                var read = new System.Collections.Generic.HashSet<long>();
                foreach (var s in LayoutMath.Spots(500.5f, -299.5f, x1, z1))
                {
                    foreach (var k in LayoutMath.CellsWithin(cells, s[0], s[1], LayoutMath.ReadRadius))
                    {
                        read.Add(k);
                    }
                }

                Assert.Equal(cells.Count, read.Count);
            }
        }

        [Fact]
        public void TheStakesStandOnTheTwoEdgesAbeamASpot()
        {
            var st = LayoutMath.Stakes(0f, 0f, 0f, 80f, 9f, 0f, 40f);        // heading north: right is +X
            Assert.Equal(-4.5f, st[0], 3);
            Assert.Equal(40f, st[1], 3);
            Assert.Equal(4.5f, st[2], 3);
            Assert.Equal(40f, st[3], 3);
        }
    }
}

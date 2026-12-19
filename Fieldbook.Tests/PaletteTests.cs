using FieldbookCore;
using Xunit;

namespace Fieldbook.Tests
{
    public class PaletteTests
    {
        [Fact]
        public void OffReturnsTheCallersLiteral()
        {
            Palette.Mode = 0;
            Assert.Equal("200,20,20,255", Palette.Rgba(Tone.Bad, "200,20,20,255"));
            Assert.Equal("C0392B", Palette.Tag(Tone.Bad, "C0392B"));
            Assert.Equal("●", Palette.Mark(Tone.Good, "●"));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void PaletteDiffersInLightnessAndReadsOnBlack(int mode)
        {
            // Pairs differ by at least 1.3:1 (so they split in greyscale too, with the marks as the main cue); each is 4.5:1 on a near-black screen.
            for (var a = 0; a < 3; a++)
            {
                var la = Palette.Luminance(Palette.Rgb((Tone)a, mode));
                Assert.True((la + 0.05) / 0.05 >= 4.5, "tone " + a + " too dark on black");
                for (var b = a + 1; b < 3; b++)
                {
                    var lb = Palette.Luminance(Palette.Rgb((Tone)b, mode));
                    var ratio = (System.Math.Max(la, lb) + 0.05) / (System.Math.Min(la, lb) + 0.05);
                    Assert.True(ratio >= 1.3, "tones " + a + " and " + b + " ratio " + ratio);
                }
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void AppAccentsAreDistinctAndOffIsNull(int mode)
        {
            Palette.Mode = 0;
            Assert.Null(Palette.App(3));
            Palette.Mode = mode;
            for (var a = 0; a < Palette.AppSlots; a++)
            {
                for (var b = a + 1; b < Palette.AppSlots; b++)
                {
                    var x = Palette.App(a);
                    var y = Palette.App(b);
                    var d = System.Math.Sqrt(System.Math.Pow(x[0] - y[0], 2) + System.Math.Pow(x[1] - y[1], 2) + System.Math.Pow(x[2] - y[2], 2));
                    Assert.True(d >= 60, "apps " + a + " and " + b + " are " + d + " apart");
                }
            }

            Palette.Mode = 0;
        }

        [Fact]
        public void RouteColoursAreDistinctAndOffIsNull()
        {
            Palette.Mode = 0;
            Assert.Null(Palette.Route(2));
            try
            {
                for (var mode = 1; mode <= 2; mode++)
                {
                    Palette.Mode = mode;
                    for (var a = 0; a < Palette.RouteSlots; a++)
                    {
                        for (var b = a + 1; b < Palette.RouteSlots; b++)
                        {
                            Assert.NotEqual(string.Join(",", Palette.Route(a)), string.Join(",", Palette.Route(b)));
                        }
                    }

                    Assert.Equal(Palette.Route(1), Palette.Route(1 + Palette.RouteSlots));
                }
            }
            finally
            {
                Palette.Mode = 0;
            }
        }

        [Fact]
        public void OreAndHazardColoursAreDistinct()
        {
            try
            {
                for (var mode = 1; mode <= 2; mode++)
                {
                    Palette.Mode = mode;
                    for (var a = 0; a < 6; a++)
                    {
                        for (var b = a + 1; b < 6; b++)
                        {
                            Assert.NotEqual(string.Join(",", Palette.Ore(a)), string.Join(",", Palette.Ore(b)));
                        }
                    }

                    // a hazard must not share a colour with any ore (the side view shows both)
                    for (var h = 0; h < 4; h++)
                    {
                        for (var o = 0; o < 6; o++)
                        {
                            if (!(h == 3 && o == 0))
                            {
                                Assert.NotEqual(string.Join(",", Palette.Hazard(h)), string.Join(",", Palette.Ore(o)));
                            }
                        }
                    }
                }

                Palette.Mode = 0;
                Assert.Null(Palette.Ore(1));
                Assert.Null(Palette.Hazard(1));
            }
            finally
            {
                Palette.Mode = 0;
            }
        }

        [Fact]
        public void PaletteOnGivesMarksAndHex()
        {
            Palette.Mode = 1;
            try
            {
                Assert.Equal("x", Palette.Mark(Tone.Bad, "●"));
                Assert.Equal("3C8CDC", Palette.Tag(Tone.Good, "6FAE6A"));
                Assert.Equal("255,122,26,255", Palette.Rgba(Tone.Bad, "1,2,3,255"));
            }
            finally
            {
                Palette.Mode = 0;
            }
        }

        [Fact]
        public void LedFollowsThePaletteAndAddsTheMark()
        {
            Palette.Mode = 0;
            Assert.Equal("120,116,106,255", Led.Rgba(0));
            Assert.Equal("60,230,140,255", Led.Rgba(1));
            Assert.Equal("", Led.Mark(3));
            Assert.Contains("\u25CF", Led.Text(2));
            Palette.Mode = 1;
            Assert.Equal(Palette.Rgba(Tone.Bad, ""), Led.Rgba(3));
            Assert.Equal("+", Led.Mark(1));
            Assert.Equal("x", Led.Mark(3));
            Assert.Equal("", Led.Mark(0));
            Assert.Contains("[b]!", Led.Text(2));
            Assert.Contains("\u25CF", Led.Text(0));
            Assert.Equal(Led.Rgba(3), Led.Rgba(99));
            Palette.Mode = 0;
        }
    }
}

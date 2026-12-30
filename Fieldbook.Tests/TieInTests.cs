using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class TieInTests
    {
        // a face at (100, 200) whose way out is +x, floor 60, 3 wide, 10 m of pad
        private static TieIn Tie(bool atEnd = true) => new TieIn { FaceX = 100, FaceZ = 200, OutX = 1, OutZ = 0, Floor = 60, HalfWidth = 1, Length = 10, AtEnd = atEnd };

        [Fact]
        public void TheTunnelsSideOfTheFaceIsNotTheRoads()
        {
            Assert.True(Tie().Inside(100, 200));
            Assert.True(Tie().Inside(95, 205));
            Assert.False(Tie().Inside(101, 200));
            Assert.True(Tie().Near(101, 200));
            Assert.False(Tie().Near(111, 200));
        }

        [Fact]
        public void ThePadIsLevelAndTheBanksOnlyCut()
        {
            float h;
            bool paved;
            Assert.True(Tie().Target(101, 201, 55f, out h, out paved));
            Assert.Equal(60f, h);
            Assert.True(paved);
            Assert.True(Tie().Target(101, 204, 70f, out h, out paved)); // 3 columns beyond the floor: a bank 3 high
            Assert.Equal(63f, h);
            Assert.False(paved);
            Assert.False(Tie().Target(101, 204, 61f, out h, out paved)); // ground already below the bank
            Assert.False(Tie().Target(100, 200, 70f, out h, out paved));
        }

        [Fact]
        public void TiesSurviveTheirText()
        {
            var back = TieIn.Parse(TieIn.Encode(new[] { Tie(), Tie(false) }));
            Assert.Equal(2, back.Count);
            Assert.Equal(TieIn.Encode(new[] { Tie(), Tie(false) }), TieIn.Encode(back));
            Assert.Empty(TieIn.Parse(""));
        }

        [Fact]
        public void TheRoadEndsLevelAtTheFloorWithinTheGrade()
        {
            var design = new double[20];
            for (var i = 0; i < design.Length; i++)
            {
                design[i] = 62;
            }

            Assert.True(TieIn.Pin(design, 4, new[] { Tie() }, 0.125));
            for (var i = 16; i < 20; i++) // the last 10 m and a bit
            {
                Assert.Equal(60, design[i]);
            }

            for (var i = 1; i < design.Length; i++)
            {
                Assert.True(System.Math.Abs(design[i] - design[i - 1]) <= 0.5 + 1e-9);
            }

            Assert.Equal(62, design[0]);
        }

        [Fact]
        public void TooShortARoadIsRefused()
        {
            var low = Tie(false);
            var high = Tie();
            high.Floor = 80;
            var design = new double[10];
            Assert.False(TieIn.Pin(design, 4, new[] { low, high }, 0.125));
            Assert.Equal(0, design[9]);
        }

        [Fact]
        public void ALegKeepsItsTunnelBuild()
        {
            var chain = PlanChain.FromTwoPoints(new ChainPoint(0, 60, 0), true, new ChainPoint(100, 60, 0), ChainLeg.Tunnel, 0f, "draft", "", "");
            chain.Legs[0].Build = new TunnelSpec { Size = 3, Lining = 2, Frame = 1, Support = 6, Torch = 12 }.ToString();
            var lines = chain.ToLines("A-P01").ConvertAll(l => l.Split('\t'));
            var back = PlanChain.FromLines(lines);
            TunnelSpec spec;
            Assert.True(TunnelSpec.TryParse(back.Legs[0].Build, out spec));
            Assert.Equal(3, spec.Size);
            Assert.Equal(2, spec.Lining);
        }
    }
}

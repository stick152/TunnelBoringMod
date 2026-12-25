using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class WorksiteMathTests
    {
        [Theory]
        [InlineData(80f, 1)]
        [InlineData(100f, 1)]
        [InlineData(113f, 2)]
        [InlineData(160f, 2)]
        [InlineData(230f, 3)]
        [InlineData(10f, 1)]
        public void SplitCountIsNearestWholeNumberOfTargets(float total, int count)
        {
            Assert.Equal(count, WorksiteMath.Split(0f, total, 75f).Count);
        }

        [Fact]
        public void SlicesAreContiguousAndCoverTheRange()
        {
            var s = WorksiteMath.Split(-3f, 227f, 75f);
            Assert.Equal(-3f, s[0].Along0);
            Assert.Equal(227f, s[s.Count - 1].Along1, 3);
            for (var i = 1; i < s.Count; i++)
            {
                Assert.Equal(s[i - 1].Along1, s[i].Along0, 3);
            }
        }

        [Fact]
        public void SliceAtPutsABoundaryInTheLaterSliceAndTheEndInTheLast()
        {
            var s = WorksiteMath.Split(0f, 150f, 75f);
            Assert.Equal(0, WorksiteMath.SliceAt(s, 0f));
            Assert.Equal(0, WorksiteMath.SliceAt(s, 74.9f));
            Assert.Equal(1, WorksiteMath.SliceAt(s, 75f));
            Assert.Equal(1, WorksiteMath.SliceAt(s, 150f));
            Assert.Equal(-1, WorksiteMath.SliceAt(s, 150.1f));
            Assert.Equal(-1, WorksiteMath.SliceAt(s, -0.1f));
        }

        [Fact]
        public void InsideChecksAlongAndAcross()
        {
            var s = WorksiteMath.Split(0f, 100f, 75f)[0];
            Assert.True(WorksiteMath.Inside(s, 7.5f, 50f, -7.5f));
            Assert.False(WorksiteMath.Inside(s, 7.5f, 50f, 7.6f));
            Assert.False(WorksiteMath.Inside(s, 7.5f, 100f, 0f));
        }

        [Fact]
        public void ClearIsDoneOnlyWhenReadInFullAndEmpty()
        {
            Assert.True(WorksiteMath.ClearDone(0, true));
            Assert.False(WorksiteMath.ClearDone(0, false));
            Assert.False(WorksiteMath.ClearDone(3, true));
        }

        [Fact]
        public void StagesRunInOrder()
        {
            // clear, obstacles, level, shoulder, surface, rails
            Assert.Equal(WorksiteMath.Stage.Clear, WorksiteMath.StageOf(false, false, false, false, false));
            Assert.Equal(WorksiteMath.Stage.Clear, WorksiteMath.StageOf(false, true, true, true, true));
            Assert.Equal(WorksiteMath.Stage.Obstacles, WorksiteMath.StageOf(true, false, false, false, false));
            Assert.Equal(WorksiteMath.Stage.Level, WorksiteMath.StageOf(true, true, false, false, false));
            Assert.Equal(WorksiteMath.Stage.Shoulder, WorksiteMath.StageOf(true, true, true, false, false));
            Assert.Equal(WorksiteMath.Stage.Surface, WorksiteMath.StageOf(true, true, true, true, false));
            Assert.Equal(WorksiteMath.Stage.Done, WorksiteMath.StageOf(true, true, true, true, true));
            Assert.Equal(WorksiteMath.Stage.Rails, WorksiteMath.StageOf(true, true, true, true, true, false));
            Assert.Equal(WorksiteMath.Stage.Surface, WorksiteMath.StageOf(true, true, true, true, false, false));
        }

        [Fact]
        public void MixRoundsUp()
        {
            Assert.Equal(0, WorksiteMath.MixFor(0, 4));
            Assert.Equal(1, WorksiteMath.MixFor(1, 4));
            Assert.Equal(1, WorksiteMath.MixFor(4, 4));
            Assert.Equal(2, WorksiteMath.MixFor(5, 4));
            Assert.Equal(0, WorksiteMath.MixFor(10, 0));
        }

        [Fact]
        public void RateGrowsWithTier()
        {
            Assert.Equal(4f, WorksiteMath.ColumnsPerSecond(1, 4f, 1.5f));
            Assert.Equal(11.5f, WorksiteMath.ColumnsPerSecond(6, 4f, 1.5f));
            Assert.Equal(4f, WorksiteMath.ColumnsPerSecond(0, 4f, 1.5f));
        }

        [Fact]
        public void SplitLegsNeverRunsRoundABend()
        {
            var slices = WorksiteMath.SplitLegs(new[] { 160f, 30f, 230f }, 75f);
            Assert.Equal(6, slices.Count);   // 2 + 1 + 3
            Assert.Equal(0, slices[0].Leg);
            Assert.Equal(1, slices[2].Leg);
            Assert.Equal(160f, slices[1].Chain1);
            Assert.Equal(160f, slices[2].Chain0);
            Assert.Equal(190f, slices[2].Chain1);
            Assert.Equal(420f, slices[5].Chain1, 3);
            for (var i = 0; i < slices.Count; i++)
            {
                Assert.Equal(i, slices[i].Index);
            }
        }

        [Fact]
        public void APortalBoxIsCentredOnThePortalAlongTheTunnel()
        {
            float x0, z0, x1, z1;
            WorksiteMath.PortalBox(100f, 50f, 100f, 250f, out x0, out z0, out x1, out z1);
            Assert.Equal(100f, x0, 3);
            Assert.Equal(38f, z0, 3);
            Assert.Equal(100f, x1, 3);
            Assert.Equal(62f, z1, 3);
        }
    }
}

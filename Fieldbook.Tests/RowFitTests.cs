using FieldbookCore;
using Xunit;

namespace Fieldbook.Tests
{
    public class RowFitTests
    {
        [Fact]
        public void NotEnlargedKeepsTheBaseRows()
        {
            Assert.Equal(7, RowFit.Rows(7, 16, 62, 0, 0, 40));
            Assert.Equal(7, RowFit.Rows(7, 16, 62, -30, 0, 40));
        }

        [Fact]
        public void OneRowPerPitchOfGrowth()
        {
            Assert.Equal(7, RowFit.Rows(7, 16, 62, 61, 0, 40));
            Assert.Equal(8, RowFit.Rows(7, 16, 62, 62, 0, 40));
            Assert.Equal(10, RowFit.Rows(7, 16, 62, 200, 0, 40));
        }

        [Fact]
        public void NeverMoreThanTheCapOrTheItems()
        {
            Assert.Equal(16, RowFit.Rows(7, 16, 62, 5000, 0, 40));
            Assert.Equal(9, RowFit.Rows(7, 16, 62, 5000, 0, 9));
        }

        [Fact]
        public void NeverFewerThanTheBaseEvenWithFewItems()
        {
            Assert.Equal(7, RowFit.Rows(7, 16, 62, 5000, 0, 2));
            Assert.Equal(7, RowFit.Rows(7, 16, 62, 5000, 0, 0));
        }

        [Fact]
        public void BiasCountsBeforeDividing()
        {
            Assert.Equal(6, RowFit.Rows(6, 14, 26, 7, 0, 99));
            Assert.Equal(7, RowFit.Rows(6, 14, 26, 0, 26, 99));
            Assert.Equal(7, RowFit.Rows(6, 14, 26, 8, 18, 99));
        }

        [Fact]
        public void BadPitchIsIgnored()
        {
            Assert.Equal(5, RowFit.Rows(5, 16, 0, 400, 0, 99));
        }
    }
}

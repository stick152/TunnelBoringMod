using System.Collections.Generic;
using System.Linq;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class SurveyClipTests
    {
        [Fact]
        public void AnAreaPastTheEdgeIsCutAtTheEdge()
        {
            // a 3400 m box from x 2400 to 5800 in a world that ends at 5120
            List<double> x, z;
            SurveyClip.ToBox(new[] { 2400.0, 5800.0, 5800.0, 2400.0 }, new[] { 0.0, 0.0, 3400.0, 3400.0 }, -5120, -5120, 5120, 5120, out x, out z);
            Assert.Equal(4, x.Count);
            Assert.Equal(5120.0, x.Max());
            Assert.Equal(2400.0, x.Min());
            Assert.Equal(3400.0, z.Max());
        }

        [Fact]
        public void AnAreaInsideIsUntouchedAndOneWhollyOutsideIsNothing()
        {
            List<double> x, z;
            SurveyClip.ToBox(new[] { 0.0, 100.0, 100.0 }, new[] { 0.0, 0.0, 100.0 }, -5120, -5120, 5120, 5120, out x, out z);
            Assert.Equal(3, x.Count);
            SurveyClip.ToBox(new[] { 6000.0, 7000.0, 7000.0, 6000.0 }, new[] { 0.0, 0.0, 100.0, 100.0 }, -5120, -5120, 5120, 5120, out x, out z);
            Assert.True(x.Count < 3);
        }

        [Fact]
        public void OnlyChunksWhollyInTheWorldAreRead()
        {
            Assert.True(SurveyClip.ChunkInside(319, 0, -5120, -5120, 5120, 5120));   // 5104..5120
            Assert.False(SurveyClip.ChunkInside(320, 0, -5120, -5120, 5120, 5120));
            Assert.True(SurveyClip.ChunkInside(-320, -320, -5120, -5120, 5120, 5120));
            Assert.False(SurveyClip.ChunkInside(-321, 0, -5120, -5120, 5120, 5120));
        }
    }
}

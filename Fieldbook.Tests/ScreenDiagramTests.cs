using Fieldbook;
using Xunit;

namespace Fieldbook.Tests
{
    public class ScreenDiagramTests
    {
        [Fact]
        public void SnapPutsTheBarOnTheDesktopBottomLikeTheFactoryLayout()
        {
            int x, y, w;
            ScreenDiagram.SnapBarToBottom(SettingDefaults.DeskX, SettingDefaults.DeskY, SettingDefaults.DeskW, SettingDefaults.DeskH, SettingDefaults.BarH, out x, out y, out w);
            Assert.Equal(SettingDefaults.BarX, x);
            Assert.Equal(SettingDefaults.BarY, y);
            Assert.Equal(SettingDefaults.BarW, w);
        }

        [Fact]
        public void FitKeepsEverythingInsideAndTheSameScale()
        {
            var boxes = new[] { new ScreenDiagram.Box(-26, 20, 774, 658), new ScreenDiagram.Box(-24, 12, 771, 660), new ScreenDiagram.Box(-24, -619, 771, 29) };
            var r = ScreenDiagram.Fit(490, 140, boxes);
            foreach (var b in r)
            {
                Assert.InRange(b.X, 0, 490);
                Assert.InRange(b.Y, 0, 140);
                Assert.True(b.X + b.W <= 490 && b.Y + b.H <= 140, "inside the picture");
            }

            // height is the limit here (658 units into 132 px), so the desktop is about 660 * 132/670 tall
            Assert.InRange(r[1].H, 125, 135);
            Assert.True(r[2].Y > r[1].Y); // the bar is below the desktop's top
        }

        [Fact]
        public void ABoxFarOutsideStillFitsAndNothingVanishes()
        {
            var boxes = new[] { new ScreenDiagram.Box(0, 0, 720, 606), new ScreenDiagram.Box(200, 200, 1000, 12) };
            var r = ScreenDiagram.Fit(490, 140, boxes);
            Assert.All(r, b => Assert.True(b.W >= 1 && b.H >= 1));
            Assert.True(r[1].X + r[1].W <= 490);
        }
    }
}

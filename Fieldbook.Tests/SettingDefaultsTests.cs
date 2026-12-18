using System.Collections.Generic;
using Fieldbook;
using Xunit;

namespace Fieldbook.Tests
{
    public class SettingDefaultsTests
    {
        [Fact]
        public void KeysAreUnique()
        {
            var seen = new HashSet<string>();
            foreach (var d in SettingDefaults.All)
            {
                Assert.True(seen.Add(d.Key), "duplicate key " + d.Key);
            }
        }

        [Fact]
        public void EveryDefaultIsInsideItsRange()
        {
            foreach (var d in SettingDefaults.All)
            {
                Assert.True(d.Min < d.Max, d.Key);
                Assert.InRange(d.Value, d.Min, d.Max);
            }
        }

        [Fact]
        public void EveryPageHasSettingsAndAllIsTheirUnion()
        {
            var total = 0;
            for (var p = 0; p < SettingDefaults.Pages; p++)
            {
                var on = SettingDefaults.On(p);
                if (p == SettingDefaults.PageSafety)
                {
                    Assert.Empty(on); // folded into Desktop: its settings are on PageDesktop now
                    continue;
                }

                Assert.NotEmpty(on);
                total += on.Count;
                foreach (var d in on)
                {
                    Assert.Equal(p, d.Page);
                }
            }

            Assert.Equal(SettingDefaults.All.Length, total);
            Assert.Equal(total, SettingDefaults.On(-1).Count);
            Assert.All(SettingDefaults.All, d => Assert.InRange(d.Page, 0, SettingDefaults.Pages - 1));
        }

        [Fact]
        public void HeldPageSplitsIntoSevenOpenAndSevenClosedSettings()
        {
            var held = SettingDefaults.On(SettingDefaults.PageHeld);
            Assert.Equal(7, held.FindAll(d => d.Key.StartsWith("op")).Count);
            Assert.Equal(7, held.FindAll(d => d.Key.StartsWith("cl")).Count);
            Assert.Equal(14, held.Count);
        }

        [Fact]
        public void AttackDefaultIsAlertOnly()
        {
            Assert.Equal((int)AttackMode.Alert, SettingDefaults.Attack);
        }

        [Fact]
        public void TaskbarStartsFlushWithTheDesktopBottom()
        {
            Assert.Equal(SettingDefaults.DeskX, SettingDefaults.BarX);
            Assert.Equal(SettingDefaults.DeskW, SettingDefaults.BarW);
            Assert.Equal(SettingDefaults.DeskY - SettingDefaults.DeskH, SettingDefaults.BarY - SettingDefaults.BarH);
        }
    }
}

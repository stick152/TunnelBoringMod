namespace Fieldbook
{
    /// <summary>
    /// Every System setting's factory value and range in one table, so the Settings app can reset a page or everything, and so the values the code starts with
    /// (<c>LaptopLayout</c>, <c>HeldLaptop</c>, <c>ShellSettings</c>, <c>LaptopDesktop</c>) are these constants and cannot drift from what Reset restores.
    /// No game types: unit-tested.
    /// </summary>
    internal static class SettingDefaults
    {
        public const int PageDesktop = 0, PageSafety = 1, PageScreen = 2, PageHeld = 3, Pages = 4;

        // Desktop (flags are 0 / 1)
        public const int Snap = 1, WinAlpha = 10, Confirm = 0, Grid = 0, WinSize = 1, TipTime = 2, ColourMode = 0;   // TipTime: 0 off, 1 to 3 = 3, 6, 10 seconds, 4 stays

        // Safety: AttackMode.Alert is 1; 100 = any damage
        public const int Attack = 1, AttackAt = 100;

        // Screen: desktop and taskbar rectangles, in laptop screen units. The bar is flush with the desktop: same left and width, bottom on the desktop's bottom edge (12 - 660 = -648).
        public const int DeskX = -24, DeskY = 12, DeskW = 771, DeskH = 660;
        public const int BarX = -24, BarY = -619, BarW = 771, BarH = 29;

        // Held laptop, open: shift right/up/forward in cm, pitch/turn/roll in degrees, size in per cent
        public const int OpX = 0, OpY = 0, OpZ = 0, OpPitch = -7, OpYaw = 0, OpRoll = 0, OpTrim = 100;

        // Held laptop, closed: from the hand in cm, turn in degrees, size in per cent
        public const int ClX = 0, ClY = 1, ClZ = 5, ClPitch = 0, ClYaw = 0, ClRoll = 12, ClScale = 60;

        public struct Def
        {
            public string Key;
            public int Page, Value, Min, Max;
        }

        private static Def D(string key, int page, int value, int min, int max)
        {
            return new Def { Key = key, Page = page, Value = value, Min = min, Max = max };
        }

        public static readonly Def[] All =
        {
            D("snap", PageDesktop, Snap, 0, 1),
            D("winAlpha", PageDesktop, WinAlpha, 2, 10),
            D("confirm", PageDesktop, Confirm, 0, 1),
            D("grid", PageDesktop, Grid, 0, 1),
            D("attack", PageDesktop, Attack, 0, 3),
            D("attackAt", PageDesktop, AttackAt, 10, 100),
            D("deskX", PageScreen, DeskX, -200, 200),
            D("deskY", PageScreen, DeskY, -200, 200),
            D("deskW", PageScreen, DeskW, 300, 1000),
            D("deskH", PageScreen, DeskH, 300, 1000),
            D("barX", PageScreen, BarX, -200, 200),
            D("barY", PageScreen, BarY, -1000, 0),
            D("barW", PageScreen, BarW, 300, 1000),
            D("barH", PageScreen, BarH, 12, 80),
            D("opX", PageHeld, OpX, -50, 50),
            D("opY", PageHeld, OpY, -50, 50),
            D("opZ", PageHeld, OpZ, -50, 100),
            D("opPitch", PageHeld, OpPitch, -90, 90),
            D("opYaw", PageHeld, OpYaw, -90, 90),
            D("opRoll", PageHeld, OpRoll, -90, 90),
            D("opTrim", PageHeld, OpTrim, 50, 200),
            D("clX", PageHeld, ClX, -50, 50),
            D("clY", PageHeld, ClY, -50, 50),
            D("clZ", PageHeld, ClZ, -50, 100),
            D("clPitch", PageHeld, ClPitch, -180, 180),
            D("clYaw", PageHeld, ClYaw, -180, 180),
            D("clRoll", PageHeld, ClRoll, -180, 180),
            D("clScale", PageHeld, ClScale, 10, 200),
            D("winSize", PageDesktop, WinSize, 0, 2),   // keep new rows at the end, so the reset buttons keep their numbers (btnRs28)
            D("tipTime", PageDesktop, TipTime, 0, 4),   // btnRs29
            D("colourMode", PageDesktop, ColourMode, 0, 2),   // btnRs30
        };

        /// <summary>The settings of one page (<paramref name="page"/> -1 = all of them), in table order.</summary>
        public static System.Collections.Generic.List<Def> On(int page)
        {
            var list = new System.Collections.Generic.List<Def>();
            foreach (var d in All)
            {
                if (page < 0 || d.Page == page)
                {
                    list.Add(d);
                }
            }

            return list;
        }
    }
}

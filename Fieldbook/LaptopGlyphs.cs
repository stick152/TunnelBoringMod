using System.Globalization;
using FieldbookCore;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>The drawn signal bars and battery in the taskbar tray: colours and fill amounts for the shapes in windows.xml (no sprites needed).</summary>
    internal static class LaptopGlyphs
    {
        private const string Dim = "70,76,96,255", White = "255,255,255,255", Grey = "128,128,128,255";
        private static string Amber { get { return Palette.Rgba(Tone.Warn, "255,176,48,255"); } }
        private static string Red { get { return Palette.Rgba(Tone.Bad, "255,80,80,255"); } }

        public static bool Answer(ref string value, string name)
        {
            switch (name)
            {
                case "tbmgxbatfill":
                    value = Mathf.Clamp01(LaptopPower.Level()).ToString("0.00", CultureInfo.InvariantCulture);
                    return true;
                case "tbmgxbatc":
                    value = BatteryColour();
                    return true;
                case "tbmgxbatpct":
                    var level = LaptopPower.Level();
                    value = level < 0f ? "NO BAT" : Mathf.CeilToInt(level * 100f) + "%";
                    return true;
            }

            int bar;
            if (name.StartsWith("tbmgxsig") && int.TryParse(name.Substring(8), out bar))
            {
                value = SignalColour(bar);
                return true;
            }

            return false;
        }

        private static string BatteryColour()
        {
            var level = LaptopPower.Level();
            return level < 0f || level <= LaptopPower.CriticalLevel ? Red : level <= LaptopPower.LowLevel ? Amber : White;
        }

        /// <summary>Bar i (0 to 3) is lit when the active device's link has more than i bars; no device leaves all dim, no link lights the first bar red.</summary>
        private static string SignalColour(int bar)
        {
            var bars = LaptopSignal.ActiveBars();
            if (bars < 0)
            {
                return Dim;
            }

            if (bars == 0)
            {
                return bar == 0 ? Red : Dim;
            }

            return bar < bars ? (bars == 1 ? Amber : White) : Dim;
        }
    }
}

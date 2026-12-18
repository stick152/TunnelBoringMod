using FieldbookCore;

namespace Fieldbook
{
    /// <summary>
    /// The shell's bindings (clock, calendar, start menu, taskbar), all from static state so they can be answered while the window XML is parsed (before any
    /// controller exists). Used by the top panel and by the desktop panel.
    /// </summary>
    internal static class LaptopBindings
    {
        private static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>The player's compass heading, eight points and degrees ("NE 047"); yaw 0 is north in the game.</summary>
        private static string Heading()
        {
            var me = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return "";
            }

            var yaw = me.AttachedToEntity != null ? me.AttachedToEntity.transform.eulerAngles.y : me.rotation.y; // seated, the player's own yaw stays where it was: the way the craft points is the heading
            var deg = (yaw % 360f + 360f) % 360f;
            return Points[(int)((deg + 22.5f) / 45f) % 8] + " " + ((int)deg).ToString("000");
        }

        public static bool Answer(ref string value, string bindingName)
        {
            if (bindingName.StartsWith("tbmgx"))
            {
                return LaptopGlyphs.Answer(ref value, bindingName);
            }

            if (bindingName.StartsWith("tbmtray") || bindingName.StartsWith("tbmfly") || bindingName.StartsWith("tbmbell"))
            {
                return LaptopTray.Answer(ref value, bindingName);
            }

            switch (bindingName)
            {
                case "tbmclock":
                    value = LaptopCalendar.ClockText();
                    return true;
                case "tbmclockt":
                    value = LaptopCalendar.ClockTime();
                    return true;
                case "tbmclockd":
                    value = LaptopCalendar.ClockDay();
                    return true;
                case "tbmhead":
                    value = Heading();
                    return true;
                case "tbmsig":
                    value = LaptopSignal.TrayText();
                    return true;
                case "tbmbat":
                    value = LaptopPower.TrayText();
                    return true;
                case "tbmofftext":
                    value = LaptopPower.OffText();
                    return true;
                case "tbmon":
                    value = LaptopDesktop.Off ? "false" : "true";
                    return true;
                case "tbmgrid":
                    value = LaptopLayout.Grid && !LaptopDesktop.Off ? "true" : "false";
                    return true;
                case "tbmoff":
                    value = LaptopDesktop.Off ? "true" : "false";
                    return true;
                case "tbmcal":
                    value = LaptopWindows.CalendarOpen ? "true" : "false";
                    return true;
                case "tbmcaltext":
                    value = LaptopCalendar.CalendarText();
                    return true;
                case "tbmmenu":
                    value = LaptopDesktop.StartOpen ? "true" : "false";
                    return true;
                case "tbmpwr":
                    value = LaptopDesktop.StartOpen && LaptopDesktop.PowerOpen ? "true" : "false";
                    return true;
                case "tbmpwrdev":
                    value = GamePrefs.GetBool(EnumGamePrefs.DebugMenuEnabled) ? "true" : "false"; // dev mode, the same test as the terminal map's teleport item
                    return true;
                case "tbmctx":
                    value = LaptopDesktop.CtxKind != 0 ? "true" : "false";
                    return true;
            }

            int cell;
            if (bindingName.Length > 6 && bindingName.StartsWith("tbmcd") && int.TryParse(bindingName.Substring(6), out cell))
            {
                value = LaptopCalendar.CalendarCell(bindingName[5], cell);
                return true;
            }

            var cut = bindingName.Length;
            while (cut > 0 && bindingName[cut - 1] >= '0' && bindingName[cut - 1] <= '9')
            {
                cut--;
            }

            int n;
            if (cut > 3 && cut < bindingName.Length && int.TryParse(bindingName.Substring(cut), out n))
            {
                var kind = bindingName.Substring(0, cut);
                var known = n < Laptop.Count;
                var bar = n < LaptopWindows.Count && FbSoftware.Has(Laptop.All[n]); // a taskbar button for an app this laptop lacks stays away
                switch (kind)
                {
                    case "tbmicon":
                        value = known && FbSoftware.Has(Laptop.All[n]) ? Laptop.All[n].Icon : "";
                        return true;
                    case "tbmcap":
                        value = known && FbSoftware.Has(Laptop.All[n]) ? Laptop.All[n].Caption : "";
                        return true;
                    case "tbmbar":
                        value = bar && (LaptopWindows.Open[n] || LaptopDesktop.Pinned[n]) ? "true" : "false";
                        return true;
                    case "tbmdim":
                        value = bar && !LaptopWindows.Open[n] && LaptopDesktop.Pinned[n] ? "true" : "false";
                        return true;
                    case "tbmtint": // the underline of an open app is in the app's own colour, the one of its title bar's stripe
                        var acc = known ? Laptop.All[n].AccentNow() : null;
                        value = acc != null && acc.Length >= 3 ? acc[0] + "," + acc[1] + "," + acc[2] + ",255" : "214,160,40,255";
                        return true;
                    case "tbmlit":
                        value = bar && LaptopWindows.Open[n] && LaptopWindows.TopVisible() == n ? "true" : "false";
                        return true;
                }
            }

            return false;
        }
    }
}

using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>
    /// The shell's bindings (clock, calendar, start menu, taskbar), all from static state so they can be answered while the window XML is parsed (before any
    /// controller exists). Used by the top panel and by the desktop panel.
    /// </summary>
    internal static class LaptopBindings
    {
        public static bool Answer(ref string value, string bindingName)
        {
            switch (bindingName)
            {
                case "tbmclock":
                    value = LaptopCalendar.ClockText();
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

            if (bindingName.Length > 4 && bindingName[bindingName.Length - 1] >= '0' && bindingName[bindingName.Length - 1] <= '7')
            {
                var n = bindingName[bindingName.Length - 1] - '0';
                var kind = bindingName.Substring(0, bindingName.Length - 1);
                switch (kind)
                {
                    case "tbmwin":
                        value = LaptopWindows.Open[n] && !LaptopWindows.Min[n] ? "true" : "false";
                        return true;
                    case "tbmbar":
                        value = LaptopWindows.Open[n] || LaptopDesktop.Pinned[n] ? "true" : "false";
                        return true;
                    case "tbmdim":
                        value = !LaptopWindows.Open[n] && LaptopDesktop.Pinned[n] ? "true" : "false";
                        return true;
                    case "tbmlit":
                        value = LaptopWindows.Open[n] && LaptopWindows.TopVisible() == n ? "true" : "false";
                        return true;
                    case "tbmpage":
                        value = LaptopWindows.Open[n] && !LaptopWindows.Settings[n] ? "true" : "false";
                        return true;
                    case "tbmset":
                        value = LaptopWindows.Open[n] && LaptopWindows.Settings[n] ? "true" : "false";
                        return true;
                    case "tbmtitle":
                        value = LaptopWindows.Titles[n] + (LaptopWindows.Settings[n] ? " SETTINGS" : "");
                        return true;
                    case "tbmtext":
                        value = !LaptopWindows.Open[n] ? "" : "";
                        return true;
                }
            }

            return false;
        }
    }
}

using FieldbookCore;

namespace Fieldbook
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

            if (bindingName.Length > 4 && bindingName[bindingName.Length - 1] >= '0' && bindingName[bindingName.Length - 1] <= '9')
            {
                var n = bindingName[bindingName.Length - 1] - '0';
                var kind = bindingName.Substring(0, bindingName.Length - 1);
                var known = n < Laptop.Count;
                switch (kind)
                {
                    case "tbmicon":
                        value = known && FbSoftware.Has(Laptop.All[n]) ? Laptop.All[n].Icon : "";
                        return true;
                    case "tbmcap":
                        value = known && FbSoftware.Has(Laptop.All[n]) ? Laptop.All[n].Caption : "";
                        return true;
                    case "tbmbar":
                        value = n < LaptopWindows.Count && (LaptopWindows.Open[n] || LaptopDesktop.Pinned[n]) ? "true" : "false";
                        return true;
                    case "tbmdim":
                        value = n < LaptopWindows.Count && !LaptopWindows.Open[n] && LaptopDesktop.Pinned[n] ? "true" : "false";
                        return true;
                    case "tbmlit":
                        value = n < LaptopWindows.Count && LaptopWindows.Open[n] && LaptopWindows.TopVisible() == n ? "true" : "false";
                        return true;
                }
            }

            return false;
        }
    }
}

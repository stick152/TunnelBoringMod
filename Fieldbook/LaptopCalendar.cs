using FieldbookCore;
using System;
using System.Text;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>The laptop's clock and calendar: the game day and time, the blood moon days, and the text of each calendar cell.</summary>
    internal static class LaptopCalendar
    {
        internal static bool GameTime(out int day, out int hour, out int minute)
        {
            day = hour = minute = 0;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return false;
            }

            day = GameUtils.WorldTimeToDays(world.worldTime);
            hour = GameUtils.WorldTimeToHours(world.worldTime);
            minute = GameUtils.WorldTimeToMinutes(world.worldTime);
            return true;
        }

        /// <summary>The app bar's clock: the game day and the time of day.</summary>
        internal static string ClockText()
        {
            int d, h, m;
            return GameTime(out d, out h, out m) ? "DAY " + d + "   " + h.ToString("00") + ":" + m.ToString("00") : "";
        }

        /// <summary>The taskbar clock's top line: the time of day.</summary>
        internal static string ClockTime()
        {
            int d, h, m;
            return GameTime(out d, out h, out m) ? h.ToString("00") + ":" + m.ToString("00") : "";
        }

        /// <summary>The taskbar clock's bottom line: the game day.</summary>
        internal static string ClockDay()
        {
            int d, h, m;
            return GameTime(out d, out h, out m) ? "DAY " + d : "";
        }

        private const int CalCells = 35;  // five weeks of seven days

        /// <summary>The first day on the calendar: the first day of the week (days 1 to 7, 8 to 14, ...) the current day is in.</summary>
        internal static int CalFirst(int today)
        {
            return (Mathf.Max(today, 1) - 1) / 7 * 7 + 1;
        }

        /// <summary>
        /// Blood moons are a sandbox option: a frequency of 0 turns them off. The game keeps only the next day (BloodMoonDay); the ones after it are the
        /// frequency apart, and with a range above 0 each is up to that many days later, so they are only estimates then.
        /// </summary>
        internal static bool BloodMoonsOn()
        {
            return AIDirectorBloodMoonComponent.BloodMoonFrequency > 0;
        }

        internal static bool HordeDay(int day, out bool exact)
        {
            exact = false;
            var freq = AIDirectorBloodMoonComponent.BloodMoonFrequency;
            var next = GameStats.GetInt(EnumGameStats.BloodMoonDay);
            if (freq <= 0 || next <= 0 || day < next)
            {
                return false;
            }

            if (day == next)
            {
                exact = true;
                return true;
            }

            if ((day - next) % freq != 0)
            {
                return false;
            }

            exact = AIDirectorBloodMoonComponent.BloodMoonRange <= 0;
            return true;
        }

        /// <summary>One cell of the calendar grid: kind t is the day number, n today, h a horde night, e an estimated one.</summary>
        internal static string CalendarCell(char kind, int cell)
        {
            int d, h, m;
            if (!LaptopWindows.CalendarOpen || cell < 0 || cell >= CalCells || !GameTime(out d, out h, out m))
            {
                return kind == 't' ? "" : "false";
            }

            var day = CalFirst(d) + cell;
            bool exact;
            var horde = HordeDay(day, out exact);
            switch (kind)
            {
                case 't': return day.ToString();
                case 'n': return day == d ? "true" : "false";
                case 'h': return horde && exact ? "true" : "false";
                default: return horde && !exact ? "true" : "false";
            }
        }

        /// <summary>The line under the calendar: when the next horde night is, or that blood moons are off.</summary>
        internal static string CalendarText()
        {
            int d, h, m;
            if (!LaptopWindows.CalendarOpen || !GameTime(out d, out h, out m))
            {
                return "";
            }

            if (!BloodMoonsOn())
            {
                return "Blood moons are turned off in this game's settings.";
            }

            var horde = GameStats.GetInt(EnumGameStats.BloodMoonDay);
            var range = AIDirectorBloodMoonComponent.BloodMoonRange;
            var freq = AIDirectorBloodMoonComponent.BloodMoonFrequency;
            if (horde <= 0)
            {
                return "Next horde night: not scheduled yet.";
            }

            if (horde < d)
            {
                // the game keeps only the last blood moon day until it picks the next one; the marks on the grid count on from it, so the line does too
                var est = horde + ((d - horde + freq - 1) / freq) * freq;
                return "Last horde night: day " + horde + ".\nThe next one is estimated for day " + est + (est == d ? " (today)." : ", in " + (est - d) + (est - d == 1 ? " day." : " days."));
            }

            var days = horde - d;
            var line = horde == d ? "HORDE NIGHT IS TODAY (day " + horde + ")." : "Next horde night: day " + horde + ", in " + days + (days == 1 ? " day." : " days.");
            return line + (range > 0 ? "\nLater ones come every " + AIDirectorBloodMoonComponent.BloodMoonFrequency + " to " + (AIDirectorBloodMoonComponent.BloodMoonFrequency + range) + " days (shown faint)." : "");
        }
    }
}

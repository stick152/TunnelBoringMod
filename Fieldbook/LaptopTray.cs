using System.Collections.Generic;
using System.Text;
using FieldbookCore;

namespace Fieldbook
{
    /// <summary>
    /// The device icons in the taskbar tray (carriers, shaft diggers, drones): a count badge, coloured by the worst state among the units, and a flyout
    /// per category listing every unit with its link and state. Clicking a unit makes it the active device, the one the signal bars follow.
    /// </summary>
    internal static class LaptopTray
    {
        public const int Rows = 8;
        private static readonly string[] Kinds = { "carrier", "digger", "drone" };
        private static readonly string[] Titles = { "CARRIERS", "SHAFT DIGGERS", "DRONES" };
        private static readonly string[] Icons = { "ui_game_symbol_minibike", "ui_game_symbol_map_cave", "ui_game_symbol_drone" };

        /// <summary>Which category's flyout is open ("" = none).</summary>
        public static string OpenKind = "";

        public static int Categories { get { return Kinds.Length; } }

        public static string KindOf(int i)
        {
            return Kinds[i];
        }

        public static List<LaptopDevice> Of(string kind)
        {
            var list = LaptopSignal.Devices().FindAll(d => d.Kind == kind);
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }

        /// <summary>0 fine, 1 warning, 2 critical: the worse of the device's own state and its link (no link is critical, one bar a warning).</summary>
        public static int State(LaptopDevice d)
        {
            var bars = SignalMath.BarCount(LaptopSignal.LinkOf(d));
            var link = bars == 0 ? 2 : bars == 1 ? 1 : 0;
            return d.Warn > link ? d.Warn : link;
        }

        public static string Colour(int state)
        {
            return state >= 2 ? Palette.Rgba(Tone.Bad, "255,80,80,255") : state == 1 ? Palette.Rgba(Tone.Warn, "255,176,48,255") : Palette.Rgba(Tone.Good, "100,210,100,255");
        }

        private static string Tag(int state)
        {
            return state >= 2 ? Palette.Tag(Tone.Bad, "FF5050") : state == 1 ? Palette.Tag(Tone.Warn, "FFB030") : "FFFFFF";
        }

        /// <summary>The mark that goes with a tag when a colour blind palette is on (x for a fault, ! for a warning), so the line reads without colour.</summary>
        private static string Cue(int state)
        {
            return !Palette.Active || state <= 0 ? "" : Palette.Mark(state >= 2 ? Tone.Bad : Tone.Warn, "") + " ";
        }

        public const string AlertsKind = "alerts";

        /// <summary>The bell: opens the alert list and marks everything read.</summary>
        public static void ToggleAlerts()
        {
            OpenKind = OpenKind == AlertsKind ? "" : AlertsKind;
            LaptopWindows.CalendarOpen = false;
            if (OpenKind == AlertsKind)
            {
                LaptopAlerts.Log.MarkAllRead();
            }
        }

        private static readonly List<int> Arrival = new List<int>();

        /// <summary>
        /// The categories that have at least one device, in the order they first appeared: slot 0 is the right-most (against the status items) and goes to the
        /// category that appeared first; later ones stack to its left. A category that empties gives up its place, and the ones after it close up.
        /// </summary>
        private static List<int> Present()
        {
            for (var i = 0; i < Kinds.Length; i++)
            {
                var has = Of(Kinds[i]).Count > 0;
                if (!has)
                {
                    Arrival.Remove(i);
                }
                else if (!Arrival.Contains(i))
                {
                    Arrival.Add(i);
                }
            }

            return new List<int>(Arrival);
        }

        public static void Toggle(int slot)
        {
            var present = Present();
            if (slot >= present.Count)
            {
                return;
            }

            var k = Kinds[present[slot]];
            OpenKind = OpenKind == k ? "" : k;
            LaptopWindows.CalendarOpen = false;
        }

        public static void Choose(int row)
        {
            var rows = OpenKind == AlertsKind ? new List<LaptopDevice>() : Of(OpenKind);
            if (row < rows.Count)
            {
                LaptopSignal.ActiveKey = rows[row].Key;
                LaptopSignal.Invalidate();
            }

            OpenKind = "";
        }

        /// <summary>Answers the tray bindings: tbmtray{v,n,c,i}{category}, tbmfly{on,h}, tbmfly{t,v}{row}.</summary>
        public static bool Answer(ref string value, string name)
        {
            if (name.StartsWith("tbmtray") && name.Length > 8)
            {
                int slot;
                if (!int.TryParse(name.Substring(8), out slot) || slot < 0 || slot >= Kinds.Length)
                {
                    return false;
                }

                var present = Present();
                if (slot >= present.Count)
                {
                    value = name[7] == 'v' ? "false" : name[7] == 'i' ? Icons[0] : name[7] == 'c' ? "0,0,0,0" : "";
                    return name[7] == 'v' || name[7] == 'i' || name[7] == 'c' || name[7] == 'n';
                }

                var c = present[slot];

                var list = Of(Kinds[c]);
                var worst = 0;
                foreach (var d in list)
                {
                    worst = System.Math.Max(worst, State(d));
                }

                switch (name[7])
                {
                    case 'v': value = list.Count > 0 ? "true" : "false"; return true;
                    case 'n': value = list.Count.ToString(); return true;
                    case 'c': value = Colour(worst); return true;
                    case 'i': value = Icons[c]; return true;
                }

                return false;
            }

            if (name == "tbmbellc")
            {
                var w = LaptopAlerts.Log.WorstUnread;
                value = w < 0 ? "200,200,200,255" : Colour(w);
                return true;
            }

            if (name == "tbmbelln")
            {
                var n = LaptopAlerts.Log.Unread;
                value = n == 0 ? "" : n > 9 ? "9+" : n.ToString();
                return true;
            }

            if (name == "tbmflyon")
            {
                value = OpenKind != "" && !LaptopDesktop.Off ? "true" : "false";
                return true;
            }

            if (name == "tbmflyh")
            {
                var i = System.Array.IndexOf(Kinds, OpenKind);
                value = OpenKind == AlertsKind ? "ALERTS" : i < 0 ? "" : Titles[i];
                return true;
            }

            if (name.StartsWith("tbmfly") && name.Length > 7)
            {
                int row;
                if (!int.TryParse(name.Substring(7), out row))
                {
                    return false;
                }

                if (OpenKind == AlertsKind)
                {
                    var log = LaptopAlerts.Log.Entries;
                    switch (name[6])
                    {
                        case 'v': value = row < log.Count ? "true" : "false"; return true;
                        case 't': value = row < log.Count ? AlertText(log[row]) : ""; return true;
                    }

                    return false;
                }

                var rows = OpenKind == "" ? new List<LaptopDevice>() : Of(OpenKind);
                switch (name[6])
                {
                    case 'v': value = row < rows.Count ? "true" : "false"; return true;
                    case 't': value = row < rows.Count ? RowText(rows[row]) : ""; return true;
                }
            }

            return false;
        }

        private static string AlertText(AlertEntry e)
        {
            var secs = (int)(UnityEngine.Time.time - e.Time);
            var ago = secs < 60 ? secs + "s" : secs < 3600 ? secs / 60 + "m" : secs / 3600 + "h";
            return "[" + Tag((int)e.Sev) + "]" + Cue((int)e.Sev) + e.Text + "  (" + ago + " ago)[-]";
        }

        private static string RowText(LaptopDevice d)
        {
            var bars = SignalMath.BarCount(LaptopSignal.LinkOf(d));
            var sb = new StringBuilder();
            sb.Append('[').Append(Tag(State(d))).Append(']').Append(Cue(State(d)));
            sb.Append(LaptopSignal.IsActive(d) ? "> " : "  ").Append(d.Name).Append("   SIG ").Append(bars).Append('/').Append(SignalMath.Bars);
            if (!string.IsNullOrEmpty(d.Detail))
            {
                sb.Append("   ").Append(d.Detail);
            }

            sb.Append("[-]");
            return sb.ToString();
        }
    }
}

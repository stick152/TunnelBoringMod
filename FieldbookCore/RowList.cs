using System;
using System.Collections.Generic;
using System.Globalization;

namespace FieldbookCore
{
    /// <summary>
    /// A list of clickable rows for a laptop app, so each app does not hand-copy rows in XML and text blobs with Previous and Next buttons.
    /// The XML has <c>Rows</c> row elements per list. Row i of list L is a button <c>btnRowLi</c> inside a rect shown by <c>{tbmrsLi}</c>, its text is
    /// <c>{tbmrtLi}</c>, the outline of the chosen row is shown by <c>{tbmrhLi}</c> and the thin progress bar is filled by <c>{tbmrpLi}</c>
    /// (L is a one character list id, 0 to 9 then a to z, i a one digit row). <c>btnRowUpL</c> and <c>btnRowDnL</c> choose the row above and below. The owner supplies the rows, and
    /// reads and sets the chosen index, so the list holds no choice of its own that could disagree with the rest of the app.
    /// </summary>
    public sealed class RowList
    {
        public struct Row
        {
            public string Text;
            /// <summary>0..1 fills the bar under the row; a negative number shows no bar.</summary>
            public float Progress;
            /// <summary>The status light at the row's corner: 0 idle (grey), 1 working (green), 2 waiting, paused or stopped (amber), 3 blocked or failed (red).</summary>
            public int Led;
        }

        // Each owner (a window or panel controller) has its own lists: two windows can hold the same list id at once, and must not read each other's rows or choice.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, RowList[]> registry = new System.Runtime.CompilerServices.ConditionalWeakTable<object, RowList[]>();

        private static int hoverCount;

        /// <summary>The pointer is over a list row or arrow: the wheel belongs to the list then (the laptop zoom must leave it alone).</summary>
        public static bool PointerOver { get { return hoverCount > 0; } }

        public readonly int Id;
        /// <summary>How many rows show at once (an owner may grow or shrink it; the XML needs that many row elements, at most 10).</summary>
        public int Rows { get; private set; }

        /// <summary>A mirror of this list elsewhere (kind <c>q</c>) shows only this many rows: its room is smaller than the list's.</summary>
        public int Cap = int.MaxValue;

        public void SetRows(int rows)
        {
            Rows = Math.Max(1, Math.Min(36, rows));
            first = Math.Max(0, Math.Min(first, Math.Max(0, data.Count - Rows)));
        }
        private readonly Func<List<Row>> source;
        private readonly Func<int> getSel;
        private readonly Action<int> setSel;
        private List<Row> data = new List<Row>();
        private int first, lastSel = -1;
        private int lastClick = -1;
        private float lastClickAt;

        /// <summary>Runs when the same row is clicked twice within 0.4 s (after the row is chosen).</summary>
        public Action DoubleClick;

        /// <summary>The list's id as one character in the names: 0 to 9, then a to z (so there can be 36 lists).</summary>
        private static char Key(int id)
        {
            return (char)(id < 10 ? '0' + id : 'a' + id - 10);
        }

        private static int FromKey(char c)
        {
            return c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'z' ? c - 'a' + 10 : -1;
        }

        private static string LedColour(int led)
        {
            switch (led)
            {
                case 1: return Palette.Rgba(Tone.Good, "60,230,140,255");
                case 2: return Palette.Rgba(Tone.Warn, "255,200,40,255");
                case 3: return Palette.Rgba(Tone.Bad, "230,70,50,255");
                default: return "120,116,106,255";
            }
        }

        /// <summary>The mark drawn on the light with a colour blind palette (+ working, ! waiting, x blocked); empty when the palette is off or idle.</summary>
        private static string LedMark(int led)
        {
            return led == 1 ? Palette.Mark(Tone.Good, "") : led == 2 ? Palette.Mark(Tone.Warn, "") : led == 3 ? Palette.Mark(Tone.Bad, "") : "";
        }

        public int Count { get { return data.Count; } }

        public RowList(object owner, int id, int rows, Func<List<Row>> source, Func<int> getSel, Action<int> setSel)
        {
            Id = id;
            Rows = rows;
            this.source = source;
            this.getSel = getSel;
            this.setSel = setSel;
            registry.GetValue(owner, o => new RowList[36])[id] = this;
        }

        /// <summary>Hooks the row buttons and the scroll buttons in the controller's tree. <paramref name="changed"/> runs after any click.</summary>
        public void Wire(XUiController root, Action changed)
        {
            for (var i = 0; i < 36; i++) // every row element the XML has: a list may grow later
            {
                var slot = i;
                var b = root.GetChildById("btnRow" + Key(Id) + Key(i)) as XUiC_SimpleButton;
                if (b != null)
                {
                    HookWheel(b, changed);
                    b.OnPressed += (_, _2) =>
                    {
                        var at = first + slot;
                        var again = at == lastClick && UnityEngine.Time.unscaledTime - lastClickAt < 0.4f;
                        lastClick = at;
                        lastClickAt = UnityEngine.Time.unscaledTime;
                        if (at < data.Count)
                        {
                            setSel(at);
                            lastSel = at;
                        }

                        if (again && at < data.Count)
                        {
                            lastClick = -1;
                            DoubleClick?.Invoke();
                        }

                        changed();
                    };
                }
            }

            var up = root.GetChildById("btnRowUp" + Key(Id)) as XUiC_SimpleButton;
            if (up != null)
            {
                HookWheel(up, changed);
                up.OnPressed += (_, _2) => { Step(-1); changed(); };
            }

            var dn = root.GetChildById("btnRowDn" + Key(Id)) as XUiC_SimpleButton;
            if (dn != null)
            {
                HookWheel(dn, changed);
                dn.OnPressed += (_, _2) => { Step(1); changed(); };
            }
        }

        /// <summary>The mouse wheel (and the gamepad stick, which the game sends as the same scroll event) over a row or an arrow button scrolls the list by one row.</summary>
        private void HookWheel(XUiController c, Action changed)
        {
            // a simple button is a wrapper: the events come from the button view inside it (itself, or a child named "clickable")
            if (!(c.ViewComponent is XUiV_Button))
            {
                c = c.GetChildById("clickable") ?? c;
            }

            if (c.ViewComponent != null)
            {
                c.ViewComponent.EventOnScroll = true;
                c.ViewComponent.EventOnHover = true;
            }

            var over = false;
            c.OnHover += (_, hovered) =>
            {
                if (hovered != over)
                {
                    over = hovered;
                    hoverCount += hovered ? 1 : -1;
                }

                if (hovered)
                {
                    hoveredList = this;
                    hoveredChanged = changed;
                }
                else if (hoveredList == this)
                {
                    hoveredList = null;
                }
            };

            c.OnScroll += (_, delta) =>
            {
                Scroll(delta > 0f ? -1 : 1);
                changed();
            };
        }

        /// <summary>Moves the visible window by whole rows without touching the choice.</summary>
        private void Scroll(int by)
        {
            if (data.Count > Rows)
            {
                first = Math.Max(0, Math.Min(first + by, data.Count - Rows));
            }
        }

        private static RowList hoveredList;
        private static Action hoveredChanged;
        private static float padRepeatAt;

        /// <summary>The right thumbstick scrolls the list the pointer is over (up scrolls up), repeating while held. Runs every frame from <see cref="RowListPad"/>.</summary>
        internal static void PadTick()
        {
            var pad = InControl.InputManager.ActiveDevice;
            if (pad == null || hoveredList == null)
            {
                padRepeatAt = 0f;
                return;
            }

            var y = pad.RightStickY.Value;
            if (Math.Abs(y) < 0.5f)
            {
                padRepeatAt = 0f;
                return;
            }

            var now = UnityEngine.Time.unscaledTime;
            if (now < padRepeatAt)
            {
                return;
            }

            padRepeatAt = now + (Math.Abs(y) > 0.9f ? 0.1f : 0.2f);
            hoveredList.Scroll(y > 0f ? -1 : 1);
            hoveredChanged();
        }

        /// <summary>The arrow buttons: choose the row above or below the chosen one (the list scrolls to follow it on the next refresh).</summary>
        private void Step(int by)
        {
            if (data.Count == 0)
            {
                return;
            }

            var sel = getSel();
            var at = sel < 0 ? (by > 0 ? 0 : data.Count - 1) : Math.Max(0, Math.Min(data.Count - 1, sel + by));
            setSel(at);
            lastSel = -2; // the list scrolls to the new choice on the next refresh
        }

        /// <summary>Reads the rows again, and scrolls to the chosen one if the choice moved since last time.</summary>
        public void Refresh()
        {
            data = source() ?? new List<Row>();
            var sel = getSel();
            if (sel != lastSel)
            {
                lastSel = sel;
                if (sel < first)
                {
                    first = sel;
                }
                else if (sel >= first + Rows)
                {
                    first = sel - Rows + 1;
                }
            }

            first = Math.Max(0, Math.Min(first, Math.Max(0, data.Count - Rows)));
        }

        /// <summary>The line under the list: which rows are showing.</summary>
        public string Range
        {
            get
            {
                if (data.Count <= Rows)
                {
                    return ""; // everything is showing: no "N rows" line
                }

                return (first + 1) + " to " + Math.Min(data.Count, first + Rows) + " of " + data.Count;
            }
        }

        /// <summary>Answers <c>tbmrs</c>, <c>tbmrt</c>, <c>tbmrh</c> and <c>tbmrp</c> bindings (seven characters: kind, list id, row digit), and <c>tbmrangeL</c>.</summary>
        public static bool Binding(object owner, ref string value, string name)
        {
            RowList[] lists;
            if (!registry.TryGetValue(owner, out lists))
            {
                lists = new RowList[36];
            }

            if (name.Length == 9 && name.StartsWith("tbmrange", StringComparison.Ordinal))
            {
                var rid = FromKey(name[8]);
                value = rid >= 0 && rid < lists.Length && lists[rid] != null ? lists[rid].Range : "";
                return true;
            }

            if (name.Length == 7 && name.StartsWith("tbmscr", StringComparison.Ordinal))
            {
                // the up and down buttons: only with two rows or more (they choose the row above and below)
                var sid = FromKey(name[6]);
                value = sid >= 0 && sid < lists.Length && lists[sid] != null && lists[sid].data.Count > 1 ? "true" : "false";
                return true;
            }

            if (name.Length != 7 || !name.StartsWith("tbmr", StringComparison.Ordinal))
            {
                return false;
            }

            var kind = name[4];
            var id = FromKey(name[5]);
            var i = FromKey(name[6]);
            if ((kind != 's' && kind != 't' && kind != 'h' && kind != 'p' && kind != 'l' && kind != 'm' && kind != 'q') || id < 0 || id >= lists.Length || i < 0)
            {
                return false;
            }

            var l = lists[id];
            var at = l != null ? l.first + i : -1;
            var has = l != null && i < l.Rows && at < l.data.Count;
            switch (kind)
            {
                case 's':
                    value = has ? "true" : "false";
                    break;
                case 'q':
                    value = has && i < l.Cap ? "true" : "false";
                    break;
                case 't':
                    value = has ? l.data[at].Text : "";
                    break;
                case 'h':
                    value = has && l.getSel() == at ? "true" : "false";
                    break;
                case 'l':
                    value = LedColour(has ? Math.Max(0, Math.Min(3, l.data[at].Led)) : 0);
                    break;
                case 'm':
                    value = has ? LedMark(Math.Max(0, Math.Min(3, l.data[at].Led))) : "";
                    break;
                default:
                    value = has && l.data[at].Progress > 0f ? Math.Min(1f, l.data[at].Progress).ToString("0.###", CultureInfo.InvariantCulture) : "0";
                    break;
            }

            return true;
        }
    }
}

namespace FieldbookCore
{
    [HarmonyLib.HarmonyPatch(typeof(PlayerMoveController), nameof(PlayerMoveController.Update))]
    internal static class RowListPad
    {
        private static void Postfix()
        {
            RowList.PadTick();
        }
    }
}

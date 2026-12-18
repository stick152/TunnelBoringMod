using System;
using System.Text;

namespace FieldbookCore
{
    /// <summary>
    /// The laptop's desktop: which apps have an icon on it, where each icon sits, and whether icons snap to the grid. Kept between sessions
    /// (the shell writes it). Positions are in the desktop's own units, the top left of the icon, y going down as a negative number.
    /// </summary>
    public static class LaptopDesktop
    {
        public static readonly int Count = Laptop.Count;
        public const int OriginX = -18, OriginY = 8, CellW = 92, CellH = 72, Cols = 7, Rows = 8, ColumnRows = 8;
        public const int MinX = -20, MaxX = 664, MinY = -555, MaxY = 8;

        public static readonly string[] Names = CaptionList();
        public static readonly int[] X = new int[Count];
        public static readonly int[] Y = new int[Count];
        public static readonly bool[] Shown = new bool[Count];

        /// <summary>Whether an app is available on this laptop right now (the shell sets it from the installed software); icons of apps that are not do not take part in sorting, snapping or a free cell.</summary>
        public static Func<int, bool> Available = _ => true;

        private static bool OnDesk(int i)
        {
            return Shown[i] && Available(i);
        }
        public static bool Snap = true; // SettingDefaults.Snap (that file is in the Fieldbook mod; the core cannot see it)
        /// <summary>The laptop is shut down: the screen is dark and nothing shows until it is switched on again (not saved; the laptop opens switched on).</summary>
        public static bool Off;
        /// <summary>Apps pinned to the taskbar: shown there even when closed (only the first six apps, the ones that open in a window).</summary>
        public static readonly bool[] Pinned = new bool[Count];
        /// <summary>How solid the app windows are, in tens of percent (2..10).</summary>
        /// <summary>Tooltips on the laptop apps: 0 off, 1 to 3 gone after 3, 6 or 10 seconds, 4 stay while the pointer rests (SettingDefaults.TipTime).</summary>
        public static int TipMode = 2;

        public static int WinAlpha = 10; // SettingDefaults.WinAlpha

        /// <summary>The start menu is dropped down.</summary>
        public static bool StartOpen;
        /// <summary>The power menu (RESTART, SHUT DOWN, and in dev mode SHUT DOWN GAME) is open beside the start menu's SHUT DOWN row.</summary>
        public static bool PowerOpen;
        /// <summary>Time.unscaledTime at which a restart switches the screen back on; 0 when none is under way.</summary>
        public static float RestartAt;
        /// <summary>A context menu is showing: 0 none, 1 an icon on the desktop, 2 the empty desktop, 3 an app in the start menu.</summary>
        public static int CtxKind;
        public static int CtxApp;

        private static string[] CaptionList()
        {
            var r = new string[Laptop.Count];
            for (var i = 0; i < r.Length; i++)
            {
                r[i] = Laptop.All[i].Caption;
            }

            return r;
        }

        static LaptopDesktop()
        {
            for (var i = 0; i < Count; i++)
            {
                Shown[i] = true;
            }

            Arrange(false);
        }

        private static void CellOf(int x, int y, out int col, out int row)
        {
            col = Math.Max(0, Math.Min((int)Math.Round((x - OriginX) / (double)CellW), Cols - 1));
            row = Math.Max(0, Math.Min((int)Math.Round((OriginY - y) / (double)CellH), Rows - 1));
        }

        private static bool Free(int col, int row, int except)
        {
            for (var b = 0; b < Count; b++)
            {
                if (b != except && OnDesk(b))
                {
                    int c, r;
                    CellOf(X[b], Y[b], out c, out r);
                    if (c == col && r == row)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>Put an icon on the nearest free grid cell to where it is.</summary>
        public static void SnapIcon(int a)
        {
            var best = -1.0;
            int bc = 0, br = 0;
            for (var c = 0; c < Cols; c++)
            {
                for (var r = 0; r < Rows; r++)
                {
                    if (!Free(c, r, a))
                    {
                        continue;
                    }

                    double dx = OriginX + c * CellW - X[a], dy = OriginY - r * CellH - Y[a];
                    var d = dx * dx + dy * dy;
                    if (best < 0 || d < best)
                    {
                        best = d;
                        bc = c;
                        br = r;
                    }
                }
            }

            X[a] = OriginX + bc * CellW;
            Y[a] = OriginY - br * CellH;
        }

        public static void SnapAll()
        {
            for (var i = 0; i < Count; i++)
            {
                if (OnDesk(i))
                {
                    SnapIcon(i);
                }
            }
        }

        /// <summary>Line the icons that are shown up in columns from the top left, in app order or by name.</summary>
        public static void Arrange(bool byName)
        {
            var order = new System.Collections.Generic.List<int>();
            for (var i = 0; i < Count; i++)
            {
                order.Add(i);
            }

            if (byName)
            {
                order.Sort((p, q) => string.Compare(Names[p], Names[q], StringComparison.Ordinal));
            }

            var n = 0;
            foreach (var i in order)
            {
                X[i] = OriginX + n / ColumnRows * CellW;
                Y[i] = OriginY - n % ColumnRows * CellH;
                if (OnDesk(i))
                {
                    n++;
                }
            }
        }

        /// <summary>Move icons that share a cell with an earlier one to the first free cell (apps that became available, say after software was installed, may sit where others already are).</summary>
        public static void Settle()
        {
            for (var i = 0; i < Count; i++)
            {
                if (!OnDesk(i))
                {
                    continue;
                }

                int c, r;
                CellOf(X[i], Y[i], out c, out r);
                var taken = false;
                for (var j = 0; j < i && !taken; j++)
                {
                    int c2, r2;
                    if (OnDesk(j))
                    {
                        CellOf(X[j], Y[j], out c2, out r2);
                        taken = c2 == c && r2 == r;
                    }
                }

                if (!taken)
                {
                    continue;
                }

                for (var n = 0; n < Cols * ColumnRows; n++)
                {
                    int fc = n / ColumnRows, fr = n % ColumnRows;
                    if (Free(fc, fr, i))
                    {
                        X[i] = OriginX + fc * CellW;
                        Y[i] = OriginY - fr * CellH;
                        break;
                    }
                }
            }
        }

        public static void Show(int a)
        {
            Shown[a] = true;
            for (var n = 0; n < Cols * ColumnRows; n++)
            {
                int c = n / ColumnRows, r = n % ColumnRows;
                if (Free(c, r, a))
                {
                    X[a] = OriginX + c * CellW;
                    Y[a] = OriginY - r * CellH;
                    return;
                }
            }

            SnapIcon(a);
        }

        public static void Hide(int a)
        {
            Shown[a] = false;
        }

        public static bool Load(string key, int v)
        {
            if (key == "deskSnap")
            {
                Snap = v != 0;
                return true;
            }

            if (key.StartsWith("barPin"))
            {
                var n = AppOf(key.Substring(6));
                if (n >= 0)
                {
                    Pinned[n] = v != 0;
                    return true;
                }
            }

            if (key == "winAlpha")
            {
                WinAlpha = Math.Max(2, Math.Min(v, 10));
                return true;
            }

            if (key == "colourMode")
            {
                Palette.Mode = Math.Max(0, Math.Min(v, 2));
                return true;
            }

            if (key == "tipTime")
            {
                TipMode = Math.Max(0, Math.Min(v, 4));
                return true;
            }

            if (key == "winSize")
            {
                LaptopWindows.SizeStep = Math.Max(0, Math.Min(v, 2));
                return true;
            }

            int n2;
            if (key.StartsWith("winX_") && (n2 = AppOf(key.Substring(4))) >= 0 && n2 < LaptopWindows.Count) { LaptopWindows.SavedX[n2] = Math.Max(-2000, Math.Min(v, 2000)); LaptopWindows.Remembered[n2] = true; return true; }
            if (key.StartsWith("winY_") && (n2 = AppOf(key.Substring(4))) >= 0 && n2 < LaptopWindows.Count) { LaptopWindows.SavedY[n2] = Math.Max(-2000, Math.Min(v, 2000)); LaptopWindows.Remembered[n2] = true; return true; }
            if (key.StartsWith("deskShow") && (n2 = AppOf(key.Substring(8))) >= 0) { Shown[n2] = v != 0; return true; }
            if (key.StartsWith("deskX") && (n2 = AppOf(key.Substring(5))) >= 0) { X[n2] = Math.Max(MinX, Math.Min(v, MaxX)); return true; }
            if (key.StartsWith("deskY") && (n2 = AppOf(key.Substring(5))) >= 0) { Y[n2] = Math.Max(MinY, Math.Min(v, MaxY)); return true; }

            return false;
        }

        /// <summary>The slot a saved key's suffix names: an app id after an underscore ("_plans"), or, in files from before apps had ids, the slot number.</summary>
        private static int AppOf(string suffix)
        {
            if (suffix.StartsWith("_"))
            {
                var a = Laptop.ById(suffix.Substring(1));
                return a != null ? a.Index : -1;
            }

            int n;
            return int.TryParse(suffix, out n) && n >= 0 && n < Count && suffix == n.ToString() ? n : -1;
        }

        public static void Write(StringBuilder sb)
        {
            sb.Append("deskSnap\t").Append(Snap ? 1 : 0).Append('\n');
            sb.Append("winAlpha\t").Append(WinAlpha).Append('\n');
            sb.Append("tipTime\t").Append(TipMode).Append('\n');
            sb.Append("colourMode\t").Append(Palette.Mode).Append('\n');
            sb.Append("winSize\t").Append(LaptopWindows.SizeStep).Append('\n');
            for (var i = 0; i < Count; i++)
            {
                sb.Append("barPin_").Append(Laptop.All[i].Id).Append('\t').Append(Pinned[i] ? 1 : 0).Append('\n');
            }
            for (var i = 0; i < Count; i++)
            {
                var id = Laptop.All[i].Id;
                sb.Append("deskX_").Append(id).Append('\t').Append(X[i]).Append('\n');
                sb.Append("deskY_").Append(id).Append('\t').Append(Y[i]).Append('\n');
                sb.Append("deskShow_").Append(id).Append('\t').Append(Shown[i] ? 1 : 0).Append('\n');
            }

            for (var i = 0; i < LaptopWindows.Count; i++)
            {
                if (LaptopWindows.Remembered[i])
                {
                    var id = Laptop.All[i].Id;
                    sb.Append("winX_").Append(id).Append('\t').Append((int)LaptopWindows.SavedX[i]).Append('\n');
                    sb.Append("winY_").Append(id).Append('\t').Append((int)LaptopWindows.SavedY[i]).Append('\n');
                }
            }
        }
    }
}

using System;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>
    /// The laptop's desktop: which apps have an icon on it, where each icon sits, and whether icons snap to the grid. Kept between sessions
    /// (GlobalSettings writes it). Positions are in the desktop's own units, the top left of the icon, y going down as a negative number.
    /// </summary>
    public static class LaptopDesktop
    {
        public static readonly int Count = LaptopApps.Count;
        /// <summary>The desktop icon that opens the game's own map; the icons below it open a window of the same number (see LaptopWindows).</summary>
        public static readonly int GameMap = LaptopApps.GameMap.Index;
        public const int OriginX = 14, OriginY = 8, CellW = 92, CellH = 72, Cols = 7, Rows = 8, ColumnRows = 8;
        public const int MinX = -20, MaxX = 664, MinY = -555, MaxY = 8;

        public static readonly string[] Names = CaptionList();
        public static readonly int[] X = new int[Count];
        public static readonly int[] Y = new int[Count];
        public static readonly bool[] Shown = new bool[Count];
        public static bool Snap = true;
        /// <summary>Apps pinned to the taskbar: shown there even when closed (only the first six apps, the ones that open in a window).</summary>
        public static readonly bool[] Pinned = new bool[Count];
        /// <summary>How solid the app windows are, in tens of percent (2..10).</summary>
        public static int WinAlpha = 10;

        /// <summary>The start menu is dropped down.</summary>
        public static bool StartOpen;
        /// <summary>A context menu is showing: 0 none, 1 an icon on the desktop, 2 the empty desktop, 3 an app in the start menu.</summary>
        public static int CtxKind;
        public static int CtxApp;

        private static string[] CaptionList()
        {
            var r = new string[LaptopApps.Count];
            for (var i = 0; i < r.Length; i++)
            {
                r[i] = LaptopApps.All[i].Caption;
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
                if (b != except && Shown[b])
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
                if (Shown[i])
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
                if (Shown[i])
                {
                    n++;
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

            int n2;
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
                var a = LaptopApps.ById(suffix.Substring(1));
                return a != null ? a.Index : -1;
            }

            int n;
            return int.TryParse(suffix, out n) && n >= 0 && n < Count && suffix == n.ToString() ? n : -1;
        }

        public static void Write(StringBuilder sb)
        {
            sb.Append("deskSnap\t").Append(Snap ? 1 : 0).Append('\n');
            sb.Append("winAlpha\t").Append(WinAlpha).Append('\n');
            for (var i = 0; i < Count; i++)
            {
                sb.Append("barPin_").Append(LaptopApps.All[i].Id).Append('\t').Append(Pinned[i] ? 1 : 0).Append('\n');
            }
            for (var i = 0; i < Count; i++)
            {
                var id = LaptopApps.All[i].Id;
                sb.Append("deskX_").Append(id).Append('\t').Append(X[i]).Append('\n');
                sb.Append("deskY_").Append(id).Append('\t').Append(Y[i]).Append('\n');
                sb.Append("deskShow_").Append(id).Append('\t').Append(Shown[i] ? 1 : 0).Append('\n');
            }
        }
    }
}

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
        public const int Count = 9;
        /// <summary>The desktop icon that opens the game's own map; the icons below it open a window of the same number (see LaptopWindows).</summary>
        public const int GameMap = 8;
        public const int OriginX = 14, OriginY = 8, CellW = 92, CellH = 72, Cols = 7, Rows = 8, ColumnRows = 8;
        public const int MinX = -20, MaxX = 664, MinY = -555, MaxY = 8;

        public static readonly string[] Names = { "PLANS", "CARRIERS", "DRONES", "SURVEYS", "SETTINGS", "EVERYTHING", "MAP", "SHAFTS", "GAME MAP" };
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

            if (key.StartsWith("barPin") && key.Length == 7)
            {
                var n = key[6] - '0';
                if (n >= 0 && n < Count)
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

            for (var i = 0; i < Count; i++)
            {
                if (key == "deskX" + i) { X[i] = Math.Max(MinX, Math.Min(v, MaxX)); return true; }
                if (key == "deskY" + i) { Y[i] = Math.Max(MinY, Math.Min(v, MaxY)); return true; }
                if (key == "deskShow" + i) { Shown[i] = v != 0; return true; }
            }

            return false;
        }

        public static void Write(StringBuilder sb)
        {
            sb.Append("deskSnap\t").Append(Snap ? 1 : 0).Append('\n');
            sb.Append("winAlpha\t").Append(WinAlpha).Append('\n');
            for (var i = 0; i < Count; i++)
            {
                sb.Append("barPin").Append(i).Append('\t').Append(Pinned[i] ? 1 : 0).Append('\n');
            }
            for (var i = 0; i < Count; i++)
            {
                sb.Append("deskX").Append(i).Append('\t').Append(X[i]).Append('\n');
                sb.Append("deskY").Append(i).Append('\t').Append(Y[i]).Append('\n');
                sb.Append("deskShow").Append(i).Append('\t').Append(Shown[i] ? 1 : 0).Append('\n');
            }
        }
    }
}

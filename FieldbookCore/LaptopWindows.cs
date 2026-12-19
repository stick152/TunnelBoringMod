using System.Collections.Generic;

namespace FieldbookCore
{
    /// <summary>
    /// The laptop's app windows: which are open, where, maximized or not, showing the app or its own settings page, and which is in front. The apps are
    /// the first six of the desktop (Plans, Carriers, Drones, Surveys, System settings, Everything), then the map and the shaft diggers. Positions are the window's top left in laptop-screen
    /// units (y going down as a negative number).
    /// </summary>
    public static class LaptopWindows
    {
        /// <summary>How many apps have a window (their slots are the first Count of <see cref="Laptop.All"/>).</summary>
        public static readonly int Count = Laptop.WindowCount;
        public static readonly float[] NativeW = Sizes(true);     // a window as laid out in windows.xml
        public static readonly float[] NativeH = Sizes(false);
        /// <summary>The player's "Window size" setting: 0 Compact, 1 Normal, 2 Large. Windows opened afterwards (and already open ones) use the matching multiplier on their scale.</summary>
        public static int SizeStep = 1;
        public static readonly float[] SizeMult = { 0.85f, 1f, 1.2f };
        public const float WinScale = 0.68f, MapWinScale = 0.8f;       // opened as a smaller window; maximized fills the screen (a little stretched)
        public const float ScreenLeft = -26f, ScreenRight = 748f, BarBottom = 20f, ScreenBottom = -619f;
        public const float ScreenHeight = 658f;   // the desktop is 774 x 658 units, its top at BarBottom
        public const float Keep = 160f, TaskbarHeight = 29f, TitleHeight = 46f;   // how much of a window stays on the screen, the taskbar, the title bar (native units)

        public const int BarFirst = 44, BarStep = 34;                  // the app section of the taskbar: where the first icon goes, and the spacing

        public static readonly string[] Titles = TitleList();

        public static readonly bool[] Open = new bool[Count];
        public static readonly bool[] Max = new bool[Count];
        public static readonly bool[] Settings = new bool[Count];
        /// <summary>Open but put away into the app bar.</summary>
        public static readonly bool[] Min = new bool[Count];
        /// <summary>The calendar above the clock is showing.</summary>
        public static bool CalendarOpen;
        public static readonly float[] X = new float[Count];
        public static readonly float[] Y = new float[Count];
        /// <summary>The open windows, the one at the back first.</summary>
        public static readonly List<int> Order = new List<int>();
        /// <summary>The drone app fills the whole laptop screen.</summary>

        private static float[] Sizes(bool width)
        {
            var r = new float[Laptop.WindowCount];
            for (var i = 0; i < r.Length; i++)
            {
                r[i] = width ? Laptop.All[i].NativeW : Laptop.All[i].NativeH;
            }

            return r;
        }

        private static string[] TitleList()
        {
            var r = new string[Laptop.WindowCount];
            for (var i = 0; i < r.Length; i++)
            {
                r[i] = Laptop.All[i].Title;
            }

            return r;
        }

        static LaptopWindows()
        {
            for (var i = 0; i < Count; i++)
            {
                X[i] = 10f + 26f * i;
                Y[i] = -34f - 26f * i;
            }
        }

        public static float ScaleX(int a)
        {
            if (Max[a] && !Laptop.All[a].RealMax)
            {
                return (ScreenRight - ScreenLeft) / NativeW[a];
            }

            return OpenScale(a) * Fit[a];
        }

        public static float ScaleY(int a)
        {
            if (Max[a] && !Laptop.All[a].RealMax)
            {
                return (BarBottom - ScreenBottom) / NativeH[a];
            }

            return OpenScale(a) * Fit[a];
        }

        /// <summary>The window's native width now: as laid out, or (a real maximize) the whole screen at the window's own scale.</summary>
        public static float CurW(int a)
        {
            return Max[a] && Laptop.All[a].RealMax ? (ScreenRight - ScreenLeft) / ScaleX(a) : NativeW[a];
        }

        public static float CurH(int a)
        {
            return Max[a] && Laptop.All[a].RealMax ? (BarBottom - ScreenBottom) / ScaleY(a) : NativeH[a];
        }

        /// <summary>The scale of a window that is not maximized: the app's own hint (a small window while it has nothing to show), else the usual one.</summary>
        private static float OpenScale(int a)
        {
            var app = Laptop.All[a];
            var hint = app.ScaleHint != null ? app.ScaleHint() : 0f;
            return (hint > 0f ? hint : (app.BigScale ? MapWinScale : WinScale)) * SizeMult[SizeStep];
        }

        /// <summary>Per window: 1, or less when the window at its usual scale is bigger than the work area (set when it opens, like Windows shrinking a window that does not fit).</summary>
        public static readonly float[] Fit = NewFit();

        private static float[] NewFit()
        {
            var f = new float[Laptop.WindowCount];
            for (var i = 0; i < f.Length; i++)
            {
                f[i] = 1f;
            }

            return f;
        }

        public const float CascadeStep = 26f, CascadeMargin = 10f;   // a new window sits one title-bar step down and right of the last one
        private static int cascade;

        /// <summary>The place the player last left each window (by dragging it), kept in the settings file; a window opens there instead of cascading.</summary>
        public static readonly bool[] Remembered = new bool[Laptop.WindowCount];
        public static readonly float[] SavedX = new float[Laptop.WindowCount];
        public static readonly float[] SavedY = new float[Laptop.WindowCount];

        /// <summary>Called when a drag ends: this is where the app's window opens next time.</summary>
        public static void Remember(int a)
        {
            if (a < 0 || a >= Count || Max[a])
            {
                return;
            }

            float x, y;
            Place(a, out x, out y);
            SavedX[a] = (float)System.Math.Round(x);
            SavedY[a] = (float)System.Math.Round(y);
            Remembered[a] = true;
        }

        /// <summary>Forget every remembered place: windows cascade again.</summary>
        public static void ForgetAll()
        {
            for (var i = 0; i < Count; i++)
            {
                Remembered[i] = false;
            }
        }

        /// <summary>
        /// Where a window that has just opened goes, the way Windows does it: the first one at the top left of the work area, each next one a step down and right,
        /// back to the top left when the next step would not fit; a window larger than the work area is scaled down to fit it, and one that fits is never placed hanging over an edge.
        /// </summary>
        private static float FitFor(int a, float s)
        {
            var workW = ScreenRight - ScreenLeft;
            var workH = BarBottom - (ScreenBottom + TaskbarHeight);
            return System.Math.Min(1f, System.Math.Min(workW / (NativeW[a] * s), workH / (NativeH[a] * s)));
        }

        /// <summary>The Window size setting changed: every open window takes the new scale, shrinks to fit the work area if it no longer fits, and is pulled back inside the screen.</summary>
        public static void RefitAll()
        {
            for (var a = 0; a < Count; a++)
            {
                if (!Open[a])
                {
                    continue;
                }

                var s = (Laptop.All[a].BigScale ? MapWinScale : WinScale) * SizeMult[SizeStep];
                Fit[a] = FitFor(a, s);
                if (Max[a])
                {
                    continue;
                }

                var w = NativeW[a] * s * Fit[a];
                var h = NativeH[a] * s * Fit[a];
                X[a] = System.Math.Max(ScreenLeft, System.Math.Min(X[a], ScreenRight - w));
                Y[a] = System.Math.Min(BarBottom, System.Math.Max(Y[a], ScreenBottom + TaskbarHeight + h));
            }
        }

        private static void PlaceNew(int a)
        {
            var anyOpen = false;
            for (var i = 0; i < Count; i++)
            {
                anyOpen |= i != a && Open[i];
            }

            if (!anyOpen)
            {
                cascade = 0;
            }

            var workW = ScreenRight - ScreenLeft;
            var workH = BarBottom - (ScreenBottom + TaskbarHeight);
            var s = (Laptop.All[a].BigScale ? MapWinScale : WinScale) * SizeMult[SizeStep];
            Fit[a] = FitFor(a, s);
            var w = NativeW[a] * s * Fit[a];
            var h = NativeH[a] * s * Fit[a];
            float x, y;
            var back = Remembered[a];
            if (back)
            {
                x = SavedX[a];
                y = SavedY[a];
            }
            else
            {
                x = ScreenLeft + CascadeMargin + CascadeStep * cascade;
                y = BarBottom - CascadeMargin - CascadeStep * cascade;
                if (cascade > 0 && (x + w > ScreenRight || y - h < ScreenBottom + TaskbarHeight))
                {
                    cascade = 0;
                    x = ScreenLeft + CascadeMargin;
                    y = BarBottom - CascadeMargin;
                }

                cascade++;
            }

            // pulled fully inside the screen (a remembered place may be from a different size, a large window can still hang over at the origin)
            X[a] = System.Math.Max(ScreenLeft, System.Math.Min(x, ScreenRight - w));
            Y[a] = System.Math.Min(BarBottom, System.Math.Max(y, ScreenBottom + TaskbarHeight + h));
        }

        /// <summary>Where the window's top left is, with the window kept where it can be reached (it may hang over the edges) (a maximized one sits in the middle).</summary>
        public static void Place(int a, out float x, out float y)
        {
            var w = CurW(a) * ScaleX(a);
            var h = CurH(a) * ScaleY(a);
            if (Max[a])
            {
                x = ScreenLeft;
                y = BarBottom;
                return;
            }

            // A window may hang over the edges, but never so far that it cannot be reached again: Keep units of the title bar stay on the screen
            // sideways, the title bar stays under the top edge and above the taskbar.
            x = System.Math.Max(ScreenLeft + Keep - w, System.Math.Min(X[a], ScreenRight - Keep));
            y = System.Math.Min(BarBottom, System.Math.Max(Y[a], ScreenBottom + TaskbarHeight + TitleHeight * ScaleY(a)));
        }

        /// <summary>Open the app, or bring it to the front when it is open.</summary>
        public static void Show(int a)
        {
            if (!Open[a])
            {
                Settings[a] = false;
                Max[a] = false;
                PlaceNew(a);
                Open[a] = true;
            }

            Min[a] = false;
            Front(a);
            // A press on a button in another window (GO TO IT in Everything) also fronts that window, after this runs: bring this one forward again a frame later.
            LaterApp = a;
            LaterFrame = UnityEngine.Time.frameCount + 1;
        }

        public static int LaterApp = -1;
        public static int LaterFrame;

        public static void Close(int a)
        {
            Open[a] = false;
            Settings[a] = false;
            Min[a] = false;
            Order.Remove(a);
            Laptop.All[a].OnClose?.Invoke();
        }

        public static void Front(int a)
        {
            if (Order.Count == 0 || Order[Order.Count - 1] != a)
            {
                Order.Remove(a);
                Order.Add(a);
            }
        }

        /// <summary>The window at the front that is showing (not put away), or -1.</summary>
        public static int TopVisible()
        {
            for (var n = Order.Count - 1; n >= 0; n--)
            {
                if (Open[Order[n]] && !Min[Order[n]])
                {
                    return Order[n];
                }
            }

            return -1;
        }

        /// <summary>The app's button in the app bar: a put-away window comes back, the front one is put away, any other comes to the front.</summary>
        public static void Taskbar(int a)
        {
            MenusToClose?.Invoke();
            if (!Open[a])
            {
                if (LaptopDesktop.Pinned[a])
                {
                    Show(a); // a pinned app that is closed opens
                }

                return;
            }

            if (Min[a])
            {
                Min[a] = false;
                Front(a);
            }
            else if (TopVisible() == a)
            {
                Min[a] = true;
            }
            else
            {
                Front(a);
            }
        }

        /// <summary>The window drawn as the front one: the topmost that is showing (a put-away window is not in front of anything).</summary>
        public static bool IsFront(int a)
        {
            return TopVisible() == a;
        }

        /// <summary>Set by the desktop: closes the Start menu, the power menu and any context menu. A press on a window or on the taskbar closes them, like a click on the bare desktop does.</summary>
        public static System.Action MenusToClose;

        /// <summary>A press on a window: it comes to the front and any open menu closes.</summary>
        public static void Touch(int a)
        {
            Front(a);
            MenusToClose?.Invoke();
        }
    }
}

using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The laptop's app windows: which are open, where, maximized or not, showing the app or its own settings page, and which is in front. The apps are
    /// the first six of the desktop (Plans, Carriers, Drones, Surveys, System settings, Everything), then the map and the shaft diggers. Positions are the window's top left in laptop-screen
    /// units (y going down as a negative number).
    /// </summary>
    public static class LaptopWindows
    {
        public const int Count = 8;
        public static readonly float[] NativeW = { 720f, 880f, 720f, 720f, 720f, 720f, 780f, 880f };     // a window as laid out in windows.xml
        public static readonly float[] NativeH = { 544f, 704f, 544f, 544f, 544f, 544f, 560f, 704f };
        public const float WinScale = 0.68f, MapWinScale = 0.8f;       // opened as a smaller window; maximized fills the screen (a little stretched)
        public const float ScreenLeft = -26f, ScreenRight = 748f, BarBottom = 20f, ScreenBottom = -619f;
        public const int BaseDepth = 60, DepthStep = 30;
        public const int BarFirst = 44, BarStep = 34;                  // the app section of the taskbar: where the first icon goes, and the spacing

        public static readonly string[] Titles = { "PLANS", "CARRIERS", "DRONES", "SURVEYS", "SYSTEM SETTINGS", "EVERYTHING DEPLOYED", "TERMINAL MAP", "SHAFT DIGGERS" };
        /// <summary>On-device panel mode: 0 = the laptop, 1 = a carrier's panel, 2 = a shaft digger's panel. The panel is the laptop window showing only that machine, with a bezel
        /// instead of the desktop and taskbar (the machines have their own digital panels; the laptop is the upgrade).</summary>
        public static int Unit;
        public static int UnitId;
        public static string UnitName = "";
        public static int UnitApp { get { return Unit == 1 ? 1 : 7; } }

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
        public static bool DroneFull;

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
            return Max[a] ? (ScreenRight - ScreenLeft) / NativeW[a] : a == 6 || a == 1 || a == 7 ? MapWinScale : WinScale;
        }

        public static float ScaleY(int a)
        {
            return Max[a] ? (BarBottom - ScreenBottom) / NativeH[a] : a == 6 || a == 1 || a == 7 ? MapWinScale : WinScale;
        }

        /// <summary>Where the window's top left is, with the window kept on the screen and under the top bar (a maximized one sits in the middle).</summary>
        public static void Place(int a, out float x, out float y)
        {
            var w = NativeW[a] * ScaleX(a);
            var h = NativeH[a] * ScaleY(a);
            if (Max[a])
            {
                x = ScreenLeft;
                y = BarBottom;
                return;
            }

            x = System.Math.Max(ScreenLeft, System.Math.Min(X[a], ScreenRight - w));
            y = System.Math.Min(BarBottom, System.Math.Max(Y[a], ScreenBottom + h));
        }

        /// <summary>Open the app, or bring it to the front when it is open.</summary>
        public static void Show(int a)
        {
            if (!Open[a])
            {
                Open[a] = true;
                Settings[a] = false;
                Max[a] = false;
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
            if (a == 2)
            {
                DroneFull = false;
                DroneCam.Hide(); // the view is part of the Drones window: closing it closes the view
            }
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

        public static bool IsFront(int a)
        {
            return Order.Count > 0 && Order[Order.Count - 1] == a;
        }
    }
}

using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The laptop's app windows: which are open, where, maximized or not, showing the app or its own settings page, and which is in front. The apps are
    /// the first six of the desktop (Plans, Carriers, Drones, Surveys, System settings, Everything). Positions are the window's top left in laptop-screen
    /// units (y going down as a negative number).
    /// </summary>
    public static class LaptopWindows
    {
        public const int Count = 6;
        public const float Native = 720f, NativeHeight = 544f;     // a window as laid out in windows.xml
        public const float WinScale = 0.68f;                       // opened as a smaller window; maximized fills the screen (a little stretched)
        public const float ScreenLeft = -26f, ScreenRight = 748f, BarBottom = -26f, ScreenBottom = -638f;
        public const int BaseDepth = 60, DepthStep = 30;

        public static readonly string[] Titles = { "PLANS", "CARRIERS", "DRONES", "SURVEYS", "SYSTEM SETTINGS", "EVERYTHING DEPLOYED" };
        public static readonly bool[] Open = new bool[Count];
        public static readonly bool[] Max = new bool[Count];
        public static readonly bool[] Settings = new bool[Count];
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
            return Max[a] ? (ScreenRight - ScreenLeft) / Native : WinScale;
        }

        public static float ScaleY(int a)
        {
            return Max[a] ? (BarBottom - ScreenBottom) / NativeHeight : WinScale;
        }

        /// <summary>Where the window's top left is, with the window kept on the screen and under the top bar (a maximized one sits in the middle).</summary>
        public static void Place(int a, out float x, out float y)
        {
            var w = Native * ScaleX(a);
            var h = NativeHeight * ScaleY(a);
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

            Front(a);
        }

        public static void Close(int a)
        {
            Open[a] = false;
            Settings[a] = false;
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

        public static bool IsFront(int a)
        {
            return Order.Count > 0 && Order[Order.Count - 1] == a;
        }
    }
}

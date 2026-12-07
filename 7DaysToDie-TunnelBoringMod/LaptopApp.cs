using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// One app on the laptop: its id, the caption under its desktop icon, its window title and native size, and what is special about it. The laptop's
    /// arrays (icon positions, window state) are still indexed by <see cref="Index"/> (windows.xml names its widgets win0..7, grpIc0..8), but code names apps
    /// through these descriptors and the saved layout is keyed by <see cref="Id"/>, so apps can be added, moved to another mod, or reordered without
    /// renumbering anything in the code or in the saved file. Apps with no window of their own (the game map) have <see cref="HasWindow"/> false; they sort after the windowed ones.
    /// </summary>
    public sealed class LaptopApp
    {
        public LaptopApp(string id, string caption, string title, float nativeW, float nativeH, bool bigScale, bool hasWindow = true)
        {
            Id = id;
            Caption = caption;
            Title = title;
            NativeW = nativeW;
            NativeH = nativeH;
            BigScale = bigScale;
            HasWindow = hasWindow;
        }

        public string Id { get; }

        /// <summary>The text under the desktop icon and in the start menu.</summary>
        public string Caption { get; }

        /// <summary>The window's title bar text.</summary>
        public string Title { get; }

        /// <summary>The window as laid out in windows.xml.</summary>
        public float NativeW { get; }

        public float NativeH { get; }

        /// <summary>Opens at the larger window scale (the apps that show a map or a panel).</summary>
        public bool BigScale { get; }

        public bool HasWindow { get; }

        /// <summary>Slot in the laptop's arrays, set once when the list is built.</summary>
        public int Index { get; internal set; }

        /// <summary>Runs when the app's window is closed.</summary>
        public Action OnClose { get; set; }
    }

    /// <summary>The laptop's apps, in desktop order.</summary>
    public static class LaptopApps
    {
        public static readonly LaptopApp Plans = new LaptopApp("plans", "PLANS", "PLANS", 720f, 544f, false);
        public static readonly LaptopApp Carriers = new LaptopApp("carriers", "CARRIERS", "CARRIERS", 880f, 704f, true);
        public static readonly LaptopApp Drones = new LaptopApp("drones", "DRONES", "DRONES", 720f, 544f, false);
        public static readonly LaptopApp Surveys = new LaptopApp("surveys", "SURVEYS", "SURVEYS", 720f, 544f, false);
        public static readonly LaptopApp Settings = new LaptopApp("settings", "SETTINGS", "SYSTEM SETTINGS", 720f, 544f, false);
        public static readonly LaptopApp Everything = new LaptopApp("everything", "EVERYTHING", "EVERYTHING DEPLOYED", 720f, 544f, false);
        public static readonly LaptopApp Map = new LaptopApp("map", "MAP", "TERMINAL MAP", 780f, 560f, true);
        public static readonly LaptopApp Shafts = new LaptopApp("shafts", "SHAFTS", "SHAFT DIGGERS", 880f, 704f, true);
        /// <summary>The desktop icon that opens the game's own map: no window of its own.</summary>
        public static readonly LaptopApp GameMap = new LaptopApp("gamemap", "GAME MAP", "GAME MAP", 0f, 0f, false, false);

        /// <summary>Every app, windowed ones first (their index is the window's slot), then the window-less ones.</summary>
        public static readonly IReadOnlyList<LaptopApp> All = Build();

        /// <summary>How many apps have a window.</summary>
        public static readonly int WindowCount = CountWindows();

        private static LaptopApp[] Build()
        {
            var all = new[] { Plans, Carriers, Drones, Surveys, Settings, Everything, Map, Shafts, GameMap };
            for (var i = 0; i < all.Length; i++)
            {
                all[i].Index = i;
            }

            return all;
        }

        private static int CountWindows()
        {
            var n = 0;
            foreach (var a in All)
            {
                if (a.HasWindow)
                {
                    n++;
                }
            }

            return n;
        }

        public static int Count => All.Count;

        /// <summary>The app with this id, or null.</summary>
        public static LaptopApp ById(string id)
        {
            foreach (var a in All)
            {
                if (a.Id == id)
                {
                    return a;
                }
            }

            return null;
        }
    }
}

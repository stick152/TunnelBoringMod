using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>The laptop apps TBM brings, with what they do when something asks the laptop to open them. Registered from InitMod.</summary>
    internal static class TbmApps
    {
        public static readonly LaptopApp Plans = new LaptopApp("plans", "PROJECTS", "PROJECTS", 720f, 544f, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_quest", WindowName = "windowTbmPlans", GroupName = "tbmPlans" };
        public static readonly LaptopApp Carriers = new LaptopApp("carriers", "CARRIERS", "CARRIERS", 880f, 662f, true) { Software = "tbmSoftware", Icon = "ui_game_symbol_minibike", WindowName = "windowTbmCarriers", GroupName = "tbmCarriers" };
        public static readonly LaptopApp Drones = new LaptopApp("drones", "DRONES", "DRONES", 720f, 544f, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_drone", WindowName = "windowTbmDrones", GroupName = "tbmDrones" };
        public static readonly LaptopApp Surveys = new LaptopApp("surveys", "SURVEYS", "SURVEYS", 720f, 544f, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_search", WindowName = "windowTbmSurveys", GroupName = "tbmSurveys" };
        public static readonly LaptopApp Map = new LaptopApp("map", "MAP", "TERMINAL MAP", 780f, 560f, true) { Software = "tbmSoftware", Icon = "ui_game_symbol_map", WindowName = "windowTbmMap", GroupName = "tbmMap" };
        public static readonly LaptopApp Shafts = new LaptopApp("shafts", "SHAFTS", "SHAFT DIGGERS", 880f, 680f, true) { Software = "tbmSoftware", Icon = "ui_game_symbol_map_cave", WindowName = "windowTbmShafts", GroupName = "tbmShafts" };
        /// <summary>The desktop icon that opens the game's own map: no window of its own.</summary>

        /// <summary>The window scale of an app that has nothing to show (a window with content is FullScale).</summary>
        private const float EmptyScale = 0.5f;

        /// <summary>The window scale of Carriers and Shaft Diggers when they have something to show (the laptop screen is 774 wide; their windows are 880 native).</summary>
        private const float FullScale = 0.64f;

        /// <summary>Registers TBM's apps, and the shell's two, in the desktop order the window XML still expects.</summary>
        public static void Register()
        {
            Carriers.ScaleHint = () => CarriersApp.HasCarrier() ? FullScale : EmptyScale;   // a small window while there is nothing to show
            Shafts.ScaleHint = () => ShaftDiggers.List.Count > 0 ? FullScale : EmptyScale;
            Carriers.OnOpen = id => CarriersApp.Choose((int)id);
            Shafts.OnOpen = id => ShaftsApp.Choose((int)id);
            Surveys.OnOpen = plan =>
            {
                var p = plan as Plan;
                if (p != null)
                {
                    ProjectRecords.SelectPlan(p);
                }
            };
            Map.OnOpen = target =>
            {
                var t = (MapTarget)target;
                MapApp.CenterOn(t.X, t.Z, t.Extent);
            };
            Drones.OnClose = () =>
            {
                DroneCam.Hide(); // the view is part of the Drones window: closing it closes the view
                GlobalSettings.Save();   // the app's settings boxes only set the value, so keep them when the window closes
            };
            Surveys.OnClose = () => GlobalSettings.Save();
            Carriers.Accent = new byte[] { 226, 120, 30 };
            Carriers.AccentSlot = 0;
            Shafts.Accent = new byte[] { 150, 104, 60 };
            Shafts.AccentSlot = 1;
            Drones.Accent = new byte[] { 40, 178, 190 };
            Drones.AccentSlot = 2;
            Map.Accent = new byte[] { 40, 200, 120 };
            Map.AccentSlot = 3;
            Plans.Accent = new byte[] { 90, 140, 214 };
            Plans.AccentSlot = 4;
            Surveys.Accent = new byte[] { 164, 112, 204 };
            Surveys.AccentSlot = 5;
            Surveys.CanMaximize = false;   // a fixed small list and report: a bigger window would only be a magnifier
            Carriers.RealMax = true;       // maximized: a live column (supplies, route) beside the panel
            Carriers.Relayout = CarriersApp.Relayout;
            Shafts.RealMax = true;         // maximized: longer lists, and a live column beside the digger panel
            Shafts.Relayout = ShaftsApp.Relayout;
            Plans.RealMax = true;          // maximized: the tree shows more rows
            Plans.Relayout = ProjectsApp.Relayout;
            Map.RealMax = true;            // maximized: more map at the same zoom
            Map.Relayout = (w, h) =>
            {
                var t = MapApp.TerminalNow;
                if (t != null)
                {
                    t.Relayout(w, h);
                }
            };
            Laptop.Register(Plans, Carriers, Drones, Surveys, Map, Shafts);
        }
    }
}

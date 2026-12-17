using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>The laptop apps TBM brings, with what they do when something asks the laptop to open them. Registered from InitMod.</summary>
    internal static class TbmApps
    {
        public static readonly LaptopApp Plans = new LaptopApp("plans", "PROJECTS", "PROJECTS", 720f, 544f, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_quest", WindowName = "windowTbmPlans", GroupName = "tbmPlans" };
        public static readonly LaptopApp Carriers = new LaptopApp("carriers", "CARRIERS", "CARRIERS", 880f, 704f, true) { Software = "tbmSoftware", Icon = "ui_game_symbol_minibike", WindowName = "windowTbmCarriers", GroupName = "tbmCarriers" };
        public static readonly LaptopApp Drones = new LaptopApp("drones", "DRONES", "DRONES", 720f, 544f, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_drone", WindowName = "windowTbmDrones", GroupName = "tbmDrones" };
        public static readonly LaptopApp Surveys = new LaptopApp("surveys", "SURVEYS", "SURVEYS", 720f, 544f, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_search", WindowName = "windowTbmSurveys", GroupName = "tbmSurveys" };
        public static readonly LaptopApp Map = new LaptopApp("map", "MAP", "TERMINAL MAP", 780f, 560f, true) { Software = "tbmSoftware", Icon = "ui_game_symbol_map", WindowName = "windowTbmMap", GroupName = "tbmMap" };
        public static readonly LaptopApp Shafts = new LaptopApp("shafts", "SHAFTS", "SHAFT DIGGERS", 880f, 704f, true) { Software = "tbmSoftware", Icon = "ui_game_symbol_map_cave", WindowName = "windowTbmShafts", GroupName = "tbmShafts" };
        /// <summary>The desktop icon that opens the game's own map: no window of its own.</summary>

        /// <summary>The window scale of an app that has nothing to show (the usual one is 0.8 for these apps).</summary>
        private const float EmptyScale = 0.5f;

        /// <summary>Registers TBM's apps, and the shell's two, in the desktop order the window XML still expects.</summary>
        public static void Register()
        {
            Carriers.ScaleHint = () => CarriersApp.HasCarrier() ? 0f : EmptyScale;   // a small window while there is nothing to show
            Shafts.ScaleHint = () => ShaftDiggers.List.Count > 0 ? 0f : EmptyScale;
            Carriers.OnOpen = id => CarriersApp.Choose((int)id);
            Shafts.OnOpen = id => ShaftsApp.Choose((int)id);
            Map.OnOpen = target =>
            {
                var t = (MapTarget)target;
                MapApp.CenterOn(t.X, t.Z, t.Extent);
            };
            Drones.OnClose = () =>
            {
                DroneCam.Hide(); // the view is part of the Drones window: closing it closes the view
            };
            Laptop.Register(Plans, Carriers, Drones, Surveys, Map, Shafts);
        }
    }
}

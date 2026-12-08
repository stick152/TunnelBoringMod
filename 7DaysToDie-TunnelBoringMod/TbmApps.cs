using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>The laptop apps TBM brings, with what they do when something asks the laptop to open them. Registered from InitMod.</summary>
    internal static class TbmApps
    {
        public static readonly LaptopApp Plans = new LaptopApp("plans", "PLANS", "PLANS", 720f, 544f, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_quest", WindowName = "windowTbmPlans", GroupName = "tbmPlans" };
        public static readonly LaptopApp Carriers = new LaptopApp("carriers", "CARRIERS", "CARRIERS", 880f, 704f, true) { Software = "tbmSoftware", Icon = "ui_game_symbol_minibike", WindowName = "windowTbmCarriers", GroupName = "tbmCarriers" };
        public static readonly LaptopApp Drones = new LaptopApp("drones", "DRONES", "DRONES", 720f, 544f, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_drone", WindowName = "windowTbmDrones", GroupName = "tbmDrones" };
        public static readonly LaptopApp Surveys = new LaptopApp("surveys", "SURVEYS", "SURVEYS", 720f, 544f, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_search", WindowName = "windowTbmSurveys", GroupName = "tbmSurveys" };
        public static readonly LaptopApp Map = new LaptopApp("map", "MAP", "TERMINAL MAP", 780f, 560f, true) { Software = "tbmSoftware", Icon = "ui_game_symbol_map", WindowName = "windowTbmMap", GroupName = "tbmMap" };
        public static readonly LaptopApp Shafts = new LaptopApp("shafts", "SHAFTS", "SHAFT DIGGERS", 880f, 704f, true) { Software = "tbmSoftware", Icon = "ui_game_symbol_map_cave", WindowName = "windowTbmShafts", GroupName = "tbmShafts" };
        /// <summary>The desktop icon that opens the game's own map: no window of its own.</summary>
        public static readonly LaptopApp GameMap = new LaptopApp("gamemap", "GAME MAP", "GAME MAP", 0f, 0f, false, false) { Software = "tbmSoftware", Icon = "ui_game_symbol_compass" };

        /// <summary>Registers TBM's apps, and the shell's two, in the desktop order the window XML still expects.</summary>
        public static void Register()
        {
            Carriers.OnOpen = id => CarriersApp.Choose((int)id);
            Shafts.OnOpen = id => ShaftsApp.Choose((int)id);
            Map.OnOpen = target =>
            {
                var t = (MapTarget)target;
                MapApp.CenterOn(t.X, t.Z, t.Extent);
            };
            GameMap.OnOpen = _ =>
            {
                // the desktop icon for the game's own map: the laptop closes, the map opens in TBM mode, and closing it brings the laptop back
                var ui = LocalPlayerUI.GetUIForPrimaryPlayer();
                if (ui == null)
                {
                    return;
                }

                TbmMode.ReturnToLaptop = true;
                TbmMode.LaptopMap = true;
                Laptop.CloseWindow(ui);
                XUiC_WindowSelector.OpenSelectorAndWindow(ui.entityPlayer, "map");
            };
            Drones.OnClose = () =>
            {
                DroneCam.Hide(); // the view is part of the Drones window: closing it closes the view
            };
            Laptop.Register(Plans, Carriers, Drones, Surveys, Map, Shafts, GameMap);
        }
    }
}

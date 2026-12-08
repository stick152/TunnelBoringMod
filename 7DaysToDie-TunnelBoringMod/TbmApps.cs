using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>The laptop apps TBM brings, with what they do when something asks the laptop to open them. Registered from InitMod.</summary>
    internal static class TbmApps
    {
        public static readonly LaptopApp Plans = new LaptopApp("plans", "PLANS", "PLANS", 720f, 544f, false) { WindowName = "windowTbmPlans", GroupName = "tbmPlans" };
        public static readonly LaptopApp Carriers = new LaptopApp("carriers", "CARRIERS", "CARRIERS", 880f, 704f, true) { WindowName = "windowTbmCarriers", GroupName = "tbmCarriers" };
        public static readonly LaptopApp Drones = new LaptopApp("drones", "DRONES", "DRONES", 720f, 544f, false) { WindowName = "windowTbmDrones", GroupName = "tbmDrones" };
        public static readonly LaptopApp Surveys = new LaptopApp("surveys", "SURVEYS", "SURVEYS", 720f, 544f, false) { WindowName = "windowTbmSurveys", GroupName = "tbmSurveys" };
        public static readonly LaptopApp Map = new LaptopApp("map", "MAP", "TERMINAL MAP", 780f, 560f, true) { WindowName = "windowTbmMap", GroupName = "tbmMap" };
        public static readonly LaptopApp Shafts = new LaptopApp("shafts", "SHAFTS", "SHAFT DIGGERS", 880f, 704f, true) { WindowName = "windowTbmShafts", GroupName = "tbmShafts" };
        /// <summary>The desktop icon that opens the game's own map: no window of its own.</summary>
        public static readonly LaptopApp GameMap = new LaptopApp("gamemap", "GAME MAP", "GAME MAP", 0f, 0f, false, false);

        /// <summary>Registers TBM's apps, and (until the shell moves to its own mod) the shell's two, in the desktop order the window XML still expects.</summary>
        public static void Register()
        {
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
            Laptop.Register(Plans, Carriers, Drones, Surveys, ShellApps.Settings, ShellApps.Everything, Map, Shafts, GameMap);
        }
    }

    /// <summary>The two apps the laptop shell itself provides (they move to the shell's mod with it).</summary>
    internal static class ShellApps
    {
        public static readonly LaptopApp Settings = new LaptopApp("settings", "SETTINGS", "SYSTEM SETTINGS", 720f, 544f, false) { WindowName = "windowTbmSettings", GroupName = "tbmSettings" };
        public static readonly LaptopApp Everything = new LaptopApp("everything", "EVERYTHING", "EVERYTHING DEPLOYED", 720f, 544f, false) { WindowName = "windowTbmEverything", GroupName = "tbmEverything" };
    }
}

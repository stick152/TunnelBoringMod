namespace TunnelBoringMod
{
    /// <summary>
    /// The mod's layer on the map (route overlay, menu rows, plan placing, survey dots, hover readouts) is only there in TBM mode: the player is riding a
    /// carrier, or holds the handheld laptop (not built yet). Outside it the map is the game's own, so the mod never gets in the way of other mods
    /// that change the map. "tbm map on" forces the mode for testing and for play before the laptop exists.
    /// </summary>
    public static class TbmMode
    {
        public const string LaptopName = "tbmLaptop";
        public static bool Forced;
        public static bool LaptopMap; // the map was opened with the laptop (the M key never makes the TBM map unless riding a carrier)

        public static bool Active
        {
            get
            {
                if (Forced || SurveyFlight.Flying)
                {
                    return true;
                }

                var world = GameManager.Instance != null ? GameManager.Instance.World : null;
                var player = world != null ? world.GetPrimaryPlayer() : null;
                if (player == null)
                {
                    return false;
                }

                return CarrierInfo.IsCarrier(player.AttachedToEntity as EntityVehicle) || HoldingLaptop(player);
            }
        }

        private static bool mapSeen;
        private static float setAt = -1f;

        /// <summary>
        /// Every frame (game update): the laptop's map mode ends when its map closes. It used to end in the map area's own update, which does not run once the map is closed, so a map opened with
        /// the laptop once left the mode on and the M key then showed the TBM map.
        /// </summary>
        public static void Watch()
        {
            WatchLaptopMap();
            if (laptopMapWas && !LaptopMap)
            {
                PendingLaptop = ReturnToLaptop; // the game map the laptop opened has closed
                ReturnToLaptop = false;
            }

            laptopMapWas = LaptopMap;
            if (PendingLaptop)
            {
                PendingLaptop = false;
                var w = GameManager.Instance != null ? GameManager.Instance.World : null;
                var p = w != null ? w.GetPrimaryPlayer() : null;
                var u = p != null ? LocalPlayerUI.GetUIForPlayer(p) : null;
                if (u != null && !u.windowManager.IsWindowOpen("map") && !u.windowManager.IsWindowOpen(XUiC_TbmMap.Group))
                {
                    u.windowManager.Open(XUiC_TbmLaptop.Group, true); // back to the laptop screen we came from
                }
            }
        }

        /// <summary>Set when the laptop opens a map: closing that map brings the laptop back (on the page it was on). A map opened any other way just closes.</summary>
        public static bool ReturnToLaptop;
        /// <summary>Open the laptop on the next frame (set when the terminal map closes; a window is not opened from inside another's close).</summary>
        public static bool PendingLaptop;
        private static bool laptopMapWas;

        private static void WatchLaptopMap()
        {
            if (!LaptopMap)
            {
                mapSeen = false;
                setAt = -1f;
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            var ui = player != null ? LocalPlayerUI.GetUIForPlayer(player) : null;
            if (ui == null)
            {
                LaptopMap = false;
                return;
            }

            if (setAt < 0f)
            {
                setAt = UnityEngine.Time.time;
            }

            if (ui.windowManager.IsWindowOpen("map"))
            {
                mapSeen = true;
            }
            else if (mapSeen || UnityEngine.Time.time - setAt > 3f)
            {
                LaptopMap = false; // the map has closed (or never opened)
                mapSeen = false;
                setAt = -1f;
            }
        }

        private static bool HoldingLaptop(EntityPlayerLocal player)
        {
            return LaptopMap; // the laptop's own map: opened by using it, over when that map closes
        }
    }
}

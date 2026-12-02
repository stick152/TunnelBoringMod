namespace TunnelBoringMod
{
    /// <summary>
    /// The mod's layer on the map (route overlay, menu rows, plan placing, survey dots, hover readouts) is only there in TBM mode: the player is riding a
    /// carrier, or holds the handheld tablet (not built yet). Outside it the map is the game's own, so the mod never gets in the way of other mods
    /// that change the map. "tbm map on" forces the mode for testing and for play before the tablet exists.
    /// </summary>
    public static class TbmMode
    {
        public const string TabletName = "tbmTablet";
        public static bool Forced;
        public static bool TabletMap; // the map was opened with the tablet (the M key never makes the TBM map unless riding a carrier)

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

                return CarrierInfo.IsCarrier(player.AttachedToEntity as EntityVehicle) || HoldingTablet(player);
            }
        }

        private static bool mapSeen;
        private static float setAt = -1f;

        /// <summary>
        /// Every frame (game update): the tablet's map mode ends when its map closes. It used to end in the map area's own update, which does not run once the map is closed, so a map opened with
        /// the tablet once left the mode on and the M key then showed the TBM map.
        /// </summary>
        public static void Watch()
        {
            if (!TabletMap)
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
                TabletMap = false;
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
                TabletMap = false; // the map has closed (or never opened)
                mapSeen = false;
                setAt = -1f;
            }
        }

        private static bool HoldingTablet(EntityPlayerLocal player)
        {
            return TabletMap; // the tablet's own map: opened by using it, over when that map closes
        }
    }
}

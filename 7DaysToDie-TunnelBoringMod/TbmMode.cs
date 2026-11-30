namespace TunnelBoringMod
{
    /// <summary>
    /// The mod's layer on the map (route overlay, menu rows, plan placing, survey dots, hover readouts) is only there in TBM mode: the player is riding a
    /// carrier, or holds the handheld tablet (not built yet). Outside it the map is the game's own, so the mod never gets in the way of other mods
    /// that change the map. "tbm map on" forces the mode for testing and for play before the tablet exists.
    /// </summary>
    public static class TbmMode
    {
        public static bool Forced;

        public static bool Active
        {
            get
            {
                if (Forced)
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

        private static bool HoldingTablet(EntityPlayerLocal player)
        {
            return false; // the handheld tablet is a later slice
        }
    }
}

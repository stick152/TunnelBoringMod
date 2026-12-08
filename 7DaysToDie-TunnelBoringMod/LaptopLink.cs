using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>
    /// How the rest of TBM reaches the laptop: ask it to open an app (the carrier's panel, a digger, a place on the map), and fall back to the machine's own
    /// terminal when no laptop is installed or the player is not holding one.
    /// </summary>
    internal static class LaptopLink
    {
        /// <summary>The Carriers app with this carrier chosen (the terminal map's menu on a carrier).</summary>
        public static void ShowCarrier(int entityId)
        {
            Laptop.Open("carriers", entityId);
        }

        /// <summary>The Carriers app with this carrier chosen, opening the laptop first when it is not open (the carrier's radial menu).</summary>
        public static void OpenCarrier(EntityPlayerLocal player, int entityId)
        {
            Laptop.Open("carriers", entityId, player);
        }

        /// <summary>The Shafts app with this digger chosen. From the laptop itself (the terminal map) it just fronts the app; from the game map it opens the laptop first.</summary>
        public static void ShowDigger(int diggerId, EntityPlayerLocal player = null)
        {
            Laptop.Open("shafts", diggerId, player);
        }

        /// <summary>Shows the terminal map app centred on a place, <paramref name="extent"/> metres across.</summary>
        public static bool ShowMapAt(float x, float z, float extent)
        {
            return Laptop.Open("map", new MapTarget { X = x, Z = z, Extent = extent });
        }

        /// <summary>A carrier's own panel (or the laptop at Carriers when the player holds one).</summary>
        public static void OpenCarrierPanel(EntityPlayerLocal player, int entityId)
        {
            if (Laptop.Holds(player))
            {
                OpenCarrier(player, entityId);
            }
            else
            {
                XUiC_TbmUnit.OpenCarrier(player, entityId); // the machine's own terminal (its own window)
            }
        }

        /// <summary>A shaft digger's own panel (or the laptop at Shafts when the player holds one).</summary>
        public static void OpenDiggerPanel(EntityPlayerLocal player, int diggerId)
        {
            if (Laptop.Holds(player))
            {
                ShowDigger(diggerId, player);
            }
            else
            {
                XUiC_TbmUnit.OpenDigger(player, diggerId); // the machine's own terminal
            }
        }
    }

    /// <summary>The laptop shell's side of <see cref="Laptop"/> (it moves into the shell's own mod with the shell).</summary>
    internal sealed class LaptopShell : ILaptopShell
    {
        public void Show(LaptopApp app, EntityPlayerLocal player)
        {
            LaptopWindows.Show(app.Index);
            XUiC_TbmLaptop.RefreshAll();
            if (player != null && !player.PlayerUI.windowManager.IsWindowOpen(XUiC_TbmLaptop.Group))
            {
                player.PlayerUI.windowManager.Open(XUiC_TbmLaptop.Group, true);
            }
        }

        public bool Holds(EntityPlayerLocal player)
        {
            var item = player != null && player.inventory != null ? player.inventory.holdingItem : null;
            return item != null && item.GetItemName() == TbmMode.LaptopName;
        }
    }
}

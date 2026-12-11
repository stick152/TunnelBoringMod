using FieldbookCore;
using HarmonyLib;

namespace Fieldbook
{
    /// <summary>
    /// A "Laptop" entry on the game's main radial (the one with the map, crafting and the rest), for opening the laptop where the item cannot be used: in a vehicle's seat.
    /// Shown while the player carries a laptop on the toolbelt or in the bag. The game's radial (<c>XUiC_Radial.SetupMenuData</c>) has 13 places and uses command
    /// indexes 0 to 9, so ours is 10: the menu handler is passed it too, and answers anything it does not know with the crafting window, so it is taken first.
    /// </summary>
    internal static class LaptopRadial
    {
        public const int Command = 10;

        /// <summary>A laptop on the toolbelt or in the bag, by name: the game's item count skips an item with mods installed, and the laptop takes modules.</summary>
        public static bool Carries(EntityPlayerLocal p)
        {
            if (p == null || p.inventory == null)
            {
                return false;
            }

            for (var i = 0; i < p.inventory.Length; i++)
            {
                if (IsLaptop(p.inventory.GetStackAt(i)))
                {
                    return true;
                }
            }

            var found = false;
            p.bag.PerformActionOnSlots(s => found |= IsLaptop(s));
            return found;
        }

        private static bool IsLaptop(ItemStack s)
        {
            return s != null && !s.IsEmpty() && s.itemValue.ItemClass != null && s.itemValue.ItemClass.GetItemName() == FbShell.ItemName;
        }
    }

    [HarmonyPatch(typeof(XUiC_Radial), nameof(XUiC_Radial.SetupMenuData))]
    public static class LaptopRadialSetupPatch
    {
        public static void Postfix(XUiC_Radial __instance)
        {
            var player = __instance.xui.playerUI.entityPlayer;
            if (Laptop.Shell == null || !LaptopRadial.Carries(player))
            {
                return;
            }

            __instance.CreateRadialEntry(LaptopRadial.Command, "ui_game_symbol_computer", "UIAtlas", "", Localization.Get("fbRadialLaptop"));
            __instance.updateRadialButtonPositions(); // the places are spread by how many there are, which the game worked out before ours was added
        }
    }

    [HarmonyPatch(typeof(XUiC_Radial), nameof(XUiC_Radial.handleMenuCommand))]
    public static class LaptopRadialCommandPatch
    {
        public static bool Prefix(XUiC_Radial _sender, int _commandIndex)
        {
            if (_commandIndex != LaptopRadial.Command)
            {
                return true;
            }

            Laptop.OpenWindow(_sender.xui.playerUI);
            return false;
        }
    }
}

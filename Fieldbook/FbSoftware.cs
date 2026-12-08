using FieldbookCore;

namespace Fieldbook
{
    /// <summary>Which apps the held laptop has: an app that names a software disk (<see cref="LaptopApp.Software"/>) needs that modifier installed in the laptop item.</summary>
    internal static class FbSoftware
    {
        public static bool Has(LaptopApp app)
        {
            if (app == null || string.IsNullOrEmpty(app.Software))
            {
                return true;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            var item = player != null && player.inventory != null ? player.inventory.holdingItemItemValue : null;
            if (item == null || item.ItemClass == null || item.ItemClass.GetItemName() != FbShell.ItemName)
            {
                return true; // not a held laptop (a console command, a window opened some other way): nothing to check against
            }

            for (var i = 0; i < item.ModificationCount; i++)
            {
                var mod = item.GetModification(i);
                if (mod != null && !mod.IsEmpty() && mod.ItemClass != null && mod.ItemClass.GetItemName() == app.Software)
                {
                    return true;
                }
            }

            return false;
        }
    }
}

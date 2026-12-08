using FieldbookCore;

namespace Fieldbook
{
    /// <summary>The laptop shell's side of <see cref="Laptop"/>: what the rest of the game (and every app) asks the shell to do.</summary>
    internal sealed class FbShell : ILaptopShell
    {
        /// <summary>The laptop item.</summary>
        public const string ItemName = "fieldbookLaptop";

        public string Group => XUiC_FbLaptop.Group;

        public ILaptopHost Host => XUiC_FbLaptop.CurrentHost;

        public void Show(LaptopApp app, EntityPlayerLocal player)
        {
            LaptopWindows.Show(app.Index);
            XUiC_FbLaptop.RefreshAll();
            if (player != null && !player.PlayerUI.windowManager.IsWindowOpen(Group))
            {
                player.PlayerUI.windowManager.Open(Group, true);
            }
        }

        public bool Holds(EntityPlayer player)
        {
            var item = player != null && player.inventory != null ? player.inventory.holdingItem : null;
            return item != null && item.GetItemName() == ItemName;
        }

        public void RefreshAll()
        {
            XUiC_FbLaptop.RefreshAll();
        }

        public void BeginDrag(int app)
        {
            if (LaptopWindowsUi.Active != null)
            {
                LaptopWindowsUi.Active.BeginDrag(app);
            }
        }

        public void EndDrag()
        {
            if (LaptopWindowsUi.Active != null)
            {
                LaptopWindowsUi.Active.EndDrag();
            }
        }
    }
}

using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>The Shafts app as a window of its own: the list of shaft diggers and the digger's panel. It is the host of the panel inside it (<see cref="IPanelHost"/>).</summary>
    [Preserve]
    public class XUiC_TbmShafts : XUiC_TbmAppWindow, IPanelHost
    {
        private readonly ShaftsApp ui = new ShaftsApp();

        protected override LaptopApp AppDesc => TbmApps.Shafts;

        protected override LaptopAppUi AppUi => ui;

        bool IPanelHost.IsShown(PanelKind kind)
        {
            return kind == PanelKind.Digger && AppShowing;
        }

        void IPanelHost.RequestClose()
        {
            xui.playerUI.windowManager.Close(XUiC_TbmLaptop.Group);
        }

        bool IPanelHost.ShowMap(float x, float z, float extent)
        {
            return MapApp.ShowAt(x, z, extent);
        }
    }
}

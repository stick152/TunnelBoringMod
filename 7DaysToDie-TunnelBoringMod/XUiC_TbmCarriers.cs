using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The Carriers app as a window of its own: the carrier list, the carrier panel and the settings page. It is the host of the carrier panel inside it
    /// (<see cref="IPanelHost"/>): the panel works while this app is showing its main page.
    /// </summary>
    [Preserve]
    public class XUiC_TbmCarriers : XUiC_TbmAppWindow, IPanelHost
    {
        private readonly CarriersApp ui = new CarriersApp();

        protected override LaptopApp AppDesc => TbmApps.Carriers;

        protected override LaptopAppUi AppUi => ui;

        bool IPanelHost.IsShown(PanelKind kind)
        {
            return kind == PanelKind.Carrier && AppShowing && AppOnMainPage;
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

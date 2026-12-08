using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>The Drones app as a window of its own: the drone's picture and minimap, the view buttons, and the settings page. Full screen is the window maximised.</summary>
    [Preserve]
    public class XUiC_TbmDrones : XUiC_TbmAppWindow
    {
        private readonly DronesApp ui = new DronesApp();

        protected override LaptopApp AppDesc => TbmApps.Drones;

        protected override LaptopAppUi AppUi => ui;
    }
}

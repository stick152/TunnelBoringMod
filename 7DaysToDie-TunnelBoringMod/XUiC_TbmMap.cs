using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>The Map app as a window of its own: the terminal map and its context menu.</summary>
    [Preserve]
    public class XUiC_TbmMap : XUiC_TbmAppWindow
    {
        private readonly MapApp ui = new MapApp();

        protected override LaptopApp AppDesc => TbmApps.Map;

        protected override LaptopAppUi AppUi => ui;
    }
}

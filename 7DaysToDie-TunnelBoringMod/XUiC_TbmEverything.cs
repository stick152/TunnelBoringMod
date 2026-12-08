using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>The Everything app as a window of its own.</summary>
    [Preserve]
    public class XUiC_TbmEverything : XUiC_TbmAppWindow
    {
        private readonly EverythingApp ui = new EverythingApp();

        protected override LaptopApp AppDesc => ShellApps.Everything;

        protected override LaptopAppUi AppUi => ui;
    }
}

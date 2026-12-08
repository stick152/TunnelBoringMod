using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>The System settings app as a window of its own.</summary>
    [Preserve]
    public class XUiC_TbmSettings : XUiC_TbmAppWindow
    {
        private readonly SettingsApp ui = new SettingsApp();

        protected override LaptopApp AppDesc => ShellApps.Settings;

        protected override LaptopAppUi AppUi => ui;
    }
}

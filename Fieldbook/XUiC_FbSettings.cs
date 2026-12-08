using FieldbookCore;
using UnityEngine.Scripting;

namespace Fieldbook
{
    /// <summary>The System settings app as a window of its own.</summary>
    [Preserve]
    public class XUiC_FbSettings : XUiC_AppWindow
    {
        private readonly SettingsApp ui = new SettingsApp();

        protected override LaptopApp AppDesc => FbApps.Settings;

        protected override LaptopAppUi AppUi => ui;
    }
}

using FieldbookCore;
using UnityEngine.Scripting;

namespace Fieldbook
{
    /// <summary>The Everything app as a window of its own.</summary>
    [Preserve]
    public class XUiC_FbEverything : XUiC_AppWindow
    {
        private readonly EverythingApp ui = new EverythingApp();

        protected override LaptopApp AppDesc => FbApps.Everything;

        protected override LaptopAppUi AppUi => ui;
    }
}

using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>The Projects app as a window of its own: the frame comes from the <c>tbmLaptopChrome</c> template, the body is the plans list and buttons.</summary>
    [Preserve]
    public class XUiC_TbmProjects : XUiC_AppWindow
    {
        private readonly ProjectsApp ui = new ProjectsApp();

        protected override LaptopApp AppDesc => TbmApps.Plans;

        protected override LaptopAppUi AppUi => ui;
    }
}

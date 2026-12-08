using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>The Plans app as a window of its own: the frame comes from the <c>tbmLaptopChrome</c> template, the body is the plans list and buttons.</summary>
    [Preserve]
    public class XUiC_TbmPlans : XUiC_TbmAppWindow
    {
        private readonly PlansApp ui = new PlansApp();

        protected override LaptopApp AppDesc => TbmApps.Plans;

        protected override LaptopAppUi AppUi => ui;
    }
}

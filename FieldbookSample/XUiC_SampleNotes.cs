using FieldbookCore;
using UnityEngine.Scripting;

namespace FieldbookSample
{
    /// <summary>The window of the sample app (the XML names it as FieldbookSample.SampleNotes).</summary>
    [Preserve]
    public class XUiC_SampleNotes : XUiC_AppWindow
    {
        private readonly SampleApp ui = new SampleApp();

        protected override LaptopApp AppDesc => SampleApp.Desc;

        protected override LaptopAppUi AppUi => ui;
    }
}

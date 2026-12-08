using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>The Surveys app as a window of its own: the list of surveyed plans, the survey card, the ORE, SURVEY AGAIN and DELETE buttons, and the settings page.</summary>
    [Preserve]
    public class XUiC_TbmSurveys : XUiC_TbmAppWindow
    {
        private readonly SurveysApp ui = new SurveysApp();

        protected override LaptopApp AppDesc => TbmApps.Surveys;

        protected override LaptopAppUi AppUi => ui;
    }
}

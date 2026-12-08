using FieldbookCore;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The Plans app as a window of its own (slice 4b spike): the frame comes from the <c>tbmLaptopChrome</c> template, the body is the plans list and buttons.
    /// The laptop opens this window with itself and places, scales and layers it; the app code is <see cref="PlansApp"/>, unchanged.
    /// </summary>
    [Preserve]
    public class XUiC_TbmPlans : XUiController
    {
        // Made with the controller: the game asks for bindings while it parses the XML, before Init, and a binding nobody answers then stays unanswered.
        private readonly PlansApp ui = new PlansApp();
        private readonly LaptopChrome chrome = new LaptopChrome(TbmApps.Plans);
        private AppWindowHost host;

        public override void Init()
        {
            base.Init();
            host = new AppWindowHost(this);
            chrome.Attach(this);
            ui.Init(host);
            Laptop.RegisterUi(ui);
        }

        public override void OnOpen()
        {
            base.OnOpen();
            host.ReloadSettings();
            RefreshBindings();
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            chrome.Update();
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            if (chrome.Binding(bindingName, ref value))
            {
                return true;
            }

            if (bindingName == "tbmtext")
            {
                value = chrome.Showing ? ui.Text() : "";
                return true;
            }

            if (RowList.Binding(this, ref value, bindingName))
            {
                return true;
            }

            if (ui.Binding(bindingName, ref value))
            {
                return true;
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

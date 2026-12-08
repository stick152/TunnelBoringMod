using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>
    /// The controller of a laptop app that is a window of its own (slice 4b): it wires the frame (<c>tbmLaptopChrome</c>), gives the app its host, and answers
    /// the frame's bindings, the list bindings and the app's own. A subclass names its app and creates its app UI (both in field initialisers: the game asks
    /// for bindings while it parses the XML, before <c>Init</c>, and a binding nobody answers then stays unanswered).
    /// Written to move into FieldbookCore once the apps are all through it.
    /// </summary>
    public abstract class XUiC_TbmAppWindow : XUiController
    {
        private LaptopChrome chromeObj;
        private AppWindowHost hostObj;

        /// <summary>The app's descriptor.</summary>
        protected abstract LaptopApp AppDesc { get; }

        /// <summary>The app's UI object (made with the controller).</summary>
        protected abstract LaptopAppUi AppUi { get; }

        private LaptopChrome Chrome
        {
            get
            {
                if (chromeObj == null)
                {
                    chromeObj = new LaptopChrome(AppDesc);
                }

                return chromeObj;
            }
        }

        /// <summary>The app is open and not put away.</summary>
        protected bool AppShowing => Chrome.Showing;

        /// <summary>The app is open and on its main page (not the settings page).</summary>
        protected bool AppOnMainPage => LaptopWindows.Open[AppDesc.Index] && !LaptopWindows.Settings[AppDesc.Index];

        public override void Init()
        {
            base.Init();
            hostObj = new AppWindowHost(this);
            Chrome.Attach(this);
            AppUi.Init(hostObj);
            Laptop.RegisterUi(AppUi);
        }

        public override void OnOpen()
        {
            base.OnOpen();
            hostObj.ReloadSettings();
            RefreshBindings();
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            Chrome.Update();
            if (hostObj != null)
            {
                AppUi.Update();
            }
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            if (Chrome.Binding(bindingName, ref value))
            {
                return true;
            }

            if (bindingName == "tbmtext")
            {
                value = Chrome.Showing ? AppUi.Text() : "";
                return true;
            }

            if (RowList.Binding(this, ref value, bindingName))
            {
                return true;
            }

            if (AppUi.Binding(bindingName, ref value))
            {
                return true;
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

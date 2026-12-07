namespace ToyAppZ
{
    public class ToyAppZApi : IModApi
    {
        public void InitMod(Mod modInstance)
        {
            Log.Out("[ToyAppZ] InitMod");
            ToyShell.Registry.Register("Z");
        }
    }

    public class XUiC_ToyAppZ : XUiController
    {
        private int clicks;

        public override void Init()
        {
            base.Init();
            var btn = GetChildById("btnTest") as XUiC_SimpleButton;
            Log.Out("[ToyAppZ] button found=" + (btn != null));
            if (btn != null)
            {
                btn.OnPressed += (_, __) => { btn.Text = "CLICKED " + (++clicks); Log.Out("[ToyAppZ] CLICK on " + (ViewComponent != null ? ViewComponent.ID : "?")); };
            }

            Log.Out("[ToyAppZ] controller Init; parent=" + (Parent != null ? Parent.GetType().Name : "none") + " id=" + (ViewComponent != null ? ViewComponent.ID : "?"));
        }
    }
}

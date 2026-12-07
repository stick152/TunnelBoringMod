namespace ToyAppA
{
    public class ToyAppAApi : IModApi
    {
        public void InitMod(Mod modInstance)
        {
            Log.Out("[ToyAppA] InitMod");
            ToyShell.Registry.Register("A");
        }
    }

    public class XUiC_ToyAppA : XUiController
    {
        private int clicks;

        public override void Init()
        {
            base.Init();
            var btn = GetChildById("btnTest") as XUiC_SimpleButton;
            Log.Out("[ToyAppA] button found=" + (btn != null));
            if (btn != null)
            {
                btn.OnPressed += (_, __) => { btn.Text = "CLICKED " + (++clicks); Log.Out("[ToyAppA] CLICK on " + (ViewComponent != null ? ViewComponent.ID : "?")); };
            }

            Log.Out("[ToyAppA] controller Init; parent=" + (Parent != null ? Parent.GetType().Name : "none") + " id=" + (ViewComponent != null ? ViewComponent.ID : "?"));
        }
    }
}

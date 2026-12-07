using ToyKernel;

namespace ToyChild
{
    public class ToyChildApi : IModApi
    {
        public void InitMod(Mod modInstance)
        {
            Log.Out($"[ToyChild] InitMod v{modInstance.Version}; binding to kernel api {Kernel.ApiVersion} at {Kernel.WhereAmI()}");
            Kernel.RegisterApp("ToyChild", "Hello");
        }
    }
}

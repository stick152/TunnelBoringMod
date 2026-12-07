using ToyKernel;

namespace ToyChildNaive
{
    /// <summary>No version guard: calls the v1 API directly. Shows what a v2 kernel does to it.</summary>
    public class ToyChildNaiveApi : IModApi
    {
        public void InitMod(Mod modInstance)
        {
            Log.Out("[ToyTest] ToyChildNaive calling Kernel.RegisterApp (v1 API) with no guard");
            Kernel.RegisterApp("ToyChildNaive", "Hello");
            Log.Out("[ToyTest] ToyChildNaive survived the call");
        }
    }
}

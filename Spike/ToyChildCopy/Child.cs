using ToyKernel;

namespace ToyChildCopy
{
    /// <summary>Wrongly ships its own copy of ToyKernel.dll; what does the game do?</summary>
    public class ToyChildCopyApi : IModApi
    {
        public void InitMod(Mod modInstance)
        {
            var asm = typeof(Kernel).Assembly;
            Log.Out($"[ToyTest] ToyChildCopy sees kernel {asm.GetName().Version} at '{asm.Location}', kernel-instance {Kernel.Instance}");
            Kernel.RegisterApp("ToyChildCopy", "Hello");
        }
    }
}

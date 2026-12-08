using System.Runtime.CompilerServices;
using FieldbookCore;

namespace FieldbookSample
{
    /// <summary>Mod entry point of the sample: registers one laptop app. Everything an app mod needs is here, in <c>SampleApp.cs</c>, in <c>XUiC_SampleNotes.cs</c> and in the XML.</summary>
    public class FieldbookSampleApi : IModApi
    {
        public const string ModId = "FieldbookSample";

        public void InitMod(Mod modInstance)
        {
            // The version guard in a method of its own: a missing kernel member throws when the calling method is compiled.
            if (!Kernel.IsCompatible(1))
            {
                Log.Error($"[{ModId}] NOT starting: needs FieldbookCore api 1.x, found {Kernel.ApiVersion}.");
                return;
            }

            Start(modInstance);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Start(Mod modInstance)
        {
            Kernel.RegisterChild(ModId, modInstance.Version.ToString());
            Laptop.Register(SampleApp.Desc);
            Log.Out($"[{ModId}] Loaded v{modInstance.Version}.");
        }
    }
}

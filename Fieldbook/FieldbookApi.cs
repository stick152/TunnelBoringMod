using System.Runtime.CompilerServices;
using FieldbookCore;
using HarmonyLib;

namespace Fieldbook
{
    /// <summary>Mod entry point of the laptop shell; the game finds the IModApi implementation in our assembly.</summary>
    public class FieldbookApi : IModApi
    {
        public const string ModId = "Fieldbook";

        public void InitMod(Mod modInstance)
        {
            // Version guard first, in a method of its own (see TunnelBoringModApi): a missing kernel member throws when the calling method is compiled.
            if (!Kernel.IsCompatible(1))
            {
                Log.Error($"[{ModId}] NOT starting: this build needs FieldbookCore api 1.x, found {Kernel.ApiVersion}. Update the FieldbookCore mod.");
                return;
            }

            Start(modInstance);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Start(Mod modInstance)
        {
            Log.Out($"[{ModId}] Loading v{modInstance.Version} from {modInstance.Path}");
            Kernel.RegisterChild(ModId, modInstance.Version.ToString());
            FbApps.Register();
            new Harmony("com.edwar.fieldbook").PatchAll(typeof(FieldbookApi).Assembly);
            Laptop.Shell = new FbShell();
            LaptopDevices.LinkProvider = LaptopSignal.LinkAt;
            PanelBase.LaptopConfirmRule = () => { ShellSettings.EnsureLoaded(); return ShellSettings.Confirm; };
            HoldRepeater.RegisterOwner(c => c is XUiC_FbLaptop || c is XUiC_AppWindow);
            if (FbSelfTest.Requested)
            {
                ModEvents.UnityUpdate.RegisterHandler((ref ModEvents.SUnityUpdateData _) => FbSelfTest.Tick());
            }

            ModEvents.GameUpdate.RegisterHandler((ref ModEvents.SGameUpdateData _) => { ShellSettings.Tick(); HeldLaptop.Tick(); LaptopAlerts.Tick(); });
            Log.Out($"[{ModId}] Loaded.");
        }
    }
}

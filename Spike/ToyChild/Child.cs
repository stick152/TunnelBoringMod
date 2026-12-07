using System.Runtime.CompilerServices;
using HarmonyLib;
using ToyKernel;

namespace ToyChild
{
    public class ToyChildApi : IModApi
    {
        public void InitMod(Mod modInstance)
        {
            // Version guard first. Body() is a separate method: a call to a missing kernel member throws when the
            // CALLING method is JIT-compiled, so it must not be in this method or the guard could never run.
            string kv = Kernel.ApiVersion;
            Log.Out($"[ToyChild] kernel api {kv}, kernel-instance {Kernel.Instance}");
            if (!kv.StartsWith("1."))
            {
                Log.Warning($"[ToyTest] ToyChild REFUSING to start: needs kernel api 1.x, found {kv}");
                return;
            }
            Body();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Body()
        {
            Kernel.RegisterApp("ToyChild", "Hello");
            Kernel.PatchAssembly(typeof(ToyChildApi).Assembly, "toy.child");
            ModEvents.GameStartDone.RegisterHandler(OnStart);
            Log.Out("[ToyTest] ToyChild started normally");
        }

        private static void OnStart(ref ModEvents.SGameStartDoneData _)
        {
            bool fired = HarmonyProbe.Fired; // read before our own lookup below can set it
            var yes = ItemClass.GetItemClass("toyChildItem", false);
            var no = ItemClass.GetItemClass("toyChildItemNeg", false);
            Log.Out($"[ToyTest] XML conditional true-branch item: {(yes != null ? "PRESENT" : "MISSING")}; false-branch item: {(no != null ? "PRESENT (wrong)" : "absent (right)")}");
            Log.Out($"[ToyTest] Harmony patch applied through the kernel fired during game load: {fired}");
        }
    }

    [HarmonyPatch(typeof(ItemClass), nameof(ItemClass.GetItemClass))]
    public static class HarmonyProbe
    {
        public static bool Fired;
        public static void Postfix() { Fired = true; }
    }
}

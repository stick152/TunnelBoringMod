using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace ToyKernel
{
    /// <summary>The shared surface children bind to. Lives in exactly one DLL (the core's folder).</summary>
    public static class Kernel
    {
        // A property, never a const: a const is baked into the child at compile time and could not detect a mismatch.
#if KERNEL_V2
        public static string ApiVersion => "2.0";
#else
        public static string ApiVersion => "1.0";
#endif
        public static readonly Guid Instance = Guid.NewGuid();
        private static readonly List<string> apps = new List<string>();

        public static IReadOnlyList<string> Apps => apps;

#if KERNEL_V2
        // Breaking change: v1's RegisterApp(owner, name) is gone.
        public static void RegisterApplication(string owner, string name, int slots)
        {
            apps.Add(owner + ":" + name);
            Log.Out($"[ToyKernel] app registered (v2): {owner}:{name}/{slots} (now {apps.Count}) kernel-instance {Instance}");
        }
#else
        public static void RegisterApp(string owner, string name)
        {
            apps.Add(owner + ":" + name);
            Log.Out($"[ToyKernel] app registered: {owner}:{name} (now {apps.Count}) kernel-instance {Instance}");
        }
#endif

        /// <summary>Patches another assembly's [HarmonyPatch] classes with the game's Harmony, on the child's behalf.</summary>
        public static void PatchAssembly(Assembly asm, string harmonyId)
        {
            new Harmony(harmonyId).PatchAll(asm);
            Log.Out($"[ToyKernel] Harmony PatchAll for {asm.GetName().Name} as {harmonyId}");
        }
    }

    public class ToyKernelApi : IModApi
    {
        public void InitMod(Mod modInstance)
        {
            Log.Out($"[ToyKernel] InitMod v{modInstance.Version}, api {Kernel.ApiVersion}, mod-path {modInstance.Path}, kernel-instance {Kernel.Instance}");
            Log.Out($"[ToyKernel] apps already registered by children that initialised first: {Kernel.Apps.Count}");
        }
    }
}

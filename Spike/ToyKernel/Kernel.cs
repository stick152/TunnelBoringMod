using System.Collections.Generic;
using System.Reflection;

namespace ToyKernel
{
    /// <summary>The shared surface children bind to. Lives in exactly one DLL (the core's folder).</summary>
    public static class Kernel
    {
        public const int ApiVersion = 1;
        private static readonly List<string> apps = new List<string>();

        public static IReadOnlyList<string> Apps => apps;

        public static void RegisterApp(string owner, string name)
        {
            apps.Add(owner + ":" + name);
            Log.Out($"[ToyKernel] app registered: {owner}:{name} (now {apps.Count})");
        }

        public static string WhereAmI() => Assembly.GetExecutingAssembly().Location;
    }

    public class ToyKernelApi : IModApi
    {
        public void InitMod(Mod modInstance)
        {
            Log.Out($"[ToyKernel] InitMod v{modInstance.Version}, api {Kernel.ApiVersion}, from {Kernel.WhereAmI()}");
            Log.Out($"[ToyKernel] apps already registered by children that initialised first: {Kernel.Apps.Count}");
        }
    }
}

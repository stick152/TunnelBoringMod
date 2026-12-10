using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;

namespace FieldbookCore
{
    /// <summary>
    /// The shared core every child mod binds to. It lives in exactly one DLL, in the kernel mod's own folder; a child references it with copy-local off and
    /// never ships a copy (a stray copy fails silently, see Documentation/Roadmap/Kernel.md). A child registers itself from its own InitMod; the kernel's own
    /// InitMod may run before or after the child's, so nothing here depends on that order.
    /// </summary>
    public static class Kernel
    {
        public const string ModId = "FieldbookCore";

        // A property, never a const: a const is baked into the child at compile time and could not detect a mismatch.
        // Major changes when a child built against the old one would break; minor when members are only added.
        public static string ApiVersion => "1.5";

        /// <summary>The oldest and newest major version a child built against this API can run on, as a check helper for children.</summary>
        public static bool IsCompatible(int wantedMajor)
        {
            return ApiVersion.StartsWith(wantedMajor + ".", StringComparison.Ordinal);
        }

        public struct Child
        {
            public string Name;
            public string Version;
        }

        private static readonly List<Child> children = new List<Child>();

        public static IReadOnlyList<Child> Children => children;

        /// <summary>A child announces itself (so the diag command can list it, and other children can ask what is installed).</summary>
        public static void RegisterChild(string name, string version)
        {
            for (var i = 0; i < children.Count; i++)
            {
                if (children[i].Name == name)
                {
                    return;
                }
            }

            children.Add(new Child { Name = name, Version = version });
            Log.Out("[" + ModId + "] Child registered: " + name + " " + version);
        }

        /// <summary>Is a mod with this ModInfo Name loaded (the game's own check; the same one the XML mod_loaded() condition uses).</summary>
        public static bool IsInstalled(string modName)
        {
            return ModManager.ModLoaded(modName);
        }

        /// <summary>Which mod's folder the loaded kernel assembly came from, for the stray-copy check.</summary>
        internal static string OwnerMod()
        {
            var mod = ModManager.GetModForAssembly(typeof(Kernel).Assembly);
            return mod != null ? mod.Name : "(none)";
        }

        /// <summary>How many loaded mod assemblies are called FieldbookCore. More than one means a child wrongly ships a copy.</summary>
        internal static int CountKernelAssemblies()
        {
            var n = 0;
            foreach (var asm in ModManager.GetLoadedAssemblies())
            {
                if (asm.GetName().Name == "FieldbookCore")
                {
                    n++;
                }
            }

            return n;
        }

        internal static string Report()
        {
            var sb = new StringBuilder();
            sb.Append("Kernel api ").Append(ApiVersion).Append(", assembly ").Append(typeof(Kernel).Assembly.GetName().Version);
            sb.Append(", loaded from mod '").Append(OwnerMod()).Append("', kernel assemblies loaded: ").Append(CountKernelAssemblies()).Append('\n');
            if (OwnerMod() != ModId || CountKernelAssemblies() != 1)
            {
                sb.Append("WARNING: a mod other than FieldbookCore ships a FieldbookCore.dll. Children must not carry a copy; remove it.\n");
            }

            sb.Append("Children registered: ").Append(children.Count).Append('\n');
            foreach (var c in children)
            {
                sb.Append("  ").Append(c.Name).Append(' ').Append(c.Version).Append('\n');
            }

            return sb.ToString().TrimEnd('\n');
        }
    }

    /// <summary>Mod entry point of the kernel mod.</summary>
    public class KernelApi : IModApi
    {
        private static bool started;

        public void InitMod(Mod modInstance)
        {
            // Can run twice if a stray copy of this DLL sits in another mod's folder (each folder's InitMod finds it); do the work once.
            if (started)
            {
                Log.Warning("[" + Kernel.ModId + "] InitMod ran again from " + modInstance.Path + ": a second copy of FieldbookCore.dll is installed.");
                return;
            }

            started = true;
            Log.Out("[" + Kernel.ModId + "] Loading v" + modInstance.Version + " (api " + Kernel.ApiVersion + ") from " + modInstance.Path);
            new Harmony("com.edwar.fieldbookcore").PatchAll(typeof(Kernel).Assembly);
            if (Kernel.OwnerMod() != Kernel.ModId || Kernel.CountKernelAssemblies() != 1)
            {
                Log.Error("[" + Kernel.ModId + "] More than one FieldbookCore.dll is loaded (" + Kernel.CountKernelAssemblies() + "); the one in use is from mod '" + Kernel.OwnerMod() + "'. Some other mod ships a copy (the warning below names its folder); remove it. Children registered with the wrong copy may be lost.");
            }

            Log.Out("[" + Kernel.ModId + "] Loaded. Harmony patches applied.");
        }
    }

    /// <summary>F1 console: "fbc" reports the kernel version, which children registered, and warns about a stray copy of the kernel.</summary>
    public class ConsoleCmdTbmk : ConsoleCmdAbstract
    {
        public override bool IsExecuteOnClient => true;

        public override string[] getCommands() => new[] { "fbc" };

        public override string getDescription() => "The TBM kernel: version, installed child mods, and a check for a stray copy of the kernel.";

        public override string getHelp() => "fbc  - report the kernel version, the registered child mods, and any stray kernel DLL";

        public override void Execute(List<string> _params, CommandSenderInfo _senderInfo)
        {
            foreach (var line in Kernel.Report().Split('\n'))
            {
                SingletonMonoBehaviour<SdtdConsole>.Instance.Output(line);
            }
        }
    }
}

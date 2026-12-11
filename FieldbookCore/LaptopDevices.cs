using System;
using System.Collections.Generic;
using UnityEngine;

namespace FieldbookCore
{
    /// <summary>One remote machine the laptop can link to: a carrier, a shaft digger, a drone.</summary>
    public sealed class LaptopDevice
    {
        public string Kind;   // "carrier", "digger" or "drone"
        public int Id;        // unique within its kind
        public string Name;
        public Vector3 Position; // world position
        public string Detail = ""; // the device's own state for the flyout ("fuel 80%"), plain text
        public int Tier = -1;  // the device's own radio module: -1 it has no radio of its own (the laptop's alone sets the link), 0 it needs one and has none (no link), 1 to 6 the module's tier
        public int Warn;      // the device's own state: 0 fine, 1 warning, 2 critical (the link adds its own)

        public string Key { get { return Kind + ":" + Id; } }
    }

    /// <summary>
    /// The list of devices behind the laptop's status tray. Child mods register a provider (called when the tray asks, a few times a second at most);
    /// the laptop shell turns the list into link strength and the device icons.
    /// </summary>
    public static class LaptopDevices
    {
        private static readonly List<Func<IEnumerable<LaptopDevice>>> providers = new List<Func<IEnumerable<LaptopDevice>>>();

        /// <summary>Set by the laptop shell: the radio link strength (0 none to 1 full) from the player to a place. Null when no shell is installed.</summary>
        public static Func<Vector3, float> LinkProvider;

        /// <summary>Link strength to a place; 1 (always linked) when no laptop shell is installed to model a radio.</summary>
        public static float Link(Vector3 pos)
        {
            return LinkProvider == null ? 1f : LinkProvider(pos);
        }

        public static void Register(Func<IEnumerable<LaptopDevice>> provider)
        {
            if (provider != null && !providers.Contains(provider))
            {
                providers.Add(provider);
            }
        }

        public static List<LaptopDevice> All()
        {
            var list = new List<LaptopDevice>();
            foreach (var p in providers)
            {
                try
                {
                    var some = p();
                    if (some != null)
                    {
                        list.AddRange(some);
                    }
                }
                catch (Exception e)
                {
                    Log.Warning("[" + Kernel.ModId + "] A device provider failed: " + e.Message);
                }
            }

            return list;
        }
    }
}

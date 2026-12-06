using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The program queued on each carrier, by entity id. It lives here, outside any window, so a program can be queued while no panel is open (the map's USE ROUTE,
    /// a START marker) and any number of panels (a machine's own terminal, the laptop's Carriers app) can read and follow it.
    /// </summary>
    internal static class CarrierQueue
    {
        private static readonly Dictionary<int, string> Programs = new Dictionary<int, string>();

        /// <summary>Raised when something other than a panel queues a program on a carrier. A panel on that carrier loads it.</summary>
        public static event Action<int, string> Queued;

        /// <summary>Queue a program from outside a panel and tell the panels.</summary>
        public static void Queue(int carrier, string text)
        {
            Programs[carrier] = text;
            var handler = Queued;
            if (handler != null)
            {
                handler(carrier, text);
            }
        }

        /// <summary>A panel records its own queue (no event: it already shows it).</summary>
        public static void Store(int carrier, string text)
        {
            Programs[carrier] = text;
        }

        public static bool TryGet(int carrier, out string text)
        {
            return Programs.TryGetValue(carrier, out text);
        }

        /// <summary>
        /// A carrier picked up and placed again has a new entity id: it takes over the queue of a carrier that is gone. Returns that queue (and forgets it), or "".
        /// </summary>
        public static string TakeOrphan(World world)
        {
            if (world == null)
            {
                return "";
            }

            foreach (var kv in Programs)
            {
                if (world.GetEntity(kv.Key) == null)
                {
                    Programs.Remove(kv.Key);
                    return kv.Value;
                }
            }

            return "";
        }
    }
}

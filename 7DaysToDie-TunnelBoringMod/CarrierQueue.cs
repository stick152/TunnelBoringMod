using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The program queued on each carrier, by its serial (kept through pickup and placing again). It lives here, outside any window, so a program can be queued while no panel is open (the map's USE ROUTE,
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
            Store(carrier, text);
            var handler = Queued;
            if (handler != null)
            {
                handler(carrier, text);
            }
        }

        /// <summary>A panel records its own queue (no event: it already shows it).</summary>
        public static void Store(int carrier, string text)
        {
            var serial = CarrierIdentity.Serial(carrier);
            if (serial != 0)
            {
                Programs[serial] = text;
            }
        }

        public static bool TryGet(int carrier, out string text)
        {
            return Programs.TryGetValue(CarrierIdentity.Serial(carrier), out text);
        }
    }
}

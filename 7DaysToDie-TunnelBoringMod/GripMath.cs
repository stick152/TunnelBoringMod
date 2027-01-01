namespace TunnelBoringMod
{
    /// <summary>
    /// How well the grapple's jaws still have what they closed on, by how far they have opened since they met it. Game-free.
    /// </summary>
    internal static class GripMath
    {
        internal const double FirmTo = 4, HeldTo = 14;   // degrees each jaw: as gripped, then loose enough to sag, then gone

        internal enum Grip { Firm, Loose, Gone }

        internal const double Least = 6;   // the travel there has to be left above the grip to loosen and let go in

        /// <summary><paramref name="open"/> is as far as the jaws go: a wide load is gripped near there, so the steps shrink to fit.</summary>
        internal static Grip Of(double jaws, double met, double open)
        {
            var room = System.Math.Max(Least, open - met);
            var eased = jaws - met;
            return eased <= System.Math.Min(FirmTo, room * 0.3) ? Grip.Firm : eased < System.Math.Min(HeldTo, room * 0.9) ? Grip.Loose : Grip.Gone;
        }

        /// <summary>Where the jaws are taken to have met it: never so near fully open that they could not let go.</summary>
        internal static double Met(double jaws, double open) => System.Math.Min(jaws, open - Least);
    }
}

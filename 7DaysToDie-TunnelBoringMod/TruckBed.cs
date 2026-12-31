using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The farm truck's flatbed, in the model's directions (right, up, forward), measured from its pieces: where a pallet (a metre square)
    /// may stand on it. No game types: unit-tested.
    /// </summary>
    internal static class TruckBed
    {
        internal const double Floor = 1.21;
        // where a pallet's middle may be: inside the low walls and behind the headboard, a little over the open tail
        internal const double MaxX = 0.5, MinZ = -2.35, MaxZ = 0.2;
        internal const double Nudge = 0.2;   // set down this much outside, it is put straight
        internal const double Apart = 0.9;   // two pallets' middles, in one direction or the other

        /// <summary>Is a pallet whose middle is here the truck's business (and so never to become blocks inside it)?</summary>
        internal static bool Near(double x, double z) => Math.Abs(x) < 1.6 && z > -3.2 && z < 1.3;

        /// <summary>Would it stand on the bed? <paramref name="toX"/> and <paramref name="toZ"/>: where, put straight.</summary>
        internal static bool Place(double x, double z, out double toX, out double toZ)
        {
            toX = Math.Max(-MaxX, Math.Min(MaxX, x));
            toZ = Math.Max(MinZ, Math.Min(MaxZ, z));
            return Math.Abs(toX - x) <= Nudge && Math.Abs(toZ - z) <= Nudge;
        }

        internal static bool Overlaps(double x, double z, double otherX, double otherZ) => Math.Abs(x - otherX) < Apart && Math.Abs(z - otherZ) < Apart;
    }
}

using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// Pure arithmetic of the pad levelled before a shaft is dug (no game types, unit-tested). Distances are square (Chebyshev) from the
    /// shaft's centre column: the 9 x 9 pad is flat at one level, and outside it the ground may rise or fall by one block per metre for
    /// <see cref="Shoulder"/> metres. Heights are the layer of the top terrain cell of a column.
    /// </summary>
    public static class PadMath
    {
        public const int PadRadius = 4;              // 9 x 9: the 5 x 5 cover and 2 m round it
        public const int Shoulder = 4;               // metres of slope outside the pad
        public const int Reach = PadRadius + Shoulder;
        public const int EdgeRadius = PadRadius + 1; // the ring of columns just outside the pad that sets its height
        public const int MaxDepth = 16;              // a pad column needing a deeper cut or fill than this is a cliff, not a pad site

        public static int Distance(int dx, int dz)
        {
            return Math.Max(Math.Abs(dx), Math.Abs(dz));
        }

        /// <summary>The pad's level: the median of the ground on the ring round it, never below <paramref name="min"/>.</summary>
        public static int Level(IList<int> edge, int min)
        {
            if (edge.Count == 0)
            {
                return min;
            }

            var sorted = new List<int>(edge);
            sorted.Sort();
            return Math.Max(min, sorted[(sorted.Count - 1) / 2]);
        }

        /// <summary>The height a column <paramref name="distance"/> out is shaped to: the pad's level on the pad, then the ground's own height held within one block per metre of it.</summary>
        public static int Target(int ground, int level, int distance)
        {
            var slack = Math.Max(0, distance - PadRadius);
            return Math.Max(level - slack, Math.Min(level + slack, ground));
        }
    }
}

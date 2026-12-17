using System;

namespace TunnelBoringMod
{
    /// <summary>Eases a road's design heights into the ground at an end that meets an existing road, so the join has no step. Game-free, unit-tested.</summary>
    internal static class RoadBlend
    {
        /// <summary>How far in from the end (metres) the design is eased.</summary>
        public const double Length = 24;

        /// <summary>
        /// Moves <paramref name="design"/> toward <paramref name="ground"/> over <paramref name="length"/> metres from the chosen ends: the end station takes the ground height exactly, the weight falls to nothing
        /// at <paramref name="length"/> (a smooth curve, so the grade does not jump). Stations are <paramref name="step"/> metres apart.
        /// </summary>
        public static void Ease(double[] design, double[] ground, double step, bool atStart, bool atEnd, double length = Length)
        {
            if (design == null || ground == null || design.Length != ground.Length || design.Length < 2 || step <= 0)
            {
                return;
            }

            var n = design.Length;
            for (var i = 0; i < n; i++)
            {
                var w = 0.0;
                if (atStart)
                {
                    w = Math.Max(w, Weight(i * step, length));
                }

                if (atEnd)
                {
                    w = Math.Max(w, Weight((n - 1 - i) * step, length));
                }

                if (w > 0)
                {
                    design[i] += (ground[i] - design[i]) * w;
                }
            }
        }

        private static double Weight(double distance, double length)
        {
            if (distance >= length)
            {
                return 0;
            }

            var t = 1 - distance / length;
            return t * t * (3 - 2 * t);
        }
    }
}

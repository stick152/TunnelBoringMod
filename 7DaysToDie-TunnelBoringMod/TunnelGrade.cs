using System;

namespace TunnelBoringMod
{
    /// <summary>One steady grade from a tunnel's START to its portal: where along the legs the floor's one-block steps go. Game-free.</summary>
    internal static class TunnelGrade
    {
        public const int MinRun = 4;      // the steepest a graded tunnel gets (1:4)
        public const int LegMargin = 2;   // level metres kept at each end of a leg (the turns are level)

        /// <summary>The compass axis (0 north, 90 east, 180 south, 270 west) a step of (dx, dz) runs along, or -1 when it is more than 10 degrees off all of them or too short to say.</summary>
        public static int Axis(double dx, double dz)
        {
            if (dx * dx + dz * dz < 36)
            {
                return -1;
            }

            var yaw = (Math.Atan2(dx, dz) * 180.0 / Math.PI + 360.0) % 360.0;
            var axis = (int)Math.Round(yaw / 90.0) * 90;
            return Math.Abs(yaw - axis) <= 10 ? axis % 360 : -1;
        }

        /// <summary>
        /// Shares a rise of |rise| blocks over the legs that may slope (the cardinal ones) at the gentlest single grade 1:run that fits. steps[i] is the number of
        /// blocks leg i climbs or falls, so its slope is steps[i] * run metres long. False when even 1:<see cref="MinRun"/> does not fit. A rise of 0 is no steps.
        /// </summary>
        public static bool Share(int[] lengths, bool[] maySlope, int rise, out int[] steps, out int run)
        {
            steps = new int[lengths.Length];
            run = 0;
            var need = Math.Abs(rise);
            if (need == 0)
            {
                return true;
            }

            var usable = new int[lengths.Length];
            var total = 0;
            for (var i = 0; i < lengths.Length; i++)
            {
                usable[i] = maySlope[i] ? Math.Max(0, lengths[i] - 2 * LegMargin) : 0;
                total += usable[i];
            }

            for (var r = total / need; r >= MinRun; r--)
            {
                var room = 0;
                foreach (var u in usable)
                {
                    room += u / r;
                }

                if (room < need)
                {
                    continue; // whole runs do not split over the legs at this grade: try a little steeper
                }

                for (var n = 0; n < need; n++)
                {
                    // the next block goes to the leg whose slope fills the least of it
                    var best = -1;
                    var bestFill = double.MaxValue;
                    for (var i = 0; i < lengths.Length; i++)
                    {
                        if (steps[i] < usable[i] / r)
                        {
                            var fill = (steps[i] + 1.0) * r / usable[i];
                            if (fill < bestFill)
                            {
                                best = i;
                                bestFill = fill;
                            }
                        }
                    }

                    steps[best]++;
                }

                run = r;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Whether the ground holds enough over a floor, both sampled each metre along the route: the floor may meet the surface at the two ends and must be
        /// the full height and cover under it further in (the roof comes to the surface along 1:5, as in the route search).
        /// </summary>
        public static bool Covered(int[] ground, int[] floor, int height, int cover)
        {
            var total = Math.Min(ground.Length, floor.Length) - 1;
            for (var m = 0; m <= total; m++)
            {
                if (ground[m] - floor[m] < Math.Min(height + cover + 3, Math.Min(m, total - m) / 5) - 3)
                {
                    return false;
                }
            }

            return true;
        }
    }
}

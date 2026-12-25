using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The entrance portal rules of a round bore (game-free, unit-tested). A slice with ground over the crown gets the whole ring; one without
    /// is an open cut: the floor, and only as much curved wall as the ground beside it stands. Where the two meet goes a headwall.
    /// Cells are (c, r) as in RoundBore: c across from the left wall, r up from the floor blocks. rows is the footprint's height.
    /// </summary>
    internal static class RoundPortal
    {
        /// <summary>Ground stands over the ring: groundTop is the highest ground above the slice's centre.</summary>
        internal static bool Covered(int groundTop, int floorY, int rows) => groundTop >= floorY + rows;

        /// <summary>
        /// Whether the lining cell of an open slice is built. leftRise and rightRise are how far the ground just outside each side stands above
        /// the floor blocks. The top row, where the ring closes over, is never built in the open.
        /// </summary>
        internal static bool StandsOpen(int c, int r, int width, int rows, int leftRise, int rightRise)
        {
            return r == 0 || r <= Math.Min(rows - 2, c * 2 < width ? leftRise : rightRise);
        }

        /// <summary>The solid cells round the mouth: one column outside each wall, the row over the ring, and the two corners outside the circle.</summary>
        internal static IEnumerable<KeyValuePair<int, int>> Headwall(int width, int rows)
        {
            for (var r = 0; r <= rows; r++)
            {
                yield return new KeyValuePair<int, int>(-1, r);
                yield return new KeyValuePair<int, int>(width, r);
            }

            for (var c = 0; c < width; c++)
            {
                yield return new KeyValuePair<int, int>(c, rows);
            }

            yield return new KeyValuePair<int, int>(0, rows - 1);
            yield return new KeyValuePair<int, int>(width - 1, rows - 1);
        }
    }
}

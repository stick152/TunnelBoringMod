using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The entrance portal rules of a round bore (game-free, unit-tested). The tunnel is the full ring from the first slice with enough ground
    /// over the crown to the last. In front of each end lies a level apron that fans outward between sloped banks (PortalSite), and the ring
    /// stops flush with the face. Cells are (c, r) as in RoundBore: c across from the left wall, r up from the floor blocks. rows is the footprint's height.
    /// </summary>
    internal static class RoundPortal
    {
        internal const int MinCover = 2;   // layers of ground over the ring for a slice to count as under ground
        internal const int Bridge = 16;    // a dip no longer than about this, with cover on both sides, stays tunnel
        internal const int Apron = 10;     // metres of levelled approach in front of each mouth
        internal const int MaxBank = 16;   // how far up the banks and the face are cut or walled

        /// <summary>Whether the face is a concrete wall as wide and high as the cut ("full"), or only the frame round the mouth. "tbm bore face".</summary>
        internal static bool FullFace = true;

        /// <summary>Ground stands over the ring: groundTop is the highest ground above the slice's centre.</summary>
        internal static bool Covered(int groundTop, int floorY, int rows) => groundTop >= floorY + rows - 1 + MinCover;

        /// <summary>Whether a slice is part of the tunnel: covered, or in a short dip between covered slices.</summary>
        internal static bool Inside(Func<int, bool> covered, int along)
        {
            return covered(along) || CoveredWithin(covered, along, -1) && CoveredWithin(covered, along, 1);
        }

        private static bool CoveredWithin(Func<int, bool> covered, int along, int way)
        {
            for (var i = 1; i <= Bridge; i++)
            {
                if (covered(along + way * i))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>How many columns outside the bore the level floor reaches, d metres in front of the face: one more every 2 m on each side.</summary>
        internal static int Flare(int d) => d / 2;

        private const int WallGap = 2; // columns of low ground the face wall carries straight across

        /// <summary>
        /// The face wall's outline. It has one level top, at the tallest ground under it (never lower than the headwall), and runs from
        /// column -left to column right of the centre: out to the last column whose ground reaches the bank, past dips of up to WallGap.
        /// rise(x) is the ground's height above the floor blocks in column x.
        /// </summary>
        internal static void Wall(Func<int, int> rise, int halfWidth, int rows, out int left, out int right, out int top)
        {
            left = Reach(rise, halfWidth, -1);
            right = Reach(rise, halfWidth, 1);
            top = rows;
            for (var x = -left; x <= right; x++)
            {
                top = Math.Max(top, Math.Min(rise(x), MaxBank));
            }
        }

        private static int Reach(Func<int, int> rise, int halfWidth, int side)
        {
            var last = 1; // the headwall's own column
            for (var beyond = 2; beyond <= MaxBank && beyond - last <= WallGap + 1; beyond++)
            {
                if (rise(side * (halfWidth + beyond)) >= beyond)
                {
                    last = beyond;
                }
            }

            return halfWidth + last;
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

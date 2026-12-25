using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>Which spots to hold loaded so that fires go on with nobody near (game-free).</summary>
    public static class FireAnchorMath
    {
        /// <summary>A held spot covers fire this far from it each way, blocks; well inside what it keeps loaded.</summary>
        public const int Covers = 24;

        /// <summary>Most spots held at once; fire beyond them waits for someone to come.</summary>
        public const int Most = 4;

        public static bool Covered((int X, int Z) spot, (int X, int Z) fire)
        {
            return Math.Abs(spot.X - fire.X) <= Covers && Math.Abs(spot.Z - fire.Z) <= Covers;
        }

        /// <summary>
        /// The spots to hold from now on. One already held stays where it is while any fire is near it (moving it would unload ground);
        /// fire that none of them covers gets a new one, up to <see cref="Most"/>.
        /// </summary>
        public static List<(int X, int Z)> Plan(IEnumerable<(int X, int Z)> held, IReadOnlyCollection<(int X, int Z)> fires)
        {
            var spots = new List<(int X, int Z)>();
            foreach (var spot in held)
            {
                foreach (var fire in fires)
                {
                    if (Covered(spot, fire))
                    {
                        spots.Add(spot);
                        break;
                    }
                }
            }

            foreach (var fire in fires)
            {
                if (spots.Count >= Most)
                {
                    break;
                }

                if (!spots.Exists(s => Covered(s, fire)))
                {
                    spots.Add(fire);
                }
            }

            return spots;
        }
    }
}

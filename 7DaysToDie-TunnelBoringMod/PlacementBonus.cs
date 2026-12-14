using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The placement bonus, apart from the game's types so it can be tested on its own (Fieldbook.Tests): a station read whose station stands within a tolerance of the centre of its marker spot
    /// gets one roll, per spot of a plan, for a buried cache. The roll is a hash of the plan, the spot and the world's seed, so reloading a save or reading again gives the same answer; that it
    /// has been rolled is kept with the survey (Survey.Rolled).
    /// </summary>
    internal static class PlacementBonus
    {
        /// <summary>Blocks under the terrain surface the cache is buried (the game's own buried treasure is 3).</summary>
        public const int Depth = 4;

        public static float Distance(float ax, float az, float bx, float bz)
        {
            var dx = ax - bx;
            var dz = az - bz;
            return (float)System.Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The index of the spot nearest the point and its distance, or -1 when none is within <paramref name="within"/>.</summary>
        public static int Nearest(IList<GateMath.Spot> spots, float x, float z, float within, out float dist)
        {
            var best = -1;
            dist = float.MaxValue;
            for (var i = 0; i < spots.Count; i++)
            {
                var d = Distance(spots[i].X, spots[i].Z, x, z);
                if (d < dist)
                {
                    dist = d;
                    best = i;
                }
            }

            if (best >= 0 && dist > within)
            {
                return -1;
            }

            return best;
        }

        public static string Key(string planId, int spot)
        {
            return planId + ":" + spot;
        }

        /// <summary>A number in [0, 1) that depends only on the key and the seed (FNV-1a, then a finishing mix so near keys differ).</summary>
        public static double Roll(string key, int seed)
        {
            unchecked
            {
                var h = 2166136261u ^ (uint)seed;
                foreach (var c in key)
                {
                    h = (h ^ c) * 16777619u;
                }

                h ^= h >> 16;
                h *= 0x85ebca6bu;
                h ^= h >> 13;
                h *= 0xc2b2ae35u;
                h ^= h >> 16;
                return h / 4294967296.0;
            }
        }

        public static bool Hit(string key, int seed, float chancePercent)
        {
            return Roll(key, seed) * 100.0 < chancePercent;
        }
    }
}

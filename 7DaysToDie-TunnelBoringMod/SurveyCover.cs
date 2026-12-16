using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>
    /// Which chunks (16 x 16 columns) of the world the survey has read, and how deep (1 basic, 2 deep). The survey belongs to the ground, not to a plan: any plan asks this
    /// map about its own corridor. Game-free, so it is unit-tested. A chunk key is (cx &lt;&lt; 32) ^ (uint)cz, as the rest of the survey uses.
    /// </summary>
    internal sealed class CoverMap
    {
        private readonly Dictionary<long, byte> tiers = new Dictionary<long, byte>();

        public int Count { get { return tiers.Count; } }

        public static long Key(int cx, int cz)
        {
            return ((long)cx << 32) ^ (uint)cz;
        }

        public bool Contains(long key)
        {
            return tiers.ContainsKey(key);
        }

        /// <summary>Read at this depth or deeper.</summary>
        public bool Has(long key, int tier)
        {
            byte t;
            return tiers.TryGetValue(key, out t) && t >= tier;
        }

        /// <summary>The depth the chunk was read at, 0 when it was not.</summary>
        public int TierOf(long key)
        {
            byte t;
            return tiers.TryGetValue(key, out t) ? t : 0;
        }

        /// <summary>Mark a chunk read at a depth; a deeper reading already there stays.</summary>
        public void Set(long key, int tier)
        {
            byte t;
            if (!tiers.TryGetValue(key, out t) || t < tier)
            {
                tiers[key] = (byte)Math.Max(1, Math.Min(255, tier));
            }
        }

        public void Remove(long key)
        {
            tiers.Remove(key);
        }

        public void Clear()
        {
            tiers.Clear();
        }

        /// <summary>The save lines: Q, the depth, a chunk column cx, then runs of chunk rows cz0-cz1 (one line per depth and column).</summary>
        public List<string> ToLines()
        {
            var lines = new List<string>();
            var byTier = new SortedDictionary<int, SortedDictionary<int, List<int>>>();
            foreach (var kv in tiers)
            {
                var cx = (int)(kv.Key >> 32);
                var cz = (int)(kv.Key & 0xFFFFFFFFL);
                SortedDictionary<int, List<int>> columns;
                if (!byTier.TryGetValue(kv.Value, out columns))
                {
                    byTier[kv.Value] = columns = new SortedDictionary<int, List<int>>();
                }

                List<int> zs;
                if (!columns.TryGetValue(cx, out zs))
                {
                    columns[cx] = zs = new List<int>();
                }

                zs.Add(cz);
            }

            foreach (var tier in byTier)
            {
                foreach (var column in tier.Value)
                {
                    column.Value.Sort();
                    var sb = new StringBuilder("Q\t").Append(tier.Key).Append('\t').Append(column.Key);
                    for (var i = 0; i < column.Value.Count;)
                    {
                        var j = i;
                        while (j + 1 < column.Value.Count && column.Value[j + 1] == column.Value[j] + 1)
                        {
                            j++;
                        }

                        sb.Append('\t').Append(column.Value[i]).Append('-').Append(column.Value[j]);
                        i = j + 1;
                    }

                    lines.Add(sb.ToString());
                }
            }

            return lines;
        }

        /// <summary>Take in one tab-separated save line: Q (depth, cx, runs) or the old per-plan K (cx, runs; its depth is the file's). False when the line is not one of those or is broken.</summary>
        public bool AddLine(string[] f, int oldFileTier)
        {
            try
            {
                int tier, cx, first;
                if (f.Length >= 4 && f[0] == "Q")
                {
                    tier = int.Parse(f[1], CultureInfo.InvariantCulture);
                    cx = int.Parse(f[2], CultureInfo.InvariantCulture);
                    first = 3;
                }
                else if (f.Length >= 3 && f[0] == "K")
                {
                    tier = Math.Max(1, oldFileTier);
                    cx = int.Parse(f[1], CultureInfo.InvariantCulture);
                    first = 2;
                }
                else
                {
                    return false;
                }

                for (var i = first; i < f.Length; i++)
                {
                    var dash = f[i].IndexOf('-', 1); // chunk numbers can be negative: "-201--190"
                    var from = int.Parse(f[i].Substring(0, dash), CultureInfo.InvariantCulture);
                    var to = int.Parse(f[i].Substring(dash + 1), CultureInfo.InvariantCulture);
                    for (var cz = from; cz <= to; cz++)
                    {
                        Set(Key(cx, cz), tier);
                    }
                }

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}

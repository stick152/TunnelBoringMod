using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    public static partial class Survey
    {
        /// <summary>What this survey holds of one chunk, to pass to a party member or ally: null when nothing. <paramref name="tier"/> is how deep the whole chunk was read, 0 if only parts of it.</summary>
        internal static ChunkReading ShareChunk(int cx, int cz, out int tier)
        {
            tier = Covered.TierOf(Key(cx, cz));
            var reading = new ChunkReading();
            var any = tier > 0;
            for (var i = 0; i < 4; i++)
            {
                int lowest;
                reading.Ground[i] = GroundMin.TryGetValue(GroundKey(cx * 2 + i / 2, cz * 2 + i % 2), out lowest) ? lowest : -1;
                any |= reading.Ground[i] >= 0;
            }

            for (var c = 0; c < 256; c++)
            {
                ColumnRuns runs;
                if (!Hazards.TryGetValue(cx * 16 + c / 16, cz * 16 + c % 16, out runs))
                {
                    continue;
                }

                var packed = new uint[runs.Count];
                for (var i = 0; i < runs.Count; i++)
                {
                    packed[i] = runs[i].Pack();
                }

                reading.Columns[c] = packed;
                any = true;
            }

            return any ? reading : null;
        }

        /// <summary>Add another player's chunk to this survey. Nothing held is taken away: the two are put together.</summary>
        internal static void TakeShared(int cx, int cz, int tier, ChunkReading reading)
        {
            Follow(null);
            for (var i = 0; i < 4; i++)
            {
                if (reading.Ground[i] < 0)
                {
                    continue;
                }

                var gk = GroundKey(cx * 2 + i / 2, cz * 2 + i % 2);
                int lowest;
                if (!GroundMin.TryGetValue(gk, out lowest) || reading.Ground[i] < lowest)
                {
                    GroundMin[gk] = reading.Ground[i];
                }
            }

            for (var c = 0; c < 256; c++)
            {
                var theirs = reading.Columns[c];
                if (theirs == null || theirs.Length == 0)
                {
                    continue;
                }

                int x = cx * 16 + c / 16, z = cz * 16 + c % 16;
                var count = 0;
                var held = new HashSet<uint>();
                ColumnRuns mine;
                if (Hazards.TryGetValue(x, z, out mine))
                {
                    for (var i = 0; i < mine.Count && count < fresh.Length; i++)
                    {
                        if (held.Add(mine[i].Pack()))
                        {
                            fresh[count++] = mine[i];
                        }
                    }
                }

                var before = count;
                foreach (var packed in theirs)
                {
                    if (count < fresh.Length && held.Add(packed))
                    {
                        fresh[count++] = Run.Unpack(packed);
                    }
                }

                if (count == before)
                {
                    continue;
                }

                count = WithoutBlurOfExact(fresh, count);
                Array.Sort(fresh, 0, count, ByDepth);
                Hazards.Set(x, z, fresh, count);
            }

            if (tier > 0 && tier > Covered.TierOf(Key(cx, cz)))
            {
                Covered.Set(Key(cx, cz), tier);
            }

            Tier = Math.Max(Tier, tier);
            Hazards.Pack(cx, cz);
            Version++;
        }

        /// <summary>Another player's station disc.</summary>
        internal static void TakeSharedDisc(DiscRead disc)
        {
            Follow(null);
            var at = Reads.FindIndex(r => r.X == disc.X && r.Z == disc.Z);
            if (at < 0)
            {
                Reads.Add(disc);
            }
            else if (disc.Time > Reads[at].Time)
            {
                Reads[at] = disc;
            }
            else
            {
                return;
            }

            Version++;
        }

        /// <summary>The chunks of a plan's area that this survey holds something of.</summary>
        internal static IEnumerable<KeyValuePair<int, int>> HeldChunks(Plan plan)
        {
            Follow(null);
            foreach (var c in ChunkList(plan))
            {
                if (Covered.Contains(Key(c.Key, c.Value)) || Hazards.BlockAt(c.Key, c.Value) != null)
                {
                    yield return c;
                }
            }
        }
    }
}

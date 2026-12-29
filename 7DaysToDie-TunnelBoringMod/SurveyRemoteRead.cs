using System;
using System.Collections.Generic;
using System.IO;

namespace TunnelBoringMod
{
    public static partial class Survey
    {
        /// <summary>One chunk as the server read it for a joined player.</summary>
        internal sealed class ChunkReading
        {
            public readonly int[] Ground = new int[4];                // the lowest surface in each 8 x 8 cell, (x / 8) * 2 + z / 8
            public readonly byte[] Top = new byte[256];               // the surface of each column, (x & 15) * 16 + (z & 15)
            public readonly uint[][] Columns = new uint[256][];       // each column's runs, packed

            public void Write(BinaryWriter w)
            {
                foreach (var g in Ground)
                {
                    w.Write((short)g);
                }

                w.Write(Top);
                foreach (var column in Columns)
                {
                    var n = column != null ? column.Length : 0;
                    w.Write((ushort)n);
                    for (var i = 0; i < n; i++)
                    {
                        w.Write(column[i]);
                    }
                }
            }

            public static ChunkReading Read(BinaryReader r)
            {
                var reading = new ChunkReading();
                for (var i = 0; i < 4; i++)
                {
                    reading.Ground[i] = r.ReadInt16();
                }

                for (var i = 0; i < 256; i++)
                {
                    reading.Top[i] = r.ReadByte();
                }

                for (var c = 0; c < 256; c++)
                {
                    var column = new uint[r.ReadUInt16()];
                    for (var i = 0; i < column.Length; i++)
                    {
                        column[i] = r.ReadUInt32();
                    }

                    reading.Columns[c] = column;
                }

                return reading;
            }
        }

        /// <summary>Server side: read a loaded chunk into an empty survey of its own, so that nothing the server holds is mixed into what the player gets.</summary>
        internal static ChunkReading ReadForClient(World world, int cx, int cz, int tier, Instrument instruments, bool groundOnly, Func<int, int, bool> wanted = null)
        {
            var reading = new ChunkReading();
            var keptHazards = Hazards;
            var keptGround = GroundMin;
            Hazards = new SurveyStore();
            GroundMin = new Dictionary<long, int>();
            try
            {
                for (var x = cx * 16; x < cx * 16 + 16; x++)
                {
                    for (var z = cz * 16; z < cz * 16 + 16; z++)
                    {
                        if (wanted != null && !wanted(x, z))
                        {
                            continue;
                        }

                        reading.Top[(x & 15) * 16 + (z & 15)] = (byte)Math.Max(0, Math.Min(255, (int)world.GetHeightAt(x + 0.5f, z + 0.5f)));
                        if (groundOnly)
                        {
                            NoteGround(world, x, z);
                        }
                        else
                        {
                            ReadColumn(world, x, z, tier, instruments);
                        }
                    }
                }

                if (chunkCoarse.Count > 0)
                {
                    BlurChunk(cx, cz);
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
                }

                for (var i = 0; i < 4; i++)
                {
                    int lowest;
                    reading.Ground[i] = GroundMin.TryGetValue(GroundKey(cx * 2 + i / 2, cz * 2 + i % 2), out lowest) ? lowest : -1;
                }
            }
            finally
            {
                chunkCoarse.Clear();
                Hazards = keptHazards;
                GroundMin = keptGround;
            }

            return reading;
        }

        /// <summary>Joined player's side: put the server's reading of a chunk into the survey, keeping from an earlier one what these instruments cannot see (as a read on the host does).</summary>
        internal static void TakeReading(int cx, int cz, int tier, Instrument instruments, bool groundOnly, ChunkReading reading, Func<int, int, bool> wanted = null)
        {
            Follow(null);
            for (var i = 0; i < 4; i++)
            {
                if (reading.Ground[i] >= 0)
                {
                    var gk = GroundKey(cx * 2 + i / 2, cz * 2 + i % 2);
                    int lowest;
                    if (!GroundMin.TryGetValue(gk, out lowest) || reading.Ground[i] < lowest)
                    {
                        GroundMin[gk] = reading.Ground[i];
                    }
                }
            }

            PlanShare.Read(cx, cz); // sent a moment later, with all of this put in
            if (groundOnly)
            {
                return;
            }

            for (var c = 0; c < 256; c++)
            {
                int x = cx * 16 + c / 16, z = cz * 16 + c % 16;
                if (wanted != null && !wanted(x, z))
                {
                    continue; // outside a station's disc: what is held stays as it is
                }

                ColumnRuns old;
                var had = Hazards.TryGetValue(x, z, out old);
                var count = 0;
                if (reading.Columns[c] != null)
                {
                    foreach (var packed in reading.Columns[c])
                    {
                        fresh[count++] = Run.Unpack(packed);
                    }
                }

                if (had)
                {
                    var read = count;
                    count = Keep(old, fresh, read, reading.Top[c], instruments);
                    if (count > read)
                    {
                        count = WithoutBlurOfExact(fresh, count);
                        Array.Sort(fresh, 0, count, ByDepth);
                    }
                }

                Hazards.Set(x, z, fresh, count);
            }

            if (wanted == null)
            {
                Covered.Set(Key(cx, cz), tier); // only a whole chunk counts as surveyed
            }

            Hazards.Pack(cx, cz);
        }

        /// <summary>The columns a station reads: those whose middle is within the radius.</summary>
        internal static Func<int, int, bool> Disc(UnityEngine.Vector3 centre, int radius)
        {
            return (x, z) =>
            {
                var dx = x + 0.5f - centre.x;
                var dz = z + 0.5f - centre.z;
                return dx * dx + dz * dz <= radius * radius;
            };
        }

        /// <summary>Joined player's side: a station's read has come from the server; keep it as <see cref="ReadDisc"/> does on the host.</summary>
        internal static string TakeDisc(Plan plan, UnityEngine.Vector3 centre, int radius, List<StationChunk> chunks)
        {
            var world = GameManager.Instance.World;
            Follow(plan);
            PlanId = plan.Id;
            PlanName = plan.Name;
            Time = world.worldTime;
            Tier = Math.Max(Tier, 2);
            var before = (int[])Counts.Clone();
            var wanted = Disc(centre, radius);
            var columns = 0;
            var unloaded = 0;
            foreach (var c in chunks)
            {
                if (c.Reading == null)
                {
                    unloaded++;
                    continue;
                }

                for (var i = 0; i < 256; i++)
                {
                    columns += wanted(c.Cx * 16 + i / 16, c.Cz * 16 + i % 16) ? 1 : 0;
                }

                TakeReading(c.Cx, c.Cz, 2, SurveyStations.StationInstruments, false, c.Reading, wanted);
            }

            return NoteDisc(centre, radius, 2, world.worldTime, columns, unloaded, before);
        }

        /// <summary>An exact reading held from before beats the new blur of the same thing.</summary>
        private static int WithoutBlurOfExact(Run[] runs, int count)
        {
            var n = 0;
            for (var i = 0; i < count; i++)
            {
                var exact = false;
                for (var j = 0; runs[i].Probable && j < count; j++)
                {
                    exact |= !runs[j].Probable && runs[j].Kind == runs[i].Kind && runs[j].Ore == runs[i].Ore;
                }

                if (!exact)
                {
                    blurred[n++] = runs[i];
                }
            }

            Array.Copy(blurred, runs, n);
            return n;
        }
    }
}

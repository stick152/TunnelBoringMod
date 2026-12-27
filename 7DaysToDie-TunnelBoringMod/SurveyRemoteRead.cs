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
        internal static ChunkReading ReadForClient(World world, int cx, int cz, int tier, Instrument instruments, bool groundOnly)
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
        internal static void TakeReading(int cx, int cz, int tier, Instrument instruments, bool groundOnly, ChunkReading reading)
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

            if (groundOnly)
            {
                return;
            }

            for (var c = 0; c < 256; c++)
            {
                int x = cx * 16 + c / 16, z = cz * 16 + c % 16;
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

            Covered.Set(Key(cx, cz), tier);
            Hazards.Pack(cx, cz);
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

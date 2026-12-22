using System;
using System.Collections.Generic;
using System.IO;

namespace TunnelBoringMod
{
    // No game types here: the unit tests compile this file in.

    public enum HazardKind { Void = 1, Structure = 2, Water = 3, Ore = 4 }

    public static partial class Survey
    {
        /// <summary>One band of one thing in a column. A value: a survey holds millions, packed four bytes each in <see cref="SurveyStore"/>.</summary>
        public struct Run
        {
            public int Y0, Y1;
            public HazardKind Kind;
            public byte Ore;       // for ore: which (see OreNames); 0 is other or not recorded (a survey from before the kinds were kept)
            public bool Probable;  // read by an instrument that only sees a blur (airborne magnetometer, EM): shown dimmer and named "probable"; an exact reading of the column replaces it

            internal uint Pack()
            {
                return (uint)(Y0 & 255) | (uint)(Y1 & 255) << 8 | (uint)((int)Kind & 7) << 16 | (uint)(Ore & 7) << 19 | (Probable ? 1u << 22 : 0u);
            }

            internal static Run Unpack(uint v)
            {
                return new Run { Y0 = (int)(v & 255), Y1 = (int)(v >> 8 & 255), Kind = (HazardKind)(v >> 16 & 7), Ore = (byte)(v >> 19 & 7), Probable = (v >> 22 & 1) != 0 };
            }
        }
    }

    /// <summary>What one column holds. A view into the store: not to be kept past the next change to the store.</summary>
    internal struct ColumnRuns
    {
        private readonly uint[] data;
        private readonly int start;
        public readonly int Count;

        public ColumnRuns(uint[] data, int start, int count)
        {
            this.data = data;
            this.start = start;
            Count = count;
        }

        public Survey.Run this[int i] { get { return Survey.Run.Unpack(data[start + i]); } }

        public Enumerator GetEnumerator()
        {
            return new Enumerator(this);
        }

        public struct Enumerator
        {
            private readonly ColumnRuns column;
            private int i;

            public Enumerator(ColumnRuns column)
            {
                this.column = column;
                i = -1;
            }

            public Survey.Run Current { get { return column[i]; } }

            public bool MoveNext()
            {
                return ++i < column.Count;
            }
        }
    }

    /// <summary>
    /// What a survey found, by column, kept as two arrays per chunk (16 x 16 columns) instead of objects per column: millions of small objects made every garbage collection slow.
    /// The totals of each kind and ore are kept per chunk and for the whole, so nothing has to walk the columns to count them.
    /// </summary>
    internal sealed class SurveyStore
    {
        public const int KindSlots = 5, OreSlots = 6;

        public sealed class Block
        {
            public readonly int Cx, Cz;
            internal uint[] Data;
            internal readonly ushort[] End = new ushort[256]; // where each column's runs end in Data; column (x & 15) * 16 + (z & 15)
            public readonly int[] Kinds = new int[KindSlots];  // blocks of each HazardKind
            public readonly int[] Ores = new int[OreSlots];    // blocks of each ore
            public int Columns;                                // columns with something in them
            public int Changed;                                // the store's Serial when a column of this chunk was last set

            internal Block(int cx, int cz, int capacity)
            {
                Cx = cx;
                Cz = cz;
                Data = new uint[capacity];
            }

            public ColumnRuns Column(int i)
            {
                var start = i == 0 ? 0 : End[i - 1];
                return new ColumnRuns(Data, start, End[i] - start);
            }
        }

        private readonly Dictionary<long, Block> blocks = new Dictionary<long, Block>();

        /// <summary>Columns with something in them.</summary>
        public int Count { get; private set; }

        /// <summary>Goes up with every column set (never back): what was drawn from the store can be brought up to date from the chunks changed since.</summary>
        public int Serial { get; private set; }

        public readonly int[] Kinds = new int[KindSlots];
        public readonly int[] Ores = new int[OreSlots];

        public IEnumerable<Block> Blocks { get { return blocks.Values; } }

        private static long Key(int cx, int cz)
        {
            return ((long)cx << 32) ^ (uint)cz;
        }

        private static int Index(int x, int z)
        {
            return (x & 15) * 16 + (z & 15);
        }

        public Block BlockAt(int cx, int cz)
        {
            Block b;
            return blocks.TryGetValue(Key(cx, cz), out b) ? b : null;
        }

        public bool TryGetValue(int x, int z, out ColumnRuns runs)
        {
            Block b;
            if (blocks.TryGetValue(Key(x >> 4, z >> 4), out b))
            {
                runs = b.Column(Index(x, z));
                return runs.Count > 0;
            }

            runs = default(ColumnRuns);
            return false;
        }

        /// <summary>Replace what a column holds with the first <paramref name="n"/> of these (none: the column is removed).</summary>
        public void Set(int x, int z, Survey.Run[] runs, int n)
        {
            var key = Key(x >> 4, z >> 4);
            Block b;
            if (!blocks.TryGetValue(key, out b))
            {
                if (n == 0)
                {
                    return;
                }

                blocks[key] = b = new Block(x >> 4, z >> 4, Math.Max(16, n));
            }

            b.Changed = ++Serial;
            var i = Index(x, z);
            var start = i == 0 ? 0 : b.End[i - 1];
            var old = b.End[i] - start;
            for (var k = 0; k < old; k++)
            {
                Note(b, Survey.Run.Unpack(b.Data[start + k]), -1);
            }

            var used = b.End[255];
            var delta = n - old;
            if (delta != 0)
            {
                if (used + delta > b.Data.Length)
                {
                    Array.Resize(ref b.Data, used + delta + used / 2 + 16);
                }

                Array.Copy(b.Data, start + old, b.Data, start + n, used - start - old);
                for (var j = i; j < 256; j++)
                {
                    b.End[j] = (ushort)(b.End[j] + delta);
                }
            }

            for (var k = 0; k < n; k++)
            {
                b.Data[start + k] = runs[k].Pack();
                Note(b, runs[k], 1);
            }

            var change = (n > 0 ? 1 : 0) - (old > 0 ? 1 : 0);
            b.Columns += change;
            Count += change;
            if (b.Columns == 0)
            {
                blocks.Remove(key);
            }
        }

        private void Note(Block b, Survey.Run r, int sign)
        {
            var n = sign * (r.Y1 - r.Y0 + 1);
            var kind = Math.Min((int)r.Kind, KindSlots - 1);
            b.Kinds[kind] += n;
            Kinds[kind] += n;
            if (r.Kind == HazardKind.Ore)
            {
                var ore = Math.Min((int)r.Ore, OreSlots - 1);
                b.Ores[ore] += n;
                Ores[ore] += n;
            }
        }

        /// <summary>Give back the spare room of a chunk that has been read.</summary>
        public void Pack(int cx, int cz)
        {
            var b = BlockAt(cx, cz);
            if (b != null && b.Data.Length > b.End[255])
            {
                Array.Resize(ref b.Data, b.End[255]);
            }
        }

        public void RemoveChunk(int cx, int cz)
        {
            var b = BlockAt(cx, cz);
            if (b == null)
            {
                return;
            }

            for (var k = 0; k < KindSlots; k++)
            {
                Kinds[k] -= b.Kinds[k];
            }

            for (var k = 0; k < OreSlots; k++)
            {
                Ores[k] -= b.Ores[k];
            }

            Count -= b.Columns;
            blocks.Remove(Key(cx, cz));
        }

        public void Clear()
        {
            blocks.Clear();
            Count = 0;
            Array.Clear(Kinds, 0, KindSlots);
            Array.Clear(Ores, 0, OreSlots);
        }

        /// <summary>A copy that does not change when this does, for writing the file on another thread.</summary>
        public SurveyStore Snapshot()
        {
            var copy = new SurveyStore { Count = Count };
            Array.Copy(Kinds, copy.Kinds, KindSlots);
            Array.Copy(Ores, copy.Ores, OreSlots);
            foreach (var kv in blocks)
            {
                var from = kv.Value;
                var to = new Block(from.Cx, from.Cz, from.End[255]) { Columns = from.Columns };
                Array.Copy(from.Data, to.Data, to.Data.Length);
                Array.Copy(from.End, to.End, 256);
                Array.Copy(from.Kinds, to.Kinds, KindSlots);
                Array.Copy(from.Ores, to.Ores, OreSlots);
                copy.blocks[kv.Key] = to;
            }

            return copy;
        }

        /// <summary>Set every ore run to probable (or exact); returns how many ore runs there are.</summary>
        public int MarkOre(bool probable)
        {
            var n = 0;
            foreach (var b in blocks.Values)
            {
                for (var i = 0; i < b.End[255]; i++)
                {
                    var r = Survey.Run.Unpack(b.Data[i]);
                    if (r.Kind == HazardKind.Ore)
                    {
                        r.Probable = probable;
                        b.Data[i] = r.Pack();
                        n++;
                    }
                }
            }

            return n;
        }

        // ---- the column lines of the survey file: C <x> <z> <kind>[.<ore>[.1]]:<y0>-<y1> ... (tab separated) ----

        /// <summary>Writes a line per column. No strings are made on the way: a save has millions of numbers.</summary>
        public void WriteColumns(TextWriter w)
        {
            var digits = new char[12];
            foreach (var b in blocks.Values)
            {
                for (var i = 0; i < 256; i++)
                {
                    var runs = b.Column(i);
                    if (runs.Count == 0)
                    {
                        continue;
                    }

                    w.Write("C\t");
                    Write(w, b.Cx * 16 + (i >> 4), digits);
                    w.Write('\t');
                    Write(w, b.Cz * 16 + (i & 15), digits);
                    foreach (var r in runs)
                    {
                        w.Write('\t');
                        Write(w, (int)r.Kind, digits);
                        if (r.Probable || (r.Kind == HazardKind.Ore && r.Ore > 0))
                        {
                            w.Write('.');
                            Write(w, r.Ore, digits);
                            if (r.Probable)
                            {
                                w.Write(".1");
                            }
                        }

                        w.Write(':');
                        Write(w, r.Y0, digits);
                        w.Write('-');
                        Write(w, r.Y1, digits);
                    }

                    w.Write('\n');
                }
            }
        }

        internal static void Write(TextWriter w, int value, char[] digits)
        {
            var at = digits.Length;
            long v = Math.Abs((long)value);
            do
            {
                digits[--at] = (char)('0' + v % 10);
                v /= 10;
            }
            while (v > 0);
            if (value < 0)
            {
                digits[--at] = '-';
            }

            w.Write(digits, at, digits.Length - at);
        }

        /// <summary>Writes the ground heights (key: the 8 x 8 cell, gx in the high half, gz in the low).</summary>
        // the ground: G <gx> <gz0> h,h,h ... for each run of cells down a column of cells
        public static void WriteGround(TextWriter w, KeyValuePair<long, int>[] ground)
        {
            const long Flip = 0x80000000L; // sorts the low half (gz) as a signed number
            Array.Sort(ground, (a, b) => (a.Key ^ Flip).CompareTo(b.Key ^ Flip));
            var digits = new char[12];
            var gx = 0;
            var last = 0;
            for (var i = 0; i < ground.Length; i++)
            {
                var x = (int)(ground[i].Key >> 32);
                var z = (int)(ground[i].Key & 0xFFFFFFFFL);
                if (i == 0 || x != gx || z != last + 1)
                {
                    if (i > 0)
                    {
                        w.Write('\n');
                    }

                    w.Write("G\t");
                    Write(w, x, digits);
                    w.Write('\t');
                    Write(w, z, digits);
                    w.Write('\t');
                }
                else
                {
                    w.Write(',');
                }

                Write(w, ground[i].Value, digits);
                gx = x;
                last = z;
            }

            if (ground.Length > 0)
            {
                w.Write('\n');
            }
        }

        /// <summary>Take in a column line split at its tabs: what it holds replaces the column.</summary>
        public void ReadColumnLine(string[] f)
        {
            var runs = new Survey.Run[f.Length - 3];
            for (var i = 3; i < f.Length; i++)
            {
                var kind = f[i].Split(':');
                var span = kind[1].Split('-');
                var parts = kind[0].Split('.');
                runs[i - 3] = new Survey.Run { Kind = (HazardKind)int.Parse(parts[0]), Ore = parts.Length > 1 ? byte.Parse(parts[1]) : (byte)0, Probable = parts.Length > 2 && parts[2] == "1", Y0 = int.Parse(span[0]), Y1 = int.Parse(span[1]) };
            }

            Set(int.Parse(f[1]), int.Parse(f[2]), runs, runs.Length);
        }
    }
}

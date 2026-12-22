using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    public static partial class Survey
    {
        /// <summary>
        /// The reading half of a survey (slice 2 of Documentation/FleetRefactor.md): a list of chunks in the order the path reaches them, a cursor over it, and the chunks tried but not
        /// loaded yet. What it reads goes into the shared store (<see cref="Hazards"/>, <see cref="Covered"/> and the counts), which knows nothing of who wrote it. One reader over the
        /// whole list is what a survey was before; later each drone gets a reader over its own stretch.
        /// </summary>
        internal sealed class Reader
        {
            private readonly List<Pending> items;
            private int scan;                                         // the first one not tried yet
            private readonly List<int> missed = new List<int>();      // tried but not loaded then
            private float nextRetry;

            public readonly int Tier;
            public readonly Instrument Instruments;

            /// <summary>Where along the path the last of its chunks is.</summary>
            public readonly double LastAlong;

            /// <summary>The chunks it was given (read ones are set to null as they go).</summary>
            internal List<Pending> Items { get { return items; } }

            public Reader(List<Pending> items, int tier, Instrument instruments)
            {
                this.items = items;
                LastAlong = items.Count > 0 ? items[items.Count - 1].Along : 0;
                Tier = tier;
                Instruments = instruments;
            }

            /// <summary>How far along the path the reading has got (what is behind it is read, or waiting for its chunk to load).</summary>
            public double Front { get { return scan < items.Count ? items[scan].Along : double.MaxValue; } }

            /// <summary>Chunks still to read, and chunks tried and waiting for the game to load them.</summary>
            public void Progress(out int left, out int waiting)
            {
                left = 0;
                foreach (var c in items)
                {
                    if (c != null)
                    {
                        left++;
                    }
                }

                waiting = missed.Count;
            }

            /// <summary>Columns still unread whose chunk was to be read in full (what the survey counts as out of reach).</summary>
            public int UnreadColumns()
            {
                var n = 0;
                foreach (var c in items)
                {
                    if (c != null && !c.GroundOnly)
                    {
                        n += 256;
                    }
                }

                return n;
            }

            /// <summary>Read chunks, in the order the path reaches them, up to this far along it and for at most this many milliseconds; a chunk that is not loaded is tried again later.</summary>
            public void ReadUpTo(double along, double milliseconds)
            {
                var world = GameManager.Instance.World;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                if (missed.Count > 0 && (UnityEngine.Time.time > nextRetry || along == double.MaxValue))
                {
                    nextRetry = UnityEngine.Time.time + 0.5f;
                    for (var j = missed.Count - 1; j >= 0 && clock.Elapsed.TotalMilliseconds < milliseconds; j--)
                    {
                        var c = items[missed[j]];
                        if (c != null && ReadChunk(world, c))
                        {
                            items[missed[j]] = null;
                            missed.RemoveAt(j);
                        }
                    }
                }

                while (scan < items.Count && items[scan].Along <= along && clock.Elapsed.TotalMilliseconds < milliseconds)
                {
                    var c = items[scan];
                    if (ReadChunk(world, c))
                    {
                        items[scan] = null;
                    }
                    else
                    {
                        missed.Add(scan);
                    }

                    scan++;
                }

                SurveyPerf.Add(SurveyPerf.Part.Read, clock.ElapsedTicks, true);
            }

            private bool ReadChunk(World world, Pending c)
            {
                if (world.GetChunkFromWorldPos(new Vector3i(c.Cx * 16 + 8, 64, c.Cz * 16 + 8)) == null)
                {
                    return false;
                }

                for (var x = c.Cx * 16; x < c.Cx * 16 + 16; x++)
                {
                    for (var z = c.Cz * 16; z < c.Cz * 16 + 16; z++)
                    {
                        if (c.GroundOnly)
                        {
                            NoteGround(world, x, z);
                        }
                        else
                        {
                            ReadColumn(world, x, z, Tier, Instruments);
                        }
                    }
                }

                if (chunkCoarse.Count > 0)
                {
                    BlurChunk(c.Cx, c.Cz);
                    chunkCoarse.Clear();
                }

                if (!c.GroundOnly)
                {
                    Covered.Set(Key(c.Cx, c.Cz), Tier);
                }

                Hazards.Pack(c.Cx, c.Cz);

                return true;
            }
        }

        /// <summary>The readers of a survey shared by several drones (null for a survey read by one flier).</summary>
        private static List<Reader> pieces;

        /// <summary>
        /// Cuts what is still to read into pieces, one reader each, for up to this many drones (slice 3 of Documentation/FleetRefactor.md). The chunks are cut into runs where the path jumps over
        /// ground already surveyed (more than <paramref name="gap"/> metres of path between two of them); each run is a piece. With more runs than drones the two neighbouring pieces that are
        /// smallest together are joined; with fewer, the largest piece is halved while both halves keep at least <paramref name="minChunks"/> chunks. The pieces replace the survey's single
        /// reader until <see cref="Finish"/>.
        /// </summary>
        internal static List<Reader> Split(int drones, int minChunks, double gap)
        {
            var items = reader.Items;
            var cuts = new List<int[]>();
            if (items.Count > 0)
            {
                var start = 0;
                for (var i = 1; i < items.Count; i++)
                {
                    if (items[i].Along - items[i - 1].Along > gap)
                    {
                        cuts.Add(new[] { start, i });
                        start = i;
                    }
                }

                cuts.Add(new[] { start, items.Count });
            }

            drones = Math.Max(1, drones);
            while (cuts.Count > drones)
            {
                var best = 0;
                for (var i = 1; i < cuts.Count - 1; i++)
                {
                    if (Size(cuts[i]) + Size(cuts[i + 1]) < Size(cuts[best]) + Size(cuts[best + 1]))
                    {
                        best = i;
                    }
                }

                cuts[best] = new[] { cuts[best][0], cuts[best + 1][1] };
                cuts.RemoveAt(best + 1);
            }

            while (cuts.Count < drones)
            {
                var big = 0;
                for (var i = 1; i < cuts.Count; i++)
                {
                    if (Size(cuts[i]) > Size(cuts[big]))
                    {
                        big = i;
                    }
                }

                if (cuts.Count == 0 || Size(cuts[big]) < 2 * minChunks)
                {
                    break;
                }

                var mid = cuts[big][0] + Size(cuts[big]) / 2;
                var end = cuts[big][1];
                cuts[big] = new[] { cuts[big][0], mid };
                cuts.Insert(big + 1, new[] { mid, end });
            }

            var list = new List<Reader>();
            foreach (var c in cuts)
            {
                list.Add(new Reader(items.GetRange(c[0], Size(c)), reader.Tier, reader.Instruments));
            }

            pieces = list;
            return list;
        }

        private static int Size(int[] cut)
        {
            return cut[1] - cut[0];
        }

        // the reader of the survey in progress: over every chunk still to read (one flier, or the player)
        private static Reader reader = new Reader(new List<Pending>(), 0, Instrument.Ground);

        /// <summary>How far along the path the reading has got (what is behind it is read, or waiting for its chunk to load).</summary>
        public static double ReadFront { get { return reader.Front; } }

        /// <summary>Read chunks, in the order the path reaches them, up to this far along it and for at most this many milliseconds; a chunk that is not loaded is tried again later.</summary>
        public static void ReadUpTo(double along, double milliseconds)
        {
            reader.ReadUpTo(along, milliseconds);
        }

        /// <summary>For the flight's log line: chunks still to read, chunks tried and waiting for the game to load them.</summary>
        public static void Progress(out int left, out int waiting)
        {
            reader.Progress(out left, out waiting);
        }
    }
}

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

            /// <summary>The path this reader's flier takes (a drone of a swarm has its own; null for the survey's one flight).</summary>
            public ISurveyArea Path;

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

            /// <summary>On a server: chunks tried are still on their way from it.</summary>
            public bool Awaiting
            {
                get
                {
                    if (!Tbm.Joined)
                    {
                        return false;
                    }

                    foreach (var j in missed)
                    {
                        if (items[j] != null && RemoteSurvey.Expected(items[j].Cx, items[j].Cz))
                        {
                            return true;
                        }
                    }

                    return false;
                }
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
                if (Tbm.Joined)
                {
                    return RemoteSurvey.Read(c.Cx, c.Cz, Tier, Instruments, c.GroundOnly); // the server reads; the answer is put in the survey as it arrives
                }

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
                PlanShare.Read(c.Cx, c.Cz);

                return true;
            }
        }

        /// <summary>The readers of a survey shared by several drones (null for a survey read by one flier).</summary>
        private static List<Reader> pieces;

        /// <summary>
        /// Shares what is still to read among up to this many drones (slice 3 of Documentation/FleetRefactor.md): each takes neighbouring lanes of the area, with a path of its own that
        /// begins at the near end, so that no drone crosses the area before it starts reading. Narrower lanes are laid where there are more drones than lanes. A drone is given about
        /// <paramref name="minChunks"/> chunks at the least. The pieces replace the survey's single reader until <see cref="Finish"/>.
        /// </summary>
        internal static List<Reader> Split(int drones, int minChunks)
        {
            var items = reader.Items;
            var list = new List<Reader>();
            var area = shared;
            if (items.Count == 0 || area == null)
            {
                return list;
            }

            drones = Math.Max(1, Math.Min(drones, items.Count / Math.Max(1, minChunks)));
            var lanes = area.Lanes(drones);
            if (lanes.Count == 0) // a sliver between lane lines: one drone flies the survey's own path
            {
                list.Add(new Reader(new List<Pending>(items), reader.Tier, reader.Instruments) { Path = flown });
                pieces = list;
                return list;
            }

            var byLane = new List<Pending>[lanes.Count];
            var work = new int[lanes.Count];
            for (var i = 0; i < lanes.Count; i++)
            {
                byLane[i] = new List<Pending>();
            }

            foreach (var c in items)
            {
                var k = SurveyLanes.Nearest(lanes, c.Cx * 16 + 8, c.Cz * 16 + 8);
                byLane[k].Add(c);
                work[k]++;
            }

            var starts = SurveyLanes.Share(work, drones);
            for (var s = 0; s + 1 < starts.Count; s++)
            {
                int first = starts[s], end = starts[s + 1];
                while (first < end && work[first] == 0) // lanes already surveyed are not flown
                {
                    first++;
                }

                while (end > first && work[end - 1] == 0)
                {
                    end--;
                }

                if (first == end)
                {
                    continue;
                }

                var path = new LanePath(lanes.GetRange(first, end - first));
                var mine = new List<Pending>();
                for (var k = first; k < end; k++)
                {
                    mine.AddRange(byLane[k]);
                }

                foreach (var c in mine)
                {
                    c.Along = path.ArcOf(c.Cx * 16 + 8, c.Cz * 16 + 8);
                }

                mine.Sort((m, n) => m.Along.CompareTo(n.Along));
                list.Add(new Reader(mine, reader.Tier, reader.Instruments) { Path = path });
            }

            pieces = list;
            return list;
        }

        // the reader of the survey in progress: over every chunk still to read (one flier, or the player)
        private static Reader reader = new Reader(new List<Pending>(), 0, Instrument.Ground);

        /// <summary>How far along the path the reading has got (what is behind it is read, or waiting for its chunk to load).</summary>
        public static double ReadFront { get { return reader.Front; } }

        /// <summary>On a server: chunks of the survey's one flight are still on their way.</summary>
        public static bool Awaiting { get { return reader.Awaiting; } }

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

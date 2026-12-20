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
        private sealed class Reader
        {
            private readonly List<Pending> items;
            private int scan;                                         // the first one not tried yet
            private readonly List<int> missed = new List<int>();      // tried but not loaded then
            private float nextRetry;

            public readonly int Tier;
            public readonly Instrument Instruments;

            public Reader(List<Pending> items, int tier, Instrument instruments)
            {
                this.items = items;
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

                return true;
            }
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

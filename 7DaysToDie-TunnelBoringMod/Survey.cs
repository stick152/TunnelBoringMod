using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    public enum HazardKind { Void = 1, Structure = 2, Water = 3, Ore = 4 }

    /// <summary>
    /// A survey of the ground along a plan: what lies under the route that the machine should know about. Basic (tier 1) finds voids (caves and
    /// tunnels) and built structures (other tunnels, tracks, prefab basements); deep (tier 2) adds water and ore. It reads the voxels, so it only
    /// sees chunks that are loaded: the stretch beyond them is counted as unreadable (the survey flight, later, is what loads them). Host and single
    /// player only. First slice: kept in memory for the session, free of charge, not yet used by the proposals except to report what they cross.
    /// </summary>
    public static class Survey
    {
        public static int TierCap = 2; // a ceiling the player or a progression gate can put under the drone (1 basic, 2 deep)
        /// <summary>The deepest survey on offer: what the drone's instruments can read (1 basic: voids, structures; 2 deep: adds water and ore), held down by <see cref="TierCap"/>. Setting it sets the cap.</summary>
        public static int AvailableTier { get { return System.Math.Min(TierCap, SurveyDrone.Current.MaxTier); } set { TierCap = value; } }
        public static bool Charge = false; // a survey is paid for in items when on (tbm survey cost on); off until the cost is scaled to a flown survey
        private const int FloorY = 4;      // the bedrock layers are below this

        public sealed class Run
        {
            public int Y0, Y1;
            public HazardKind Kind;
            public byte Ore;       // for ore: which (see OreNames); 0 is other or not recorded (a survey from before the kinds were kept)
            public bool Probable;  // read by an instrument that only sees a blur (airborne magnetometer, EM): shown dimmer and named "probable"; an exact reading of the column replaces it
        }

        public static readonly string[] OreNames = { "other ore", "coal", "iron", "lead", "oil", "potassium nitrate" };
        public static readonly Color32[] OreColors =
        {
            new Color32(255, 230, 60, 255), new Color32(160, 160, 170, 255), new Color32(235, 120, 80, 255),
            new Color32(130, 170, 240, 255), new Color32(190, 110, 255, 255), new Color32(120, 240, 150, 255),
        };

        public static readonly int[] OreCounts = new int[6]; // voxels of each kind of ore

        /// <summary>Which ore a terrain block is, from its name (terrOreIron, terrOreStoneIronRandom, ...).</summary>
        public static byte OreOf(string blockName)
        {
            if (blockName.IndexOf("Coal", StringComparison.Ordinal) >= 0) return 1;
            if (blockName.IndexOf("Iron", StringComparison.Ordinal) >= 0) return 2;
            if (blockName.IndexOf("Lead", StringComparison.Ordinal) >= 0) return 3;
            if (blockName.IndexOf("Oil", StringComparison.Ordinal) >= 0) return 4;
            if (blockName.IndexOf("Potassium", StringComparison.Ordinal) >= 0) return 5;
            return 0;
        }

        /// <summary>Which ore the map and the side view show: -1 is all of them, otherwise an index into OreNames (the other ores are left out; the rest of the survey stays).</summary>
        public static int OreFilter = -1;

        public static bool OreShown(Run r)
        {
            return OreFilter < 0 || r.Kind != HazardKind.Ore || Math.Min((int)r.Ore, OreNames.Length - 1) == OreFilter;
        }

        /// <summary>The ore filter's next setting: all, then each ore the survey found, then all again.</summary>
        public static void NextOre()
        {
            var i = OreFilter;
            do
            {
                i++;
            }
            while (i < OreNames.Length && OreCounts[i] <= 0);
            OreFilter = i >= OreNames.Length ? -1 : i;
            Version++; // the plan and the side view repaint
        }

        public static string OreFilterName()
        {
            return OreFilter < 0 ? "ALL" : OreNames[OreFilter].ToUpperInvariant();
        }

        /// <summary>The map colour of a column: its strongest hazard, and for ore the colour of that ore. False when the filter leaves nothing to show in the column.</summary>
        public static bool ColumnColor(List<Run> runs, out Color32 colour)
        {
            var best = HazardKind.Ore;
            var rank = 0;
            Run ore = null;
            Run winner = null;
            foreach (var r in runs)
            {
                if (!OreShown(r))
                {
                    continue;
                }

                var k = r.Kind == HazardKind.Structure ? 4 : r.Kind == HazardKind.Water ? 3 : r.Kind == HazardKind.Void ? 2 : 1;
                if (r.Kind == HazardKind.Ore && ore == null)
                {
                    ore = r;
                }

                if (k > rank || (k == rank && winner != null && winner.Probable && !r.Probable))
                {
                    rank = k;
                    best = r.Kind;
                    winner = r;
                }
            }

            if (rank == 0)
            {
                colour = default(Color32);
                return false;
            }

            colour = best == HazardKind.Ore ? OreColors[Math.Min((int)ore.Ore, OreColors.Length - 1)] : ColorOf(best);
            if (winner != null && winner.Probable)
            {
                colour = Dim(colour);
            }

            return true;
        }

        /// <summary>Test aid: set every ore run of the survey on show to probable (or exact), keep it, and return how many there were.</summary>
        public static int MarkOre(bool probable)
        {
            var n = 0;
            foreach (var kv in Hazards)
            {
                foreach (var r in kv.Value)
                {
                    if (r.Kind == HazardKind.Ore)
                    {
                        r.Probable = probable;
                        n++;
                    }
                }
            }

            Version++;
            var plan = ProjectRecords.Plans.Find(p => p.Id == PlanId);
            if (plan != null)
            {
                Save();
            }

            return n;
        }

        /// <summary>The colour of a probable reading: the same hue, darker.</summary>
        public static Color32 Dim(Color32 c)
        {
            return new Color32((byte)(c.r * 0.5f), (byte)(c.g * 0.5f), (byte)(c.b * 0.5f), c.a);
        }

        private static void CountOre()
        {
            Array.Clear(OreCounts, 0, OreCounts.Length);
            foreach (var kv in Hazards)
            {
                foreach (var r in kv.Value)
                {
                    if (r.Kind == HazardKind.Ore)
                    {
                        OreCounts[Math.Min((int)r.Ore, OreCounts.Length - 1)] += r.Y1 - r.Y0 + 1;
                    }
                }
            }
        }

        public static string PlanName = "";
        public static string PlanId = "";
        public static ulong Time;          // the world time the survey was read
        private static string followed = ""; // the plan whose file was last looked for
        public static int Tier;
        public static int Version;
        public static int Columns, Unreadable;
        public static readonly Dictionary<Vector3i, List<Run>> Hazards = new Dictionary<Vector3i, List<Run>>(); // (x, 0, z) -> what lies in that column
        public static readonly int[] Counts = new int[5];

        // the lowest ground surface in each 8 x 8 cell of what was read: the route search needs it for the rock cover over the roof
        private static readonly Dictionary<long, int> GroundMin = new Dictionary<long, int>();

        private static long GroundKey(int gx, int gz)
        {
            return ((long)gx << 32) ^ (uint)gz;
        }

        public static bool GroundAt(int x, int z, out int height)
        {
            return GroundMin.TryGetValue(GroundKey(x >> 3, z >> 3), out height);
        }

        /// <summary>The ground height at a column: the world's own where its chunk is loaded, else the survey's (the lowest of the 8 x 8 block it is in), else the world's answer.
        /// A plan beyond the loaded chunks is routed and walked on the survey; asking the world there gives 0 and every walk would end at its first block.</summary>
        public static int GroundHeight(World world, float x, float z)
        {
            int h;
            var bx = Mathf.FloorToInt(x);
            var bz = Mathf.FloorToInt(z);
            if (world.GetChunkFromWorldPos(new Vector3i(bx, 64, bz)) == null && GroundAt(bx, bz, out h))
            {
                return h;
            }

            return (int)world.GetHeightAt(x, z);
        }

        public static bool Has { get { return Hazards.Count > 0 || Columns > 0; } }

        /// <summary>A disc a station has read into this survey (centre block, radius, world time), saved with it: the map draws a ring for each.</summary>
        public struct DiscRead
        {
            public int X, Z, Radius;
            public ulong Time;
        }

        public static readonly List<DiscRead> Reads = new List<DiscRead>();

        /// <summary>The station spots (plan id and spot number) whose placement bonus has been rolled; saved with the survey so a reload or a second read cannot roll again.</summary>
        public static readonly HashSet<string> Rolled = new HashSet<string>();

        /// <summary>The caches the placement bonus buried (block position, the depth is Y): kept with the survey so the map can show them after a reload.</summary>
        public static readonly List<Vector3i> Caches = new List<Vector3i>();

        public static bool WasReadAt(int x, int z)
        {
            return Reads.Exists(r => r.X == x && r.Z == z);
        }

        public static void Clear()
        {
            Reads.Clear();
            Rolled.Clear();
            Caches.Clear();
            followed = ""; // the next Follow looks for the file again
            pending = new List<Pending>();
            scan = 0;
            missed.Clear();
            if (Has)
            {
                Hazards.Clear();
                Covered.Clear();
                GroundMin.Clear();
                Columns = Unreadable = 0;
                Tier = 0;
                PlanName = "";
                PlanId = "";
                Array.Clear(Counts, 0, Counts.Length);
                Array.Clear(OreCounts, 0, OreCounts.Length);
                Version++;
            }
        }

        /// <summary>What a survey of a plan costs: paper for the sheets (one per 2500 square metres of the region, at least one) and, for the deep survey, gunpowder for the charges (one per 5000, at least one).</summary>
        public static void Cost(Plan plan, int tier, out int paper, out int powder)
        {
            var area = RegionArea(plan, tier);
            paper = Math.Max(1, (int)Math.Ceiling(area / 2500.0));
            powder = tier >= 2 ? Math.Max(1, (int)Math.Ceiling(area / 5000.0)) : 0;
        }

        public static string CostText(int paper, int powder)
        {
            return paper + " paper" + (powder > 0 ? " and " + powder + " gunpowder" : "");
        }

        public static bool CanAfford(EntityPlayerLocal player, int paper, int powder)
        {
            return !Charge || (BoringJobs.PlayerHolds(player, ItemClass.GetItem("resourcePaper")) >= paper
                && (powder == 0 || BoringJobs.PlayerHolds(player, ItemClass.GetItem("resourceGunPowder")) >= powder));
        }

        /// <summary>Take the cost from the toolbelt and the bag (bundles of the item count and are unpacked as needed).</summary>
        public static void Pay(EntityPlayerLocal player, int paper, int powder)
        {
            if (Charge)
            {
                BoringJobs.TakeFromPlayer(player, ItemClass.GetItem("resourcePaper"), paper);
                BoringJobs.TakeFromPlayer(player, ItemClass.GetItem("resourceGunPowder"), powder);
            }
        }

        private sealed class Pending
        {
            public int Cx, Cz;     // the chunk (16 x 16 columns)
            public bool GroundOnly; // read before, without the ground heights: only those are taken now
            public double Along;   // how far along the lane-by-lane path the chunk is
        }

        private static List<Pending> pending = new List<Pending>(); // chunks of the region not read yet, in the order the path reaches them
        private static int scan;                                    // the first one not tried yet
        private static readonly List<int> missed = new List<int>(); // tried but not loaded then
        private static int tierNow;
        private static Instrument instrumentsNow = Instrument.Ground;
        public const int GprDepth = 8; // blocks under the surface a ground-penetrating radar sees
        private static readonly Dictionary<Vector3i, List<Run>> chunkCoarse = new Dictionary<Vector3i, List<Run>>(); // what the blurry instruments saw in the chunk being read, as it was
        private static float nextRetry;

        /// <summary>The chunks (x >> 4, z >> 4) whose every column has been read: kept with the survey, so a later flight only flies what is missing.</summary>
        public static readonly HashSet<long> Covered = new HashSet<long>();

        private static long Key(int cx, int cz)
        {
            return ((long)cx << 32) ^ (uint)cz;
        }

        public static bool IsCovered(int x, int z)
        {
            return Covered.Contains(Key(x >> 4, z >> 4));
        }

        // the region: by Pattern, a corridor along the line from START to END (whole chunks), read in passes: out along one side of the line, back along the other
        public static int SideLanes = 2;  // lanes either side of the line (corridor pattern)
        public static int Pattern;        // 0 corridor along the line, 1 box round START and END, 2 a single pass along the line

        /// <summary>The width of a lane: what the map reveals either side of the player, less a little so that lanes overlap.</summary>
        public static int LaneWidth = 48;

        private static int LaneWidthNow()
        {
            int view;
            try
            {
                view = GameUtils.GetViewDistance();
            }
            catch (Exception)
            {
                view = 4;
            }

            // The map reveals the chunks within 4 of the one the player is in (IMapChunkDatabase.Add: 9 x 9 chunks, 144 m), so at least 64 m either side of the line flown,
            // wherever the line falls in its chunk. Lanes 112 m apart (7 chunks) therefore leave no strip unrevealed and overlap by a chunk or so. The view distance must load that much.
            return Math.Max(48, Math.Min(112, 2 * (view - 2) * 16));
        }

        private static ISurveyArea flown; // the area of the survey being flown (Begin)

        /// <summary>The corridor along the plan's line, with the lane width and lanes now (the survey area when the pattern is the corridor).</summary>
        public static SurveyCorridor CorridorOf(Plan plan)
        {
            return new SurveyCorridor(plan.Start.x + 0.5, plan.Start.z + 0.5, plan.End.x + 0.5, plan.End.z + 0.5, LaneWidthNow(), SideLanes);
        }

        /// <summary>The ground a survey of this plan covers, by the pattern chosen: 0 a corridor along the line, 1 the box round START and END, 2 a single pass along the line.</summary>
        public static ISurveyArea AreaOf(Plan plan)
        {
            return AreaOf(plan.Start, plan.End, plan.IsRunway);
        }

        /// <summary>The lane of a runway survey: a single pass of this width (56 m either side) reads the whole site (about 48 m either side of the line, 43 m past each end), which the usual lane of the map's reveal may not. The box pattern is too narrow for a runway, so it is flown as the corridor.</summary>
        private const int RunwayLane = 112;

        private static ISurveyArea AreaOf(Vector3i start, Vector3i end, bool runway)
        {
            var pattern = runway && Pattern == 1 ? 0 : Pattern;
            if (pattern == 1)
            {
                return new SurveyBox(start.x, start.z, end.x, end.z, LaneWidthNow());
            }

            return new SurveyCorridor(start.x + 0.5, start.z + 0.5, end.x + 0.5, end.z + 0.5, runway ? Math.Max(LaneWidthNow(), RunwayLane) : LaneWidthNow(), pattern == 2 ? 0 : SideLanes);
        }

        /// <summary>The same ground, flown from whichever end is nearer the flier: the path begins at the START end, or at the END end when the flier is nearer that (the ground covered is the same either way).</summary>
        public static ISurveyArea AreaOf(Plan plan, Vector3 flier)
        {
            var normal = AreaOf(plan.Start, plan.End, plan.IsRunway);
            var reversed = AreaOf(plan.End, plan.Start, plan.IsRunway);
            double nx, nz, rx, rz;
            normal.PathPoint(0, out nx, out nz);
            reversed.PathPoint(0, out rx, out rz);
            var dn = (nx - flier.x) * (nx - flier.x) + (nz - flier.z) * (nz - flier.z);
            var dr = (rx - flier.x) * (rx - flier.x) + (rz - flier.z) * (rz - flier.z);
            return dr < dn ? reversed : normal;
        }

        /// <summary>How far outside the corridor a chunk's middle may be and the chunk still be read: the half diagonal of a chunk (11.3 m) plus a little, so that every chunk touching the corridor or the runway site beyond its ends (43 m, where the end margin is 40) is read. (A slack of 8 left the corner chunks of a diagonal runway site unread, stalling it at 99 %.)</summary>
        private const double ChunkSlack = 15;

        /// <summary>The chunks of a corridor: those that touch it (whose middle is within a half diagonal of it).</summary>
        private static IEnumerable<KeyValuePair<int, int>> ChunksOf(ISurveyArea c)
        {
            int minX, maxX, minZ, maxZ;
            Box(c, out minX, out maxX, out minZ, out maxZ);
            for (var cx = minX >> 4; cx <= maxX >> 4; cx++)
            {
                for (var cz = minZ >> 4; cz <= maxZ >> 4; cz++)
                {
                    if (c.Contains(cx * 16 + 8, cz * 16 + 8, ChunkSlack))
                    {
                        yield return new KeyValuePair<int, int>(cx, cz);
                    }
                }
            }
        }

        public static void Box(ISurveyArea c, out int minX, out int maxX, out int minZ, out int maxZ)
        {
            var xs = new double[4];
            var zs = new double[4];
            c.Corners(xs, zs);
            minX = ((int)Math.Floor(Math.Min(Math.Min(xs[0], xs[1]), Math.Min(xs[2], xs[3]))) >> 4) << 4;
            maxX = (((int)Math.Ceiling(Math.Max(Math.Max(xs[0], xs[1]), Math.Max(xs[2], xs[3]))) >> 4) << 4) + 15;
            minZ = ((int)Math.Floor(Math.Min(Math.Min(zs[0], zs[1]), Math.Min(zs[2], zs[3]))) >> 4) << 4;
            maxZ = (((int)Math.Ceiling(Math.Max(Math.Max(zs[0], zs[1]), Math.Max(zs[2], zs[3]))) >> 4) << 4) + 15;
        }

        /// <summary>For the flight's log line: chunks still to read, chunks tried and waiting for the game to load them.</summary>
        public static void Progress(out int left, out int waiting)
        {
            left = 0;
            foreach (var c in pending)
            {
                if (c != null)
                {
                    left++;
                }
            }

            waiting = missed.Count;
        }

        public static double PathLength { get { return flown != null ? flown.PathLength : 0; } }

        /// <summary>Where the path is after this much of it.</summary>
        public static void PathPoint(double arc, out double x, out double z)
        {
            if (flown == null)
            {
                x = z = 0;
                return;
            }

            flown.PathPoint(arc, out x, out z);
        }

        /// <summary>The corners of the corridor of the survey being flown or last flown, for drawing; false when there is none.</summary>
        public static bool CorridorCorners(double[] xs, double[] zs)
        {
            if (flown == null)
            {
                return false;
            }

            flown.Corners(xs, zs);
            return true;
        }

        /// <summary>The box round a survey of this plan's corridor, in whole chunks (what the route search lays its lattice over).</summary>
        public static void Box(Plan plan, out int minX, out int maxX, out int minZ, out int maxZ)
        {
            Box(AreaOf(plan), out minX, out maxX, out minZ, out maxZ);
        }

        /// <summary>Chunks of the plan's corridor, and how many of them are not covered yet by the survey that is loaded for it.</summary>
        public static void Chunks(Plan plan, out int total, out int missing)
        {
            total = missing = 0;
            var loaded = Has && PlanId == plan.Id;
            foreach (var c in ChunksOf(AreaOf(plan)))
            {
                total++;
                if (!loaded || !Covered.Contains(Key(c.Key, c.Value)))
                {
                    missing++;
                }
            }
        }

        /// <summary>A survey of this plan is loaded, at least as deep, and only part of its region has been read: the flight can carry on from there.</summary>
        public static bool Resumable(Plan plan, int tier)
        {
            if (!Has || PlanId != plan.Id || Tier < tier || Covered.Count == 0)
            {
                return false;
            }

            if (GroundMin.Count == 0)
            {
                return true; // surveyed before the ground heights were kept: fly it again for those, keeping what it found
            }

            int total, missing;
            Chunks(plan, out total, out missing);
            return missing > 0 && missing < total;
        }

        /// <summary>The ground a survey of the plan has still to read, in square metres: all of it, or what is missing when it resumes.</summary>
        public static double RegionArea(Plan plan, int tier)
        {
            int total, missing;
            Chunks(plan, out total, out missing);
            return (Resumable(plan, tier) ? missing : total) * 256.0;
        }

        /// <summary>Read the whole region at once, from what is loaded now. Returns a line for the player.</summary>
        public static string Read(Plan plan, int tier)
        {
            var failed = Begin(plan, tier);
            if (failed != null)
            {
                return failed;
            }

            ReadUpTo(double.MaxValue, 1e9);
            var text = Finish(plan);
            DropEarlier(plan.Id);
            return text;
        }

        /// <summary>Set up a read of the corridor along the plan's line from START to END (null), or say why not. When part of it is already surveyed, only the rest is read.</summary>
        public static string Begin(Plan plan, int tier)
        {
            return Begin(plan, tier, null);
        }

        /// <param name="flier">Where the flier is: the path begins at the end of the region nearer to it (null: at START).</param>
        public static string Begin(Plan plan, int tier, Vector3? flier)
        {
            var world = GameManager.Instance.World;
            if (world == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "The survey needs the host's world.";
            }

            if (Math.Abs(plan.End.x - plan.Start.x) + Math.Abs(plan.End.z - plan.Start.z) < 1)
            {
                return "START and END are on the same spot.";
            }

            var resume = Resumable(plan, tier);
            var groundPass = resume && GroundMin.Count == 0;
            KeepEarlier(plan.Id, resume);
            if (!resume)
            {
                // a new survey of the plan already held keeps what is known (a station's exact readings, an aerial blur): each column read again keeps what the new instruments cannot
                // see (ReadColumn); another plan starts empty
                var keep = Has && PlanId == plan.Id;
                if (!keep)
                {
                    Hazards.Clear();
                    Array.Clear(Counts, 0, Counts.Length);
                    Array.Clear(OreCounts, 0, OreCounts.Length);
                    GroundMin.Clear();
                    Reads.Clear();
                    Rolled.Clear();
                    Caches.Clear();
                }

                Covered.Clear();
                Time = world.worldTime;
                Tier = keep ? Math.Max(Tier, tier) : tier;
            }

            PlanName = plan.Name;
            PlanId = plan.Id;
            followed = plan.Id;
            tierNow = Tier;
            instrumentsNow = flier.HasValue ? SurveyDrone.Current.Instruments : Instrument.Ground; // a flight reads with the drone's instruments, a read from the ground with everything (until stations exist)
            pending = new List<Pending>();
            scan = 0;
            missed.Clear();

            LaneWidth = LaneWidthNow();
            flown = flier.HasValue ? AreaOf(plan, flier.Value) : AreaOf(plan);
            var region = 0;
            foreach (var c in ChunksOf(flown))
            {
                region++;
                var done = Covered.Contains(Key(c.Key, c.Value));
                if (done && !groundPass)
                {
                    continue;
                }

                pending.Add(new Pending { Cx = c.Key, Cz = c.Value, GroundOnly = done, Along = flown.ArcOf(c.Key * 16 + 8, c.Value * 16 + 8) });
            }

            pending.Sort((m, n) => m.Along.CompareTo(n.Along));
            Columns = region * 256;
            Unreadable = pending.Count * 256;
            return null;
        }

        /// <summary>How far along the path the reading has got (what is behind it is read, or waiting for its chunk to load).</summary>
        public static double ReadFront { get { return scan < pending.Count ? pending[scan].Along : double.MaxValue; } }

        private static bool ReadChunk(World world, Pending c)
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
                        ReadColumn(world, x, z, tierNow, instrumentsNow);
                    }
                }
            }

            if (chunkCoarse.Count > 0)
            {
                BlurChunk(c.Cx, c.Cz);
                chunkCoarse.Clear();
            }

            Covered.Add(Key(c.Cx, c.Cz));
            return true;
        }

        /// <summary>Read chunks, in the order the path reaches them, up to this far along it and for at most this many milliseconds; a chunk that is not loaded is tried again later.</summary>
        public static void ReadUpTo(double along, double milliseconds)
        {
            var world = GameManager.Instance.World;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (missed.Count > 0 && (UnityEngine.Time.time > nextRetry || along == double.MaxValue))
            {
                nextRetry = UnityEngine.Time.time + 0.5f;
                for (var j = missed.Count - 1; j >= 0 && clock.Elapsed.TotalMilliseconds < milliseconds; j--)
                {
                    var c = pending[missed[j]];
                    if (c != null && ReadChunk(world, c))
                    {
                        pending[missed[j]] = null;
                        missed.RemoveAt(j);
                    }
                }
            }

            while (scan < pending.Count && pending[scan].Along <= along && clock.Elapsed.TotalMilliseconds < milliseconds)
            {
                var c = pending[scan];
                if (ReadChunk(world, c))
                {
                    pending[scan] = null;
                }
                else
                {
                    missed.Add(scan);
                }

                scan++;
            }
        }

        /// <summary>Close the read: whatever was not loaded is counted as out of reach, and the survey is kept.</summary>
        public static string Finish(Plan plan)
        {
            Unreadable = 0;
            foreach (var c in pending)
            {
                if (c != null && !c.GroundOnly)
                {
                    Unreadable += 256;
                }
            }

            pending = new List<Pending>();
            scan = 0;
            missed.Clear();
            Version++;
            var tier = tierNow;
            var readable = Columns - Unreadable;
            var text = plan.Name + " surveyed (" + (tier >= 2 ? "deep" : "basic") + "): " + readable + " of " + Columns + " columns read"
                + (Unreadable > 0 ? " (" + (100 * Unreadable / Math.Max(1, Columns)) + "% out of reach, not loaded)" : "")
                + ". Voids " + Counts[(int)HazardKind.Void] + ", structures " + Counts[(int)HazardKind.Structure];
            if (tier >= 2)
            {
                text += ", water " + Counts[(int)HazardKind.Water] + ", ore " + Counts[(int)HazardKind.Ore];
            }

            Tbm.Log.Out($"Survey: {text}");
            Save();
            return text + ".";
        }

        // ---- kept with the save game: one file per plan, next to the project records ----

        /// <summary>Is there a survey on file for the plan.</summary>
        public static bool HasFile(Plan plan)
        {
            try
            {
                return plan != null && File.Exists(FileFor(plan.Id));
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static readonly Dictionary<string, string[]> headerCache = new Dictionary<string, string[]>();
        private static readonly Dictionary<string, long> headerStamp = new Dictionary<string, long>();

        /// <summary>The depth, the number of columns and the world time of a plan's survey on file, read from the first line only (the header), without loading it.</summary>
        public static bool Peek(Plan plan, out int tier, out int columns, out ulong time)
        {
            tier = columns = 0;
            time = 0;
            try
            {
                var path = FileFor(plan.Id);
                if (!File.Exists(path))
                {
                    return false;
                }

                var stamp = File.GetLastWriteTimeUtc(path).Ticks;
                long seen;
                string[] f;
                if (!headerStamp.TryGetValue(plan.Id, out seen) || seen != stamp || !headerCache.TryGetValue(plan.Id, out f))
                {
                    using (var r = new StreamReader(path, Encoding.UTF8))
                    {
                        f = (r.ReadLine() ?? "").Split('\t');
                    }

                    headerCache[plan.Id] = f;
                    headerStamp[plan.Id] = stamp;
                }

                return f.Length >= 7 && f[0] == "H" && int.TryParse(f[3], out tier) && int.TryParse(f[4], out columns) && ulong.TryParse(f[6], out time);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string FileFor(string planId)
        {
            return Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.survey." + planId + ".txt");
        }

        // A fresh survey of a plan replaces the one on file as it is flown, so the earlier one is put by until the new one is complete (a cancelled flight gives it back).
        private static string EarlierFor(string planId)
        {
            return FileFor(planId) + ".prev";
        }

        private static void KeepEarlier(string planId, bool resume)
        {
            try
            {
                var file = FileFor(planId);
                if (!resume && File.Exists(file))
                {
                    File.Copy(file, EarlierFor(planId), true);
                }
                else if (File.Exists(EarlierFor(planId)))
                {
                    File.Delete(EarlierFor(planId)); // carrying on from what is on file: the one put by is older than that
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not put the earlier survey by: {e.Message}");
            }
        }

        /// <summary>The fresh survey is complete: the earlier one is not needed.</summary>
        public static void DropEarlier(string planId)
        {
            try
            {
                if (File.Exists(EarlierFor(planId)))
                {
                    File.Delete(EarlierFor(planId));
                }
            }
            catch (Exception)
            {
            }
        }

        /// <summary>The fresh survey was given up part way: put the earlier one back, on file and in memory. Returns whether there was one.</summary>
        public static bool RestoreEarlier(Plan plan)
        {
            try
            {
                var prev = EarlierFor(plan.Id);
                if (!File.Exists(prev))
                {
                    return false;
                }

                File.Copy(prev, FileFor(plan.Id), true);
                File.Delete(prev);
                followed = "";
                Follow(plan);
                Version++;
                return true;
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not put the earlier survey back: {e.Message}");
                return false;
            }
        }

        /// <summary>A station reads the ground within a radius of a point, with its instruments, into the survey of a plan (kept and saved; the chunks it touches are not marked as
        /// covered, since only a disc of them was read, so a flight or a ground read still goes over them and what the station saw stays where the new set cannot see it). Server only.</summary>
        public static string ReadDisc(Plan plan, Vector3 centre, int radius, int tier, Instrument instruments)
        {
            var world = GameManager.Instance.World;
            if (world == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "The survey needs the host's world.";
            }

            Follow(plan);
            if (PlanId != plan.Id)
            {
                PlanId = plan.Id;
                PlanName = plan.Name;
                Time = world.worldTime;
                Tier = tier;
                followed = plan.Id;
            }

            Tier = Math.Max(Tier, tier);
            tierNow = Tier;
            instrumentsNow = instruments;
            var before = (int[])Counts.Clone();
            var columns = 0;
            var unloaded = 0;
            var cx0 = (int)Math.Floor((centre.x - radius) / 16);
            var cx1 = (int)Math.Floor((centre.x + radius) / 16);
            var cz0 = (int)Math.Floor((centre.z - radius) / 16);
            var cz1 = (int)Math.Floor((centre.z + radius) / 16);
            for (var cx = cx0; cx <= cx1; cx++)
            {
                for (var cz = cz0; cz <= cz1; cz++)
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(cx * 16 + 8, 64, cz * 16 + 8)) == null)
                    {
                        unloaded++;
                        continue;
                    }

                    for (var x = cx * 16; x < cx * 16 + 16; x++)
                    {
                        for (var z = cz * 16; z < cz * 16 + 16; z++)
                        {
                            var dx = x + 0.5f - centre.x;
                            var dz = z + 0.5f - centre.z;
                            if (dx * dx + dz * dz <= radius * radius)
                            {
                                ReadColumn(world, x, z, tierNow, instruments);
                                columns++;
                            }
                        }
                    }

                    if (chunkCoarse.Count > 0)
                    {
                        BlurChunk(cx, cz);
                        chunkCoarse.Clear();
                    }
                }
            }

            Reads.RemoveAll(r => r.X == (int)Math.Floor(centre.x) && r.Z == (int)Math.Floor(centre.z));
            Reads.Add(new DiscRead { X = (int)Math.Floor(centre.x), Z = (int)Math.Floor(centre.z), Radius = radius, Time = world.worldTime });
            Version++;
            Save();
            var text = columns + " columns read within " + radius + " m" + (unloaded > 0 ? " (" + unloaded + " chunks not loaded)" : "")
                + ": voids " + (Counts[(int)HazardKind.Void] - before[(int)HazardKind.Void]) + ", structures " + (Counts[(int)HazardKind.Structure] - before[(int)HazardKind.Structure])
                + ", water " + (Counts[(int)HazardKind.Water] - before[(int)HazardKind.Water]) + ", ore " + (Counts[(int)HazardKind.Ore] - before[(int)HazardKind.Ore]) + " more blocks than before";
            Tbm.Log.Out($"Survey station at {centre}: {text}");
            return text + ".";
        }

        /// <summary>Keep what has been read so far (a flight does this every minute, so a crash loses little).</summary>
        public static void Checkpoint()
        {
            Save();
        }

        internal static void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("H\t").Append(PlanId).Append('\t').Append(PlanName).Append('\t').Append(Tier).Append('\t').Append(Columns).Append('\t').Append(Unreadable)
                    .Append('\t').Append(Time).Append('\t').Append(Counts[1]).Append(',').Append(Counts[2]).Append(',').Append(Counts[3]).Append(',').Append(Counts[4]).Append('\n');
                foreach (var kv in Hazards)
                {
                    sb.Append("C\t").Append(kv.Key.x).Append('\t').Append(kv.Key.z);
                    foreach (var r in kv.Value)
                    {
                        sb.Append('\t').Append((int)r.Kind).Append(r.Probable ? "." + r.Ore + ".1" : (r.Kind == HazardKind.Ore && r.Ore > 0 ? "." + r.Ore : "")).Append(':').Append(r.Y0).Append('-').Append(r.Y1);
                    }

                    sb.Append('\n');
                }

                foreach (var r in Reads)
                {
                    sb.Append("R\t").Append(r.X).Append('\t').Append(r.Z).Append('\t').Append(r.Radius).Append('\t').Append(r.Time).Append('\n');
                }

                foreach (var key in Rolled)
                {
                    sb.Append("T\t").Append(key).Append('\n');
                }

                foreach (var c in Caches)
                {
                    sb.Append("C\t").Append(c.x).Append('\t').Append(c.y).Append('\t').Append(c.z).Append('\n');
                }

                // the chunks fully read, as runs down each column of chunks: K <cx> <cz0>-<cz1> ...
                var byX = new SortedDictionary<int, List<int>>();
                foreach (var key in Covered)
                {
                    var kx = (int)(key >> 32);
                    var kz = (int)(key & 0xFFFFFFFFL);
                    List<int> zs;
                    if (!byX.TryGetValue(kx, out zs))
                    {
                        byX[kx] = zs = new List<int>();
                    }

                    zs.Add(kz);
                }

                foreach (var kv in byX)
                {
                    kv.Value.Sort();
                    sb.Append("K\t").Append(kv.Key);
                    for (var i = 0; i < kv.Value.Count;)
                    {
                        var j = i;
                        while (j + 1 < kv.Value.Count && kv.Value[j + 1] == kv.Value[j] + 1)
                        {
                            j++;
                        }

                        sb.Append('\t').Append(kv.Value[i]).Append('-').Append(kv.Value[j]);
                        i = j + 1;
                    }

                    sb.Append('\n');
                }

                // the ground: G <gx> <gz0> h,h,h ... for each run of cells down a column of cells
                var rows = new SortedDictionary<int, SortedDictionary<int, int>>();
                foreach (var kv in GroundMin)
                {
                    var gx = (int)(kv.Key >> 32);
                    var gz = (int)(kv.Key & 0xFFFFFFFFL);
                    SortedDictionary<int, int> col;
                    if (!rows.TryGetValue(gx, out col))
                    {
                        rows[gx] = col = new SortedDictionary<int, int>();
                    }

                    col[gz] = kv.Value;
                }

                foreach (var row in rows)
                {
                    var start = int.MinValue;
                    var last = int.MinValue;
                    var run = new StringBuilder();
                    foreach (var cell in row.Value)
                    {
                        if (start == int.MinValue || cell.Key != last + 1)
                        {
                            if (run.Length > 0)
                            {
                                sb.Append("G\t").Append(row.Key).Append('\t').Append(start).Append('\t').Append(run).Append('\n');
                            }

                            run.Length = 0;
                            start = cell.Key;
                        }

                        if (run.Length > 0)
                        {
                            run.Append(',');
                        }

                        run.Append(cell.Value);
                        last = cell.Key;
                    }

                    if (run.Length > 0)
                    {
                        sb.Append("G\t").Append(row.Key).Append('\t').Append(start).Append('\t').Append(run).Append('\n');
                    }
                }

                File.WriteAllText(FileFor(PlanId), sb.ToString(), Encoding.UTF8);
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Survey not saved: {e.Message}");
            }
        }

        /// <summary>Keep the survey in memory the one of the plan on show: load its file when the plan changes, drop the survey of another plan.</summary>
        public static void Follow(Plan plan)
        {
            var id = plan != null ? plan.Id : "";
            if (id == followed)
            {
                return;
            }

            Clear();
            followed = id;
            if (plan == null)
            {
                return;
            }

            try
            {
                var path = FileFor(plan.Id);
                if (!File.Exists(path))
                {
                    return;
                }

                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var f = line.Split('\t');
                    if (f[0] == "H" && f.Length >= 8)
                    {
                        PlanId = f[1];
                        PlanName = f[2];
                        Tier = int.Parse(f[3]);
                        Columns = int.Parse(f[4]);
                        Unreadable = int.Parse(f[5]);
                        Time = ulong.Parse(f[6]);
                        var counts = f[7].Split(',');
                        for (var i = 0; i < 4 && i < counts.Length; i++)
                        {
                            Counts[i + 1] = int.Parse(counts[i]);
                        }
                    }
                    else if (f[0] == "R" && f.Length >= 5)
                    {
                        Reads.Add(new DiscRead { X = int.Parse(f[1]), Z = int.Parse(f[2]), Radius = int.Parse(f[3]), Time = ulong.Parse(f[4]) });
                    }
                    else if (f[0] == "T" && f.Length >= 2)
                    {
                        Rolled.Add(f[1]);
                    }
                    else if (f[0] == "C" && f.Length == 4 && f[3].IndexOf(':') < 0)
                    {
                        Caches.Add(new Vector3i(int.Parse(f[1]), int.Parse(f[2]), int.Parse(f[3])));
                    }
                    else if (f[0] == "G" && f.Length >= 4)
                    {
                        var gx = int.Parse(f[1]);
                        var gz = int.Parse(f[2]);
                        foreach (var h in f[3].Split(','))
                        {
                            GroundMin[GroundKey(gx, gz++)] = int.Parse(h);
                        }
                    }
                    else if (f[0] == "K" && f.Length >= 3)
                    {
                        var cx = int.Parse(f[1]);
                        for (var i = 2; i < f.Length; i++)
                        {
                            var dash = f[i].IndexOf('-', 1); // chunk numbers can be negative: "-201--190"
                            var span = new[] { f[i].Substring(0, dash), f[i].Substring(dash + 1) };
                            var from = int.Parse(span[0]);
                            var to = int.Parse(span[1]);
                            for (var cz = from; cz <= to; cz++)
                            {
                                Covered.Add(Key(cx, cz));
                            }
                        }
                    }
                    else if (f[0] == "C" && f.Length >= 4)
                    {
                        var runs = new List<Run>();
                        for (var i = 3; i < f.Length; i++)
                        {
                            var kind = f[i].Split(':');
                            var span = kind[1].Split('-');
                            var kindParts = kind[0].Split('.');
                            runs.Add(new Run { Kind = (HazardKind)int.Parse(kindParts[0]), Ore = kindParts.Length > 1 ? byte.Parse(kindParts[1]) : (byte)0, Probable = kindParts.Length > 2 && kindParts[2] == "1", Y0 = int.Parse(span[0]), Y1 = int.Parse(span[1]) });
                        }

                        Hazards[new Vector3i(int.Parse(f[1]), 0, int.Parse(f[2]))] = runs;
                    }
                }

                CountOre();
                Version++;
                Tbm.Log.Out($"Survey of {plan.Name} loaded: {Hazards.Count} columns with something in them");
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Survey file for {plan.Name} not read: {e.Message}");
                Clear();
                followed = id;
            }
        }

        /// <summary>A plan is gone: its survey goes with it.</summary>
        public static void Forget(Plan plan)
        {
            try
            {
                File.Delete(FileFor(plan.Id));
            }
            catch (Exception)
            {
            }

            if (PlanId == plan.Id)
            {
                Clear();
            }

            followed = "";
        }

        /// <summary>How long ago the survey was read, in game days (the ground changes: caves are dug, tunnels bored), for the survey card.</summary>
        public static string AgeText()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || Time == 0)
            {
                return "";
            }

            var then = GameUtils.WorldTimeToDays(Time);
            var now = GameUtils.WorldTimeToDays(world.worldTime);
            return now <= then ? "read today (day " + then + ")" : "read day " + then + ", " + (now - then) + (now - then == 1 ? " day" : " days") + " ago";
        }

        private static void NoteGround(World world, int x, int z)
        {
            var top = (int)world.GetHeightAt(x + 0.5f, z + 0.5f);
            var gk = GroundKey(x >> 3, z >> 3);
            int lowest;
            if (!GroundMin.TryGetValue(gk, out lowest) || top < lowest)
            {
                GroundMin[gk] = top;
            }
        }

        /// <summary>What the blurry instruments saw in a chunk becomes probable readings: for each 8 x 8 cell and each kind of thing, one band covering all of it (depth rounded out to 8), put in every column of the cell that has no exact reading of that.</summary>
        private static void BlurChunk(int cx, int cz)
        {
            for (var ox = 0; ox < 16; ox += 8)
            {
                for (var oz = 0; oz < 16; oz += 8)
                {
                    var bands = new Dictionary<int, int[]>(); // kind * 256 + ore -> lowest, highest
                    for (var x = cx * 16 + ox; x < cx * 16 + ox + 8; x++)
                    {
                        for (var z = cz * 16 + oz; z < cz * 16 + oz + 8; z++)
                        {
                            List<Run> raw;
                            if (!chunkCoarse.TryGetValue(new Vector3i(x, 0, z), out raw))
                            {
                                continue;
                            }

                            foreach (var r in raw)
                            {
                                var key = (int)r.Kind * 256 + r.Ore;
                                int[] band;
                                if (!bands.TryGetValue(key, out band))
                                {
                                    bands[key] = new[] { r.Y0, r.Y1 };
                                }
                                else
                                {
                                    band[0] = Math.Min(band[0], r.Y0);
                                    band[1] = Math.Max(band[1], r.Y1);
                                }
                            }
                        }
                    }

                    foreach (var kv in bands)
                    {
                        var kind = (HazardKind)(kv.Key / 256);
                        var ore = (byte)(kv.Key % 256);
                        var y0 = Math.Max(FloorY, kv.Value[0] / 8 * 8);
                        var y1 = kv.Value[1] / 8 * 8 + 7;
                        for (var x = cx * 16 + ox; x < cx * 16 + ox + 8; x++)
                        {
                            for (var z = cz * 16 + oz; z < cz * 16 + oz + 8; z++)
                            {
                                var column = new Vector3i(x, 0, z);
                                List<Run> have;
                                if (Hazards.TryGetValue(column, out have))
                                {
                                    if (have.Exists(r => r.Kind == kind && r.Ore == ore && !r.Probable))
                                    {
                                        continue; // read exactly here already
                                    }

                                    foreach (var oldBlur in have.FindAll(r => r.Kind == kind && r.Ore == ore && r.Probable))
                                    {
                                        AddCount(oldBlur, -1); // the new blur replaces the old
                                        have.Remove(oldBlur);
                                    }
                                }
                                else
                                {
                                    Hazards[column] = have = new List<Run>();
                                }

                                have.Add(new Run { Y0 = y0, Y1 = y1, Kind = kind, Ore = ore, Probable = true });
                                Counts[(int)kind] += y1 - y0 + 1;
                                if (kind == HazardKind.Ore)
                                {
                                    OreCounts[Math.Min((int)ore, OreCounts.Length - 1)] += y1 - y0 + 1;
                                }
                            }
                        }
                    }
                }
            }
        }

        private static void ReadColumn(World world, int x, int z, int tier, Instrument instruments)
        {
            List<Run> old;
            Hazards.TryGetValue(new Vector3i(x, 0, z), out old); // replaced below, except what these instruments cannot see

            var top = (int)world.GetHeightAt(x + 0.5f, z + 0.5f);
            var gk = GroundKey(x >> 3, z >> 3);
            int lowest;
            if (!GroundMin.TryGetValue(gk, out lowest) || top < lowest)
            {
                GroundMin[gk] = top;
            }

            List<Run> runs = null;
            List<Run> coarse = null;
            Run open = null;
            Run openCoarse = null;
            for (var y = FloorY; y <= top; y++)
            {
                var p = new Vector3i(x, y, z);
                var bv = world.GetBlock(p);
                HazardKind kind = 0;
                byte ore = 0;
                if (bv.isair)
                {
                    kind = world.IsWater(p) && tier >= 2 ? HazardKind.Water : HazardKind.Void; // air under the ground surface is a void: a cave, or a tunnel
                }
                else if (BoringJobs.IsStructure(bv))
                {
                    kind = HazardKind.Structure;
                }
                else if (tier >= 2 && bv.Block.shape != null && bv.Block.shape.IsTerrain() && bv.Block.GetBlockName().StartsWith("terrOre"))
                {
                    kind = HazardKind.Ore;
                    ore = OreOf(bv.Block.GetBlockName());
                }
                else if (tier >= 2 && world.IsWater(p))
                {
                    kind = HazardKind.Water;
                }

                // what the instruments can see of it: exactly, as a blur, or not at all
                var seen = 0; // 0 not seen, 1 exact, 2 blurred
                if (kind != 0)
                {
                    var shallow = y >= top - GprDepth;
                    switch (kind)
                    {
                        case HazardKind.Structure:
                            seen = 1;
                            break;
                        case HazardKind.Void:
                            seen = (instruments & Instrument.Seismic) != 0 || ((instruments & Instrument.Gpr) != 0 && shallow) ? 1 : 0;
                            break;
                        case HazardKind.Water:
                            seen = (instruments & Instrument.Seismic) != 0 || ((instruments & Instrument.Gpr) != 0 && shallow) ? 1 : (instruments & Instrument.Em) != 0 ? 2 : 0;
                            break;
                        default: // ore: iron shows to a magnetometer, lead to the EM set, the rest (coal, oil, nitrate) only to a station
                            seen = (instruments & Instrument.Seismic) != 0 ? 1
                                : (ore == 2 && (instruments & Instrument.Magnetometer) != 0) || (ore == 3 && (instruments & Instrument.Em) != 0) ? 2 : 0;
                            break;
                    }
                }

                if (seen == 2)
                {
                    open = null;
                    if (openCoarse != null && openCoarse.Kind == kind && openCoarse.Ore == ore && openCoarse.Y1 == y - 1)
                    {
                        openCoarse.Y1 = y;
                    }
                    else
                    {
                        openCoarse = new Run { Y0 = y, Y1 = y, Kind = kind, Ore = ore };
                        if (coarse == null)
                        {
                            coarse = new List<Run>();
                        }

                        coarse.Add(openCoarse);
                    }

                    continue;
                }

                if (seen == 0)
                {
                    open = null;
                    openCoarse = null;
                    continue;
                }

                openCoarse = null;
                if (open != null && open.Kind == kind && open.Ore == ore && open.Y1 == y - 1)
                {
                    open.Y1 = y;
                }
                else
                {
                    open = new Run { Y0 = y, Y1 = y, Kind = kind, Ore = ore };
                    if (runs == null)
                    {
                        runs = new List<Run>();
                    }

                    runs.Add(open);
                }

                Counts[(int)kind]++;
                if (kind == HazardKind.Ore)
                {
                    OreCounts[ore]++;
                }
            }

            // what the column held before: all of it leaves the count, and what these instruments cannot see comes back
            var column = new Vector3i(x, 0, z);
            if (old != null)
            {
                foreach (var r in old)
                {
                    AddCount(r, -1);
                }

                foreach (var r in KeptFrom(old, runs, top, instruments))
                {
                    AddCount(r, 1);
                    if (runs == null)
                    {
                        runs = new List<Run>();
                    }

                    runs.Add(r);
                }

                if (runs != null)
                {
                    runs.Sort((m, n) => m.Y0.CompareTo(n.Y0));
                }
            }

            if (runs != null)
            {
                Hazards[column] = runs;
            }
            else
            {
                Hazards.Remove(column);
            }

            if (coarse != null)
            {
                chunkCoarse[column] = coarse;
            }
        }

        private static void AddCount(Run r, int sign)
        {
            var n = sign * (r.Y1 - r.Y0 + 1);
            Counts[(int)r.Kind] += n;
            if (r.Kind == HazardKind.Ore)
            {
                OreCounts[Math.Min((int)r.Ore, OreCounts.Length - 1)] += n;
            }
        }

        /// <summary>What an earlier reading of a column holds that a new reading with these instruments cannot replace: a station's exact voids and ore under a drone's pass, the deep part of
        /// a void under a GPR, an aerial blur of what the new set does not see at all. What the new set can see is replaced by what it read.</summary>
        private static List<Run> KeptFrom(List<Run> old, List<Run> fresh, int top, Instrument instruments)
        {
            var kept = new List<Run>();
            var seismic = (instruments & Instrument.Seismic) != 0;
            var gpr = (instruments & Instrument.Gpr) != 0;
            foreach (var r in old)
            {
                if (seismic || r.Kind == HazardKind.Structure)
                {
                    continue; // read again, exactly
                }

                if (r.Probable)
                {
                    if (fresh == null || !fresh.Exists(f => f.Kind == r.Kind && f.Ore == r.Ore))
                    {
                        kept.Add(r); // a blur: replaced only by BlurChunk, or by an exact reading of the same
                    }

                    continue;
                }

                if (gpr && (r.Kind == HazardKind.Void || r.Kind == HazardKind.Water))
                {
                    var y1 = Math.Min(r.Y1, top - GprDepth - 1); // the shallow part is read again, the deep part stays
                    if (y1 >= r.Y0)
                    {
                        kept.Add(new Run { Y0 = r.Y0, Y1 = y1, Kind = r.Kind, Ore = r.Ore });
                    }

                    continue;
                }

                if (r.Kind == HazardKind.Ore || r.Kind == HazardKind.Void || r.Kind == HazardKind.Water)
                {
                    kept.Add(r);
                }
            }

            return kept;
        }

        /// <summary>What a column holds, as text for the cursor line, or null.</summary>
        public static string Describe(int x, int z)
        {
            List<Run> runs;
            if (!Hazards.TryGetValue(new Vector3i(x, 0, z), out runs))
            {
                return null;
            }

            var text = "";
            foreach (var r in runs)
            {
                text += (text.Length > 0 ? ", " : "") + (r.Kind == HazardKind.Ore ? OreNames[Math.Min((int)r.Ore, OreNames.Length - 1)] : Name(r.Kind)) + (r.Probable ? " (probable)" : "") + " y " + r.Y0 + (r.Y1 > r.Y0 ? "-" + r.Y1 : "");
            }

            return "Survey: " + text;
        }

        public static string Name(HazardKind k)
        {
            switch (k)
            {
                case HazardKind.Void: return "void";
                case HazardKind.Structure: return "structure";
                case HazardKind.Water: return "water";
                default: return "ore";
            }
        }

        public static Color32 ColorOf(HazardKind k)
        {
            switch (k)
            {
                case HazardKind.Void: return new Color32(255, 140, 40, 255);
                case HazardKind.Structure: return new Color32(255, 70, 200, 255);
                case HazardKind.Water: return new Color32(60, 120, 255, 255);
                default: return new Color32(255, 230, 60, 255);
            }
        }

        /// <summary>The strongest hazard in a column (a structure beats water beats a void beats ore), for the plan view.</summary>
        public static HazardKind Strongest(List<Run> runs)
        {
            var best = HazardKind.Ore;
            var rank = 0;
            foreach (var r in runs)
            {
                var k = r.Kind == HazardKind.Structure ? 4 : r.Kind == HazardKind.Water ? 3 : r.Kind == HazardKind.Void ? 2 : 1;
                if (k > rank)
                {
                    rank = k;
                    best = r.Kind;
                }
            }

            return best;
        }

        /// <summary>How bad a route is against the survey: each tunnel cell (three columns wide, the tunnel's height) that lies in a structure counts 100 (the carrier stops at one), in water 10, in a void 3. 0 is clear.</summary>
        public static int Score(List<Vector3i> cells, int height)
        {
            var score = 0;
            if (Hazards.Count == 0)
            {
                return 0;
            }

            foreach (var c in cells)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        List<Run> runs;
                        if (!Hazards.TryGetValue(new Vector3i(c.x + dx, 0, c.z + dz), out runs))
                        {
                            continue;
                        }

                        foreach (var r in runs)
                        {
                            if (r.Y1 >= c.y && r.Y0 < c.y + height)
                            {
                                score += r.Kind == HazardKind.Structure ? 100 : r.Kind == HazardKind.Water ? 10 : r.Kind == HazardKind.Void ? 3 : 0;
                            }
                        }
                    }
                }
            }

            return score;
        }

        /// <summary>How many ore voxels the tunnel cuts through (three columns wide, the tunnel's height; each voxel counted once).</summary>
        public static int OreIn(List<Vector3i> cells, int height)
        {
            var seen = new HashSet<Vector3i>();
            foreach (var c in cells)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        List<Run> runs;
                        if (!Hazards.TryGetValue(new Vector3i(c.x + dx, 0, c.z + dz), out runs))
                        {
                            continue;
                        }

                        foreach (var r in runs)
                        {
                            if (r.Kind != HazardKind.Ore)
                            {
                                continue;
                            }

                            for (var y = Math.Max(r.Y0, c.y); y <= Math.Min(r.Y1, c.y + height - 1); y++)
                            {
                                seen.Add(new Vector3i(c.x + dx, y, c.z + dz));
                            }
                        }
                    }
                }
            }

            return seen.Count;
        }

        /// <summary>The hazards a route's tunnel crosses: for each, the first chainage (metres along the route) and what it is. Cells are the floor-centres, the tunnel is height cells tall.</summary>
        public static string Crosses(List<Vector3i> cells, int height, int halfWidth)
        {
            if (!Has || Hazards.Count == 0 || cells.Count == 0)
            {
                return "";
            }

            var seen = new Dictionary<HazardKind, int>();
            for (var i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                for (var dx = -halfWidth; dx <= halfWidth; dx++)
                {
                    for (var dz = -halfWidth; dz <= halfWidth; dz++)
                    {
                        List<Run> runs;
                        if (!Hazards.TryGetValue(new Vector3i(c.x + dx, 0, c.z + dz), out runs))
                        {
                            continue;
                        }

                        foreach (var r in runs)
                        {
                            if (r.Y1 >= c.y && r.Y0 < c.y + height && !seen.ContainsKey(r.Kind))
                            {
                                seen[r.Kind] = i + 1;
                            }
                        }
                    }
                }
            }

            var text = "";
            foreach (var kv in seen)
            {
                text += (text.Length > 0 ? ", " : "") + Name(kv.Key) + " at " + kv.Value + " m";
            }

            return text.Length > 0 ? "  Crosses: " + text + "." : "";
        }
    }
}

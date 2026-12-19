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

        /// <summary>The colour of ore kind <paramref name="i"/>: the table above, or the colour blind palette's.</summary>
        public static Color32 OreColor(int i)
        {
            i = Math.Min(Math.Max(i, 0), OreColors.Length - 1);
            var p = FieldbookCore.Palette.Ore(i);
            return p == null ? OreColors[i] : new Color32((byte)p[0], (byte)p[1], (byte)p[2], 255);
        }

        /// <summary>Hazard colour number <paramref name="kind"/> (0 void, 1 structure, 2 water, 3 default) from the colour blind palette, or <paramref name="off"/>.</summary>
        public static Color32 ColorOfHazardOr(int kind, Color32 off)
        {
            var p = FieldbookCore.Palette.Hazard(kind);
            return p == null ? off : new Color32((byte)p[0], (byte)p[1], (byte)p[2], 255);
        }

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

        /// <summary>Quick toggle: the survey overlays (map dots, legend, side view bands) are hidden while on. The data stays; routing still uses it. Kept between sessions (GlobalSettings).</summary>
        public static bool Hidden;

        /// <summary>Whether this run is on show under the filter. All shows everything. A named ore shows only that ore (no voids, structures or water). Other (index 0) shows everything that is not one of the named ores: voids, structures, water and ore of no recorded kind.</summary>
        public static bool OreShown(Run r)
        {
            if (OreFilter < 0)
            {
                return true;
            }

            return r.Kind == HazardKind.Ore ? Math.Min((int)r.Ore, OreNames.Length - 1) == OreFilter : OreFilter == 0;
        }

        /// <summary>Whether a void, structure or water line is on show under the filter (all, or Other).</summary>
        public static bool KindShown(HazardKind k)
        {
            return OreFilter < 0 || (k != HazardKind.Ore && OreFilter == 0);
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

            colour = best == HazardKind.Ore ? OreColor((int)ore.Ore) : ColorOf(best);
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

        private static int Delta(HazardKind k)
        {
            return Counts[(int)k] - countsAtBegin[(int)k];
        }

        /// <summary>Count every kind of hazard and ore in what is held (exact: after a column is read again the running counts would be too high).</summary>
        private static void CountAll()
        {
            Array.Clear(Counts, 0, Counts.Length);
            Array.Clear(OreCounts, 0, OreCounts.Length);
            foreach (var kv in Hazards)
            {
                foreach (var r in kv.Value)
                {
                    var n = r.Y1 - r.Y0 + 1;
                    Counts[Math.Min((int)r.Kind, Counts.Length - 1)] += n;
                    if (r.Kind == HazardKind.Ore)
                    {
                        OreCounts[Math.Min((int)r.Ore, OreCounts.Length - 1)] += n;
                    }
                }
            }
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
        private const string Loaded = "*";
        private static string followed = ""; // Loaded once the save's survey file has been read; empty until then
        private static int[] countsAtBegin = new int[5];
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

        public static bool Has { get { return Hazards.Count > 0 || Columns > 0 || Covered.Count > 0; } }

        /// <summary>A disc a station has read into this survey (centre block, radius, world time), saved with it: the map draws a ring for each.</summary>
        public struct DiscRead
        {
            public int X, Z, Radius;
            public int Tier;      // the depth the station read at (1 basic, 2 deep)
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
        internal static readonly CoverMap Covered = new CoverMap();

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
            return plan.IsArea ? PolygonOf(plan, plan.Outline[0].x, plan.Outline[0].z) : plan.IsSite ? SiteArea(plan) : AreaOf(plan.Start, plan.End, plan.IsRunway);
        }

        /// <summary>The ground of a survey Area plan: its outline, flown from the corner of its box nearest this point.</summary>
        private static ISurveyArea PolygonOf(Plan plan, double fromX, double fromZ)
        {
            var corners = plan.Outline;
            var xs = new List<double>();
            var zs = new List<double>();
            foreach (var c in corners)
            {
                xs.Add(c.x + 0.5);
                zs.Add(c.z + 0.5);
            }

            return new SurveyPolygon(xs, zs, LaneWidthNow(), fromX, fromZ);
        }

        /// <summary>A site's ground: the square round its point that holds its disc, in whole chunks.</summary>
        private static ISurveyArea SiteArea(Plan plan)
        {
            var s = plan.Start;
            var reach = Math.Max(0, plan.SiteRadius - SurveyBox.Margin);
            return new SurveyBox(s.x - reach, s.z - reach, s.x + reach, s.z + reach, LaneWidthNow());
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
            if (plan.IsArea)
            {
                return PolygonOf(plan, flier.x, flier.z);
            }

            if (plan.IsSite)
            {
                return SiteArea(plan);
            }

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

        /// <summary>Chunks of the plan's corridor, and how many of them the survey has not read yet (at this depth or deeper).</summary>
        public static void Chunks(Plan plan, int tier, out int total, out int missing)
        {
            total = missing = 0;
            foreach (var c in ChunksOf(AreaOf(plan)))
            {
                total++;
                if (!Covered.Has(Key(c.Key, c.Value), tier))
                {
                    missing++;
                }
            }
        }

        public static void Chunks(Plan plan, out int total, out int missing)
        {
            Chunks(plan, 1, out total, out missing);
        }

        private sealed class Summed
        {
            public int Version, Count, Tier, Columns, Total, Deep;
            public double BasicFrac, DeepFrac;
            public readonly int[] Counts = new int[5];
            public readonly int[] Ore = new int[6];
        }

        private static readonly Dictionary<string, Summed> summed = new Dictionary<string, Summed>();
        private static readonly Dictionary<string, Summed> lastSummed = new Dictionary<string, Summed>();

        /// <summary>What the survey holds of this plan's corridor: the shallowest depth read in it, and the columns read. The survey is of the ground, so any plan asks it about its own ground.</summary>
        public static bool Summary(Plan plan, out int tier, out int columns, out ulong time)
        {
            tier = columns = 0;
            time = Time;
            if (plan == null || !plan.Surveyable)
            {
                return false;
            }

            Follow(plan);
            var key = plan.Id + "|" + plan.Start + "|" + plan.End + "|" + Pattern + "|" + SideLanes + "|" + plan.IsRunway + "|" + plan.SiteRadius + "|" + LaneWidthNow() + (plan.IsArea ? "|" + string.Join(";", plan.Outline.ConvertAll(o => o.x + "," + o.z).ToArray()) : "");
            Summed s;
            if (!summed.TryGetValue(key, out s) || s.Version != Version || s.Count != Covered.Count + Reads.Count)
            {
                s = new Summed { Version = Version, Count = Covered.Count + Reads.Count };
                var area = AreaOf(plan);
                var min = int.MaxValue;
                foreach (var c in ChunksOf(area))
                {
                    var t = Covered.TierOf(Key(c.Key, c.Value));
                    s.Total++;
                    if (t >= 2)
                    {
                        s.Deep++;
                    }

                    if (t > 0)
                    {
                        s.Columns += 256;
                        min = Math.Min(min, t);
                        for (var x = c.Key * 16; x < c.Key * 16 + 16; x++)
                        {
                            for (var z = c.Value * 16; z < c.Value * 16 + 16; z++)
                            {
                                List<Run> runs;
                                if (!Hazards.TryGetValue(new Vector3i(x, 0, z), out runs))
                                {
                                    continue;
                                }

                                foreach (var r in runs)
                                {
                                    var n = r.Y1 - r.Y0 + 1;
                                    s.Counts[Math.Min((int)r.Kind, 4)] += n;
                                    if (r.Kind == HazardKind.Ore)
                                    {
                                        s.Ore[Math.Min((int)r.Ore, 5)] += n;
                                    }
                                }
                            }
                        }
                    }
                }

                if (s.Columns > 0)
                {
                    s.Tier = min;
                }
                else
                {
                    foreach (var r in Reads) // a station's disc inside the corridor, where no chunk is read whole
                    {
                        if (area.Contains(r.X + 0.5, r.Z + 0.5, 0))
                        {
                            s.Columns += (int)(Math.PI * r.Radius * r.Radius);
                            s.Tier = Math.Max(1, Tier);
                        }
                    }
                }

                s.BasicFrac = s.Total > 0 ? s.Columns / 256.0 / s.Total : 0;
                s.DeepFrac = s.Total > 0 ? s.Deep / (double)s.Total : 0;
                if (plan.IsSite || plan.IsArea)
                {
                    // a site is its disc and an area its outline: sample it every 4 m (wider for a big area); a point is read when its chunk was, or a station's disc holds it
                    var c0 = plan.Start;
                    var rad = plan.SiteRadius;
                    var outline = plan.Outline;
                    var ox = new List<double>();
                    var oz = new List<double>();
                    int rx0 = -rad, rx1 = rad, rz0 = -rad, rz1 = rad, sampleStep = 4;
                    if (plan.IsArea)
                    {
                        int ax0 = int.MaxValue, ax1 = int.MinValue, az0 = int.MaxValue, az1 = int.MinValue;
                        foreach (var o in outline)
                        {
                            ox.Add(o.x + 0.5);
                            oz.Add(o.z + 0.5);
                            ax0 = Math.Min(ax0, o.x);
                            ax1 = Math.Max(ax1, o.x);
                            az0 = Math.Min(az0, o.z);
                            az1 = Math.Max(az1, o.z);
                        }

                        rx0 = ax0 - c0.x;
                        rx1 = ax1 - c0.x;
                        rz0 = az0 - c0.z;
                        rz1 = az1 - c0.z;
                        sampleStep = Math.Max(4, (int)Math.Ceiling(Math.Sqrt((double)(rx1 - rx0 + 1) * (rz1 - rz0 + 1) / 4000.0)));
                    }

                    int samples = 0, readN = 0, deepN = 0;
                    for (var dx = rx0; dx <= rx1; dx += sampleStep)
                    {
                        for (var dz = rz0; dz <= rz1; dz += sampleStep)
                        {
                            if (plan.IsArea ? !SurveyPolygon.Inside(ox, oz, c0.x + dx + 0.5, c0.z + dz + 0.5) : dx * dx + dz * dz > rad * rad)
                            {
                                continue;
                            }

                            samples++;
                            var wx = c0.x + dx;
                            var wz = c0.z + dz;
                            var t = Covered.TierOf(Key(wx >> 4, wz >> 4));
                            foreach (var d in Reads)
                            {
                                var ex = wx - d.X;
                                var ez = wz - d.Z;
                                if (ex * ex + ez * ez <= d.Radius * d.Radius)
                                {
                                    t = Math.Max(t, d.Tier);
                                }
                            }

                            if (t > 0)
                            {
                                readN++;
                                if (t >= 2)
                                {
                                    deepN++;
                                }
                            }
                        }
                    }

                    if (samples > 0)
                    {
                        s.BasicFrac = readN / (double)samples;
                        s.DeepFrac = deepN / (double)samples;
                        s.Columns = readN * 16;
                        s.Tier = readN == 0 ? 0 : deepN == readN ? 2 : 1;
                    }
                }

                summed[key] = s;
            }

            lastSummed[plan.Id] = s; // the entry for the plan as it is now (the cache may hold older ones for its earlier shapes)
            tier = s.Tier;
            columns = s.Columns;
            return columns > 0;
        }

        /// <summary>What the survey found within the chunks read along the plan's corridor: blocks of each kind of hazard (index HazardKind) and of each ore (index of OreNames). Null when nothing of it is read.</summary>
        public static bool CorridorCounts(Plan plan, out int[] counts, out int[] ore)
        {
            counts = null;
            ore = null;
            int tier, columns;
            ulong time;
            if (!Summary(plan, out tier, out columns, out time))
            {
                return false;
            }

            Summed s;
            if (!lastSummed.TryGetValue(plan.Id, out s))
            {
                return false;
            }

            counts = s.Counts;
            ore = s.Ore;
            return true;
        }

        /// <summary>The fractions of the plan's corridor (chunks) read at least basic, and read deep.</summary>
        public static void Fractions(Plan plan, out double basic, out double deep)
        {
            basic = deep = 0;
            int tier, columns;
            ulong time;
            if (!Summary(plan, out tier, out columns, out time))
            {
                return;
            }

            Summed now;
            if (lastSummed.TryGetValue(plan.Id, out now))
            {
                basic = now.BasicFrac;
                deep = now.DeepFrac;
            }
        }

        /// <summary>The survey holds something of this plan's ground.</summary>
        public static bool HasFor(Plan plan)
        {
            int tier, columns;
            ulong time;
            return Summary(plan, out tier, out columns, out time);
        }

        /// <summary>A survey is loaded, at least as deep, and only part of the plan's corridor has been read: the flight can carry on from there.</summary>
        public static bool Resumable(Plan plan, int tier)
        {
            if (!Has || Covered.Count == 0)
            {
                return false;
            }

            if (GroundMin.Count == 0)
            {
                return true; // surveyed before the ground heights were kept: fly it again for those, keeping what it found
            }

            int total, missing;
            Chunks(plan, tier, out total, out missing);
            return missing > 0 && missing < total;
        }

        /// <summary>The ground a survey of the plan has still to read, in square metres: all of it, or what is missing when it resumes.</summary>
        public static double RegionArea(Plan plan, int tier)
        {
            int total, missing;
            Chunks(plan, tier, out total, out missing);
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
            return Finish(plan);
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

            if (!plan.IsSite && !plan.IsArea && Math.Abs(plan.End.x - plan.Start.x) + Math.Abs(plan.End.z - plan.Start.z) < 1)
            {
                return "START and END are on the same spot.";
            }

            Follow(plan); // the survey is of the ground: one file for the world, read once
            var resume = Resumable(plan, tier);
            var groundPass = resume && GroundMin.Count == 0;
            Time = world.worldTime;
            Tier = Math.Max(Tier, tier);
            countsAtBegin = (int[])Counts.Clone();

            PlanName = plan.Name;
            PlanId = plan.Id;
            tierNow = tier;
            instrumentsNow = flier.HasValue ? SurveyDrone.Current.Instruments : Instrument.Ground; // a flight reads with the drone's instruments, a read from the ground with everything (until stations exist)
            pending = new List<Pending>();
            scan = 0;
            missed.Clear();

            LaneWidth = LaneWidthNow();
            flown = flier.HasValue ? AreaOf(plan, flier.Value) : AreaOf(plan);
            var region = 0;
            var wanted = new List<KeyValuePair<int, int>>(ChunksOf(flown));
            var refresh = !groundPass && wanted.TrueForAll(c => Covered.Has(Key(c.Key, c.Value), tier)); // all of it read already: read it again
            foreach (var c in wanted)
            {
                region++;
                var done = Covered.Has(Key(c.Key, c.Value), tier);
                if (done && !groundPass && !refresh)
                {
                    continue;
                }

                pending.Add(new Pending { Cx = c.Key, Cz = c.Value, GroundOnly = done && groundPass, Along = flown.ArcOf(c.Key * 16 + 8, c.Value * 16 + 8) });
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

            if (!c.GroundOnly)
            {
                Covered.Set(Key(c.Cx, c.Cz), tierNow);
            }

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
            CountAll();
            Version++;
            var tier = tierNow;
            var readable = Columns - Unreadable;
            var text = plan.Name + " surveyed (" + (tier >= 2 ? "deep" : "basic") + "): " + readable + " of " + Columns + " columns read"
                + (Unreadable > 0 ? " (" + (100 * Unreadable / Math.Max(1, Columns)) + "% out of reach, not loaded)" : "")
                + ". Found voids " + Delta(HazardKind.Void) + ", structures " + Delta(HazardKind.Structure);
            if (tier >= 2)
            {
                text += ", water " + Delta(HazardKind.Water) + ", ore " + Delta(HazardKind.Ore);
            }

            Tbm.Log.Out($"Survey: {text}");
            Save();
            return text + ".";
        }

        // ---- kept with the save game: one file for the whole world, next to the project records ----
        // (before this, one file per plan: TunnelBoringMod.survey.<plan>.txt; those are merged in the first time and set aside as .migrated)

        private static string WorldFile()
        {
            return Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.survey.txt");
        }

        /// <summary>Forget what the survey holds of this plan's corridor (the player asked): the chunks read, their hazards and ground heights, and the station discs. Ground the corridor shares with another plan is forgotten for it too. Returns the chunks forgotten.</summary>
        public static int ForgetArea(Plan plan)
        {
            Follow(plan);
            var area = AreaOf(plan);
            var forgotten = 0;
            foreach (var c in new List<KeyValuePair<int, int>>(ChunksOf(area)))
            {
                var key = Key(c.Key, c.Value);
                if (!Covered.Contains(key))
                {
                    continue;
                }

                Covered.Remove(key);
                forgotten++;
                for (var x = c.Key * 16; x < c.Key * 16 + 16; x++)
                {
                    for (var z = c.Value * 16; z < c.Value * 16 + 16; z++)
                    {
                        Hazards.Remove(new Vector3i(x, 0, z));
                    }
                }

                for (var gx = c.Key * 2; gx < c.Key * 2 + 2; gx++)
                {
                    for (var gz = c.Value * 2; gz < c.Value * 2 + 2; gz++)
                    {
                        GroundMin.Remove(GroundKey(gx, gz));
                    }
                }
            }

            Reads.RemoveAll(r => area.Contains(r.X + 0.5, r.Z + 0.5, 0));
            CountAll();
            Version++;
            Save();
            return forgotten;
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
            PlanId = plan.Id;
            PlanName = plan.Name;
            Time = world.worldTime;
            Tier = Math.Max(Tier, tier);
            tierNow = tier;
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
            Reads.Add(new DiscRead { X = (int)Math.Floor(centre.x), Z = (int)Math.Floor(centre.z), Radius = radius, Tier = tier, Time = world.worldTime });
            CountAll();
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
                    sb.Append("R\t").Append(r.X).Append('\t').Append(r.Z).Append('\t').Append(r.Radius).Append('\t').Append(r.Time).Append('\t').Append(r.Tier).Append('\n');
                }

                foreach (var key in Rolled)
                {
                    sb.Append("T\t").Append(key).Append('\n');
                }

                foreach (var c in Caches)
                {
                    sb.Append("C\t").Append(c.x).Append('\t').Append(c.y).Append('\t').Append(c.z).Append('\n');
                }

                // the chunks read and how deep: Q <depth> <cx> <cz0>-<cz1> ...
                foreach (var line in Covered.ToLines())
                {
                    sb.Append(line).Append('\n');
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

                var path = WorldFile();
                File.WriteAllText(path + ".tmp", sb.ToString(), Encoding.UTF8); // whole or not at all: this file holds every survey of the world
                File.Copy(path + ".tmp", path, true);
                File.Delete(path + ".tmp");
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Survey not saved: {e.Message}");
            }
        }

        private static int HeaderTier(string path)
        {
            try
            {
                using (var r = new StreamReader(path, Encoding.UTF8))
                {
                    var f = (r.ReadLine() ?? "").Split('\t');
                    int t;
                    return f.Length >= 4 && f[0] == "H" && int.TryParse(f[3], out t) ? t : 1;
                }
            }
            catch (Exception)
            {
                return 1;
            }
        }

        /// <summary>Take in one survey file (the world's, or an old per-plan one); a column in it replaces the one held.</summary>
        private static void LoadFile(string path)
        {
            var fileTier = 1;
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                var f = line.Split('\t');
                if (f[0] == "H" && f.Length >= 8)
                {
                    fileTier = int.Parse(f[3]);
                    Tier = Math.Max(Tier, fileTier);
                    Time = Math.Max(Time, ulong.Parse(f[6]));
                }
                else if (f[0] == "R" && f.Length >= 5)
                {
                    var rx = int.Parse(f[1]);
                    var rz = int.Parse(f[2]);
                    Reads.RemoveAll(r => r.X == rx && r.Z == rz);
                    Reads.Add(new DiscRead { X = rx, Z = rz, Radius = int.Parse(f[3]), Time = ulong.Parse(f[4]), Tier = f.Length >= 6 ? int.Parse(f[5]) : Math.Max(1, fileTier) });
                }
                else if (f[0] == "T" && f.Length >= 2)
                {
                    Rolled.Add(f[1]);
                }
                else if (f[0] == "C" && f.Length == 4 && f[3].IndexOf(':') < 0)
                {
                    var cache = new Vector3i(int.Parse(f[1]), int.Parse(f[2]), int.Parse(f[3]));
                    if (!Caches.Contains(cache))
                    {
                        Caches.Add(cache);
                    }
                }
                else if (f[0] == "G" && f.Length >= 4)
                {
                    var gx = int.Parse(f[1]);
                    var gz = int.Parse(f[2]);
                    foreach (var h in f[3].Split(','))
                    {
                        var height = int.Parse(h);
                        int held;
                        var gk = GroundKey(gx, gz++);
                        if (!GroundMin.TryGetValue(gk, out held) || height < held)
                        {
                            GroundMin[gk] = height;
                        }
                    }
                }
                else if (f[0] == "K" || f[0] == "Q")
                {
                    if (!Covered.AddLine(f, fileTier))
                    {
                        Tbm.Log.Warning("Survey: a coverage line was not read");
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
        }

        /// <summary>Have the world's survey in memory: read its file the first time (and merge in the per-plan files of before). The plan is not used: the survey is of the ground.</summary>
        public static void Follow(Plan plan)
        {
            if (followed == Loaded || GameManager.Instance == null || GameManager.Instance.World == null)
            {
                return;
            }

            Clear();
            followed = Loaded;
            try
            {
                var world = WorldFile();
                if (File.Exists(world))
                {
                    LoadFile(world);
                }

                var old = new List<KeyValuePair<int, string>>();
                foreach (var path in Directory.GetFiles(GameIO.GetSaveGameDir(), "TunnelBoringMod.survey.*.txt"))
                {
                    old.Add(new KeyValuePair<int, string>(HeaderTier(path), path));
                }

                old.Sort((m, n) => m.Key != n.Key ? m.Key.CompareTo(n.Key) : string.CompareOrdinal(m.Value, n.Value)); // the deepest last, so its columns win
                var merged = new List<string>();
                foreach (var o in old)
                {
                    try
                    {
                        LoadFile(o.Value);
                        merged.Add(o.Value);
                    }
                    catch (Exception e)
                    {
                        Tbm.Log.Warning($"Old survey file {Path.GetFileName(o.Value)} not read, left where it is: {e.Message}");
                    }
                }

                CountAll();
                Version++;
                if (merged.Count > 0)
                {
                    Save();
                    if (File.Exists(world) && new FileInfo(world).Length > 0)
                    {
                        foreach (var path in merged)
                        {
                            File.Delete(path + ".migrated");
                            File.Move(path, path + ".migrated");
                        }

                        Tbm.Log.Out($"Survey: {merged.Count} per-plan file(s) merged into the world's survey (kept as .migrated)");
                    }
                }

                Tbm.Log.Out($"Survey of the world loaded: {Covered.Count} chunks, {Hazards.Count} columns with something in them");
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Survey file not read: {e.Message}");
                Clear();
                followed = Loaded; // do not try again every frame; what was read stays in memory and is saved by the next read
            }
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

        /// <summary>True when the survey found a structure or water at the surface of the 8 x 8 block that holds this column (from a little below the ground to a few blocks above it): a road must go round it.</summary>
        public static bool SurfaceHazard(int x, int z, int ground)
        {
            for (var dx = 0; dx < 8; dx += 4)
            {
                for (var dz = 0; dz < 8; dz += 4)
                {
                    List<Run> runs;
                    if (!Hazards.TryGetValue(new Vector3i((x & ~7) + dx, 0, (z & ~7) + dz), out runs))
                    {
                        continue;
                    }

                    foreach (var r in runs)
                    {
                        if ((r.Kind == HazardKind.Structure || r.Kind == HazardKind.Water) && r.Y1 >= ground - 1 && r.Y0 <= ground + 8)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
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
            var p = FieldbookCore.Palette.Hazard(k == HazardKind.Void ? 0 : k == HazardKind.Structure ? 1 : k == HazardKind.Water ? 2 : 3);
            if (p != null)
            {
                return new Color32((byte)p[0], (byte)p[1], (byte)p[2], 255);
            }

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

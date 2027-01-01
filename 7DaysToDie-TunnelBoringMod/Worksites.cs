using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>One slice of a worksite: an oriented box on the ground and what was measured in it.</summary>
    internal sealed class WorksiteSection
    {
        public int Index;
        public float Along0, Along1;
        public Vector3 Centre;           // middle of the footprint on the ground (y is looked up when drawn)
        public float Yaw, Length, Width;
        public int Trees;                // standing trees found in the box by the last full read
        public bool Known;               // every chunk of the box was loaded for that read
        public float ReadAt = -1000f;    // Time.time of the last full read
        public List<Vector3i> TreePos = new List<Vector3i>();   // those trees' parent blocks, for the workers
        public bool Stale;               // a tree was felled or the list ran dry: read again at once
        public bool Working;             // a drone job is clearing it now (the box is amber)
        public ChunkManager.ChunkObserver Observer;   // keeps the box loaded while a job works it

        // slice W3: the strip columns of the section, what was sampled for the design, and how far each stage has got
        public List<RunwayMath.Column> Cols = new List<RunwayMath.Column>();
        public List<float> SampAlong = new List<float>();
        public List<int> SampSurf = new List<int>();
        public bool Sampled;             // the strip's ground in this section was read in full (for the design height)
        public List<RunwayMath.Column> ShoulderCols = new List<RunwayMath.Column>();   // the ground beside the strip that is graded into the land (margin and batter), by where along it nearest the strip
        public bool ObstaclesDone, LevelDone, SurfaceDone, ShoulderDone, RailsDone = true;   // a road's rails stage starts undone (ShowRoad)
        public List<RunwayMath.Column> RailCols = new List<RunwayMath.Column>();   // a road's edge columns (the outermost paving column of each side for each metre), where a guard rail goes if the ground beside has dropped away
        public readonly int[] Cur = new int[5];        // cursor into Cols (level 0, surface 1), ShoulderCols (shoulder 2), RailCols (rails 3) or ObstCols (obstacles 4) for the stage
        public readonly int[] Found = new int[5];      // columns this pass handed out
        public readonly bool[] Unloaded = new bool[5]; // this pass met a column that was not loaded
        private List<RunwayMath.Column> obst;

        /// <summary>Every column boulders and stumps are cleared from: the strip and the ground beside it that is graded.</summary>
        public List<RunwayMath.Column> ObstCols
        {
            get
            {
                if (obst == null)
                {
                    obst = new List<RunwayMath.Column>(Cols);
                    obst.AddRange(ShoulderCols);
                }

                return obst;
            }
        }
        public bool Outer;               // a tile of the ground round a runway, where only the trees that would obstruct the approaches or the circuit are cut (no building; its box shows only while it is worked)
        public bool OwnFrame;            // a road section: its box is a straight piece of the road with its own frame (along runs 0 to Length), not a slice of the worksite's strip
        public SiteMath.Frame Fr;
        public int Drawn = -1;           // the box state last drawn
        public WorksiteMath.Stage Stage { get { return WorksiteMath.StageOf(ClearDone, ObstaclesDone, LevelDone, ShoulderDone, SurfaceDone, RailsDone); } }
        public bool ClearDone { get { return WorksiteMath.ClearDone(Trees, Known); } }
    }

    /// <summary>Where an edge column sits in its section's list of edge columns (its neighbours along the edge are the entries either side).</summary>
    internal sealed class RailRef
    {
        public List<RunwayMath.Column> List;
        public int K;
    }

    /// <summary>A worksite: a runway plan's footprint cut into sections (Documentation/Worksites.md, slice W1).</summary>
    internal sealed class Worksite
    {
        public string PlanId, Name;
        public SiteMath.Frame Frame;
        public float Width;               // the footprint's width: the strip plus the margin that is cleared on each side
        public readonly List<WorksiteSection> Sections = new List<WorksiteSection>();
        public string Key;                // plan and strip numbers, to find the saved design again
        public bool DesignReady;          // the paving's level is fixed (from the ground read before any work)
        public float DesignBase, DesignSlope;
        public int StripId;               // the strip number the runway will get (its undo journal is kept under it)
        public string Problem;            // why the design could not be made, or why a stage stopped
        public bool Registered;           // the finished strip has been recorded as a runway
        public string[] Src;              // plan id, name, start, end and width as staked (to stake it again after a reload); a road adds its via points
        public bool Tunnel;               // a tunnel leg: only its two portals are cleared (the carrier bores it)
        public bool Road;                 // a road: bent, paved to a design profile with side slopes, not a straight strip
        public float HalfWidth;           // a road's paving, half its width
        public double[] RoadDesign;       // a road's design height at each station
        public double RoadStep;           // metres between stations
        public List<RoadPoint> Stations;  // the stations (for the way a rail lies)
        public readonly HashSet<long> StripKeys = new HashSet<long>();   // a road's paving columns
        public List<TieIn> Ties = new List<TieIn>();                     // the tunnel mouths the road runs into

        /// <summary>The height a paving column is built to: the design's, or the pad's floor in front of a tunnel.</summary>
        public float HeightOf(RunwayMath.Column c)
        {
            return Road && TieIns.Target(Ties, c.X, c.Z, 0f, out var floor, out var paved) && paved ? floor : PaveAt(c.Along);
        }
        public Dictionary<long, RunwayMath.Column> Slopes;   // the side-slope columns by place, made when first asked for
        public readonly Dictionary<long, RailRef> RailIndex = new Dictionary<long, RailRef>();   // an edge column's place in its section's edge list

        /// <summary>The paving's height at a distance along the strip (a runway) or the road (chainage).</summary>
        public float PaveAt(float along)
        {
            return Road ? RoadBuild.PavingAt(RoadDesign, RoadStep, along) : RunwayMath.OnGrid(DesignBase + DesignSlope * along, DesignSlope);
        }
        public readonly HashSet<long> Left = new HashSet<long>();   // shoulder columns the drones may not touch (a trader area or a land claim): counted as done
    }

    /// <summary>
    /// Slice W1 of the worksite plan: the active runway plan is cut into sections, each drawn as a stake box (green: work to do, blue: cleared) and each read from the world, never credited: the
    /// clear count is the standing trees now in the box. The read is spread over frames. Nothing changes in the world, no worker uses it yet; <c>tbm worksite show|hide|status|section</c>.
    /// </summary>
    internal static partial class Worksites
    {
        /// <summary>The section a worksite job (a clearing lumberjack or a building drone) is on, or null.</summary>
        internal static WorksiteSection SectionOf(DroneJob j)
        {
            var lj = j as LumberJob;
            if (lj != null)
            {
                return lj.Section;
            }

            var sj = j as SiteJob;
            return sj != null ? sj.Section : null;
        }

        private const double ReadMs = 2.0;       // the most a frame spends on reading
        private const float ReadEvery = 10f;     // seconds between full reads of a section
        private static Worksite current;
        public static float SectionLength = WorksiteMath.SectionLength;
        public static int PickSection;   // the Worksites tab's choice: 0 = the next section that needs clearing
        public static int PickDrones = 2;

        // the read in progress
        private static int reading = -1;
        private static int x0, z0, nx, nz, cursor, trees;
        private static bool allLoaded;
        private static HashSet<Vector3i> seen = new HashSet<Vector3i>();
        private static int nextSection;
        private static float saveAt;
        private static List<Vector3i> building = new List<Vector3i>();
        private static List<float> sampA = new List<float>();
        private static List<int> sampS = new List<int>();

        public static Worksite Current { get { return current; } }

        /// <summary>Stakes out the plan's current leg: the sections, and a box for each.</summary>
        public static string Show(Plan plan)
        {
            return Show(plan, plan != null ? plan.CurrentLegIndex : -1);
        }

        /// <summary>Stakes a road or runway leg that is the plan's current one (see <see cref="Show(Plan, int)"/>).</summary>
        private static string ShowCurrent(Plan plan)
        {
            if (plan != null && plan.Kind == ChainLeg.Road && plan.HasEnd)
            {
                if (plan.Status == "built")
                {
                    return plan.Name + " is built already.";
                }

                var pts = new List<RoadPoint> { new RoadPoint(plan.Start.x, 0, plan.Start.z) };
                var vias = new StringBuilder();
                foreach (var v in plan.LegVias)
                {
                    pts.Add(new RoadPoint(v.x, 0, v.z));
                    vias.Append(vias.Length > 0 ? ";" : "").Append(v.x).Append(',').Append(v.z);
                }

                pts.Add(new RoadPoint(plan.End.x, 0, plan.End.z));
                var width = plan.Width > 0f ? plan.Width : 6f;
                var ties = TieIns.For(GameManager.Instance.World, plan, pts, width / 2);
                return ShowRoad(plan.Id, plan.Name, pts, width, vias + "~" + TieIn.Encode(ties));
            }

            if (plan == null || !plan.IsRunway || !plan.HasEnd)
            {
                return "Pick a runway or road plan with a start and an end first.";
            }

            return Show(plan.Id, plan.Name, plan.Start.x, plan.Start.z, plan.End.x, plan.End.z, plan.Width > 0f ? plan.Width : Runway.DefaultWidth);
        }

        /// <summary>Stakes a strip between two points, whatever plan it comes from (the plan's own numbers, or the console's <c>tbm worksite test</c>).</summary>
        public static string Show(string id, string name, float sx, float sz, float ex, float ez, float width)
        {
            if (Tbm.Joined)
            {
                return WorksiteNet.Send(WorksiteNet.Op.StakeStrip, id, name, WorksiteNet.F(sx), WorksiteNet.F(sz), WorksiteNet.F(ex), WorksiteNet.F(ez), WorksiteNet.F(width));
            }

            var span = new Vector2(ex - sx, ez - sz).magnitude;
            foreach (var built in Runway.List())
            {
                if (Mathf.Abs(built.X - sx) < 2f && Mathf.Abs(built.Z - sz) < 2f && Mathf.Abs(built.Length - span) < 3f)
                {
                    return name + " is already built as " + built.Label + ". Undo that runway first to stake it again.";
                }
            }

            Teardown("worksite removed");
            var f = SiteMath.MakeFrame(sx, sz, ex, ez, width);
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var ws = new Worksite { PlanId = id, Name = name, Frame = f, Width = f.Width + 2f * RunwayMath.Margin };
            ws.Src = new[] { Num(id), Num(name), sx.ToString("R", ci), sz.ToString("R", ci), ex.ToString("R", ci), ez.ToString("R", ci), width.ToString("R", ci) };
            foreach (var s in WorksiteMath.Split(-RunwayMath.Margin, f.Length + RunwayMath.Margin, SectionLength))
            {
                var mid = s.Middle;
                ws.Sections.Add(new WorksiteSection
                {
                    Index = s.Index,
                    Along0 = s.Along0,
                    Along1 = s.Along1,
                    Centre = new Vector3(f.X0 + f.Ux * mid, 0f, f.Z0 + f.Uz * mid),
                    Yaw = f.Heading,
                    Length = s.Length,
                    Width = ws.Width
                });
            }

            ws.Key = id + ":" + sx.ToString("0") + ":" + sz.ToString("0") + ":" + ex.ToString("0") + ":" + ez.ToString("0") + ":" + width.ToString("0");
            var all = RunwayMath.Footprint(f.X0, f.Z0, f.Heading, f.Length, f.Width).FindAll(c => c.OnStrip);
            all.Sort((a, b) => a.Along.CompareTo(b.Along));
            var side = RunwayMath.Footprint(f.X0, f.Z0, f.Heading, f.Length, f.Width, RunwayMath.BatterReach).FindAll(c => !c.OnStrip);
            side.Sort((a, b) =>
            {
                var d = ((int)a.Edge).CompareTo((int)b.Edge);
                return d != 0 ? d : a.Across.CompareTo(b.Across);
            });
            foreach (var sec in ws.Sections)
            {
                sec.Cols = all.FindAll(c => c.Along >= sec.Along0 && c.Along < sec.Along1);
                sec.ShoulderCols = side.FindAll(c => c.Edge >= sec.Along0 && c.Edge < sec.Along1);
            }

            AddOuter(ws);
            LoadDesign(ws);
            current = ws;
            reading = -1;
            nextSection = 0;
            Draw();
            Camp.Staked(ws);
            Tbm.Log.Out($"Worksite {name}: {ws.Sections.Count - BuiltSections(ws)} tiles for obstructing trees, {BuiltSections(ws)} sections of about {SectionLength:0} m, footprint {ws.Width:0} m wide, strip {f.Length:0} m long heading {f.Heading:0}");
            return "Staked " + name + " in " + BuiltSections(ws) + " sections (" + ws.Width.ToString("0") + " m wide), and the trees that would obstruct its approaches are cleared after them. Reading the trees in each (tbm worksite status).";
        }

        /// <summary>The tiles round a runway, after its sections, so the first clearing pass also takes the trees that would obstruct the finished strip.</summary>
        private static void AddOuter(Worksite ws)
        {
            var f = ws.Frame;
            foreach (var t in ObstacleMath.Tiles(f.Length))
            {
                float x0 = f.X0 + f.Ux * t.Along0 + f.Rx * t.Across, z0 = f.Z0 + f.Uz * t.Along0 + f.Rz * t.Across;
                var len = t.Along1 - t.Along0;
                ws.Sections.Add(new WorksiteSection
                {
                    Index = ws.Sections.Count,
                    Along0 = t.Along0,
                    Along1 = t.Along1,
                    Centre = new Vector3(x0 + f.Ux * len / 2f, 0f, z0 + f.Uz * len / 2f),
                    Yaw = f.Heading,
                    Length = len,
                    Width = t.Width,
                    Outer = true,
                    OwnFrame = true,
                    Fr = SiteMath.MakeFrame(x0, z0, x0 + f.Ux * len, z0 + f.Uz * len, t.Width),
                    Sampled = true,     // no part of the design height
                    ObstaclesDone = true,
                    LevelDone = true,
                    ShoulderDone = true,
                    SurfaceDone = true
                });
            }
        }

        /// <summary>The sections that are built: all but the tiles round a runway, which come after them.</summary>
        private static int BuiltSections(Worksite ws)
        {
            return ws.Sections.Count(s => !s.Outer);
        }

        /// <summary>Whether a tree in a tile round the runway would obstruct the finished strip (the obstruction markers' rule, against the design height).</summary>
        private static bool Obstructing(World world, Worksite ws, int x, int z)
        {
            var f = ws.Frame;
            var along = SiteMath.Along(f, x + 0.5f, z + 0.5f);
            var across = SiteMath.Across(f, x + 0.5f, z + 0.5f);
            if (along >= -RunwayMath.Margin && along < f.Length + RunwayMath.Margin && System.Math.Abs(across) <= ws.Width / 2f)
            {
                return false;   // the strip's own sections cut every tree there
            }

            var level = RunwayMath.LevelAt(ws.DesignBase, ws.DesignSlope, Mathf.Clamp(along, 0f, f.Length)) + 0.5f;
            var height = DroneAvoid.RealTop(world, x, z) + 1f - level;
            var stand = height - (world.GetHeightAt(x + 0.5f, z + 0.5f) - level);
            return ObstacleMath.Obstructs(along, across, height, stand, f.Length, f.Width);
        }

        /// <summary>
        /// Stakes a road: its bent centreline is cut into sections that each run along one straight leg, the design profile is solved once (the loaded ground where there is some, the survey elsewhere) and kept,
        /// and each section gets its paving columns and the side-slope columns beside them. <paramref name="via"/> is the via points as "x,z;x,z" (kept to stake it again after a reload).
        /// </summary>
        public static string ShowRoad(string id, string name, List<RoadPoint> line, float width, string via, double[] given = null)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || line == null || line.Count < 2)
            {
                return "Not in a world, or the road has no ends.";
            }

            var ci = System.Globalization.CultureInfo.InvariantCulture;
            double walked;
            var stations = RoadBuild.Stations(line, out walked);
            var step = walked / System.Math.Max(1, stations.Count - 1);
            if (Tbm.Joined)
            {
                // the player's game has the survey and the ground round the player: it works out the design heights and the server keeps them
                RoadLayer.Load();
                double[] mine;
                var first0 = line[0];
                var last0 = line[line.Count - 1];
                var no = RoadBuild.SolveDesign(world, line, stations, step, RoadPlanner.SurveyBias(world, (int)first0.X, (int)first0.Z, (int)last0.X, (int)last0.Z), out mine);
                return no ?? WorksiteNet.Send(WorksiteNet.Op.StakeRoad, LineWords(id, name, width, via, line), mine);
            }

            Teardown("worksite removed");
            var half = width / 2f;
            var key = new StringBuilder(id + ":road:" + width.ToString("0"));
            var legLen = new List<float>();
            for (var i = 0; i < line.Count; i++)
            {
                key.Append(':').Append((int)line[i].X).Append(',').Append((int)line[i].Z);
                if (i > 0)
                {
                    var dx = line[i].X - line[i - 1].X;
                    var dz = line[i].Z - line[i - 1].Z;
                    legLen.Add((float)System.Math.Sqrt(dx * dx + dz * dz));
                }
            }

            var first = line[0];
            var last = line[line.Count - 1];
            var ws = new Worksite
            {
                PlanId = id, Name = name, Road = true, HalfWidth = half, Width = width + 2f * RunwayMath.Margin, Key = key.ToString(),
                Frame = SiteMath.MakeFrame((float)first.X, (float)first.Z, (float)last.X, (float)last.Z, width)
            };
            ws.Src = new[] { Num(id), Num(name), ((float)first.X).ToString("R", ci), ((float)first.Z).ToString("R", ci), ((float)last.X).ToString("R", ci), ((float)last.Z).ToString("R", ci), width.ToString("R", ci), via ?? "" };
            RoadLayer.Load();
            ws.Stations = stations;
            // the tunnel mouths come in the via text ("...~tie-ins"), worked out by whoever has the plans; a site staked without them works them out here
            var mark = (via ?? "").IndexOf('~');
            ws.Ties = mark >= 0 ? TieIn.Parse(via.Substring(mark + 1)) : TieIns.For(world, ProjectRecords.AllPlans.Find(p => p.Id == id), line, half);
            LoadDesign(ws);
            if (ws.DesignReady && (ws.RoadDesign == null || ws.RoadDesign.Length != stations.Count))
            {
                ws.DesignReady = false;
            }

            if (!ws.DesignReady)
            {
                var solved = given != null && given.Length == stations.Count ? given : null;
                var why = solved != null ? null : RoadBuild.SolveDesign(world, line, stations, step, RoadPlanner.SurveyBias(world, (int)first.X, (int)first.Z, (int)last.X, (int)last.Z), out solved);
                if (why != null)
                {
                    return why;
                }

                ws.RoadDesign = solved;
                ws.RoadStep = step;
                ws.StripId = RoadBuild.NextId();
                RoadBuild.Reserved = System.Math.Max(RoadBuild.Reserved, ws.StripId);
                ws.DesignReady = true;
                SaveDesign(ws, true);
            }

            if (!TieIn.Pin(ws.RoadDesign, ws.RoadStep, ws.Ties, RoadPlanner.MaxGrade))
            {
                return name + ": the road is too short to get from the ground to the tunnel floor within the grade limit. Move the road's far end or the tunnel mouth.";
            }

            foreach (var s in WorksiteMath.SplitLegs(legLen, SectionLength))
            {
                var a = line[s.Leg];
                var b = line[s.Leg + 1];
                var legStart = 0f;
                for (var k = 0; k < s.Leg; k++)
                {
                    legStart += legLen[k];
                }

                var t0 = (s.Chain0 - legStart) / legLen[s.Leg];
                var t1 = (s.Chain1 - legStart) / legLen[s.Leg];
                float ax = (float)(a.X + (b.X - a.X) * t0), az = (float)(a.Z + (b.Z - a.Z) * t0), bx = (float)(a.X + (b.X - a.X) * t1), bz = (float)(a.Z + (b.Z - a.Z) * t1);
                var fr = SiteMath.MakeFrame(ax, az, bx, bz, ws.Width);
                ws.Sections.Add(new WorksiteSection
                {
                    Index = s.Index, Along0 = s.Chain0, Along1 = s.Chain1, Centre = new Vector3((ax + bx) / 2f, 0f, (az + bz) / 2f), Yaw = fr.Heading, Length = s.Length, Width = ws.Width,
                    OwnFrame = true, Fr = fr
                });
            }

            var strip = new List<RunwayMath.Column>();
            var side = new List<RunwayMath.Column>();
            foreach (var c in RoadFootprint.Columns(line, half + RoadBuild.SideReach))
            {
                var col = new RunwayMath.Column { X = c.X, Z = c.Z, Along = (float)c.Chainage, Across = (float)(c.Side * c.Offset), OnStrip = c.Offset <= half, Dist = (float)System.Math.Max(0.0, c.Offset - half), Edge = (float)c.Chainage };
                if (TieIns.Inside(ws.Ties, c.X, c.Z) || TieIns.Target(ws.Ties, c.X, c.Z, float.MaxValue / 2, out _, out _))
                {
                    continue; // the tunnel's own ground, or the pad's (added below)
                }

                (col.OnStrip ? strip : side).Add(col);
                if (col.OnStrip)
                {
                    ws.StripKeys.Add(((long)c.X << 32) ^ (uint)c.Z);
                }
            }

            var padded = new HashSet<long>();
            foreach (var t in ws.Ties)
            {
                foreach (var at in t.Columns())
                {
                    var key2 = ((long)at.Key << 32) ^ (uint)at.Value;
                    if (!t.Target(at.Key, at.Value, float.MaxValue / 2, out var height, out var paved) || !padded.Add(key2))
                    {
                        continue;
                    }

                    var along = t.AtEnd ? (float)walked - 0.001f : 0f;
                    var across = t.Across(at.Key, at.Value);
                    var col = new RunwayMath.Column { X = at.Key, Z = at.Value, Along = along, Across = across, OnStrip = paved, Dist = paved ? 0f : System.Math.Abs(across) - t.HalfWidth, Edge = along };
                    (paved ? strip : side).Add(col);
                    if (paved)
                    {
                        ws.StripKeys.Add(key2);
                    }
                }
            }

            strip.Sort((p, q) => p.Along.CompareTo(q.Along));
            side.Sort((p, q) => { var d = p.Edge.CompareTo(q.Edge); return d != 0 ? d : p.Dist.CompareTo(q.Dist); });
            var lastSec = ws.Sections[ws.Sections.Count - 1];
            foreach (var sec in ws.Sections)
            {
                var isLast = sec == lastSec;
                sec.Cols = strip.FindAll(c => c.Along >= sec.Along0 && (c.Along < sec.Along1 || isLast));
                sec.ShoulderCols = side.FindAll(c => c.Edge >= sec.Along0 && (c.Edge < sec.Along1 || isLast));
                sec.RailCols = RoadRails.EdgeColumns(sec.Cols);
                for (var k = 0; k < sec.RailCols.Count; k++)
                {
                    var rc = sec.RailCols[k];
                    ws.RailIndex[((long)rc.X << 32) ^ (uint)rc.Z] = new RailRef { List = sec.RailCols, K = k };
                }

                sec.RailsDone = RoadBuild.Rails && RoadRails.WorksiteStage ? false : true;
            }

            current = ws;
            reading = -1;
            nextSection = 0;
            Draw();
            Camp.Staked(ws);
            Tbm.Log.Out($"Worksite {name}: road {walked:0} m in {ws.Sections.Count} sections of about {SectionLength:0} m, {width:0} m wide, {strip.Count} paving columns, {side.Count} side-slope columns, journal #{ws.StripId}");
            return "Staked road " + name + " in " + ws.Sections.Count + " sections (" + walked.ToString("0") + " m). Reading the trees in each (tbm worksite status).";
        }

        /// <summary>A dry run of the level stage over every section: how many columns are left to do, and what would stop the drones. Nothing is changed.</summary>
        public static string Check()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || current == null || !current.DesignReady)
            {
                return "No worksite with a design staked.";
            }

            var left = 0;
            foreach (var sec in current.Sections)
            {
                var cols = sec.Cols.FindAll(c => !WorksiteBuild.LevelOk(world, current, c, out var loaded) && loaded);
                left += cols.Count;
                string problem;
                WorksiteBuild.Cells(world, world.GetPrimaryPlayer(), current, cols, 0, out problem);
                if (problem != null)
                {
                    return problem;
                }
            }

            return current.Name + ": " + left + " columns to level, nothing in the way (" + current.Ties.Count + " tunnel tie-in(s)).";
        }

        /// <summary>The player takes the worksite away: its drones stop and it is not picked up again after a reload.</summary>
        public static void Hide()
        {
            if (Tbm.Joined)
            {
                WorksiteNet.Send(WorksiteNet.Op.Hide);
                return;
            }

            Teardown("worksite removed");
            ForgetResume();
        }

        /// <summary>A plan has been deleted: its worksite, boxes and saved jobs go with it.</summary>
        internal static void PlanRemoved(string planId)
        {
            if (Tbm.Joined)
            {
                if (WorksiteNet.Stub != null && WorksiteNet.Stub.PlanId == planId)
                {
                    WorksiteNet.Send(WorksiteNet.Op.Hide);
                }

                return;
            }

            if (current != null && current.PlanId == planId)
            {
                Teardown("plan deleted");
                ForgetResume();
            }
        }

        private static void Teardown(string why)
        {
            resumeJobs.Clear();
            if (current != null)
            {
                foreach (var j in new List<DroneJob>(Fleet.Jobs()))
                {
                    if (SectionOf(j) != null && !j.Finished)
                    {
                        j.Stop(why);
                    }
                }

                foreach (var sec in current.Sections)
                {
                    DropObserver(sec);
                }
            }

            StakeBoxes.RemoveKeys("ws:");
            Camp.Cancel();
            current = null;
            reading = -1;
        }

        public static string Status(bool brief = false)
        {
            if (Tbm.Joined)
            {
                return WorksiteNet.StatusText();
            }

            if (current == null)
            {
                return "No worksite staked. tbm worksite show [plan id] (default: the active runway plan).";
            }

            var s = new StringBuilder();
            if (current.Tunnel)
            {
                s.Append(current.Name + ": tunnel portals.\n" + DigStatus(current) + "\n");
            }
            else
            {
                s.Append(current.Name + ": " + BuiltSections(current) + " sections of about " + SectionLength.ToString("0") + " m. " + DesignText(current) + "\n");
            }

            // the tab is short of room: it lists the first few sections that are not done and counts the rest
            int done = 0, listed = 0, more = 0;
            foreach (var sec in current.Sections)
            {
                if (sec.Outer)
                {
                    continue;
                }

                if (brief && sec.ReadAt >= 0f && sec.Stage == WorksiteMath.Stage.Done)
                {
                    done++;
                    continue;
                }

                if (brief && listed >= 4)
                {
                    more++;
                    continue;
                }

                listed++;
                var label = current.Tunnel ? (sec.Index == 0 ? "START portal" : "END portal") : "Section " + (sec.Index + 1) + " (" + Mathf.RoundToInt(sec.Along0) + " to " + Mathf.RoundToInt(sec.Along1) + " m)";
                s.Append(label + ": " + StageText(sec) + "\n");
            }

            if (more > 0 || done > 0)
            {
                s.Append((more > 0 ? more + " more to do. " : "") + (done > 0 ? done + " done." : "") + "\n");
            }

            var tiles = current.Sections.Count(t => t.Outer);
            if (tiles > 0)
            {
                s.Append("Obstructing trees round the strip: " + current.Sections.Count(t => t.Outer && t.ClearDone) + " of " + tiles + " areas clear.\n");
            }

            return s.ToString().TrimEnd('\n');
        }

        public static string DesignText(Worksite ws)
        {
            if (ws.DesignReady && ws.Road)
            {
                return "Road design from y " + System.Math.Round(ws.RoadDesign[0]) + " to y " + System.Math.Round(ws.RoadDesign[ws.RoadDesign.Length - 1]) + ".";
            }

            if (ws.DesignReady)
            {
                return "Paving from y " + RunwayMath.LevelAt(ws.DesignBase, ws.DesignSlope, 0f) + " rising " + (ws.DesignSlope * 100f).ToString("0.0") + " %.";
            }

            if (ws.Problem != null)
            {
                return ws.Problem;
            }

            var n = 0;
            foreach (var sec in ws.Sections)
            {
                n += !sec.Outer && sec.Sampled ? 1 : 0;
            }

            return "Ground read for the design height: " + n + " of " + BuiltSections(ws) + " sections.";
        }

        public static string StageText(WorksiteSection sec)
        {
            if (sec.ClearDone && current != null)
            {
                switch (sec.Stage)
                {
                    case WorksiteMath.Stage.Done:
                        return "done";
                    case WorksiteMath.Stage.Obstacles:
                        return current.DesignReady ? "trees cleared, boulders and stumps: " + Percent(sec, 4) : "trees cleared, waiting for the design height";
                    case WorksiteMath.Stage.Level:
                        return "boulders and stumps cleared, level: " + Percent(sec, 0);
                    case WorksiteMath.Stage.Shoulder:
                        return "level done, shoulders: " + Percent(sec, 2);
                    case WorksiteMath.Stage.Rails:
                        return "surface done, guard rails: " + Percent(sec, 3);
                    default:
                        return "shoulders done, surface: " + Percent(sec, 1);
                }
            }

            if (sec.ReadAt < 0f)
            {
                return "clear: not read yet";
            }

            return "clear: " + (sec.ClearDone ? "done" : sec.Known ? sec.Trees + " trees left" : sec.Trees + "+ trees left (part of the box is not loaded)");
        }

        /// <summary>The state colour of a box: 2 (blue) when the section is cleared, 1 (amber) while a drone clears it, else 0 (green, staked).</summary>
        private static int StateOf(WorksiteSection s)
        {
            return s.Stage == WorksiteMath.Stage.Done ? 2 : s.Working ? 1 : 0;
        }

        private static void DropObserver(WorksiteSection sec)
        {
            if (sec.Observer != null && GameManager.Instance != null)
            {
                GameManager.Instance.RemoveChunkObserver(sec.Observer);
            }

            sec.Observer = null;
        }

        private static string Percent(WorksiteSection sec, int stage)
        {
            var n = stage == 4 ? sec.ObstCols.Count : stage == 3 ? sec.RailCols.Count : stage == 2 ? sec.ShoulderCols.Count : sec.Cols.Count;
            return n == 0 ? "-" : Mathf.Clamp(sec.Cur[stage] * 100 / n, 0, 99) + " % of this pass";
        }

        private static int JobCount(WorksiteSection sec)
        {
            var n = 0;
            foreach (var j in Fleet.Jobs())
            {
                if (SectionOf(j) == sec && !j.Finished)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>The section a drone goes to next: not cleared, other than <paramref name="not"/>, the first one along the worksite (the whole swarm works one section, then moves on to the next); null when none needs work.</summary>
        internal static WorksiteSection NextSection(WorksiteSection not)
        {
            if (current == null)
            {
                return null;
            }

            foreach (var s in current.Sections)
            {
                if (s != not && !s.ClearDone && (!s.Outer || current.DesignReady))   // a tile needs the design height to tell what obstructs
                {
                    return s;
                }
            }

            return null;
        }

        /// <summary>The section the work is at: the one drones are on, else the first that is not done with everything before it read as done; null when that cannot be told yet.</summary>
        internal static WorksiteSection Active()
        {
            if (current == null)
            {
                return null;
            }

            foreach (var s in current.Sections)
            {
                if (!s.Outer && s.Working && s.Stage != WorksiteMath.Stage.Done)
                {
                    return s;
                }
            }

            foreach (var s in current.Sections)
            {
                if (s.Outer)
                {
                    continue;   // no building there: the camp does not follow
                }

                if (!s.Known)
                {
                    return null;
                }

                if (s.Stage != WorksiteMath.Stage.Done)
                {
                    return s;
                }
            }

            return null;
        }

        /// <summary>Whether any drone is still felling trees on the worksite. A section with none left reads as ready for ground work while that goes on.</summary>
        internal static bool Clearing
        {
            get { return Fleet.Jobs().Any(j => j is LumberJob && !j.Finished && ((LumberJob)j).Section != null); }
        }

        /// <summary>The camp has left these cells, where the side slopes were never graded (built things are left alone): the shoulders there are looked at again.</summary>
        internal static void Reopen(List<Vector3i> cells)
        {
            if (current == null || current.Registered || current.Tunnel || cells.Count == 0)
            {
                return;
            }

            int x0 = cells.Min(c => c.x) - 4, x1 = cells.Max(c => c.x) + 4, z0 = cells.Min(c => c.z) - 4, z1 = cells.Max(c => c.z) + 4;
            foreach (var s in current.Sections)
            {
                if (s.ShoulderDone && s.ShoulderCols.Exists(c => c.X >= x0 && c.X <= x1 && c.Z >= z0 && c.Z <= z1))
                {
                    s.ShoulderDone = false;
                    s.Cur[2] = s.Found[2] = 0;
                    s.Unloaded[2] = false;
                }
            }
        }

        private static Worksite finished;   // its leg is done: the plan's next one is staked when the drones have gone

        /// <summary>When a leg is finished, the next unbuilt leg of the plan is staked.</summary>
        private static void NextLegWhenDone()
        {
            var ws = current;
            if (ws.Tunnel && !ws.Registered && ws.Sections.All(s => s.Stage == WorksiteMath.Stage.Done))
            {
                var p = ProjectRecords.AllPlans.Find(q => q.Id == ws.PlanId);
                var at = LegOf(p, ws);
                if (at >= 0 && p.Chain.Legs[at].IsBuilt)
                {
                    ws.Registered = true;
                    finished = ws;
                }
            }

            if (finished != ws || ws.Sections.Any(s => s.Working))
            {
                return;
            }

            finished = null;
            var plan = ProjectRecords.AllPlans.Find(p => p.Id == ws.PlanId);
            var leg = LegOf(plan, ws);
            if (leg < 0)
            {
                return;
            }

            for (var i = leg + 1; i < plan.LegCount; i++)
            {
                if (plan.Chain.Legs[i].IsBuilt)
                {
                    continue;
                }

                var said = Show(plan, i);
                if (current != null && current != ws)
                {
                    pickPlan = plan.Id;
                    pickLeg = i;
                }

                Camp.Say(ws.Name + " leg " + (leg + 1) + " is finished. " + said);
                return;
            }

            Camp.Say(ws.Name + ": that was the last leg.");
        }

        private const int MostMarked = 60;       // markers over the worksite's own trees: the nearest ones
        private const float MarkWithin = 300f;

        /// <summary>Whether the player has asked to see what obstructs the staked runway (its menu on the map, or <c>tbm runway mark</c>).</summary>
        private static bool Highlighting
        {
            get { return current != null && (Runway.MarkAll || RunwaySite.HighlightPlan != null && RunwaySite.HighlightPlan.Id == current.PlanId); }
        }

        /// <summary>The trees still to be cut on a runway being built, nearest first, for the obstruction markers: the finished strip's own scan cannot run before there is a strip.</summary>
        internal static List<Vector3i> TreesToMark(World world, Vector3 from)
        {
            var found = new List<Vector3i>();
            if (!Highlighting)
            {
                return found;
            }

            foreach (var s in current.Sections)
            {
                foreach (var pos in s.TreePos)
                {
                    var dx = pos.x - from.x;
                    var dz = pos.z - from.z;
                    if (dx * dx + dz * dz > MarkWithin * MarkWithin || world.GetChunkFromWorldPos(pos) == null)
                    {
                        continue;
                    }

                    var bv = world.GetBlock(pos);
                    if (!bv.isair && bv.Block is BlockModelTree && bv.damage < bv.Block.MaxDamage)
                    {
                        found.Add(pos);
                    }
                }
            }

            found.Sort((a, b) => (a.ToVector3() - from).sqrMagnitude.CompareTo((b.ToVector3() - from).sqrMagnitude));
            if (found.Count > MostMarked)
            {
                found.RemoveRange(MostMarked, found.Count - MostMarked);
            }

            return found;
        }

        /// <summary>Whether a tile no drone is on is read anyway: highlighting is on and the player is near enough for its ground to be loaded.</summary>
        private static bool Looking(World world, WorksiteSection sec)
        {
            var me = world.GetPrimaryPlayer();
            if (!Highlighting || me == null)
            {
                return false;
            }

            var dx = sec.Centre.x - me.position.x;
            var dz = sec.Centre.z - me.position.z;
            return dx * dx + dz * dz < MarkWithin * MarkWithin && world.GetChunkFromWorldPos(new Vector3i((int)sec.Centre.x, 64, (int)sec.Centre.z)) != null;
        }

        /// <summary>Whether this spot is on a worksite still being worked (its sections and the tree tiles round a runway): nothing is sown or grows there.</summary>
        internal static bool Covers(Vector3i pos)
        {
            if (current == null || current.Registered)
            {
                return false;
            }

            foreach (var s in current.Sections)
            {
                var r = s.Yaw * Mathf.Deg2Rad;
                float ux = Mathf.Sin(r), uz = Mathf.Cos(r);
                float dx = pos.x + 0.5f - s.Centre.x, dz = pos.z + 0.5f - s.Centre.z;
                if (Mathf.Abs(dx * ux + dz * uz) <= s.Length / 2f && Mathf.Abs(dx * uz - dz * ux) <= s.Width / 2f)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Keeps the section loaded while a job works it.</summary>
        internal static void Attach(WorksiteSection sec)
        {
            if (sec.Observer == null)
            {
                var dim = Mathf.Clamp(Mathf.CeilToInt((sec.Length * 0.5f) / 16f) + 1, 4, 8);
                sec.Observer = GameManager.Instance.AddChunkObserver(sec.Centre, false, dim, -1);
            }

            sec.Stale = true;
        }

        private static bool HasJob(WorksiteSection sec)
        {
            return JobCount(sec) > 0;
        }

        /// <summary>
        /// Slice W2: sends lumberjack drones to clear a section. <paramref name="number"/> is the section's number (1 to n), or 0 for the first one that is not cleared and not being worked. The section's
        /// chunks are kept loaded while any drone works it. Returns a message for the player, or null when the drones are out.
        /// </summary>
        public static string StartClear(EntityPlayer who, int number, int most)
        {
            if (Tbm.Joined)
            {
                return WorksiteNet.Send(WorksiteNet.Op.Start, number.ToString(), most.ToString());
            }

            if (current == null)
            {
                return "No worksite staked. Stake a runway plan first (tbm worksite show).";
            }

            if (who == null)
            {
                return "No player.";
            }

            WorksiteSection only = null;
            if (number >= 1 && number <= BuiltSections(current))
            {
                only = current.Sections[number - 1];
                if (only.Stage == WorksiteMath.Stage.Done)
                {
                    return "Section " + number + " is already done.";
                }
            }
            else if (number > 0)
            {
                return "There is no section " + number + " (1 to " + BuiltSections(current) + ").";
            }
            else if (NextSection(null) == null && !BuildWorkLeft())
            {
                return current.Problem ?? "Every section is done.";
            }

            var free = SurveySwarm.FreeDrones(who);
            if (free.Count == 0)
            {
                return "No drone of yours is free.";
            }

            var focus = only != null ? only.Centre : current.Sections[0].Centre;
            free.Sort((a, b) => (a.position - focus).sqrMagnitude.CompareTo((b.position - focus).sqrMagnitude));
            var n = Mathf.Min(most <= 0 ? 1 : most, free.Count);
            var started = 0;
            var last = "";
            for (var i = 0; i < n; i++)
            {
                // a whole worksite: each drone takes the section with the fewest drones on it, and goes on to the next one that needs it by itself
                var sec = only ?? NextSection(null);
                DroneJob job;
                if (sec != null && !sec.ClearDone)
                {
                    job = new LumberJob(who, free[i], sec, only == null);
                }
                else if (only != null || BuildWorkLeft())
                {
                    job = new SiteJob(who, free[i], only);
                    sec = null;
                }
                else
                {
                    break;
                }

                var why = Fleet.Assign(job);
                if (why != null)
                {
                    last = why;
                }
                else
                {
                    started++;
                    if (sec != null)
                    {
                        Attach(sec);
                        sec.Working = true;
                    }
                }
            }

            if (started == 0)
            {
                return last == "" ? "No drone started." : last;
            }

            Draw();
            return null;
        }

        /// <summary>Stops the drones clearing worksite sections (all of them, or only one section's).</summary>
        public static int StopClear(int number, int owner = -1)
        {
            var n = 0;
            foreach (var j in new List<DroneJob>(Fleet.Jobs()))
            {
                var sec = SectionOf(j);
                if (sec != null && !j.Finished && (number <= 0 || sec.Index == number - 1) && (owner < 0 || j.Owner != null && j.Owner.entityId == owner))
                {
                    j.Stop("stopped");
                    n++;
                }
            }

            return n;
        }

        /// <summary>The nearest standing, unclaimed tree of the section's last read (felled ones are dropped from the list); zero when none. An empty list asks for a fresh read.</summary>
        internal static Vector3i NextTree(World world, WorksiteSection sec, Vector3 from)
        {
            var best = Vector3i.zero;
            var bestD = float.MaxValue;
            var standing = 0;
            for (var i = sec.TreePos.Count - 1; i >= 0; i--)
            {
                var pos = sec.TreePos[i];
                var bv = world.GetBlock(pos);
                if (bv.isair || !(bv.Block is BlockModelTree) || bv.damage >= bv.Block.MaxDamage)
                {
                    sec.TreePos.RemoveAt(i);
                    continue;
                }

                standing++;
                if (Lumber.IsClaimed(pos))
                {
                    continue;
                }

                var d = new Vector2(pos.x + 0.5f - from.x, pos.z + 0.5f - from.z).sqrMagnitude;
                if (d < bestD)
                {
                    bestD = d;
                    best = pos;
                }
            }

            if (standing == 0)
            {
                sec.Stale = true;
            }

            return best;
        }

        // ---- slice W3: the design, the build work, the finished strip

        private static string DesignPath()
        {
            return System.IO.Path.Combine(Tbm.SaveDir, "TunnelBoringMod.worksites.txt");
        }

        private static void LoadDesign(Worksite ws)
        {
            try
            {
                var path = DesignPath();
                if (!System.IO.File.Exists(path))
                {
                    return;
                }

                var lines = System.IO.File.ReadAllLines(path);
                foreach (var line in lines)
                {
                    var tiles = line.Split('|');
                    if (tiles.Length != 3 || tiles[0] != ws.Key || tiles[1] != "O")
                    {
                        continue;
                    }

                    foreach (var word in tiles[2].Split(','))
                    {
                        int n;
                        if (int.TryParse(word, out n) && n >= 0 && n < ws.Sections.Count && ws.Sections[n].Outer)
                        {
                            ws.Sections[n].Known = true;
                            ws.Sections[n].ReadAt = 0f;
                        }
                    }
                }

                foreach (var line in lines)
                {
                    var parts = line.Split('|');
                    float b, sl;
                    int id;
                    double rstep;
                    if (ws.Road && parts.Length == 5 && parts[0] == ws.Key && parts[1] == "R"
                        && double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rstep) && int.TryParse(parts[3], out id))
                    {
                        var hs = parts[4].Split(',');
                        var arr = new double[hs.Length];
                        var good = true;
                        for (var k = 0; k < hs.Length && good; k++)
                        {
                            good = double.TryParse(hs[k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out arr[k]);
                        }

                        if (good)
                        {
                            ws.RoadDesign = arr;
                            ws.RoadStep = rstep;
                            ws.StripId = id;
                            ws.DesignReady = true;
                            RoadBuild.Reserved = System.Math.Max(RoadBuild.Reserved, id);
                            Tbm.Log.Out($"Worksite {ws.Name}: road design restored ({arr.Length} stations), journal #{id}");
                            return;
                        }
                    }

                    if (!ws.Road && parts.Length == 4 && parts[0] == ws.Key
                        && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out b)
                        && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sl)
                        && int.TryParse(parts[3], out id))
                    {
                        ws.DesignBase = b;
                        ws.DesignSlope = sl;
                        ws.StripId = id;
                        ws.DesignReady = true;
                        Runway.Reserved = System.Math.Max(Runway.Reserved, id);
                        Tbm.Log.Out($"Worksite {ws.Name}: design height restored, paving from y {RunwayMath.LevelAt(b, sl, 0f)}, strip #{id}");
                        return;
                    }
                }
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Worksite design file: " + ex.Message);
            }
        }

        /// <summary>Writes (or, with <paramref name="keep"/> false, removes) this worksite's design line in the save's worksites file.</summary>
        private static void SaveDesign(Worksite ws, bool keep)
        {
            try
            {
                var path = DesignPath();
                var lines = new List<string>();
                if (System.IO.File.Exists(path))
                {
                    foreach (var line in System.IO.File.ReadAllLines(path))
                    {
                        if (!line.StartsWith(ws.Key + "|"))
                        {
                            lines.Add(line);
                        }
                    }
                }

                if (keep && ws.Road)
                {
                    var hs = new string[ws.RoadDesign.Length];
                    for (var k = 0; k < hs.Length; k++)
                    {
                        hs[k] = ws.RoadDesign[k].ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                    }

                    lines.Add(ws.Key + "|R|" + ws.RoadStep.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + ws.StripId + "|" + string.Join(",", hs));
                }
                else if (keep)
                {
                    lines.Add(ws.Key + "|" + ws.DesignBase.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + ws.DesignSlope.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + ws.StripId);
                }

                var clear = ws.Sections.FindAll(s => s.Outer && s.ClearDone);
                if (keep && clear.Count > 0)
                {
                    lines.Add(ws.Key + "|O|" + string.Join(",", clear.ConvertAll(s => s.Index.ToString()).ToArray()));
                }

                System.IO.File.WriteAllLines(path, lines.ToArray());
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Worksite design file: " + ex.Message);
            }
        }

        /// <summary>When every section's strip ground has been read in full: fit the paving's level and grade to it once and keep it (later reads see ground that the work has changed).</summary>
        private static void TryFreeze()
        {
            var ws = current;
            if (ws == null || ws.DesignReady)
            {
                return;
            }

            var alongs = new List<float>();
            var surfs = new List<int>();
            foreach (var s in ws.Sections)
            {
                if (!s.Sampled)
                {
                    return;
                }

                alongs.AddRange(s.SampAlong);
                surfs.AddRange(s.SampSurf);
            }

            float b, sl;
            RunwayMath.Profile(alongs, surfs, RunwayMath.DefaultSlope, out b, out sl);
            var deep = 0;
            for (var i = 0; i < alongs.Count; i++)
            {
                if (RunwayMath.TooDeep(surfs[i], RunwayMath.LevelAt(b, sl, alongs[i])))
                {
                    deep++;
                }
            }

            if (deep > 0)
            {
                ws.Problem = "The ground is too uneven: " + deep + " columns need more than " + RunwayMath.MaxCut + " blocks of cutting or filling (grade up to " + (RunwayMath.DefaultSlope * 100f).ToString("0.0") + " %). Pick another spot or heading.";
                Tbm.Log.Out("Worksite " + ws.Name + ": " + ws.Problem);
                return;
            }

            ws.DesignBase = b;
            ws.DesignSlope = sl;
            ws.StripId = Runway.NextId();
            Runway.Reserved = ws.StripId;
            ws.DesignReady = true;
            SaveDesign(ws, true);
            Tbm.Log.Out($"Worksite {ws.Name}: design from {alongs.Count} strip columns: paving from y {RunwayMath.LevelAt(b, sl, 0f)} rising {sl * 100f:0.0} %, strip #{ws.StripId}");
        }

        /// <summary>When every section is done, the strip is recorded as a runway, so the plan reads as built and the rest of the mod sees it.</summary>
        private static void Finish()
        {
            var ws = current;
            if (ws == null || ws.Registered || ws.Tunnel || !ws.DesignReady)
            {
                return;
            }

            foreach (var s in ws.Sections)
            {
                if (s.Stage != WorksiteMath.Stage.Done)
                {
                    return;
                }
            }

            UndoJournal.SaveDirty();
            if (ws.Road)
            {
                var plan = ProjectRecords.Plans.Find(p => p.Id == ws.PlanId);
                var leg = LegOf(plan, ws);
                if (leg >= 0)
                {
                    WithLeg(plan, leg, () =>
                    {
                        RoadBuild.Register(plan, ws.StripId);   // records the plan's current leg: the one that was staked, not what the map is on now
                        return null;
                    });
                }
                else if (plan != null)
                {
                    Tbm.Log.Out($"Worksite {ws.Name}: the plan was changed, the road is not recorded as built (journal #{ws.StripId})");
                    plan = null;
                }

                ws.Registered = true;
                finished = ws;
                SaveDesign(ws, false);
                Tbm.Log.Out($"Worksite {ws.Name}: road finished" + (plan != null ? ", recorded as built (journal #" + ws.StripId + ")" : " (a test road: not recorded, journal #" + ws.StripId + ")"));
                return;
            }

            var f = ws.Frame;
            Runway.Register(ws.StripId, f.X0, f.Z0, f.Heading, f.Length, f.Width, ws.DesignBase, ws.DesignSlope);
            ws.Registered = true;
            finished = ws;
            SaveDesign(ws, false);
            Tbm.Log.Out($"Worksite {ws.Name}: finished, recorded as runway #{ws.StripId}");
        }

        /// <summary>True when some section still has level or surface work (or its design height to wait for).</summary>
        internal static bool BuildWorkLeft()
        {
            if (current == null || current.Problem != null || current.Registered)
            {
                return false;
            }

            foreach (var s in current.Sections)
            {
                if (!s.Outer && s.Stage != WorksiteMath.Stage.Done)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The section a building drone goes to next, or null. First a section whose ground has not been read for the design yet (the drone goes there so that it loads), then the section with level or surface
        /// work that has the fewest drones on it; <paramref name="only"/> limits it to one section.
        /// </summary>
        internal static WorksiteSection NextBuild(WorksiteSection only)
        {
            var ws = current;
            if (ws == null || ws.Problem != null)
            {
                return null;
            }

            foreach (var s in ws.Sections)
            {
                if ((only != null && s != only) || s.Stage == WorksiteMath.Stage.Done)
                {
                    continue;
                }

                if (!ws.DesignReady ? !s.Sampled : s.ClearDone)
                {
                    return s;   // the first section with work: the whole swarm builds it, then moves on
                }
            }

            return null;
        }

        /// <summary>A clearing drone that has nothing left to cut becomes a building drone on the same worksite (it has already unloaded). False when there is no build work.</summary>
        internal static bool HandOver(LumberJob from)
        {
            if (!BuildWorkLeft() || from.Drone == null)
            {
                return false;
            }

            var job = new SiteJob(from.Owner, from.Drone, null);
            from.Stop("stopped, builder next");
            var why = Fleet.Assign(job);
            if (why != null)
            {
                Tbm.Log.Out($"Worksite: drone {from.Drone.entityId} could not become a builder: {why}");
                return false;
            }

            return true;
        }

        /// <summary>The boxes as the players' games should draw them.</summary>
        /// <summary>How many sections the staked worksite has (0 when none is staked); a joined player counts the server's boxes, one per section.</summary>
        internal static int StakedSections()
        {
            return Tbm.Joined ? WorksiteNet.SectionCount() : current != null ? BuiltSections(current) : 0;
        }

        internal static void Boxes(List<WorksiteNet.Box> into)
        {
            foreach (var s in current.Sections)
            {
                if (s.Outer && !s.Working)
                {
                    continue;
                }

                into.Add(new WorksiteNet.Box { Centre = s.Centre, Yaw = s.Yaw, Length = s.Length, Width = s.Width, State = (byte)StateOf(s) });
            }
        }

        /// <summary>A joined player's side: the server's worksite is finished; the plan it was staked from, when it is this player's, reads as built.</summary>
        internal static void MarkBuilt(Worksite ws)
        {
            var plan = ProjectRecords.Plans.Find(p => p.Id == ws.PlanId);
            var leg = LegOf(plan, ws);
            if (leg >= 0)
            {
                WithLeg(plan, leg, () =>
                {
                    ProjectRecords.MarkPlanBuilt(plan);
                    return null;
                });
            }
        }

        private static void Draw()
        {
            if (current == null || GameManager.IsDedicatedServer)
            {
                return;
            }

            foreach (var s in current.Sections)
            {
                s.Drawn = StateOf(s);
                if (s.Outer && !s.Working)
                {
                    StakeBoxes.Remove("ws:" + current.PlanId + ":" + s.Index);
                    continue;
                }

                StakeBoxes.Put("ws:" + current.PlanId + ":" + s.Index, s.Centre, s.Yaw, s.Length, s.Width, s.Drawn);
            }
        }

        public static void Tick()
        {
            if (resumeSite != null || resumeJobs.Count > 0)
            {
                Resume();
            }

            if (current == null)
            {
                return;
            }

            if (resumeSite == null && Time.time >= resumeSaveAt)
            {
                resumeSaveAt = Time.time + 3f;
                SaveResume();
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            var redraw = false;
            foreach (var sec in current.Sections)
            {
                var busy = HasJob(sec);
                if (busy != sec.Working)
                {
                    sec.Working = busy;
                    redraw = true;
                    if (!busy)
                    {
                        DropObserver(sec);
                        sec.Stale = true;   // the last tree went down after the last read
                    }
                }
            }

            foreach (var sec in current.Sections)
            {
                if (StateOf(sec) != sec.Drawn)
                {
                    redraw = true;
                }
            }

            if (redraw)
            {
                Draw();
            }

            Finish();
            NextLegWhenDone();
            if (current == null)
            {
                return;
            }

            if (Time.time >= saveAt)
            {
                saveAt = Time.time + 10f;
                UndoJournal.SaveDirty();
            }

            if (reading < 0)
            {
                // the next section whose read is old enough (or that a job asked to have read again)
                for (var k = 0; k < current.Sections.Count; k++)
                {
                    var i = (nextSection + k) % current.Sections.Count;
                    var cand = current.Sections[i];
                    // a section read clear is not read again (trees do not grow back); one being worked is read often, the rest rarely
                    if (cand.Outer && (!current.DesignReady || !cand.Working && !Looking(world, cand)))
                    {
                        continue;   // the many tiles round a runway are read only while drones are on them, or the player wants to see their trees
                    }

                    if (cand.Stale || (!cand.ClearDone && Time.time - cand.ReadAt >= (cand.Working ? ReadEvery : ReadEvery * 3f)))
                    {
                        Begin(i);
                        break;
                    }
                }
            }

            if (reading >= 0)
            {
                Read(world);
            }
        }

        private static void Begin(int i)
        {
            var sec = current.Sections[i];
            var half = (sec.Length + (sec.Outer ? sec.Width : current.Width)) * 0.5f;   // a radius that holds the box whatever its heading
            x0 = Mathf.FloorToInt(sec.Centre.x - half);
            z0 = Mathf.FloorToInt(sec.Centre.z - half);
            nx = Mathf.CeilToInt(half * 2f) + 1;
            nz = nx;
            cursor = 0;
            trees = 0;
            building = new List<Vector3i>();
            sampA = new List<float>();
            sampS = new List<int>();
            sec.Stale = false;
            allLoaded = true;
            seen.Clear();
            reading = i;
            nextSection = i + 1;
        }

        private static void Read(World world)
        {
            var sec = current.Sections[reading];
            var f = sec.OwnFrame ? sec.Fr : current.Frame;
            var a0 = sec.OwnFrame ? 0f : sec.Along0;
            var a1 = sec.OwnFrame ? sec.Length : sec.Along1;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var halfW = (sec.Outer ? sec.Width : current.Width) / 2f;
            var total = nx * nz;
            while (cursor < total)
            {
                var x = x0 + cursor % nx;
                var z = z0 + cursor / nx;
                cursor++;
                var along = SiteMath.Along(f, x + 0.5f, z + 0.5f);
                var across = SiteMath.Across(f, x + 0.5f, z + 0.5f);
                if (along >= a0 && along < a1 && System.Math.Abs(across) <= halfW)
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) == null)
                    {
                        allLoaded = false;
                    }
                    else
                    {
                        Vector3i pos;
                        if (Lumber.TreeAt(world, x, z, 1, out pos) && (!sec.Outer || Obstructing(world, current, x, z)) && seen.Add(pos))
                        {
                            trees++;
                            building.Add(pos);
                        }

                        if (!sec.Outer && !current.DesignReady && along >= 0f && along < f.Length && System.Math.Abs(across) <= f.Width / 2f)
                        {
                            int top;
                            var ground = Runway.SurfaceOf(world, x, z, out top);
                            if (ground >= 0)
                            {
                                sampA.Add(along);
                                sampS.Add(ground);
                            }
                        }
                    }
                }

                if ((cursor & 63) == 0 && clock.Elapsed.TotalMilliseconds > ReadMs)
                {
                    return;
                }
            }

            var wasDone = sec.ClearDone;
            sec.Trees = trees;
            sec.TreePos = building;
            // a section read clear in full stays clear when its chunks unload and a later read can only see part of it (trees do not grow back by themselves)
            sec.Known = allLoaded || (wasDone && trees == 0);
            sec.ReadAt = Time.time;
            reading = -1;
            if (allLoaded && !current.DesignReady && !sec.Sampled)
            {
                sec.SampAlong = sampA;
                sec.SampSurf = sampS;
                sec.Sampled = true;
                TryFreeze();
            }

            if (sec.Outer && sec.ClearDone && !wasDone)
            {
                SaveDesign(current, true);   // kept, or a reload would ask for every tile to be visited again
            }

            if (sec.ClearDone != wasDone)
            {
                Draw();
            }

            Tbm.Log.Out($"Worksite {current.Name} section {sec.Index + 1}: {StageText(sec)}");
        }
    }
}

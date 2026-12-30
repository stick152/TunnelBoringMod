using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>A named piece of work (per save game), code from the initials of its name: "Old Kemaru Tunnel" is OKT.</summary>
    public sealed class Project
    {
        public string Code, Name;
        public ulong Created;
    }

    /// <summary>One route from a start: a carrier's programs run back to back along the same tunnel are one alignment. Length is the chainage of its end.</summary>
    public sealed class Alignment
    {
        public string Id, Project;
        public int Carrier;
        public int Length;
        public int NextSection = 1;
        public Vector3i EndCell;
        public bool Unplanned;      // the plan this route was dug for was deleted: it no longer counts as the route of any plan (until digging continues along it)
    }

    /// <summary>One program segment as built: a stretch of an alignment between two chainages.</summary>
    /// <summary>
    /// A plan: a chain of nodes joined by legs (<see cref="PlanChain"/>). The fields every caller already uses (Start, End, HasEnd, Kind, Width, Status, Route, Program) are
    /// kept as properties on top of the chain, and all of them are those of the CURRENT leg (the one chosen with <see cref="CurrentLeg"/>, else the first leg not built yet,
    /// else the last): Start and End are that leg's two nodes, so planning, surveying, the START marker and the map's point editing act on one leg at a time without
    /// knowing about the others. <see cref="Chain"/> is the whole plan, <see cref="PlanStatus"/> its status. A plan of one START and one END is one leg, as before.
    /// </summary>
    public sealed class Plan
    {
        public string Id, Project, Name;
        public int SharedBy;  // the entity id of the party member or ally whose plan this is; 0 for our own

        private PlanChain chain = new PlanChain();
        private readonly ChainLeg template = new ChainLeg(); // a leg's values while the plan has no leg yet (a runway plan is made before its END is placed)
        private Vector3i pendingEnd;                         // the END while there is no end node (it is kept, and saved, as before)

        internal PlanChain Chain { get { return chain; } }

        /// <summary>The leg the leg-level fields act on; -1 means the first leg not built yet (else the last).</summary>
        public int CurrentLeg = -1;

        internal void ReplaceChain(PlanChain c)
        {
            chain = c;
        }

        private static ChainPoint ToPoint(Vector3i v)
        {
            return new ChainPoint(v.x, v.y, v.z);
        }

        private static Vector3i ToVec(ChainPoint p)
        {
            return new Vector3i(p.X, p.Y, p.Z);
        }

        private ChainLeg Current
        {
            get
            {
                if (chain.Legs.Count == 0)
                {
                    return template;
                }

                var i = CurrentLeg;
                if (i < 0 || i >= chain.Legs.Count)
                {
                    i = chain.NextOpenLeg();
                    if (i < 0)
                    {
                        i = chain.Legs.Count - 1;
                    }
                }

                return chain.Legs[i];
            }
        }

        public int CurrentLegIndex
        {
            get { return chain.Legs.Count == 0 ? -1 : chain.Legs.IndexOf(Current); }
        }

        private static string StatusOf(string s)
        {
            return s == "built" || s == "bored" ? ChainLeg.Built : s == ChainLeg.Chosen ? ChainLeg.Chosen : ChainLeg.Draft;
        }

        /// <summary>draft, chosen or built: the current leg's status.</summary>
        public string Status
        {
            get { return Current.Status; }
            set { Current.Status = StatusOf(value); }
        }

        /// <summary>The whole plan's status from its legs: draft, chosen, building (some legs built) or built.</summary>
        public string PlanStatus
        {
            get { return chain.Legs.Count == 0 ? template.Status : chain.Status; }
        }

        /// <summary>Metres along the straight lines of every leg (flat); the START-to-END distance of an old plan.</summary>
        public double ChainLength { get { return chain.Length; } }

        public int LegCount { get { return chain.Legs.Count; } }

        public Vector3i Start
        {
            get
            {
                if (chain.Legs.Count > 0)
                {
                    return ToVec(chain.NodeById(Current.From).At);
                }

                return chain.Nodes.Count > 0 ? ToVec(chain.First.At) : default(Vector3i);
            }
            set
            {
                if (chain.Nodes.Count == 0)
                {
                    chain.AddNode(ToPoint(value));
                }
                else if (chain.Legs.Count > 0)
                {
                    chain.NodeById(Current.From).At = ToPoint(value);
                }
                else
                {
                    chain.First.At = ToPoint(value);
                }
            }
        }

        public Vector3i End
        {
            get { return chain.HasEnd ? ToVec(chain.NodeById(Current.To).At) : pendingEnd; }
            set
            {
                if (chain.HasEnd)
                {
                    chain.NodeById(Current.To).At = ToPoint(value);
                }
                else
                {
                    pendingEnd = value;
                }
            }
        }

        /// <summary>The id of the current leg's first (start true) or second node.</summary>
        public int NodeIdOf(bool start)
        {
            return chain.Legs.Count == 0 ? (chain.Nodes.Count > 0 ? chain.First.Id : 0) : (start ? Current.From : Current.To);
        }

        /// <summary>The vias of the current leg, in order (they bend its route; not used by the route search yet).</summary>
        public List<Vector3i> LegVias
        {
            get
            {
                var list = new List<Vector3i>();
                if (chain.Legs.Count > 0)
                {
                    foreach (var v in Current.Vias)
                    {
                        list.Add(ToVec(v));
                    }
                }

                return list;
            }
        }

        public bool HasEnd
        {
            get { return chain.HasEnd; }
            set
            {
                if (value && !chain.HasEnd)
                {
                    if (chain.Nodes.Count == 0)
                    {
                        chain.AddNode(new ChainPoint());
                    }

                    chain.AddNode(ToPoint(pendingEnd), template.Mode, template.Width);
                    var leg = chain.Legs[chain.Legs.Count - 1];
                    leg.Status = template.Status;
                    leg.Route = template.Route;
                    leg.Program = template.Program;
                }
                else if (!value && chain.Legs.Count == 1)
                {
                    var cur = Current;
                    template.Mode = cur.Mode;
                    template.Width = cur.Width;
                    template.Status = cur.Status;
                    template.Route = cur.Route;
                    template.Program = cur.Program;
                    pendingEnd = ToVec(chain.Last.At);
                    var first = chain.First;
                    chain.Nodes.Clear();
                    chain.Legs.Clear();
                    chain.Nodes.Add(first);
                }
            }
        }

        /// <summary>"tunnel" or "runway" (later "road"): the current leg's mode. A new leg is made in the mode last set.</summary>
        public string Kind
        {
            get { return Current.Mode; }
            set
            {
                template.Mode = value;
                Current.Mode = value;
            }
        }

        /// <summary>The current leg's width in metres (0 for a tunnel).</summary>
        public float Width
        {
            get { return Current.Width; }
            set
            {
                template.Width = value;
                Current.Width = value;
            }
        }

        public bool IsRunway { get { return Kind == ChainLeg.Runway; } }

        /// <summary>A plan of one point and no legs, with a radius: a place to read the ground around (a well survey, a base), not a line.</summary>
        public bool IsSite { get { return chain.Nodes.Count == 1 && chain.Legs.Count == 0 && chain.First.Radius > 0; } }

        /// <summary>A plan of one node and no legs that holds an outline of three or more corners: ground to read (a box or a polygon), not a line or a place.</summary>
        public bool IsArea { get { return chain.Nodes.Count == 1 && chain.Legs.Count == 0 && chain.First.Outline.Count >= 3; } }

        /// <summary>The corners of an area, in order round it (empty for any other plan).</summary>
        public List<Vector3i> Outline
        {
            get
            {
                var list = new List<Vector3i>();
                if (chain.Nodes.Count == 1)
                {
                    foreach (var p in chain.First.Outline)
                    {
                        list.Add(ToVec(p));
                    }
                }

                return list;
            }
        }

        /// <summary>Gives the plan its outline: its point becomes the middle of the corners' bounding box.</summary>
        public void SetOutline(IList<Vector3i> corners)
        {
            if (chain.Nodes.Count == 0)
            {
                chain.AddNode(new ChainPoint());
            }

            var node = chain.First;
            node.Outline.Clear();
            int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
            foreach (var c in corners)
            {
                node.Outline.Add(ToPoint(c));
                minX = Math.Min(minX, c.x);
                maxX = Math.Max(maxX, c.x);
                minZ = Math.Min(minZ, c.z);
                maxZ = Math.Max(maxZ, c.z);
            }

            if (corners.Count > 0)
            {
                node.At = new ChainPoint((minX + maxX) / 2, corners[0].y, (minZ + maxZ) / 2);
            }
        }

        /// <summary>There is ground to survey: a line with both ends, or a site.</summary>
        public bool Surveyable { get { return HasEnd || IsSite || IsArea; } }

        public int SiteRadius
        {
            get { return chain.Nodes.Count > 0 ? chain.First.Radius : 0; }
            set { if (chain.Nodes.Count > 0) { chain.First.Radius = value; } }
        }

        public string Purpose
        {
            get { return chain.Nodes.Count > 0 ? chain.First.Purpose : ""; }
            set { if (chain.Nodes.Count > 0) { chain.First.Purpose = value ?? ""; } }
        }

        /// <summary>The program of the route chosen for the current leg with USE ROUTE (until it is dug, a new PLAN ROUTE replaces it).</summary>
        public string Route
        {
            get { return Current.Route; }
            set { Current.Route = value ?? ""; }
        }

        /// <summary>The route chosen with USE ROUTE while no carrier stood at the START: it goes onto the first carrier placed there.</summary>
        public string Program
        {
            get { return Current.Program; }
            set { Current.Program = value ?? ""; }
        }
    }

    /// <summary>A manhole shaft: where along the route it leaves the tunnel, the shaft's own position beside the tunnel, and how far up and down it runs.</summary>
    public sealed class Shaft
    {
        public string Id, Alignment;
        public int Chain, WorkOrder;
        public bool Void;
        public Vector3i Tunnel, Centre;
        public int MinY, MaxY;
    }

    public sealed class Section
    {
        public string Id, Alignment, Kind;
        public int From, To;
        public Vector3i Start, End;
        public int WorkOrder;
        public bool Void;

        /// <summary>Height of the tunnel stamp (3 or 4 m, from the size the job was started with); 0 for sections recorded before it was kept (read as 3).</summary>
        public int Height;

        /// <summary>The cells bored in this section, one per step, in order (the first is the cell after <see cref="Start"/>). Empty for sections recorded before the route map.</summary>
        public readonly List<Vector3i> Points = new List<Vector3i>();
    }

    /// <summary>
    /// Project, alignment and section records (see Documentation/Design.md): where along a tunnel something is, by chainage (metres along the
    /// alignment, written 0+450), and what built it. Kept per save game in <c>TunnelBoringMod.records.txt</c> next to the save. Sections are
    /// cut from the steps the history already records; an undo voids or trims them. Runs where the boring runs (single player and the host).
    /// </summary>
    public static class ProjectRecords
    {
        public static readonly List<Project> Projects = new List<Project>();
        public static readonly List<Alignment> Alignments = new List<Alignment>();
        public static readonly List<Section> Sections = new List<Section>();
        public static readonly List<Shaft> Shafts = new List<Shaft>();
        public static readonly List<Plan> Plans = new List<Plan>();
        private static Plan activePlan;

        /// <summary>The plans, loaded first if need be.</summary>
        internal static List<Plan> AllPlans { get { EnsureLoaded(); return Plans; } }

        /// <summary>The plan the map menu is working on: the last one made, still a draft.</summary>
        public static Plan ActivePlan
        {
            get
            {
                EnsureLoaded();
                return activePlan ?? (activePlan = Plans.FindLast(p => p.Status == "draft" && p.SharedBy == 0));
            }
        }

        /// <summary>Make a plan the one the map works on (its side view, its proposals).</summary>
        public static void SelectPlan(Plan plan)
        {
            activePlan = plan;
        }

        /// <summary>Does a recorded route belong to a plan: it starts at the plan's START, or ends at its END (the plan carries no link of its own yet).</summary>
        public static bool RouteOfPlan(Alignment a, Plan plan)
        {
            const int reach = 12;
            if (a.Unplanned)
            {
                return false;
            }

            Section first = null;
            foreach (var s in Sections)
            {
                if (s.Alignment == a.Id && !s.Void && (first == null || s.From < first.From))
                {
                    first = s;
                }
            }

            if (first != null && Math.Abs(first.Start.x - plan.Start.x) <= reach && Math.Abs(first.Start.z - plan.Start.z) <= reach)
            {
                return true;
            }

            return plan.HasEnd && Math.Abs(a.EndCell.x - plan.End.x) <= reach && Math.Abs(a.EndCell.z - plan.End.z) <= reach;
        }

        /// <summary>A new plan in the current project (named Plan 1, Plan 2, ...) starting at a place on the ground.</summary>
        public static Plan NewPlan(Vector3i start, string kind = "tunnel")
        {
            var runway = kind == "runway";
            var site = kind == "site";
            var area = kind == "area";
            var prefix = runway ? "Runway " : site ? "Site " : area ? "Area " : "Plan ";
            var project = Current;
            if (project == null)
            {
                // a plan always sits in a project: with none yet, one is started (as the first carrier program would)
                var world = GameManager.Instance != null ? GameManager.Instance.World : null;
                project = NewProject(PresetNames.GetName(PresetNames.SeedOf(Tbm.SaveDir + "|plan")), world != null ? world.worldTime : 0UL);
            }

            var code = project.Code;
            var number = 1; // one more than the highest number in use, so a plan taken away never leaves a number used twice
            foreach (var p in Plans)
            {
                int n;
                if (p.Project == code && p.Name.StartsWith(prefix) && int.TryParse(p.Name.Substring(prefix.Length), out n) && n >= number)
                {
                    number = n + 1;
                }
            }

            while (GameManager.Instance != null && GameManager.Instance.World != null && RoadBuild.IdInUse(code + (runway ? "-R" : site ? "-S" : area ? "-A" : "-P") + number.ToString("00")))
            {
                number++; // a road built for a plan taken away is still recorded under its id: that id is not used again
            }

            var plan = new Plan { Id = code + (runway ? "-R" : site ? "-S" : area ? "-A" : "-P") + number.ToString("00"), Project = code, Name = prefix + number, Start = start, Kind = site || area ? "tunnel" : kind, Width = runway ? Runway.DefaultWidth : 0f };
            Plans.Add(plan);
            activePlan = plan;
            dirty = true;
            Save();
            return plan;
        }

        /// <summary>A new Site (Site 1, Site 2, ...): one point and a radius, with what it is for. The ground within the radius is what a survey of it reads.</summary>
        public static Plan NewSite(Vector3i at, int radius, string purpose)
        {
            var plan = NewPlan(at, "site");
            plan.SiteRadius = Math.Max(8, Math.Min(200, radius));
            plan.Purpose = purpose ?? "";
            dirty = true;
            Save();
            return plan;
        }

        /// <summary>A new survey Area (Area 1, Area 2, ...): the corners of a box or polygon, with what it is for. The ground inside is what a survey of it reads.</summary>
        public static Plan NewArea(IList<Vector3i> corners, string purpose)
        {
            var plan = NewPlan(corners[0], "area");
            plan.SetOutline(corners);
            plan.Purpose = purpose ?? "";
            dirty = true;
            Save();
            return plan;
        }

        /// <summary>A plan was changed in place (its radius, its purpose): keep the records.</summary>
        public static void Touch()
        {
            dirty = true;
            Save();
        }

        public static void RemovePlan(Plan plan)
        {
            Plans.Remove(plan);
            Worksites.PlanRemoved(plan.Id);
            foreach (var a in Alignments)
            {
                // a route dug for this plan stays in the records, but a plan made later at the same place is not that route
                if (!a.Unplanned && RouteOfPlan(a, plan) && !Plans.Exists(p => RouteOfPlan(a, p)))
                {
                    a.Unplanned = true;
                }
            }

            if (activePlan == plan)
            {
                activePlan = null;
            }

            dirty = true;
            Save();
        }

        /// <summary>Give a plan a new name (tabs and line breaks are dropped, since the records file is tab separated). False if the name is empty.</summary>
        public static bool RenamePlan(Plan plan, string name)
        {
            name = (name ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (plan == null || name.Length == 0)
            {
                return false;
            }

            plan.Name = name;
            dirty = true;
            Save();
            return true;
        }

        /// <summary>Does the route still have anything dug: a section that is not voided or undone down to nothing.</summary>
        public static bool HasLiveSections(Alignment a)
        {
            return Sections.Exists(s => s.Alignment == a.Id && !s.Void && s.To > s.From);
        }

        /// <summary>How many routes (alignments) are filed under a project. A route with nothing left dug (all undone) does not count.</summary>
        public static int AlignmentCount(Project p)
        {
            var n = 0;
            foreach (var a in Alignments)
            {
                n += p != null && a.Project == p.Code && HasLiveSections(a) ? 1 : 0;
            }

            return n;
        }

        /// <summary>Files every route of one project under another. The routes keep their ids (MP-A stays MP-A), so records and history that name them still find them.</summary>
        public static int MoveAlignments(Project from, Project to)
        {
            if (from == null || to == null || from == to)
            {
                return 0;
            }

            var n = 0;
            foreach (var a in Alignments)
            {
                if (a.Project == from.Code)
                {
                    a.Project = to.Code;
                    n++;
                }
            }

            if (n > 0)
            {
                dirty = true;
                Save();
            }

            return n;
        }

        /// <summary>Does the section belong to a route filed under this project (by the route's own record, not by the letters of its id).</summary>
        public static bool SectionInProject(Section s, Project p)
        {
            return Alignments.Exists(a => a.Id == s.Alignment && a.Project == p.Code);
        }

        /// <summary>The plans filed under a project.</summary>
        public static List<Plan> PlansOf(Project p)
        {
            EnsureLoaded();
            return p == null ? new List<Plan>() : Plans.FindAll(x => x.Project == p.Code);
        }

        /// <summary>The dug routes (alignments) of a plan: those filed under the plan's project that start at its START or end at its END.</summary>
        public static List<Alignment> RoutesOfPlan(Plan plan)
        {
            return Alignments.FindAll(a => a.Project == plan.Project && RouteOfPlan(a, plan));
        }

        /// <summary>The dug routes of a project that belong to none of its plans (the plan was deleted, or the route was dug without one).</summary>
        public static List<Alignment> LooseRoutes(Project p)
        {
            var plans = PlansOf(p);
            return Alignments.FindAll(a => a.Project == p.Code && !plans.Exists(pl => RouteOfPlan(a, pl)));
        }

        /// <summary>Metres dug along a route that are still there (not undone).</summary>
        public static int LiveMetres(Alignment a)
        {
            var m = 0;
            foreach (var s in Sections)
            {
                m += s.Alignment == a.Id && !s.Void && s.To > s.From ? s.To - s.From : 0;
            }

            return m;
        }

        /// <summary>What deleting a project takes with it, in words for the confirmation: "2 plans, 1 route (34 m dug), 1 shaft".</summary>
        public static string ContentsText(Project p)
        {
            var plans = PlansOf(p).Count;
            var routes = Alignments.FindAll(a => a.Project == p.Code);
            var metres = 0;
            var shafts = 0;
            foreach (var a in routes)
            {
                metres += LiveMetres(a);
                shafts += Shafts.FindAll(h => h.Alignment == a.Id && !h.Void).Count;
            }

            return plans + (plans == 1 ? " plan, " : " plans, ") + routes.Count + (routes.Count == 1 ? " route" : " routes") + " (" + metres + " m dug), " + shafts + (shafts == 1 ? " shaft" : " shafts");
        }

        /// <summary>Takes away one recorded route with its sections and shafts. The tunnel itself stays in the world; only the records go.</summary>
        public static void RemoveAlignment(Alignment a)
        {
            if (a == null)
            {
                return;
            }

            Alignments.Remove(a);
            Sections.RemoveAll(s => s.Alignment == a.Id);
            Shafts.RemoveAll(s => s.Alignment == a.Id);
            dirty = true;
            Save();
        }

        /// <summary>Takes away a project with everything filed under it: its plans (callers remove those first with <c>TerminalMap.Remove</c>, which also drops surveys), routes, sections and shafts. The tunnels stay in the world.</summary>
        public static void DeleteProject(Project p)
        {
            if (p == null)
            {
                return;
            }

            Plans.RemoveAll(x => x.Project == p.Code);
            if (activePlan != null && !Plans.Contains(activePlan))
            {
                activePlan = null;
            }

            var gone = Alignments.FindAll(a => a.Project == p.Code).ConvertAll(a => a.Id);
            Alignments.RemoveAll(a => gone.Contains(a.Id));
            Sections.RemoveAll(s => gone.Contains(s.Alignment));
            Shafts.RemoveAll(s => gone.Contains(s.Alignment));
            Projects.Remove(p);
            dirty = true;
            Save();
        }

        public static void SetPlanStart(Plan plan, Vector3i start)
        {
            plan.Start = start;
            plan.Program = ""; // a route saved for the old START no longer fits
            plan.Route = "";
            dirty = true;
            Save();
        }

        public static void SetPlanEnd(Plan plan, Vector3i end)
        {
            plan.End = end;
            plan.HasEnd = true;
            plan.Program = "";
            plan.Route = "";
            dirty = true;
            Save();
        }

        private static ChainPoint Pt(Vector3i v)
        {
            return new ChainPoint(v.x, v.y, v.z);
        }

        /// <summary>Makes a leg the plan's current one (the one the START, END, route and survey fields act on) and the plan the chosen one.</summary>
        public static void SelectLeg(Plan plan, int leg)
        {
            if (leg >= 0 && leg < plan.LegCount)
            {
                plan.CurrentLeg = leg;
            }

            activePlan = plan;
        }

        /// <summary>Adds a node at the end of the plan: a new leg runs to it from the old END (in the mode of the last leg), and it becomes the current leg.</summary>
        public static bool ExtendPlan(Plan plan, Vector3i at)
        {
            if (!plan.HasEnd)
            {
                return false;
            }

            plan.Chain.AddNode(Pt(at));
            plan.CurrentLeg = plan.LegCount - 1;
            activePlan = plan;
            dirty = true;
            Save();
            return true;
        }

        /// <summary>Drops a via on a leg at the nearest place in its order; false when the leg is built.</summary>
        public static bool InsertPlanVia(Plan plan, int leg, Vector3i at)
        {
            var ok = leg >= 0 && leg < plan.LegCount && plan.Chain.InsertVia(leg, plan.Chain.ViaPlace(leg, Pt(at)), Pt(at).AsPinned());
            if (ok)
            {
                dirty = true;
                Save();
            }

            return ok;
        }

        public static bool MovePlanVia(Plan plan, int leg, int index, Vector3i at)
        {
            var ok = plan.Chain.MoveVia(leg, index, Pt(at).AsPinned());
            if (ok)
            {
                dirty = true;
                Save();
            }

            return ok;
        }

        public static bool DeletePlanVia(Plan plan, int leg, int index)
        {
            var ok = plan.Chain.DeleteVia(leg, index);
            if (ok)
            {
                dirty = true;
                Save();
            }

            return ok;
        }

        /// <summary>Replaces the vias of a leg with these, in order; false when the leg is built.</summary>
        internal static bool SetPlanVias(Plan plan, int leg, List<ChainPoint> vias)
        {
            if (leg < 0 || leg >= plan.LegCount || plan.Chain.Legs[leg].IsBuilt)
            {
                return false;
            }

            var count = plan.Chain.Legs[leg].Vias.Count;
            for (var i = count - 1; i >= 0; i--)
            {
                plan.Chain.DeleteVia(leg, i);
            }

            for (var i = 0; i < vias.Count; i++)
            {
                plan.Chain.InsertVia(leg, i, vias[i]);
            }

            dirty = true;
            Save();
            return true;
        }

        /// <summary>Marks the stretch of the plan's leg between two map points as a tunnel (or a road along a tunnel): the leg is cut at both ends. Returns null when done, else why not. The marked part becomes the current leg.</summary>
        public static string MarkSection(Plan plan, int leg, Vector3i a, Vector3i b, string mode)
        {
            if (plan == null || leg < 0 || leg >= plan.LegCount)
            {
                return "No such leg.";
            }

            var width = mode == ChainLeg.Tunnel ? 0f : (plan.Width > 0f ? plan.Width : 6f);
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            string why;
            var marked = plan.Chain.MarkSection(leg, Pt(a), Pt(b), mode, width, world == null ? (Func<int, int, int>)null : (x, z) => Survey.GroundHeight(world, x + 0.5f, z + 0.5f), out why);
            if (marked < 0)
            {
                return why;
            }

            plan.CurrentLeg = marked;
            dirty = true;
            Save();
            return null;
        }

        /// <summary>Cuts a leg into road and tunnel parts (the road search found where the ground has to be bored through); false when the leg is built.</summary>
        internal static bool SplitLeg(Plan plan, int leg, List<PlanChain.LegSpec> parts)
        {
            if (!plan.Chain.ReplaceLeg(leg, parts))
            {
                return false;
            }

            plan.CurrentLeg = leg;
            dirty = true;
            Save();
            return true;
        }

        /// <summary>Switches the plan's current leg to another mode (tunnel or runway), or says why not (null when it was done). Refused when the leg is built or dug, and for a runway when the plan has other legs, vias or an unsuitable length.</summary>
        public static string SetPlanMode(Plan plan, string mode)
        {
            if (plan == null || !plan.HasEnd)
            {
                return "The plan needs an END first.";
            }

            if (plan.Kind == mode)
            {
                return plan.Name + " is a " + mode + " already.";
            }

            if (plan.Status == "built" || PlanActions.Started(plan))
            {
                return plan.Name + " is built or being dug: its mode cannot change now.";
            }

            if (mode == ChainLeg.Runway)
            {
                if (plan.LegCount > 1 || plan.LegVias.Count > 0)
                {
                    return "A runway is one straight leg: remove the other legs and the vias first.";
                }

                var problem = RunwayLayouts.Problem(plan.Start, plan.End);
                if (problem != null)
                {
                    return problem;
                }
            }

            var width = mode == ChainLeg.Runway ? Runway.DefaultWidth : mode == ChainLeg.Road ? 6f : 0f;
            if (!plan.Chain.SetMode(plan.CurrentLegIndex, mode, width))
            {
                return "That leg is built.";
            }

            plan.Kind = mode;
            plan.Width = width;
            dirty = true;
            Save();
            return null;
        }

        /// <summary>Deletes a node (an end takes its leg, a middle one joins its two legs); false when a built leg ends there or it is the plan's only node.</summary>
        public static bool DeletePlanNode(Plan plan, int nodeId)
        {
            if (plan.Chain.Nodes.Count <= 1 || !plan.Chain.DeleteNode(nodeId))
            {
                return false;
            }

            plan.CurrentLeg = -1;
            dirty = true;
            Save();
            return true;
        }

        /// <summary>The current tunnel leg was dug right to its END: it is marked built, and the next leg not built becomes the current one.</summary>
        public static bool MarkLegDug(Plan plan)
        {
            var leg = plan.CurrentLegIndex;
            if (leg < 0 || plan.Chain.Legs[leg].IsBuilt)
            {
                return false;
            }

            plan.Chain.Legs[leg].Status = ChainLeg.Built;
            var next = plan.Chain.NextOpenLeg();
            plan.CurrentLeg = next >= 0 ? next : leg;
            dirty = true;
            Save();
            return true;
        }

        /// <summary>The route chosen for the plan (and, when no carrier stands at the START, the program that waits for one); empty strings take them away.</summary>
        public static void SetPlanRoute(Plan plan, string route, string waiting)
        {
            plan.Route = route ?? "";
            plan.Program = waiting ?? "";
            dirty = true;
            Save();
        }

        /// <summary>What a tunnel leg is to be built as.</summary>
        internal static void SetLegBuild(Plan plan, int leg, TunnelSpec spec)
        {
            if (plan == null || leg < 0 || leg >= plan.LegCount)
            {
                return;
            }

            plan.Chain.Legs[leg].Build = spec.ToString();
            dirty = true;
            Save();
        }

        /// <summary>A built runway plan is made a draft again (its strip was undone): what was read for it is kept, so it can be built at once.</summary>
        public static void ReopenPlan(Plan plan)
        {
            plan.Status = "draft";
            activePlan = plan;
            dirty = true;
            Save();
        }

        /// <summary>A runway plan was built: it is kept as a record, no longer a draft.</summary>
        public static void MarkPlanBuilt(Plan plan)
        {
            var leg = plan.CurrentLegIndex;
            plan.Status = "built";
            plan.CurrentLeg = leg; // the leg just built stays the one in view (else the next open leg takes its place, and its undo and repair rows go with it)
            dirty = true;
            Save();
        }

        /// <summary>The plan's route went to a carrier: it is no longer a draft.</summary>
        public static void ChoosePlan(Plan plan)
        {
            plan.Status = "chosen";
            dirty = true;
            Save();
        }

        private static readonly Dictionary<int, Shaft> ShaftOfJob = new Dictionary<int, Shaft>(); // the shaft job drilling it, by job id (this session only)

        private static string loadedFor;
        private static bool dirty;

        private static string FilePath { get { return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.records.txt"); } }

        /// <summary>0+450 style station text: kilometres, a plus, metres.</summary>
        public static string Chain(int metres)
        {
            return (metres / 1000) + "+" + (metres % 1000).ToString("000");
        }

        public static void Clear()
        {
            Projects.Clear();
            Alignments.Clear();
            Sections.Clear();
            Shafts.Clear();
            Plans.Clear();
            Flags.Clear();
            activePlan = null;
            ShaftOfJob.Clear();
            loadedFor = null;
            dirty = false;
        }

        /// <summary>Loads the records of this save if they are not yet (for the console).</summary>
        public static void EnsureLoadedPublic()
        {
            EnsureLoaded();
        }

        private static void EnsureLoaded()
        {
            string path;
            try
            {
                path = FilePath;
            }
            catch (Exception)
            {
                return;
            }

            if (loadedFor == path)
            {
                return;
            }

            Clear();
            loadedFor = path;
            try
            {
                if (!File.Exists(path))
                {
                    return;
                }

                var chainLines = new Dictionary<string, List<string[]>>(); // a plan's nodes and legs (PN, PL, PC lines), put on the plan once all lines are read
                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var f = line.Split('\t');
                    if (f[0] == "P" && f.Length >= 4 && f.Length < 12) // a project line; the plan lines (also P) have 12 or more fields
                    {
                        Projects.Add(new Project { Code = f[1], Name = f[2], Created = ulong.Parse(f[3]) });
                    }
                    else if (f[0] == "A" && f.Length >= 8)
                    {
                        Alignments.Add(new Alignment { Id = f[1], Project = f[2], Length = int.Parse(f[3]), NextSection = int.Parse(f[4]), EndCell = new Vector3i(int.Parse(f[5]), int.Parse(f[6]), int.Parse(f[7])), Carrier = f.Length > 8 ? int.Parse(f[8]) : 0, Unplanned = f.Length > 9 && f[9] == "1" });
                    }
                    else if (f[0] == "P" && f.Length >= 12)
                    {
                        Plans.Add(ParsePlan(f));
                    }
                    else if ((f[0] == "PN" || f[0] == "PL" || f[0] == "PC") && f.Length >= 3)
                    {
                        List<string[]> mine;
                        if (!chainLines.TryGetValue(f[1], out mine))
                        {
                            chainLines[f[1]] = mine = new List<string[]>();
                        }

                        mine.Add(f);
                    }
                    else if (f[0] == "H" && f.Length >= 14)
                    {
                        Shafts.Add(new Shaft
                        {
                            Id = f[1], Alignment = f[2], Chain = int.Parse(f[3]), WorkOrder = int.Parse(f[4]), Void = f[5] == "1",
                            Tunnel = new Vector3i(int.Parse(f[6]), int.Parse(f[7]), int.Parse(f[8])), Centre = new Vector3i(int.Parse(f[9]), int.Parse(f[10]), int.Parse(f[11])),
                            MinY = int.Parse(f[12]), MaxY = int.Parse(f[13])
                        });
                    }
                    else if (f[0] == "K" && f.Length >= 5)
                    {
                        Flags[f[1]] = new Vector3i(int.Parse(f[2]), int.Parse(f[3]), int.Parse(f[4]));
                    }
                    else if (f[0] == "S" && f.Length >= 13)
                    {
                        Sections.Add(new Section
                        {
                            Id = f[1], Alignment = f[2], From = int.Parse(f[3]), To = int.Parse(f[4]), Kind = f[5],
                            Start = new Vector3i(int.Parse(f[6]), int.Parse(f[7]), int.Parse(f[8])), End = new Vector3i(int.Parse(f[9]), int.Parse(f[10]), int.Parse(f[11])),
                            WorkOrder = int.Parse(f[12]), Void = f.Length > 13 && f[13] == "1"
                        });
                        if (f.Length > 14)
                        {
                            DecodePoints(Sections[Sections.Count - 1], f[14]);
                        }

                        if (f.Length > 15)
                        {
                            int height;
                            int.TryParse(f[15], out height);
                            Sections[Sections.Count - 1].Height = height;
                        }
                    }
                }

                // a plan saved with its chain takes it whole; one without (a file from before legs) keeps the one leg its P line made
                foreach (var plan in Plans)
                {
                    List<string[]> mine;
                    if (chainLines.TryGetValue(plan.Id, out mine))
                    {
                        var c = PlanChain.FromLines(mine);
                        if (c != null)
                        {
                            plan.ReplaceChain(c);
                        }
                        else
                        {
                            Tbm.Log.Warning("The nodes and legs saved for plan " + plan.Id + " could not be read; its start and end are used instead.");
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not read the project records: {e.Message}");
            }
        }

        /// <summary>
        /// The cells of a section as run-length coded steps from its start cell: "1,0,0*12;0,1,0*3" is twelve steps of +x then three of +y.
        /// A straight leg costs a few characters however long it is.
        /// </summary>
        private static string EncodePoints(Section s)
        {
            var sb = new StringBuilder();
            var prev = s.Start;
            var run = default(Vector3i);
            var count = 0;
            foreach (var p in s.Points)
            {
                var d = p - prev;
                prev = p;
                if (count > 0 && d == run)
                {
                    count++;
                    continue;
                }

                if (count > 0)
                {
                    sb.Append(run.x).Append(',').Append(run.y).Append(',').Append(run.z).Append('*').Append(count).Append(';');
                }

                run = d;
                count = 1;
            }

            if (count > 0)
            {
                sb.Append(run.x).Append(',').Append(run.y).Append(',').Append(run.z).Append('*').Append(count).Append(';');
            }

            return sb.ToString();
        }

        private static void DecodePoints(Section s, string text)
        {
            var cur = s.Start;
            foreach (var run in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var star = run.IndexOf('*');
                var xyz = run.Substring(0, star).Split(',');
                var d = new Vector3i(int.Parse(xyz[0]), int.Parse(xyz[1]), int.Parse(xyz[2]));
                var n = int.Parse(run.Substring(star + 1));
                for (var i = 0; i < n; i++)
                {
                    cur += d;
                    s.Points.Add(cur);
                }
            }
        }

        /// <summary>Number of cells and the lowest and highest cell height of a section (for the console report).</summary>
        private static string Shape(Section s)
        {
            if (s.Points.Count == 0)
            {
                return "no route";
            }

            var lo = int.MaxValue;
            var hi = int.MinValue;
            foreach (var p in s.Points)
            {
                lo = Math.Min(lo, p.y);
                hi = Math.Max(hi, p.y);
            }

            return s.Points.Count + " cells, y " + lo + (hi != lo ? " to " + hi : "");
        }

        /// <summary>The trader's flag pole standing at a plan's START while a route waits there: plan id to the base cell of the pole (saved, so it can be taken down after a reload).</summary>
        public static readonly Dictionary<string, Vector3i> Flags = new Dictionary<string, Vector3i>();

        public static void SetFlag(string planId, Vector3i at)
        {
            Flags[planId] = at;
            dirty = true;
        }

        public static void DropFlag(string planId)
        {
            if (Flags.Remove(planId))
            {
                dirty = true;
            }
        }

        private static Plan ParsePlan(string[] f)
        {
            // the properties are set in this order on purpose: the legs' values wait on the plan until the END makes a leg
            return new Plan
            {
                Id = f[1], Project = f[2], Name = f[3], Status = f[4],
                Start = new Vector3i(int.Parse(f[5]), int.Parse(f[6]), int.Parse(f[7])),
                End = new Vector3i(int.Parse(f[9]), int.Parse(f[10]), int.Parse(f[11])),
                Program = f.Length > 12 ? f[12].Replace("\\n", "\n") : "",
                Route = f.Length > 13 ? f[13].Replace("\\n", "\n") : "",
                Kind = f.Length > 14 && f[14] == "runway" ? "runway" : "tunnel",
                Width = f.Length > 15 ? float.Parse(f[15], System.Globalization.CultureInfo.InvariantCulture) : 0f,
                HasEnd = f[8] == "1"
            };
        }

        private static void AppendPlan(StringBuilder sb, Plan pl)
        {
            sb.Append("P\t").Append(pl.Id).Append('\t').Append(pl.Project).Append('\t').Append(pl.Name).Append('\t').Append(pl.Status).Append('\t')
                .Append(pl.Start.x).Append('\t').Append(pl.Start.y).Append('\t').Append(pl.Start.z).Append('\t').Append(pl.HasEnd ? 1 : 0).Append('\t')
                .Append(pl.End.x).Append('\t').Append(pl.End.y).Append('\t').Append(pl.End.z)
                .Append('\t').Append((pl.Program ?? "").Replace("\t", " ").Replace("\r", "").Replace("\n", "\\n"))
                .Append('\t').Append((pl.Route ?? "").Replace("\t", " ").Replace("\r", "").Replace("\n", "\\n"))
                .Append('\t').Append(pl.Kind).Append('\t').Append(pl.Width.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            foreach (var chainLine in pl.Chain.ToLines(pl.Id))
            {
                sb.Append(chainLine).Append('\n');
            }
        }

        // ---- plans between party members and allies (see PlanShare): another player's are here while they are heard from, never saved ----

        /// <summary>This player's own plans as the lines of the records file.</summary>
        internal static string OwnPlanText(out List<Plan> own)
        {
            EnsureLoaded();
            own = Plans.FindAll(p => p.SharedBy == 0);
            var sb = new StringBuilder();
            foreach (var p in own)
            {
                AppendPlan(sb, p);
            }

            return sb.ToString();
        }

        /// <summary>All of another player's plans as they are now; ones they no longer have go.</summary>
        internal static void TakeShared(int owner, string ownerName, string text)
        {
            EnsureLoaded();
            var parsed = new List<Plan>();
            var chainLines = new Dictionary<string, List<string[]>>();
            try
            {
                foreach (var line in text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = line.Split('\t');
                    if (f[0] == "P" && f.Length >= 12)
                    {
                        parsed.Add(ParsePlan(f));
                    }
                    else if (f.Length >= 3)
                    {
                        List<string[]> mine;
                        if (!chainLines.TryGetValue(f[1], out mine))
                        {
                            chainLines[f[1]] = mine = new List<string[]>();
                        }

                        mine.Add(f);
                    }
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not read {ownerName}'s plans: {e.Message}");
                return;
            }

            var ids = new HashSet<string>();
            foreach (var plan in parsed)
            {
                List<string[]> mine;
                var chain = chainLines.TryGetValue(plan.Id, out mine) ? PlanChain.FromLines(mine) : null;
                if (chain != null)
                {
                    plan.ReplaceChain(chain);
                }

                foreach (var leg in plan.Chain.Legs)
                {
                    leg.Program = ""; // a route waiting for a carrier is its owner's: it must not go onto one of ours
                }

                plan.Program = "";
                plan.Id += "~" + owner;
                plan.Project += "~" + owner;
                plan.Name += " (" + ownerName + ")";
                plan.SharedBy = owner;
                ids.Add(plan.Id);
                var at = Plans.FindIndex(p => p.Id == plan.Id);
                if (at < 0)
                {
                    Plans.Add(plan);
                    continue;
                }

                var old = Plans[at];
                plan.CurrentLeg = old.CurrentLeg;
                Plans[at] = plan;
                if (activePlan == old)
                {
                    activePlan = plan;
                }
            }

            RemoveShared(p => p.SharedBy == owner && !ids.Contains(p.Id));
        }

        internal static void DropShared(int owner)
        {
            RemoveShared(p => p.SharedBy == owner);
        }

        private static void RemoveShared(Predicate<Plan> gone)
        {
            if (activePlan != null && gone(activePlan))
            {
                activePlan = null;
            }

            Plans.RemoveAll(gone);
        }

        public static void SaveIfDirty()
        {
            if (dirty)
            {
                Save();
            }
        }

        public static void Save()
        {
            dirty = false;
            try
            {
                var sb = new StringBuilder();
                foreach (var p in Projects)
                {
                    sb.Append("P\t").Append(p.Code).Append('\t').Append(p.Name).Append('\t').Append(p.Created).Append('\n');
                }

                foreach (var a in Alignments)
                {
                    sb.Append("A\t").Append(a.Id).Append('\t').Append(a.Project).Append('\t').Append(a.Length).Append('\t').Append(a.NextSection).Append('\t')
                        .Append(a.EndCell.x).Append('\t').Append(a.EndCell.y).Append('\t').Append(a.EndCell.z).Append('\t').Append(a.Carrier).Append('\t').Append(a.Unplanned ? 1 : 0).Append('\n');
                }

                foreach (var s in Sections)
                {
                    sb.Append("S\t").Append(s.Id).Append('\t').Append(s.Alignment).Append('\t').Append(s.From).Append('\t').Append(s.To).Append('\t').Append(s.Kind).Append('\t')
                        .Append(s.Start.x).Append('\t').Append(s.Start.y).Append('\t').Append(s.Start.z).Append('\t')
                        .Append(s.End.x).Append('\t').Append(s.End.y).Append('\t').Append(s.End.z).Append('\t').Append(s.WorkOrder).Append('\t').Append(s.Void ? 1 : 0).Append('\t').Append(EncodePoints(s)).Append('\t').Append(s.Height).Append('\n');
                }

                foreach (var pl in Plans)
                {
                    if (pl.SharedBy == 0)
                    {
                        AppendPlan(sb, pl);
                    }
                }

                foreach (var h in Shafts)
                {
                    sb.Append("H\t").Append(h.Id).Append('\t').Append(h.Alignment).Append('\t').Append(h.Chain).Append('\t').Append(h.WorkOrder).Append('\t').Append(h.Void ? 1 : 0).Append('\t')
                        .Append(h.Tunnel.x).Append('\t').Append(h.Tunnel.y).Append('\t').Append(h.Tunnel.z).Append('\t')
                        .Append(h.Centre.x).Append('\t').Append(h.Centre.y).Append('\t').Append(h.Centre.z).Append('\t').Append(h.MinY).Append('\t').Append(h.MaxY).Append('\n');
                }

                foreach (var k in Flags)
                {
                    sb.Append("K\t").Append(k.Key).Append('\t').Append(k.Value.x).Append('\t').Append(k.Value.y).Append('\t').Append(k.Value.z).Append('\n');
                }

                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not save the project records: {e.Message}");
            }
        }

        // ---- projects ----

        public static Project Current
        {
            get
            {
                EnsureLoaded();
                return Projects.Count > 0 ? Projects[Projects.Count - 1] : null;
            }
        }

        private static string CodeOf(string name)
        {
            var code = new StringBuilder();
            foreach (var word in name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (char.IsLetterOrDigit(word[0]))
                {
                    code.Append(char.ToUpperInvariant(word[0]));
                }
            }

            return code.Length == 0 ? "P" : code.ToString();
        }

        private static string UniqueCode(string wanted)
        {
            var code = wanted;
            for (var n = 2; Projects.Exists(p => p.Code == code); n++)
            {
                code = wanted + n;
            }

            return code;
        }

        public static Project NewProject(string name, ulong now)
        {
            EnsureLoaded();
            name = (name ?? "").Replace('\t', ' ').Replace('\n', ' ').Trim();
            if (name.Length == 0)
            {
                name = "Project " + (Projects.Count + 1);
            }

            var p = new Project { Name = name, Code = UniqueCode(CodeOf(name)), Created = now };
            Projects.Add(p);
            dirty = true;
            return p;
        }

        /// <summary>Give a project a new name (its code stays, so the ids already handed out keep their meaning).</summary>
        public static bool Rename(Project p, string name)
        {
            name = (name ?? "").Replace('\t', ' ').Replace('\n', ' ').Trim();
            if (p == null || name.Length == 0)
            {
                return false;
            }

            p.Name = name;
            dirty = true;
            Save();
            return true;
        }

        /// <summary>Make a project the one new programs are filed under (the newest in the list is the one in use).</summary>
        public static void Use(Project p)
        {
            if (p == null || Projects.IndexOf(p) < 0)
            {
                return;
            }

            Projects.Remove(p);
            Projects.Add(p);
            dirty = true;
            Save();
        }

        /// <summary>Sections and voided sections of an alignment.</summary>
        public static void CountSections(Alignment a, out int sections, out int voids)
        {
            sections = voids = 0;
            foreach (var s in Sections)
            {
                if (s.Alignment == a.Id)
                {
                    sections++;
                    voids += s.Void ? 1 : 0;
                }
            }
        }

        public static bool RenameCurrent(string name)
        {
            var p = Current;
            name = (name ?? "").Replace('\t', ' ').Replace('\n', ' ').Trim();
            if (p == null || name.Length == 0)
            {
                return false;
            }

            p.Name = name; // the code stays: ids already handed out keep their meaning
            dirty = true;
            Save();
            return true;
        }

        private static string LetterId(int index)
        {
            var s = "";
            for (var n = index; n >= 0; n = n / 26 - 1)
            {
                s = (char)('A' + n % 26) + s;
            }

            return s;
        }

        public static Alignment FindAlignment(string id)
        {
            return Alignments.Find(a => a.Id == id);
        }

        // ---- the work of a program ----

        /// <summary>A carrier program starts: it continues the carrier's alignment when it begins where that one ended, else it opens a new one.</summary>
        public static void Begin(World world, BoreJob job, UndoHistory.Entry entry)
        {
            if (job.CarrierId == 0)
            {
                return;
            }

            EnsureLoaded();
            var project = Current;
            if (project == null)
            {
                var seed = PresetNames.SeedOf(Tbm.SaveDir + "|" + job.Program);
                project = NewProject(PresetNames.GetName(seed), world.worldTime);
            }

            Alignment al = null;
            for (var i = Alignments.Count - 1; i >= 0 && al == null; i--)
            {
                if (Alignments[i].Carrier == job.CarrierId && Alignments[i].Project == project.Code)
                {
                    al = Alignments[i];
                }
            }

            var near = al != null && Math.Abs(al.EndCell.x - job.ConsolePos.x) <= 3 && Math.Abs(al.EndCell.z - job.ConsolePos.z) <= 3 && Math.Abs(al.EndCell.y - job.ConsolePos.y) <= 2;
            if (!near)
            {
                var count = 0;
                foreach (var a in Alignments)
                {
                    count += a.Project == project.Code ? 1 : 0;
                }

                var newId = project.Code + "-" + LetterId(count);
                while (Alignments.Exists(x => x.Id == newId))
                {
                    count++; // a route moved in from another project may already carry this id
                    newId = project.Code + "-" + LetterId(count);
                }

                al = new Alignment { Id = newId, Project = project.Code, Carrier = job.CarrierId, EndCell = job.ConsolePos };
                Alignments.Add(al);
                Tbm.Log.Out($"Records: new alignment {al.Id} in project {project.Name}");
            }
            else
            {
                al.Unplanned = false; // digging goes on along this route: it is a plan's route again
            }

            entry.Alignment = al.Id;
            entry.StartChain = al.Length;
            entry.CurSeg = -1;
            entry.CurSection = null;
            dirty = true;
        }

        /// <summary>The program bored one more cell: extend the section it is in, or open the next one when the program moved on to another segment.</summary>
        public static void Step(UndoHistory.Entry entry, Vector3i cell, int seg, BoreProgram program, int height = 0)
        {
            if (string.IsNullOrEmpty(entry.Alignment))
            {
                return;
            }

            var al = FindAlignment(entry.Alignment);
            if (al == null)
            {
                return;
            }

            var chain = entry.StartChain + entry.Trail.Count;
            if (entry.CurSection == null || entry.CurSeg != seg)
            {
                var from = entry.Trail.Count >= 2 ? entry.Trail[entry.Trail.Count - 2].Cell : entry.Console;
                var one = new BoreProgram();
                if (program != null && seg >= 0 && seg < program.Segments.Count)
                {
                    one.Segments.Add(program.Segments[seg]);
                }

                var section = new Section
                {
                    Id = al.Id + "-S" + al.NextSection++.ToString("000"),
                    Alignment = al.Id, From = chain - 1, To = chain, Kind = one.ToString(), Start = from, End = cell, WorkOrder = entry.Number, Height = height
                };
                Sections.Add(section);
                entry.CurSection = section;
                entry.CurSeg = seg;
            }
            else
            {
                entry.CurSection.To = chain;
                entry.CurSection.End = cell;
            }

            entry.CurSection.Points.Add(cell);

            al.Length = chain;
            al.EndCell = cell;
            dirty = true;
        }

        /// <summary>A shaft job was started from the tunnel at a cell: note it on the route, at the chainage the program has reached.</summary>
        public static void BeginShaft(UndoHistory.Entry entry, int jobId, Vector3i tunnel, Vector3i centre)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Alignment))
            {
                return;
            }

            var shaft = new Shaft
            {
                Id = entry.Alignment + "-H" + (Shafts.FindAll(x => x.Alignment == entry.Alignment).Count + 1).ToString("00"),
                Alignment = entry.Alignment, Chain = entry.StartChain + entry.Trail.Count, WorkOrder = entry.Number,
                Tunnel = tunnel, Centre = centre, MinY = tunnel.y, MaxY = tunnel.y
            };
            Shafts.Add(shaft);
            ShaftOfJob[jobId] = shaft;
            dirty = true;
        }

        /// <summary>The shaft job bored a cell: the shaft reaches that far up or down.</summary>
        public static void ShaftCell(int jobId, Vector3i cell)
        {
            Shaft shaft;
            if (ShaftOfJob.TryGetValue(jobId, out shaft) && (cell.y < shaft.MinY || cell.y > shaft.MaxY))
            {
                shaft.MinY = Math.Min(shaft.MinY, cell.y);
                shaft.MaxY = Math.Max(shaft.MaxY, cell.y);
                dirty = true;
            }
        }

        /// <summary>A program ended (finished, stopped or blocked): write the records.</summary>
        public static void End()
        {
            SaveIfDirty();
        }

        /// <summary>
        /// An undo or redo changed what stands of a work order: sections inside the undone steps are void (and come back with a redo), a section
        /// that straddles the cut is trimmed to the steps that remain. The alignment's length follows its last section that stands.
        /// </summary>
        public static void Resync(UndoHistory.Entry entry)
        {
            if (string.IsNullOrEmpty(entry.Alignment))
            {
                return;
            }

            var al = FindAlignment(entry.Alignment);
            if (al == null)
            {
                return;
            }

            var start = entry.StartChain;
            var end = start + entry.Trail.Count;
            foreach (var s in Sections)
            {
                if (s.Alignment != al.Id || s.WorkOrder != entry.Number)
                {
                    continue;
                }

                if (s.From >= start && s.To <= end)
                {
                    s.Void = entry.Undone;
                }
                else if (s.From >= start && s.From < end && s.To > end && !entry.Undone)
                {
                    s.To = end;
                    var keep = s.To - s.From;
                    if (s.Points.Count > keep && keep >= 0)
                    {
                        s.Points.RemoveRange(keep, s.Points.Count - keep);
                        if (keep > 0)
                        {
                            s.End = s.Points[keep - 1];
                        }
                    }
                }
            }

            foreach (var h in Shafts)
            {
                if (h.Alignment == al.Id && h.WorkOrder == entry.Number)
                {
                    h.Void = entry.Undone || h.Chain > end; // the shaft goes with the stretch of tunnel it leaves from
                }
            }

            var length = 0;
            var endCell = al.EndCell;
            foreach (var s in Sections)
            {
                if (s.Alignment == al.Id && !s.Void && s.To >= length)
                {
                    length = s.To;
                    endCell = s.End;
                }
            }

            al.Length = length;
            al.EndCell = endCell;
            dirty = true;
            Save();
        }

        /// <summary>Alignment and chainage of a work order for its history row, e.g. "OKT-A 0+120-0+168" (empty without records).</summary>
        public static string Label(UndoHistory.Entry entry)
        {
            if (string.IsNullOrEmpty(entry.Alignment))
            {
                return "";
            }

            // The project's current name leads (so a rename shows); the record ID stays on `tbm records`.
            var name = ProjectName(entry);
            var id = name.Length == 0 ? entry.Alignment : (name.Length > 14 ? name.Substring(0, 13) + "..." : name) + " " + entry.Alignment.Substring(entry.Alignment.LastIndexOf('-') + 1);
            return id + " " + Chain(entry.StartChain) + "-" + Chain(entry.StartChain + entry.Trail.Count);
        }

        /// <summary>Current name of the project a work order belongs to (empty without records).</summary>
        public static string ProjectName(UndoHistory.Entry entry)
        {
            var dash = string.IsNullOrEmpty(entry.Alignment) ? -1 : entry.Alignment.LastIndexOf('-');
            if (dash <= 0)
            {
                return "";
            }

            var code = entry.Alignment.Substring(0, dash);
            var p = Projects.Find(x => x.Code == code);
            return p != null ? p.Name : "";
        }

        // ---- the console report ----

        public static string Report()
        {
            EnsureLoaded();
            var sb = new StringBuilder();
            if (Projects.Count == 0)
            {
                return "No project records yet: they start with the first carrier program.";
            }

            foreach (var p in Projects)
            {
                sb.Append(p == Current ? "* " : "  ").Append(p.Code).Append("  ").Append(p.Name).Append('\n');
                foreach (var a in Alignments)
                {
                    if (a.Project != p.Code)
                    {
                        continue;
                    }

                    sb.Append("    ").Append(a.Id).Append("  length ").Append(Chain(a.Length)).Append("  (").Append(a.Length).Append(" m), ends at ").Append(a.EndCell).Append('\n');
                    var shown = 0;
                    for (var i = Sections.Count - 1; i >= 0 && shown < 12; i--)
                    {
                        var s = Sections[i];
                        if (s.Alignment == a.Id)
                        {
                            sb.Insert(sb.Length, "        " + s.Id + "  " + Chain(s.From) + " to " + Chain(s.To) + "  " + s.Kind + "  WO-" + s.WorkOrder.ToString("000") + "  " + Shape(s) + (s.Void ? "  VOID" : "") + "\n");
                            shown++;
                        }
                    }
                }
            }

            return sb.ToString().TrimEnd('\n');
        }
    }
}

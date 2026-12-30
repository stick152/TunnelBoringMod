using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>A position on the ground in whole blocks (the game's Vector3i without the game).</summary>
    internal struct ChainPoint
    {
        public int X, Y, Z;
        public bool Pinned;     // a via the user placed or moved by hand: the road planner routes through it and keeps it (the ones the planner made are replaced at the next plan)

        public ChainPoint(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
            Pinned = false;
        }

        public ChainPoint AsPinned()
        {
            return new ChainPoint(X, Y, Z) { Pinned = true };
        }

        public double FlatDistanceTo(ChainPoint o)
        {
            double dx = o.X - X, dz = o.Z - Z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        public override string ToString()
        {
            return X + "," + Y + "," + Z;
        }
    }

    /// <summary>A place on a plan: a Site (a named place with a purpose: a trader, a base, a shaft head) or a Junction (three or more legs meet; later). Bends in a leg are not nodes, they are <see cref="ChainLeg.Vias"/>.</summary>
    internal sealed class ChainNode
    {
        public const string Site = "site";
        public const string Junction = "junction";

        public int Id;
        public ChainPoint At;
        public string Kind = Site;
        public string Name = "";
        public int Radius;            // above 0, a plan of this one node is a Site: the ground within this many metres is what it is about
        public string Purpose = "";   // what the site is for (a well survey, a base, a shaft head)

        /// <summary>The corners, in order round, of a survey area (a plan of this one node with three or more of them): a box or a polygon. Empty for a site or a leg's node.</summary>
        public readonly List<ChainPoint> Outline = new List<ChainPoint>();
    }

    /// <summary>What a tunnel leg is to be built as: the carrier's size, tunnel lining, frame material and frame and torch spacing.</summary>
    internal struct TunnelSpec
    {
        public int Size, Lining, Frame, Support, Torch;

        public override string ToString()
        {
            return Size + "," + Lining + "," + Frame + "," + Support + "," + Torch;
        }

        public static bool TryParse(string text, out TunnelSpec spec)
        {
            spec = new TunnelSpec();
            var f = (text ?? "").Split(',');
            return f.Length == 5 && int.TryParse(f[0], out spec.Size) && int.TryParse(f[1], out spec.Lining) && int.TryParse(f[2], out spec.Frame)
                && int.TryParse(f[3], out spec.Support) && int.TryParse(f[4], out spec.Torch);
        }
    }

    /// <summary>
    /// One stretch of a plan between two nodes, with its own mode, status and chosen route. Vias are control points dropped on it to bend it: the planner
    /// works out each span between consecutive anchors (the From node, the vias in order, the To node) and joins them.
    /// </summary>
    internal sealed class ChainLeg
    {
        public const string Tunnel = "tunnel";
        public const string Road = "road";
        public const string Runway = "runway";

        public const string Draft = "draft";
        public const string Chosen = "chosen";
        public const string Built = "built";

        public int From, To;                                  // node ids
        public string Mode = Tunnel;
        public float Width;                                   // metres (0 for a tunnel)
        public string Status = Draft;                         // draft, chosen (a route is picked), built
        public string Route = "";                             // the program chosen with USE ROUTE
        public string Program = "";                           // the route chosen while no carrier stood at the start
        public string Build = "";                             // a tunnel leg's TunnelSpec ("" none chosen yet)
        public readonly List<ChainPoint> Vias = new List<ChainPoint>();

        public bool IsBuilt { get { return Status == Built; } }

        /// <summary>The leg goes back to a draft with no chosen route (something it depended on was moved).</summary>
        public void Reset()
        {
            Status = Draft;
            Route = "";
            Program = "";
        }
    }

    /// <summary>
    /// A plan as a chain of nodes joined by legs, with no game types so it can be unit-tested. <see cref="Legs"/>[i] joins <see cref="Nodes"/>[i] and
    /// <see cref="Nodes"/>[i + 1]: chains only for now (branches and junctions come later). A built leg is a record of what was dug, so the edits that would
    /// change it (moving or deleting its ends, adding vias, changing its mode) are refused. A plan of one node and no legs is a Site on its own.
    /// </summary>
    internal sealed class PlanChain
    {
        public readonly List<ChainNode> Nodes = new List<ChainNode>();
        public readonly List<ChainLeg> Legs = new List<ChainLeg>();
        private int nextNodeId = 1;

        public int NextNodeId { get { return nextNodeId; } set { nextNodeId = value; } }

        public bool HasEnd { get { return Legs.Count > 0; } }
        public ChainNode First { get { return Nodes.Count > 0 ? Nodes[0] : null; } }
        public ChainNode Last { get { return Nodes.Count > 0 ? Nodes[Nodes.Count - 1] : null; } }

        /// <summary>The chain an old two-point plan becomes: its START, and when it has an END a leg to it carrying the plan's mode, width, status and route.</summary>
        public static PlanChain FromTwoPoints(ChainPoint start, bool hasEnd, ChainPoint end, string mode, float width, string status, string route, string program)
        {
            var chain = new PlanChain();
            chain.AddNode(start);
            if (hasEnd)
            {
                chain.AddNode(end, mode, width);
                var leg = chain.Legs[0];
                leg.Status = status == "built" || status == "bored" ? ChainLeg.Built : status == ChainLeg.Chosen ? ChainLeg.Chosen : ChainLeg.Draft;
                leg.Route = route ?? "";
                leg.Program = program ?? "";
            }

            return chain;
        }

        public ChainNode NodeById(int id)
        {
            return Nodes.Find(n => n.Id == id);
        }

        public int NodeIndex(int id)
        {
            return Nodes.FindIndex(n => n.Id == id);
        }

        /// <summary>Adds a node at the end of the chain. With a node already there, a leg joins them (the mode and width given, or those of the last leg).</summary>
        public ChainNode AddNode(ChainPoint at, string mode = null, float width = -1f)
        {
            var node = new ChainNode { Id = nextNodeId++, At = at };
            if (Nodes.Count > 0)
            {
                var prev = Legs.Count > 0 ? Legs[Legs.Count - 1] : null;
                var leg = new ChainLeg { From = Last.Id, To = node.Id };
                leg.Mode = mode ?? (prev != null ? prev.Mode : ChainLeg.Tunnel);
                leg.Width = width >= 0f ? width : (prev != null && prev.Mode == leg.Mode ? prev.Width : 0f);
                Legs.Add(leg);
            }

            Nodes.Add(node);
            return node;
        }

        /// <summary>The points a leg's route goes through, in order: its From node, its vias, its To node.</summary>
        public List<ChainPoint> Anchors(int legIndex)
        {
            var leg = Legs[legIndex];
            var list = new List<ChainPoint> { NodeById(leg.From).At };
            list.AddRange(leg.Vias);
            list.Add(NodeById(leg.To).At);
            return list;
        }

        /// <summary>Metres along the straight lines between a leg's anchors (the flat distance; the real route is longer).</summary>
        public double LegLength(int legIndex)
        {
            var a = Anchors(legIndex);
            double sum = 0;
            for (var i = 1; i < a.Count; i++)
            {
                sum += a[i - 1].FlatDistanceTo(a[i]);
            }

            return sum;
        }

        public double Length
        {
            get
            {
                double sum = 0;
                for (var i = 0; i < Legs.Count; i++)
                {
                    sum += LegLength(i);
                }

                return sum;
            }
        }

        /// <summary>The plan's status from its legs: built when all are, building when some are, chosen when every leg has a route picked, else draft. A plan with no legs is a draft.</summary>
        public string Status
        {
            get
            {
                if (Legs.Count == 0)
                {
                    return ChainLeg.Draft;
                }

                int built = 0, chosen = 0;
                foreach (var l in Legs)
                {
                    if (l.Status == ChainLeg.Built)
                    {
                        built++;
                    }
                    else if (l.Status == ChainLeg.Chosen)
                    {
                        chosen++;
                    }
                }

                if (built == Legs.Count)
                {
                    return ChainLeg.Built;
                }

                if (built > 0)
                {
                    return "building";
                }

                return chosen == Legs.Count ? ChainLeg.Chosen : ChainLeg.Draft;
            }
        }

        /// <summary>The first leg that is not built (the one to work on next), or -1.</summary>
        public int NextOpenLeg()
        {
            return Legs.FindIndex(l => !l.IsBuilt);
        }

        private bool TouchesBuilt(int nodeIndex)
        {
            return (nodeIndex > 0 && Legs[nodeIndex - 1].IsBuilt) || (nodeIndex < Legs.Count && Legs[nodeIndex].IsBuilt);
        }

        /// <summary>Moves a node. Refused (false) when a built leg ends there. The legs at it go back to drafts with no route, since the route no longer joins the same points.</summary>
        public bool MoveNode(int id, ChainPoint to)
        {
            var i = NodeIndex(id);
            if (i < 0 || TouchesBuilt(i))
            {
                return false;
            }

            Nodes[i].At = to;
            if (i > 0)
            {
                Legs[i - 1].Reset();
            }

            if (i < Legs.Count)
            {
                Legs[i].Reset();
            }

            return true;
        }

        /// <summary>Drops a via on a leg, at a place in its order (0 is the first, after the From node). Refused when the leg is built or the place is out of range.</summary>
        public bool InsertVia(int legIndex, int at, ChainPoint where)
        {
            if (legIndex < 0 || legIndex >= Legs.Count || Legs[legIndex].IsBuilt || at < 0 || at > Legs[legIndex].Vias.Count)
            {
                return false;
            }

            Legs[legIndex].Vias.Insert(at, where);
            Legs[legIndex].Reset();
            return true;
        }

        /// <summary>
        /// Where a new via should go in a leg's order when it is dropped at a point: between the two consecutive anchors whose segment passes nearest to it.
        /// </summary>
        public int ViaPlace(int legIndex, ChainPoint p)
        {
            var a = Anchors(legIndex);
            var best = 0;
            var bestD = double.MaxValue;
            for (var i = 1; i < a.Count; i++)
            {
                var d = DistanceToSegment(p, a[i - 1], a[i]);
                if (d < bestD)
                {
                    bestD = d;
                    best = i - 1;
                }
            }

            return best;
        }

        public bool MoveVia(int legIndex, int index, ChainPoint to)
        {
            if (legIndex < 0 || legIndex >= Legs.Count || Legs[legIndex].IsBuilt || index < 0 || index >= Legs[legIndex].Vias.Count)
            {
                return false;
            }

            Legs[legIndex].Vias[index] = to;
            Legs[legIndex].Reset();
            return true;
        }

        public bool DeleteVia(int legIndex, int index)
        {
            if (legIndex < 0 || legIndex >= Legs.Count || Legs[legIndex].IsBuilt || index < 0 || index >= Legs[legIndex].Vias.Count)
            {
                return false;
            }

            Legs[legIndex].Vias.RemoveAt(index);
            Legs[legIndex].Reset();
            return true;
        }

        /// <summary>
        /// Deletes a node. An end node takes its one leg with it; a middle node joins its two legs into one (the first leg's mode and width, the vias of both in order).
        /// Refused when a built leg ends at the node.
        /// </summary>
        public bool DeleteNode(int id)
        {
            var i = NodeIndex(id);
            if (i < 0 || TouchesBuilt(i))
            {
                return false;
            }

            if (Nodes.Count == 1)
            {
                Nodes.RemoveAt(0);
                return true;
            }

            if (i == 0)
            {
                Legs.RemoveAt(0);
            }
            else if (i == Nodes.Count - 1)
            {
                Legs.RemoveAt(Legs.Count - 1);
            }
            else
            {
                var a = Legs[i - 1];
                var b = Legs[i];
                a.To = b.To;
                a.Vias.AddRange(b.Vias);
                a.Reset();
                Legs.RemoveAt(i);
            }

            Nodes.RemoveAt(i);
            return true;
        }

        /// <summary>One part of a leg that is being cut into several: the mode and width it gets, where it ends, and its vias.</summary>
        public sealed class LegSpec
        {
            public string Mode = ChainLeg.Road;
            public float Width;
            public ChainPoint To;
            public readonly List<ChainPoint> Vias = new List<ChainPoint>();
        }

        /// <summary>
        /// Cuts one leg into the parts given, in order: a node is made where each part but the last ends (the last ends at the leg's own end node). The legs after it keep their places.
        /// Refused when the leg is built or no parts are given.
        /// </summary>
        public bool ReplaceLeg(int legIndex, IList<LegSpec> parts)
        {
            if (legIndex < 0 || legIndex >= Legs.Count || Legs[legIndex].IsBuilt || parts == null || parts.Count == 0)
            {
                return false;
            }

            var old = Legs[legIndex];
            var legs = new List<ChainLeg>();
            var nodes = new List<ChainNode>();
            var from = old.From;
            for (var i = 0; i < parts.Count; i++)
            {
                int to;
                if (i == parts.Count - 1)
                {
                    to = old.To;
                }
                else
                {
                    var node = new ChainNode { Id = nextNodeId++, At = parts[i].To };
                    nodes.Add(node);
                    to = node.Id;
                }

                var leg = new ChainLeg { From = from, To = to, Mode = parts[i].Mode, Width = parts[i].Width, Build = old.Build };
                leg.Vias.AddRange(parts[i].Vias);
                legs.Add(leg);
                from = to;
            }

            Legs.RemoveAt(legIndex);
            Legs.InsertRange(legIndex, legs);
            Nodes.InsertRange(legIndex + 1, nodes);
            return true;
        }

        /// <summary>The shortest stretch a hand-marked section, or what is left over either side of it, may be: a leftover shorter than this is absorbed into the section.</summary>
        public const double MinSection = 16;

        /// <summary>The distance along a leg's anchor line of the point on it nearest to (x, z), and that point.</summary>
        private double Project(IList<ChainPoint> anchors, double x, double z, out double px, out double pz)
        {
            double best = double.MaxValue, bestArc = 0, run = 0;
            px = anchors[0].X;
            pz = anchors[0].Z;
            for (var i = 1; i < anchors.Count; i++)
            {
                double ax = anchors[i - 1].X, az = anchors[i - 1].Z, bx = anchors[i].X - ax, bz = anchors[i].Z - az;
                var len2 = bx * bx + bz * bz;
                var t = len2 > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * bx + (z - az) * bz) / len2)) : 0;
                var cx = ax + bx * t;
                var cz = az + bz * t;
                var d = (x - cx) * (x - cx) + (z - cz) * (z - cz);
                var seg = Math.Sqrt(len2);
                if (d < best)
                {
                    best = d;
                    bestArc = run + seg * t;
                    px = cx;
                    pz = cz;
                }

                run += seg;
            }

            return bestArc;
        }

        /// <summary>
        /// Marks a stretch of a leg, between the points on it nearest to a and b, as another mode (a tunnel through a road, or a road along a tunnel): the leg is cut into up to three
        /// parts with a node at each end of the stretch, the outer parts keeping the leg's own mode and width. A leftover shorter than <see cref="MinSection"/> is absorbed. Returns the index
        /// of the marked part, or -1 with the reason. yAt gives the ground height for a new node (null: interpolated along the leg).
        /// </summary>
        public int MarkSection(int legIndex, ChainPoint a, ChainPoint b, string mode, float width, Func<int, int, int> yAt, out string why)
        {
            why = null;
            if (legIndex < 0 || legIndex >= Legs.Count)
            {
                why = "No such leg.";
                return -1;
            }

            var leg = Legs[legIndex];
            if (leg.IsBuilt)
            {
                why = "That leg is built.";
                return -1;
            }

            var anchors = Anchors(legIndex);
            var arcs = new double[anchors.Count];
            for (var i = 1; i < anchors.Count; i++)
            {
                arcs[i] = arcs[i - 1] + anchors[i - 1].FlatDistanceTo(anchors[i]);
            }

            var total = arcs[anchors.Count - 1];
            double ax, az, bx, bz;
            var sa = Project(anchors, a.X, a.Z, out ax, out az);
            var sb = Project(anchors, b.X, b.Z, out bx, out bz);
            if (sa > sb)
            {
                var s = sa; sa = sb; sb = s;
                var tx = ax; ax = bx; bx = tx;
                var tz = az; az = bz; bz = tz;
            }

            if (sb - sa < MinSection)
            {
                why = "The marked stretch is too short (under " + (int)MinSection + " m).";
                return -1;
            }

            var lead = sa >= MinSection;
            var tail = total - sb >= MinSection;
            var cuts = new List<double>();
            var points = new List<ChainPoint>();
            if (lead)
            {
                cuts.Add(sa);
                points.Add(Node((int)Math.Round(ax), (int)Math.Round(az), anchors, arcs, sa, yAt));
            }

            if (tail)
            {
                cuts.Add(sb);
                points.Add(Node((int)Math.Round(bx), (int)Math.Round(bz), anchors, arcs, sb, yAt));
            }

            var parts = new List<LegSpec>();
            var lo = 0.0;
            var markedIndex = -1;
            for (var i = 0; i <= cuts.Count; i++)
            {
                var hi = i < cuts.Count ? cuts[i] : total;
                var marked = (lead && i == 1) || (!lead && i == 0);
                var spec = new LegSpec { Mode = marked ? mode : leg.Mode, Width = marked ? width : leg.Width };
                for (var k = 1; k < anchors.Count - 1; k++)
                {
                    if (arcs[k] > lo && arcs[k] <= hi)
                    {
                        spec.Vias.Add(anchors[k]);
                    }
                }

                if (i < cuts.Count)
                {
                    spec.To = points[i];
                }

                if (marked)
                {
                    markedIndex = i;
                }

                parts.Add(spec);
                lo = hi;
            }

            if (!ReplaceLeg(legIndex, parts))
            {
                why = "That leg is built.";
                return -1;
            }

            return legIndex + markedIndex;
        }

        private static ChainPoint Node(int x, int z, IList<ChainPoint> anchors, double[] arcs, double arc, Func<int, int, int> yAt)
        {
            if (yAt != null)
            {
                return new ChainPoint(x, yAt(x, z), z);
            }

            for (var i = 1; i < anchors.Count; i++)
            {
                if (arc <= arcs[i] + 1e-9)
                {
                    var span = arcs[i] - arcs[i - 1];
                    var f = span > 0 ? (arc - arcs[i - 1]) / span : 0;
                    return new ChainPoint(x, (int)Math.Round(anchors[i - 1].Y + (anchors[i].Y - anchors[i - 1].Y) * f), z);
                }
            }

            return new ChainPoint(x, anchors[anchors.Count - 1].Y, z);
        }

        /// <summary>Switches a leg's mode (and width) while it is a draft or has only a route chosen; the route goes, since another mode finds another route. Refused when built.</summary>
        public bool SetMode(int legIndex, string mode, float width)
        {
            if (legIndex < 0 || legIndex >= Legs.Count || Legs[legIndex].IsBuilt)
            {
                return false;
            }

            Legs[legIndex].Mode = mode;
            Legs[legIndex].Width = width;
            Legs[legIndex].Reset();
            return true;
        }

        /// <summary>The chain's problems: legs that do not join the nodes next to them, repeated node ids, a leg count other than one fewer than the nodes. Empty when it is sound.</summary>
        public string Check()
        {
            if (Nodes.Count == 0)
            {
                return Legs.Count == 0 ? "" : "legs with no nodes";
            }

            if (Legs.Count != Nodes.Count - 1)
            {
                return "expected " + (Nodes.Count - 1) + " legs for " + Nodes.Count + " nodes, found " + Legs.Count;
            }

            var seen = new HashSet<int>();
            foreach (var n in Nodes)
            {
                if (!seen.Add(n.Id))
                {
                    return "node id " + n.Id + " is used twice";
                }
            }

            for (var i = 0; i < Legs.Count; i++)
            {
                if (Legs[i].From != Nodes[i].Id || Legs[i].To != Nodes[i + 1].Id)
                {
                    return "leg " + i + " does not join nodes " + i + " and " + (i + 1);
                }
            }

            return "";
        }

        // ---- the save file: one PN line per node, one PL line per leg and one PC line for the id counter, tab separated, after the plan's own P line ----

        private static string Esc(string s)
        {
            return (s ?? "").Replace("\t", " ").Replace("\r", "").Replace("\n", "\\n");
        }

        private static string Unesc(string s)
        {
            return s.Replace("\\n", "\n");
        }

        private static string Num(float v)
        {
            return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The save lines of this chain (no line breaks), each tagged with the plan's id.</summary>
        /// <summary>"x,y,z;x,y,z" for the corners of an area, empty for none.</summary>
        private static string EncodeOutline(List<ChainPoint> outline)
        {
            var parts = new List<string>();
            foreach (var p in outline)
            {
                parts.Add(p.X + "," + p.Y + "," + p.Z);
            }

            return string.Join(";", parts.ToArray());
        }

        private static void DecodeOutline(string text, List<ChainPoint> into)
        {
            foreach (var v in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var xyz = v.Split(',');
                into.Add(new ChainPoint(int.Parse(xyz[0]), int.Parse(xyz[1]), int.Parse(xyz[2])));
            }
        }

        public List<string> ToLines(string planId)
        {
            var lines = new List<string> { "PC\t" + planId + "\t" + nextNodeId };
            foreach (var n in Nodes)
            {
                lines.Add("PN\t" + planId + "\t" + n.Id + "\t" + n.At.X + "\t" + n.At.Y + "\t" + n.At.Z + "\t" + n.Kind + "\t" + Esc(n.Name) + "\t" + n.Radius + "\t" + Esc(n.Purpose) + "\t" + EncodeOutline(n.Outline));
            }

            foreach (var l in Legs)
            {
                var vias = new List<string>();
                foreach (var v in l.Vias)
                {
                    vias.Add(v.X + "," + v.Y + "," + v.Z + (v.Pinned ? ",p" : ""));
                }

                lines.Add("PL\t" + planId + "\t" + l.From + "\t" + l.To + "\t" + l.Mode + "\t" + Num(l.Width) + "\t" + l.Status + "\t" + Esc(l.Route) + "\t" + Esc(l.Program) + "\t" + string.Join(";", vias.ToArray()) + "\t" + Esc(l.Build));
            }

            return lines;
        }

        /// <summary>
        /// Reads a chain back from the fields of its saved lines (PC, PN and PL, split on tabs, for one plan). Null when there are no nodes or what was read
        /// is not a sound chain, so the caller keeps what the plan's own P line made.
        /// </summary>
        public static PlanChain FromLines(IEnumerable<string[]> lines)
        {
            var chain = new PlanChain();
            var next = 0;
            try
            {
                foreach (var f in lines)
                {
                    if (f[0] == "PC" && f.Length >= 3)
                    {
                        next = int.Parse(f[2]);
                    }
                    else if (f[0] == "PN" && f.Length >= 8)
                    {
                        var node = new ChainNode { Id = int.Parse(f[2]), At = new ChainPoint(int.Parse(f[3]), int.Parse(f[4]), int.Parse(f[5])), Kind = f[6], Name = Unesc(f[7]), Radius = f.Length >= 10 ? int.Parse(f[8]) : 0, Purpose = f.Length >= 10 ? Unesc(f[9]) : "" };
                        if (f.Length >= 11)
                        {
                            DecodeOutline(f[10], node.Outline);
                        }

                        chain.Nodes.Add(node);
                    }
                    else if (f[0] == "PL" && f.Length >= 10)
                    {
                        var leg = new ChainLeg
                        {
                            From = int.Parse(f[2]), To = int.Parse(f[3]), Mode = f[4], Width = float.Parse(f[5], System.Globalization.CultureInfo.InvariantCulture),
                            Status = f[6], Route = Unesc(f[7]), Program = Unesc(f[8]), Build = f.Length > 10 ? Unesc(f[10]) : ""
                        };
                        foreach (var v in f[9].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var xyz = v.Split(',');
                            var via = new ChainPoint(int.Parse(xyz[0]), int.Parse(xyz[1]), int.Parse(xyz[2]));
                            via.Pinned = xyz.Length > 3 && xyz[3] == "p";
                            leg.Vias.Add(via);
                        }

                        chain.Legs.Add(leg);
                    }
                }
            }
            catch (FormatException)
            {
                return null;
            }
            catch (IndexOutOfRangeException)
            {
                return null;
            }

            if (chain.Nodes.Count == 0 || chain.Check() != "")
            {
                return null;
            }

            var top = 0;
            foreach (var n in chain.Nodes)
            {
                top = Math.Max(top, n.Id);
            }

            chain.nextNodeId = Math.Max(next, top + 1);
            return chain;
        }

        private static double DistanceToSegment(ChainPoint p, ChainPoint a, ChainPoint b)
        {
            double abx = b.X - a.X, abz = b.Z - a.Z;
            double apx = p.X - a.X, apz = p.Z - a.Z;
            var len2 = abx * abx + abz * abz;
            var t = len2 <= 0 ? 0 : Math.Max(0, Math.Min(1, (apx * abx + apz * abz) / len2));
            double cx = a.X + t * abx - p.X, cz = a.Z + t * abz - p.Z;
            return Math.Sqrt(cx * cx + cz * cz);
        }
    }
}

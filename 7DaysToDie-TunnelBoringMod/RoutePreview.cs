using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The dry run: the route the carrier's queued program would bore from where it stands, walked offline with the same <see cref="PathWalker"/>
    /// the real job uses and kept as a list of cells. The map draws it as a ghost on the plan, and the profile shows it as the route "PREVIEW".
    /// It follows the queue on the laptop, and goes when the program starts or the queue is emptied. Host and single player only.
    /// </summary>
    public static class RoutePreview
    {
        public const string Id = "PREVIEW";
        private const int Limit = 3000;
        private const int MinY = 3; // the real job stays above the bedrock layer

        /// <summary>The end of one program segment: a task node, drawn as a square on the map and the profile.</summary>
        public sealed class Node
        {
            public int Index;      // index into Cells of the last cell of the segment (the chainage is Index + 1)
            public string Text;    // the segment as program text, e.g. D1:6x60
            public Vector3i Cell;
        }

        /// <summary>One of the proposals worked out together for a plan: its program and the cells and nodes it walks.</summary>
        public sealed class Alt
        {
            public string Name, Program, Summary;
            public Vector3i Start;
            public readonly List<Vector3i> Cells = new List<Vector3i>();
            public readonly List<Node> Nodes = new List<Node>();
        }

        public static readonly List<Alt> Alts = new List<Alt>();
        public static int Active; // the proposal that is the ghost (the others are drawn fainter)

        public static string ActiveName { get { return Proposal && Active < Alts.Count ? Alts[Active].Name : ""; } }

        /// <summary>Each proposal has its own colour on the plan and the side view.</summary>
        public static Color32 ColorOf(string name)
        {
            switch (name)
            {
                case "Fastest": return MapShared.RouteTone(0, new Color32(255, 150, 40, 255));
                case "Safest": return MapShared.RouteTone(1, new Color32(110, 220, 110, 255));
                case "Level": return MapShared.RouteTone(2, new Color32(190, 140, 255, 255));
                case "Richest": return MapShared.RouteTone(3, new Color32(255, 220, 60, 255));
                default: return MapShared.RouteTone(4, new Color32(120, 230, 255, 255));
            }
        }

        public static void BeginProposals()
        {
            Alts.Clear();
            Active = 0;
        }

        /// <summary>Keep the route just walked (by <see cref="SetProposal"/>) as one of the proposals.</summary>
        public static void KeepProposal(string name, string program, string summary)
        {
            var alt = new Alt { Name = name, Program = program, Summary = summary, Start = Start };
            alt.Cells.AddRange(Cells);
            alt.Nodes.AddRange(Nodes);
            Alts.Add(alt);
        }

        /// <summary>Make one of the proposals the ghost.</summary>
        public static void Select(int index)
        {
            if (index < 0 || index >= Alts.Count)
            {
                return;
            }

            var alt = Alts[index];
            Cells.Clear();
            Cells.AddRange(alt.Cells);
            Nodes.Clear();
            Nodes.AddRange(alt.Nodes);
            Start = alt.Start;
            Active = index;
            Proposal = true;
            Version++;
        }

        public static readonly List<Vector3i> Cells = new List<Vector3i>();
        public static readonly List<Node> Nodes = new List<Node>();
        public static Vector3i Start;
        public static int Version;
        public static bool Capped;
        public static int CarrierId;
        public static int Height = 3; // tunnel height of the carrier the dry run is for
        public static bool Proposal;  // the walk is a proposal for a plan (from the plan's START), not the carrier's queue

        public static bool Has { get { return Cells.Count > 0; } }

        public static void Clear()
        {
            Proposal = false;
            Alts.Clear();
            if (Cells.Count > 0)
            {
                Cells.Clear();
                Nodes.Clear();
                Version++;
            }
        }

        private static int queueCarrier;
        private static string queueText = "";
        private static Vector3i walkedFrom;

        /// <summary>The queue on a carrier's window changed: keep it, and walk it.</summary>
        public static void Set(int carrierId, string programText)
        {
            Proposal = false;
            queueCarrier = carrierId;
            queueText = programText ?? "";
            Compute(carrierId, programText);
        }

        /// <summary>Once a second while the map shows: the carrier has moved or its program has ended since the queue was last walked, so walk it again from where it stands (and drop it while a program is on the carrier).</summary>
        public static void Refresh()
        {
            if (Proposal || queueCarrier == 0 || queueText.Length == 0 || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            var world = GameManager.Instance.World;
            var vehicle = world != null ? world.GetEntity(queueCarrier) as EntityVehicle : null;
            if (vehicle == null || BoringJobs.CarrierHasJob(queueCarrier))
            {
                Clear();
                return;
            }

            var p = vehicle.position;
            var at = new Vector3i(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y + 0.2f), Mathf.FloorToInt(p.z));
            if (!Has || !at.Equals(walkedFrom))
            {
                Compute(queueCarrier, queueText);
            }
        }

        /// <summary>The segment just walked ends at the last cell: note a node there.</summary>
        private static void EndNode(Segment seg)
        {
            if (seg == null || Cells.Count == 0)
            {
                return;
            }

            var one = new BoreProgram();
            one.Segments.Add(seg);
            Nodes.Add(new Node { Index = Cells.Count - 1, Text = one.ToString(), Cell = Cells[Cells.Count - 1] });
        }

        /// <summary>Walk a program from where the carrier is, facing as it faces (to the nearest eighth of the compass).</summary>
        private static void Compute(int carrierId, string programText)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer || string.IsNullOrEmpty(programText) || carrierId == 0)
            {
                Clear();
                return;
            }

            var world = GameManager.Instance.World;
            var vehicle = world != null ? world.GetEntity(carrierId) as EntityVehicle : null;
            BoreProgram program;
            string error;
            if (BoringJobs.CarrierHasJob(carrierId))
            {
                Clear();
                return;
            }

            if (vehicle == null || !BoreProgram.TryParse(programText, out program, out error) || !program.HasEnabled)
            {
                Clear();
                return;
            }

            var p = vehicle.position;
            var pos = new Vector3i(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y + 0.2f), Mathf.FloorToInt(p.z));
            var fwd = vehicle.PhysicsTransform != null ? vehicle.PhysicsTransform.forward : vehicle.transform.forward;
            var yaw = (((Mathf.RoundToInt(Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg / 45f) % 8) + 8) % 8) * 45.0;
            // the tunnel height of this carrier (3 or 4), for the rock left over the roof
            var settings = MachineSettings.ForCarrier(carrierId);
            Walk(program, pos, yaw, carrierId, BoreProfile.ForSize(settings[0]).Height, false);
        }

        /// <summary>A proposal for a plan: the program walked from the plan's START and shown as the ghost, in place of the carrier's queue.</summary>
        public static bool SetProposal(Vector3i start, string programText, int height)
        {
            BoreProgram program;
            string error;
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer || !BoreProgram.TryParse(programText, out program, out error))
            {
                return false;
            }

            Walk(program, start, 0.0, 0, height, true);
            return true;
        }

        /// <summary>The route assigned to a plan, shown on its own: the one ghost, with no other proposals to step to.</summary>
        public static bool ShowAssigned(Vector3i start, string programText, int height)
        {
            if (!SetProposal(start, programText, height))
            {
                return false;
            }

            Alts.Clear();
            Active = 0;
            return true;
        }

        private static void Walk(BoreProgram program, Vector3i pos, double yaw, int carrierId, int height, bool proposal)
        {
            var world = GameManager.Instance.World;
            var walker = new PathWalker(program, new Cell(pos.x, pos.y, pos.z), yaw);
            Cells.Clear();
            Nodes.Clear();
            CarrierId = carrierId;
            Start = pos;
            walkedFrom = pos;
            Capped = false;
            if (!proposal)
            {
                Alts.Clear();
            }

            Proposal = proposal;
            Height = height;
            var prev = pos;
            Segment current = null;
            Cell cell;
            while (walker.TryNext(out cell))
            {
                if (Cells.Count >= Limit)
                {
                    Capped = true;
                    break;
                }

                // the same endings the real job has: a slope stops at bedrock, at the surface (a layer of rock left over the roof) or where it would come out
                // into the open, and the program goes on with the next segment at that level; anything else that comes out into the open stops the run
                var seg = walker.StepSegment;
                var slope = seg != null && seg.Kind == SegmentKind.Slope;
                var ground = Survey.GroundHeight(world, cell.X + 0.5f, cell.Z + 0.5f);
                var breach = slope && seg.Breach;
                var ends = (!breach && cell.Y > prev.y && ground < cell.Y + Height + 1) || (breach && cell.Y > prev.y && ground < cell.Y) || ground < cell.Y - 2 || cell.Y < MinY;
                if (ends)
                {
                    if (slope)
                    {
                        walker.EndSlopeAt(new Cell(prev.x, prev.y, prev.z));
                        continue;
                    }

                    break;
                }

                if (seg != current)
                {
                    EndNode(current);
                    current = seg;
                }

                var here = new Vector3i(cell.X, cell.Y, cell.Z);
                Cells.Add(here);
                prev = here;
            }

            EndNode(current);

            Version++;
        }
    }
}

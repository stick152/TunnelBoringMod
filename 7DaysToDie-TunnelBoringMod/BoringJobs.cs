using System.Linq;
using FieldbookCore;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>Cross-section of the bore, stamped around the console (which sits on the tunnel floor, centred).</summary>
    public sealed class BoreProfile
    {
        public static readonly BoreProfile Bore3 = new BoreProfile(1, 3);

        // Selectable tunnel sizes: 3x3, 3x4, 5x3, 5x4 (width x height), 7 round, 11 round, then 5x5, 7x6, 7x7, 11x6, 11x7. Odd widths keep a centre column.
        // Saved settings, presets and jobs hold the index, so new sizes go at the end.
        // The round ones are 7 and 11 wide and 6 high above their floor blocks (RoundBore): 7x6 and 11x6 match their openings.
        private static readonly BoreProfile[] Sizes = { Bore3, new BoreProfile(1, 4), new BoreProfile(2, 3), new BoreProfile(2, 4), new BoreProfile(RoundBore.Width / 2, RoundBore.Rows - 1, true), new BoreProfile(RoundBore.WideWidth / 2, RoundBore.Rows - 1, true), new BoreProfile(2, 5), new BoreProfile(3, 6), new BoreProfile(3, 7), new BoreProfile(5, 6), new BoreProfile(5, 7) };

        public static int LastSize => Sizes.Length - 1;

        // The order the drop-downs show: by width, then height, a square before the round of the same dimensions.
        private static readonly int[] Order = Enumerable.Range(0, Sizes.Length).OrderBy(i => Sizes[i].HalfWidth).ThenBy(i => Sizes[i].Height).ThenBy(i => Sizes[i].Round).ToArray();

        /// <summary>The size index shown at <paramref name="position"/> in a drop-down.</summary>
        public static int SizeAt(int position) => Order[Math.Max(0, Math.Min(position, Order.Length - 1))];

        /// <summary>Where a size index sits in the drop-downs.</summary>
        public static int PositionOf(int size) => Array.IndexOf(Order, Math.Max(0, Math.Min(size, LastSize)));

        /// <summary>The size index of the round bore <paramref name="width"/> blocks wide.</summary>
        public static int RoundSize(int width) => Array.FindIndex(Sizes, p => p.Round && p.HalfWidth == width / 2);

        public static BoreProfile ForSize(int size)
        {
            return Sizes[Math.Max(0, Math.Min(size, Sizes.Length - 1))];
        }

        public static string SizeName(int size)
        {
            var p = ForSize(size);
            if (p.Round)
            {
                return (p.HalfWidth * 2 + 1) + " round";
            }

            return (p.HalfWidth * 2 + 1) + " x " + p.Height;
        }

        public readonly int HalfWidth;
        public readonly int Height;

        public readonly bool Round; // lined as it is dug, straight and level only

        public BoreProfile(int halfWidth, int height, bool round = false)
        {
            Round = round;
            HalfWidth = halfWidth;
            Height = height;
        }

        /// <summary>Is the cell inside the stamp placed with its floor-centre at <paramref name="center"/>?</summary>
        public bool Contains(Vector3i cell, Vector3i center)
        {
            return Math.Abs(cell.x - center.x) <= HalfWidth
                   && Math.Abs(cell.z - center.z) <= HalfWidth
                   && cell.y >= center.y
                   && cell.y < center.y + Height;
        }
    }

    /// <summary>A timber frame or torch to place behind the machine once it has moved on (queued when the cell was bored).</summary>
    public struct SupplyOrder
    {
        public Vector3i Cell;
        public bool AlongX;      // the tunnel runs mostly along X here, so the frame spans Z
        public bool Torch;
        public bool Lining;      // line the tunnel walls around this cell
        public bool Bevel;       // this lining order is in a long flat straight stretch: bevel the long edges too
        public bool Diag;        // a torch on a diagonal run: Step is the diagonal heading
        public bool RampCeiling; // the ramp is for the ceiling (a thickening of the top layer, pieces upside down)
        public bool FloorRamp;   // a rail-grade floor ramp (RampRun pieces of ramp6m0k / ramp8m0k): Cell is the first column of the new level, Step the heading
        public int RampRun;
        public bool RampAscend;
        public bool NoSmooth;    // a lining order on a rail-grade slope: the floor ramps replace the 45 degree staircase smoothing
        public int ReleaseStep;  // place it when the job has bored this many cells
        public Vector3i Step;    // one cell along the tunnel (torches slide along it when the spot is taken by a frame)
        public int Tries;
    }

    public enum JobState { Running, Paused, Done, Blocked, Aborted, Stopped }

    public sealed class BoreJob
    {
        public int Id;
        public int OwnerEntityId;
        public Vector3i ConsolePos;
        public BoreProgram Program;
        public PathWalker Walker;
        public BoreProfile Profile = BoreProfile.Bore3;
        public JobState State = JobState.Running;
        public string Reason = "";
        public int Steps;
        public int SupportBlocks;
        public bool PendingManhole;
        public bool PendingDown;
        public int ManholeFace = -1; // 0 N(+Z), 1 E(+X), 2 S(-Z), 3 W(-X): where the shaft's back wall (and ladder) is
        public bool Round;                     // shaft jobs: built as a round shaft (RoundShaft)
        public bool RefitRound;                // and the shaft being refitted is one
        public string RoundLadder = StandoffLadder.StepsName; // the ladder block chosen for a round shaft
        public int LadderL;                    // the ladder's column in the shaft: 0 the middle of its wall, 1 the corner (when an exit of a level is on the ladder's wall)
        public int ShaftLo = int.MaxValue;     // lowest / highest layer the open shaft reaches (for the final lining pass)
        public int ShaftHi = int.MinValue;
        public int LastYStep = -100;            // the job step at which the path last changed level (up or down)
        public int LastRiseStep = -100;         // the job step at which the path last climbed
        public int AirFloorSteps;              // consecutive steps with nothing but air under the centre of the new position
        public int CarrierId;                  // 0 = driven by a console block; else the entity id of the TBM carrier vehicle that is the machine
        public int MachineEntityId;            // a deployable digger (EntityShaftDigger) that is the machine: it stays put, the job position (ConsolePos) is the drill head
        public int CacheY = int.MinValue;      // an entity job with a buried cache: the layer the drill head has to reach (int.MinValue = none)
        public bool Refit;                     // an entity job on a shaft that was already dug: layers that are open already are walked past quickly, nothing is paid for them but the pipe
        public int RefitFace = -1;             // the existing shaft's ladder wall, read by the scan (-1: not a refit)
        public int RefitLadderL;               // and the ladder's column on it
        public int PipeUsed;                   // an entity job: lengths of drill pipe taken from the rig's storage so far (given back when the job ends)
        public bool Perfect;                   // an entity job placed within the tolerance of a marker's centre: it digs faster
        public Vector3i StartPos;              // an entity job: the first cell of its shaft (where the drill head started)
        public Vector3i HomePos;               // where that digger stands (its cell); the job is found by this, since ConsolePos moves
        public Vector3i Anchor { get { return MachineEntityId != 0 ? HomePos : ConsolePos; } }
        public int MissingTicks;
        public int SupportEvery;               // carrier jobs: set a timber frame every N metres (0 = off), wood taken from the carrier's storage
        public int Nudged;                     // cells the tunnel was bored on past a manhole segment to get clear of a bend
        public int Size;                       // tunnel size index (BoreProfile.ForSize)
        public bool Bevel;                     // also bevel the long edges of a straight tunnel (floor-wall, wall-ceiling)
        public readonly List<KeyValuePair<BlockValue, Vector3i>> PortalDrops = new List<KeyValuePair<BlockValue, Vector3i>>(); // debris cleared at a tunnel mouth, to be harvested into storage
        public readonly Dictionary<Vector3i, int> CutGround = new Dictionary<Vector3i, int>(); // (x, 0, z) -> the ground height of a column before an open cut took the rock off it
        public readonly HashSet<Vector3i> CutCols = new HashSet<Vector3i>(); // (x, 0, z) columns an open cut took the rock off
        public Segment CutSeg;   // the breaching slope the cut state below belongs to
        public int CutState;     // 0 not yet open, 1 open, 2 closed again (a dive that has gone deep)
        public readonly HashSet<Vector3i> Own = new HashSet<Vector3i>(); // cells this job placed a block in (its lining and ramps are not "a built structure ahead")
        public readonly HashSet<Vector3i> PortalSkipLogged = new HashSet<Vector3i>();
        public readonly HashSet<Vector3i> PortalCols = new HashSet<Vector3i>(); // (x, 0, z) columns of portal collar lining: no staircase smoothing in or next to them
        public int TunnelLining;               // 0 none, 1 cobblestone, 2 concrete: lines and smooths the tunnel behind the machine (carrier only)
        public int FrameMat;                   // frame material: 0 wood, 1 cobblestone, 2 concrete, 3 steel
        public int TorchEvery;                 // carrier jobs: hang a torch every N metres (0 = off)
        public int TorchCount;                 // torches placed so far (alternates the side)
        public int ShaftTorchEvery;            // shaft jobs: a torch every N metres between the chambers' own (0 = none)
        public Vector3i? LadderPaidFor;        // shaft jobs: the next cell whose ladders are already paid for (so a retry does not pay twice)
        public readonly Queue<string> LadderKinds = new Queue<string>(); // the ladder blocks paid for, placed in order
        public double DiagYaw;                 // the diagonal heading of the current run, and how many steps in a row went that way (torches only)
        public int DiagRun;
        public Vector3i StraightDir;           // the last step direction (cardinal), and how many steps in a row went that way: frames and torches only go on straight, axis-aligned runs
        public int StraightRun;
        public readonly List<KeyValuePair<Vector3i, Vector3i>> ShaftSpots = new List<KeyValuePair<Vector3i, Vector3i>>(); // shafts beside this tunnel: no frames or torches are placed in front of their doorways
        public bool FrameDue, TorchDue;        // a frame / torch is due but waits for a straight stretch
        public int HallFace = -1;              // shaft jobs: the direction from the shaft toward its hallway and the tunnel, the hallway length, the tunnel level, and the door
        public int HallLen;
        public int HallY;
        public int Door;                       // 0 none, 1 wood, 2 iron, 3 steel
        public int BaseLining;                 // the lining chosen in the window; a manhole segment may override it (Lining) for its own shaft
        public int Lining;                     // 0 none, 1 cobblestone, 2 concrete: the material the shaft lining is made of and paid with
        public string HatchName = "manholeHatch"; // the hatch block paid for (a wooden one when only wood was there)
        public bool HatchPaid;                 // shaft jobs: the hatch has been paid for
        public string WaitingFor = "";         // out of supplies: what the machine is waiting for (not persisted)
        public readonly List<SupplyOrder> SupplyQueue = new List<SupplyOrder>();
        public int ParentId;                   // shaft jobs: the tunnel job that spawned them (0 = a top-level job)
        public int WaitForId;                  // tunnel jobs: waiting for this shaft job to finish
        public bool UpCapping;                 // up shafts: the dig is done, the cap is being built in stages
        public int CapStage;                   // down shafts: cap built in stages (0 none, 1 footings, 2 edges, 3 lid)
        public int ShaftCapY = int.MinValue;   // layer of the lid, once the ground level is known
        public Vector3i? SupportPos; // manhole: the single support voxel under the machine
        public Vector3i? BridgePos;  // up shaft: a support voxel beside the machine, against the shaft wall, so the machine is held from the side too
        public float NextStep;
        public bool HasPrevStamp;
        public Cell? Pending;      // next path cell, fetched but not yet dug (waiting on chunks etc.)
    }

    /// <summary>
    /// Server-side boring jobs. A job walks a <see cref="BoreProgram"/> path one cell per step, digging the new
    /// part of the bore stamp (dropping vanilla Harvest drops) and moving the console into the opened cell.
    /// Jobs pause while no player is near, and stop with a reason when they hit bedrock, protection or water.
    /// In-memory only (persistence is Phase 2b).
    /// </summary>
    public static class BoringJobs
    {
        private const float StepInterval = 0.5f;

        /// <summary>Throttle per carrier in percent of full speed (100 = one step per StepInterval); set from the window while a program runs or before it starts.</summary>
        private static readonly Dictionary<int, int> CarrierSpeed = new Dictionary<int, int>();

        public static void SetSpeed(int carrierId, int percent)
        {
            CarrierSpeed[carrierId] = Math.Max(10, Math.Min(percent, 200));
        }

        /// <summary>The throttle of a carrier in percent (100 = full speed).</summary>
        public static int SpeedPercent(int carrierId)
        {
            int percent;
            return CarrierSpeed.TryGetValue(carrierId, out percent) ? percent : 100;
        }

        private static float StepSeconds(BoreJob job)
        {
            int percent;
            var root = RootOf(job);
            return StepInterval * 100f / ((CarrierSpeed.TryGetValue(root.CarrierId, out percent) ? percent : 100) + (root.Perfect ? RigBonus.SpeedPercent : 0));
        }
        private const int MinY = 3;                  // stay clear of the bedrock layer
        /// <summary>Jobs keep running with no player near (the "Carriers work while you are away" setting): each running job holds a chunk observer at its machine, which keeps the chunks round it loaded, and counts as near.</summary>
        public static bool KeepRunningAway = true;
        private const int AnchorView = 3;            // chunks either way of the machine kept loaded
        private static readonly Dictionary<int, ChunkManager.ChunkObserver> Anchors = new Dictionary<int, ChunkManager.ChunkObserver>();
        private const float PauseRange = 48f;        // a player must be this close to keep the machine running
        private const int MaxSteps = 4000;           // hard cap per job, for unlimited segments
        private const int NearestStopRange = 24;
        private const int MaxBridgeSteps = 0;        // floating support voxels collapse, so the machine never bridges open air: it stops at the edge

        private static readonly Dictionary<int, BoreJob> Jobs = new Dictionary<int, BoreJob>();

        /// <summary>Is a job on this carrier boring right now?</summary>
        public static bool CarrierRunning(int carrierId)
        {
            foreach (var j in Jobs.Values)
            {
                if (j.CarrierId == carrierId && j.ParentId == 0 && j.State == JobState.Running)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The program of the job on a carrier (running, stopped or blocked), as text; empty if it has none.</summary>
        public static string ProgramOf(int carrierId)
        {
            foreach (var j in Jobs.Values)
            {
                if (j.CarrierId == carrierId && j.ParentId == 0 && j.Program != null)
                {
                    return j.Program.ToString();
                }
            }

            return "";
        }

        /// <summary>Is any job boring right now? (The map redraws itself while one is.)</summary>
        public static bool AnyRunning
        {
            get
            {
                foreach (var j in Jobs.Values)
                {
                    if (j.State == JobState.Running)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>Server: the carriers that have a program on them, for the joined players.</summary>
        public static List<int> BusyCarriers()
        {
            var list = new List<int>();
            foreach (var j in Jobs.Values)
            {
                if (j.CarrierId != 0 && j.ParentId == 0 && !list.Contains(j.CarrierId))
                {
                    list.Add(j.CarrierId);
                }
            }

            list.Sort();
            return list;
        }

        /// <summary>Whether a carrier has a program on it, running or stopped (the dry run is not drawn then: the queue is the program already being bored).</summary>
        public static bool CarrierHasJob(int carrierId)
        {
            if (Tbm.Joined)
            {
                return SharedNet.CarrierBusy(carrierId);
            }

            foreach (var j in Jobs.Values)
            {
                if (j.CarrierId == carrierId && j.ParentId == 0)
                {
                    return true;
                }
            }

            return false;
        }
        private static readonly List<int> Finished = new List<int>();
        private const float SaveInterval = 15f;
        private const string SupportBlock = "terrStone";
        internal const string LiningBlock = "tbmLining";
        private const int LiningPerCell = 1;       // lining material units per lined cell (a plate counts as one cell too)
        internal const string PlateBlock = "tbmPlate";             // the concrete cap plate
        internal const string PlateCobbleBlock = "tbmPlateCobble"; // the same plate in cobblestone (a cobblestone run)
        internal const string PlateWoodBlock = "tbmPlateWood";     // the same plate in wood (what a lid falls back to when the lining cannot pay for it)
        internal const string HatchWoodBlock = "woodHatch";        // the vanilla wooden hatch
        private const int HatchWoodCost = 10;      // resourceWood for a wooden hatch (its vanilla recipe)
        private const int WoodPerCell = 1;         // resourceWood per cell of wooden cap (a plate counts as one cell, as in the lining)
        private const string LadderBlock = "ladderSteel";
        internal const string HatchBlock = "manholeHatch";
        private static readonly string[] LadderKinds = { "ladderWood", "ladderMetal", "ladderSteel" }; // ladder items taken from storage, cheapest first
        private const int LadderWoodCost = 3;      // resourceWood for a wood ladder when no ladder item is in storage (the vanilla recipe)
        private const int LadderIronCost = 5;      // resourceForgedIron for a metal ladder when no ladder item or wood is left (the vanilla recipe)
        private const int HatchIronCost = 5;       // resourceForgedIron for a manhole hatch when none is in storage (its vanilla repair cost; vanilla has no recipe)
        public static int LadderRotation = 0; // calibrate in game with "tbm ladder <n>"
        public static int PlateRotation = 0;  // 0 = plate lies on the bottom face of its cell (the vanilla default); calibrate with "tbm plate <0..23>"
        public static int TorchRotation = 0;  // offset added to the torch rotation (face + 2); calibrate with "tbm torch <0..3>"
        public const int WoodPerTimber = 4;   // resourceWood per frame piece (a frame is up to 7 pieces)
        private const int LiningLag = 2;     // the tunnel lining follows this many metres behind the machine
        private const int SupplyLag = 4;      // frames and torches go in this many metres behind the machine
        public static int DoorRotation = 0;   // offset added to the hallway direction for the door; calibrate with "tbm door <n>"
        private const int DoorMaterialCost = 10; // resourceWood / resourceForgedIron for a door when no door item is in storage (the vanilla recipes)
        public static int HatchRotation = 0;  // offset added to the shaft face for the hatch; calibrate with "tbm hatch <n>"
        private const int MaxEvents = 50;

        private static readonly List<string> Events = new List<string>();
        private static int nextId = 1;
        private static bool dirty;
        private static float lastSave;

        public static IEnumerable<BoreJob> All => Jobs.Values;

        public static bool IsActive(BoreJob job)
        {
            return job != null && Jobs.ContainsKey(job.Id);
        }

        /// <summary>Recent job events (start, stop, pause, finish), oldest first; persisted.</summary>
        public static IList<string> RecentEvents { get { return Events; } }

        public static void AddEvent(string text)
        {
            Events.Add(DateTime.Now.ToString("MM-dd HH:mm") + "  " + text);
            while (Events.Count > MaxEvents)
            {
                Events.RemoveAt(0);
            }

            dirty = true;
        }

        /// <summary>Keeps one chunk observer on each running job's machine (moved as it moves) and gives back those of jobs that ended, halted, or when the setting is off.</summary>
        private static void SyncAnchors()
        {
            if (Anchors.Count > 0)
            {
                var drop = new List<int>();
                foreach (var id in Anchors.Keys)
                {
                    BoreJob j;
                    if (!KeepRunningAway || !Jobs.TryGetValue(id, out j) || Halted(j) && !WaitsForPlayer(j))
                    {
                        drop.Add(id);
                    }
                }

                foreach (var id in drop)
                {
                    ReleaseAnchor(id, true);
                }
            }

            if (!KeepRunningAway)
            {
                return;
            }

            foreach (var job in Jobs.Values)
            {
                if (Halted(job) && !WaitsForPlayer(job))
                {
                    continue;
                }

                var at = job.ConsolePos.ToVector3Center();
                ChunkManager.ChunkObserver ob;
                if (Anchors.TryGetValue(job.Id, out ob))
                {
                    ob.SetPosition(at);
                }
                else
                {
                    Anchors[job.Id] = GameManager.Instance.AddChunkObserver(at, false, AnchorView, -1);
                    Tbm.Log.Out($"Job {job.Id}: chunks kept loaded round the machine at {job.ConsolePos}");
                }
            }
        }

        private static readonly HashSet<int> Seen = new HashSet<int>();

        /// <summary>A carrier's program that stopped or got blocked keeps its chunks loaded until a player has come within range to look at it (and resume or clear it), so it is still there to find. Not saved: after a reload it waits again.</summary>
        private static bool WaitsForPlayer(BoreJob job)
        {
            if (!Halted(job) || job.ParentId != 0 || job.CarrierId == 0)
            {
                return false;
            }

            if (Seen.Contains(job.Id))
            {
                return false;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world != null)
            {
                var at = job.ConsolePos.ToVector3Center();
                foreach (var p in world.Players.list)
                {
                    if ((p.position - at).sqrMagnitude <= PauseRange * PauseRange)
                    {
                        Seen.Add(job.Id);
                        return false;
                    }
                }
            }

            return true;
        }

        private static void ReleaseAnchor(int id, bool give)
        {
            ChunkManager.ChunkObserver ob;
            if (!Anchors.TryGetValue(id, out ob))
            {
                return;
            }

            Anchors.Remove(id);
            try
            {
                if (give && GameManager.Instance != null && GameManager.Instance.World != null)
                {
                    GameManager.Instance.RemoveChunkObserver(ob);
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Out($"Job {id}: the chunk observer was not given back ({e.GetType().Name})");
            }
        }

        private static void ReleaseAnchors()
        {
            foreach (var id in new List<int>(Anchors.Keys))
            {
                ReleaseAnchor(id, true);
            }
        }

        public static void Clear()
        {
            ReleaseAnchors();
            Jobs.Clear();
            UndoJournal.Clear();
            UndoHistory.Clear();
            ProjectRecords.Clear();
            CarrierDrive.Reset();
            HistoryLink.Reset();
            Events.Clear();
            nextId = 1;
            dirty = false;
        }

        /// <summary>
        /// Console undo: restore the world to how it was before job (or the root job of a child shaft) touched it, for any job id still
        /// journaled. Anyone in the way is moved to flat ground first. The journal is dropped afterwards (no redo).
        /// </summary>
        public static string Undo(int jobId)
        {
            BoreJob job;
            var rootId = jobId;
            if (Jobs.TryGetValue(jobId, out job))
            {
                rootId = RootOf(job).Id;
            }

            return RestoreWorld(rootId, false, null);
        }

        /// <summary>Undo or redo the program of root job rootId. h (the history entry) is null for the console path.</summary>
        private static string RestoreWorld(int rootId, bool redo, UndoHistory.Entry h, int carrierNow = 0)
        {
            var world = GameManager.Instance?.World;
            if (world == null)
            {
                return "No world.";
            }

            foreach (var other in Jobs.Values)
            {
                if ((other.State == JobState.Running || other.State == JobState.Paused) && RootOf(other).Id == rootId)
                {
                    return "Job " + rootId + " is still running. Stop it first.";
                }
            }

            var map = UndoJournal.Get(rootId);
            if (map.Count == 0)
            {
                return "Nothing to " + (redo ? "redo" : "undo") + " for job " + rootId + " (no journal).";
            }

            var used = new List<Vector3>();
            var carrierEnt = h != null ? world.GetEntity(carrierNow != 0 ? carrierNow : h.CarrierId) : null;
            var ownerEnt = h != null ? world.GetEntity(h.OwnerId) as EntityPlayer : null;
            if (h != null && !redo)
            {
                // Remember where the carrier and the player stood in the tunnel so redo can put them back there.
                h.HasEndCarrier = carrierEnt != null && NearJournal(map, new Vector3i(carrierEnt.position), 6, 4, 6);
                if (h.HasEndCarrier) { h.EndCarrierPos = carrierEnt.position; h.EndCarrierRot = carrierEnt.rotation; }
                h.HasEndPlayer = ownerEnt != null && NearJournal(map, new Vector3i(ownerEnt.position), 6, 4, 6);
                if (h.HasEndPlayer) { h.EndPlayerPos = ownerEnt.position; h.EndPlayerRot = ownerEnt.rotation; }
            }

            // On redo the carrier and the owner are about to be put back at their recorded tunnel spots, so do not shuffle them out first.
            var skip = new List<int>();
            if (redo && h != null)
            {
                if (h.HasEndCarrier && carrierEnt != null) { skip.Add(carrierEnt.entityId); }
                if (h.HasEndPlayer && ownerEnt != null) { skip.Add(ownerEnt.entityId); }
            }

            var settle = new List<KeyValuePair<Entity, KeyValuePair<Vector3, Vector3>>>();
            var moved = RelocateBlockers(world, map, h, used, skip, settle);
            if (moved == null)
            {
                return (redo ? "Redo" : "Undo") + " job " + rootId + " cancelled: a player or vehicle is inside the tunnel and no flat, safe ground was found nearby to move it to. Move it well clear and try again.";
            }

            var cells = new List<KeyValuePair<Vector3i, UndoJournal.Entry>>(map);
            cells.Sort((x, y) => redo ? x.Key.y.CompareTo(y.Key.y) : y.Key.y.CompareTo(x.Key.y)); // undo goes top down so lining comes off before what it held back
            int restored = 0, changedSince = 0, unloaded = 0;
            var batch = new List<BlockChangeInfo>();
            foreach (var kv in cells)
            {
                var p = kv.Key;
                if (world.GetChunkFromWorldPos(p) == null)
                {
                    unloaded++;
                    continue;
                }

                var e = kv.Value;
                if (world.GetBlock(p).rawData != (redo ? e.OldRaw : e.PlacedRaw))
                {
                    changedSince++;
                    continue;
                }

                var bv = new BlockValue(redo ? e.PlacedRaw : e.OldRaw);
                if (!redo)
                {
                    bv.damage = e.OldDamage;
                }

                batch.Add(new BlockChangeInfo(p, bv, redo ? e.PlacedDensity : e.OldDensity));
                restored++;
                if (batch.Count >= 2000)
                {
                    GameManager.Instance.SetBlocksRPC(batch);
                    batch = new List<BlockChangeInfo>();
                }
            }

            if (batch.Count > 0)
            {
                GameManager.Instance.SetBlocksRPC(batch);
            }

            if (!redo)
            {
                var doomed = new List<int>();
                foreach (var other in Jobs.Values)
                {
                    if (RootOf(other).Id == rootId)
                    {
                        doomed.Add(other.Id);
                    }
                }

                foreach (var id in doomed)
                {
                    Jobs.Remove(id);
                }

                if (h == null && unloaded == 0)
                {
                    UndoJournal.Discard(rootId);
                }

                // The ground is back: set the carrier and the player who started the program on flat ground at their recorded spots.
                if (h != null)
                {
                    var home = new List<string>();
                    Vector3 spot;
                    var carrier = h.HasCarrier ? carrierEnt : null;
                    if (carrier != null && (Underground(world, h.CarrierPos) ? Fixed(h.CarrierPos, out spot) : FindFlatSpot(world, null, h.CarrierPos, true, used, out spot)))
                    {
                        PlaceEntity(carrier, spot, h.CarrierRot);
                        settle.Add(new KeyValuePair<Entity, KeyValuePair<Vector3, Vector3>>(carrier, new KeyValuePair<Vector3, Vector3>(spot, h.CarrierRot)));
                        used.Add(spot);
                        home.Add("the carrier");
                    }

                    var owner = ownerEnt;
                    if (h.HasPlayer && owner != null && (Underground(world, h.PlayerPos) ? Fixed(h.PlayerPos, out spot) : FindFlatSpot(world, null, h.PlayerPos, false, used, out spot)))
                    {
                        PlaceEntity(owner, spot, h.PlayerRot);
                        used.Add(spot);
                        home.Add(owner.EntityName);
                    }

                    if (home.Count > 0)
                    {
                        moved += (moved.Length > 0 ? "; " : "") + string.Join(" and ", home.ToArray()) + " returned to the start";
                    }
                }
            }

            if (settle.Count > 0)
            {
                // A vehicle put down before the rebuilt chunks have their collision falls through the floor: put it down again once they are ready.
                var rebuilt = ChunksOf(world, map);
                foreach (var s in settle)
                {
                    ThreadManager.StartCoroutine(DelayedPlace(s.Key, s.Value.Key, s.Value.Value, RedoCarrierDelay, rebuilt));
                }
            }

            if (redo && h != null)
            {
                var touched = ChunksOf(world, map);
                Tbm.Log.Out($"redo end spots: carrier {h.HasEndCarrier} {h.EndCarrierPos} (entity {(carrierEnt != null)}), player {h.HasEndPlayer} {h.EndPlayerPos} (entity {(ownerEnt != null)})");
                if (h.HasEndCarrier && carrierEnt != null)
                {
                    // Same wait as for the player: a carrier put into a tunnel the physics has not rebuilt yet is "in ground" and takes damage.
                    ThreadManager.StartCoroutine(DelayedPlace(carrierEnt, h.EndCarrierPos, h.EndCarrierRot, RedoCarrierDelay, touched));
                }
                if (h.HasEndPlayer && ownerEnt != null)
                {
                    // Give the rebuilt tunnel a moment to reach the player's client, or the teleport finds solid ground and pops them up to the surface.
                    ThreadManager.StartCoroutine(DelayedPlace(ownerEnt, h.EndPlayerPos, h.EndPlayerRot, RedoPlayerDelay, touched));
                }
            }

            string money = "";
            if (h != null)
            {
                // Repay / refund after the world change; the Spent tally stays so the next undo or redo balances again.
                UndoHistory.LedgerRoot = -1;
                money = redo ? RepaySpent(h, carrierEnt) : RefundSpent(h, carrierEnt, ownerEnt);
            }

            dirty = true;
            var text = (money.Length > 0 ? money + ". " : "") + (moved.Length > 0 ? moved + ". " : "") + (redo ? "Redo" : "Undo") + " job " + rootId + ": " + (redo ? "rebuilt " : "restored ") + restored + " cells, " + changedSince + " changed since and left alone, " + unloaded + " in unloaded chunks (stand near them and run it again).";
            AddEvent(text);
            Tbm.Log.Out($"{text}");
            return text;
        }

        private static string HistoryCounts(int ownerId, int carrierId = 0)
        {
            int undo, redo;
            UndoHistory.Counts(ownerId, out undo, out redo, carrierId);
            return " (" + undo + " more to undo, " + redo + " to redo)";
        }

        private static bool Failed(string text)
        {
            return text.StartsWith("Job ") || text.StartsWith("Nothing") || text.Contains("cancelled") || text == "No world.";
        }

        /// <summary>
        /// Window Undo: take back the newest program run on this player. amount 0 = the whole program, -1 = its last instruction (step),
        /// N &gt; 0 = its last N metres. A partial undo splits the program into the part that stays and the removed part, which is
        /// then undone like a program of its own (so redo brings exactly that part back).
        /// </summary>
        public static void UndoLast(int carrierId, Vector3i pos, int ownerEntityId, int amount = 0)
        {
            var h = UndoHistory.LastApplied(ownerEntityId, carrierId);
            if (h == null)
            {
                var job = HaltedJob(carrierId, pos);
                NotifyInfo(ownerEntityId, job != null ? Undo(job.Id) : "Nothing to undo: no program has been run on this machine this session.");
                return;
            }

            NotifyInfo(ownerEntityId, UndoEntry(h, carrierId, amount));
        }

        /// <summary>Undo one history entry (whole, last step or last N metres, see UndoLast); returns the report.</summary>
        public static string UndoEntry(UndoHistory.Entry h, int carrierId, int amount)
        {
            var keep = 0;
            if (amount != 0)
            {
                keep = amount < 0 ? KeepBeforeLastInstruction(h) : Math.Max(0, h.Trail.Count - amount);
            }

            if (keep <= 0 || keep >= h.Trail.Count)
            {
                if (amount != 0 && h.Trail.Count == 0)
                {
                    return "Nothing to undo in part: no steps were recorded for this program. Use Program.";
                }

                var whole = RestoreWorld(h.RootId, false, h, carrierId);
                if (!Failed(whole))
                {
                    h.Undone = true;
                    UndoHistory.Dirty = true;
                    ProjectRecords.Resync(h);
                }

                return whole + HistoryCounts(h.OwnerId, h.CarrierId);
            }

            foreach (var other in Jobs.Values)
            {
                if ((other.State == JobState.Running || other.State == JobState.Paused) && RootOf(other).Id == h.RootId)
                {
                    return "Job " + h.RootId + " is still running. Stop it first.";
                }
            }

            var h2 = SplitHistory(h, keep);
            var text = RestoreWorld(h2.RootId, false, h2, carrierId);
            if (Failed(text))
            {
                MergeHistory(h, h2);
                return text;
            }

            h2.Undone = true;
            UndoHistory.Dirty = true;
            ProjectRecords.Resync(h2);
            ProjectRecords.Resync(h);
            var doomed = new List<int>();
            foreach (var other in Jobs.Values)
            {
                if (RootOf(other).Id == h.RootId)
                {
                    doomed.Add(other.Id); // the program now ends earlier: the halted job can no longer be resumed
                }
            }

            foreach (var id in doomed)
            {
                Jobs.Remove(id);
            }

            return text + HistoryCounts(h.OwnerId, h.CarrierId);
        }

        /// <summary>Steps to keep so that the last instruction (the segment the machine was in) is removed entirely; 0 = it was the only one.</summary>
        private static int KeepBeforeLastInstruction(UndoHistory.Entry h)
        {
            if (h.Trail.Count == 0)
            {
                return 0;
            }

            var seg = h.Trail[h.Trail.Count - 1].Seg;
            var i = h.Trail.Count;
            while (i > 0 && h.Trail[i - 1].Seg == seg)
            {
                i--;
            }

            return i;
        }

        /// <summary>
        /// Cut a program in two at step keep: h keeps the first keep steps, the returned entry takes everything beyond (journal cells,
        /// supply ledger, trail). Cells and supplies belong to the nearest step of the path.
        /// </summary>
        private static UndoHistory.Entry SplitHistory(UndoHistory.Entry h, int keep)
        {
            var map = UndoJournal.Get(h.RootId);
            var newId = UndoHistory.NewSplitId();
            UndoJournal.Discard(newId);
            var newMap = UndoJournal.Get(newId);
            var move = new List<Vector3i>();
            foreach (var p in map.Keys)
            {
                if (UndoHistory.NearestTrail(h.Trail, p) >= keep)
                {
                    move.Add(p);
                }
            }

            foreach (var p in move)
            {
                newMap[p] = map[p];
                map.Remove(p);
            }

            UndoJournal.MarkDirty(h.RootId);
            UndoJournal.MarkDirty(newId);

            var cut = h.Trail[keep - 1];
            var h2 = new UndoHistory.Entry
            {
                RootId = newId,
                Number = h.Number,
                Started = h.Started,
                Ended = h.Ended,
                Outcome = h.Outcome,
                Alignment = h.Alignment,
                StartChain = h.StartChain + keep,
                CarrierId = h.CarrierId,
                CarrierSerial = h.CarrierSerial,
                Console = h.Console,
                Program = h.Program + " (after " + keep + " m)",
                OwnerId = h.OwnerId,
                HasCarrier = cut.HasCarrier,
                CarrierPos = cut.CarrierPos,
                CarrierRot = cut.CarrierRot,
                HasPlayer = cut.HasPlayer,
                PlayerPos = cut.PlayerPos,
                PlayerRot = cut.PlayerRot
            };
            for (var i = keep; i < h.Trail.Count; i++)
            {
                h2.Trail.Add(h.Trail[i]);
            }

            for (var i = keep - 1; i >= 0; i--)
            {
                if (h.Trail[i].HasCarrier && (h2.SafeSpots.Count == 0 || Vector3.Distance(h2.SafeSpots[h2.SafeSpots.Count - 1], h.Trail[i].CarrierPos) >= 4f))
                {
                    h2.SafeSpots.Add(h.Trail[i].CarrierPos);
                }
            }

            h.Trail.RemoveRange(keep, h.Trail.Count - keep);
            var rest = new List<UndoHistory.SpendRec>();
            var all = CombinedTrail(h, h2);
            foreach (var r in h.Ledger)
            {
                if (UndoHistory.NearestTrail(all, r.Cell) >= keep)
                {
                    h2.Ledger.Add(r);
                }
                else
                {
                    rest.Add(r);
                }
            }

            h.Ledger.Clear();
            h.Ledger.AddRange(rest);
            UndoHistory.All.Insert(UndoHistory.All.IndexOf(h) + 1, h2);
            return h2;
        }

        private static List<UndoHistory.TrailPoint> CombinedTrail(UndoHistory.Entry h, UndoHistory.Entry h2)
        {
            var all = new List<UndoHistory.TrailPoint>(h.Trail);
            all.AddRange(h2.Trail);
            return all;
        }

        /// <summary>Undo of a split part was refused: put the part back into its program.</summary>
        private static void MergeHistory(UndoHistory.Entry h, UndoHistory.Entry h2)
        {
            var map = UndoJournal.Get(h.RootId);
            foreach (var kv in UndoJournal.Get(h2.RootId))
            {
                map[kv.Key] = kv.Value;
            }

            UndoJournal.MarkDirty(h.RootId);
            UndoJournal.Discard(h2.RootId);
            h.Trail.AddRange(h2.Trail);
            h.Ledger.AddRange(h2.Ledger);
            UndoHistory.All.Remove(h2);
        }

        /// <summary>Window Redo: replay the newest undone program of this machine.</summary>
        /// <summary>Undo one program of the session history (the window History tab); only the player who ran it may.</summary>
        public static void UndoJob(int ownerId, int carrierId, int jobId, int amount)
        {
            var h = UndoHistory.Find(jobId);
            if (h == null || h.OwnerId != ownerId)
            {
                Notify(ownerId, "That program is no longer in the history.");
                return;
            }

            if (h.Undone)
            {
                Notify(ownerId, "That program is already undone.");
                return;
            }

            var later = false;
            for (var i = UndoHistory.All.IndexOf(h) + 1; i < UndoHistory.All.Count; i++)
            {
                later = later || (!UndoHistory.All[i].Undone && UndoHistory.All[i].OwnerId == ownerId);
            }

            NotifyInfo(ownerId, UndoEntry(h, carrierId, amount) + (later ? " Note: newer programs are still applied; cells they changed since are left alone." : ""));
        }

        /// <summary>Redo one undone program of the session history (the window History tab).</summary>
        public static void RedoJob(int ownerId, int carrierId, int jobId)
        {
            var h = UndoHistory.Find(jobId);
            if (h == null || h.OwnerId != ownerId || !h.Undone)
            {
                Notify(ownerId, "Nothing to redo for that program.");
                return;
            }

            NotifyInfo(ownerId, RedoEntry(h, carrierId));
        }

        public static void RedoLast(int carrierId, Vector3i pos, int ownerEntityId)
        {
            var h = UndoHistory.NextRedo(ownerEntityId, carrierId);
            NotifyInfo(ownerEntityId, h == null ? "Nothing to redo." : RedoEntry(h, carrierId));
        }

        /// <summary>Redo one undone history entry; returns the report.</summary>
        public static string RedoEntry(UndoHistory.Entry h, int carrierId)
        {
            var text = RestoreWorld(h.RootId, true, h, carrierId);
            if (!Failed(text))
            {
                h.Undone = false;
                UndoHistory.Dirty = true;
                ProjectRecords.Resync(h);
            }

            return text + HistoryCounts(h.OwnerId, h.CarrierId);
        }

        /// <summary>
        /// Console undo (tbm undo [job] [step|metres]): the newest applied program, or the one that job id belongs to, through the
        /// session history; a job without a history entry (an older journal) is restored whole without redo.
        /// </summary>
        public static string ConsoleUndo(int jobId, int amount)
        {
            UndoHistory.Entry h = null;
            if (jobId == 0)
            {
                for (var i = UndoHistory.All.Count - 1; i >= 0 && h == null; i--)
                {
                    h = UndoHistory.All[i].Undone ? null : UndoHistory.All[i];
                }

                if (h == null)
                {
                    return "Nothing to undo: no program applied in this session.";
                }
            }
            else
            {
                BoreJob job;
                var rootId = Jobs.TryGetValue(jobId, out job) ? RootOf(job).Id : jobId;
                h = UndoHistory.Find(rootId);
                if (h == null)
                {
                    return Undo(jobId);
                }

                if (h.Undone)
                {
                    return "Job " + rootId + " is already undone (tbm redo " + rootId + " brings it back).";
                }
            }

            var later = false;
            foreach (var e in UndoHistory.All)
            {
                later = later || (UndoHistory.All.IndexOf(e) > UndoHistory.All.IndexOf(h) && !e.Undone && e.OwnerId == h.OwnerId);
            }

            return UndoEntry(h, 0, amount) + (later ? " Note: newer programs of this player are still applied; cells they changed since are left alone." : "");
        }

        /// <summary>Console redo (tbm redo [job]): the oldest undone program, or the one that job id belongs to.</summary>
        public static string ConsoleRedo(int jobId)
        {
            UndoHistory.Entry h = null;
            if (jobId == 0)
            {
                foreach (var e in UndoHistory.All)
                {
                    if (e.Undone)
                    {
                        h = e;
                        break;
                    }
                }
            }
            else
            {
                BoreJob job;
                h = UndoHistory.Find(Jobs.TryGetValue(jobId, out job) ? RootOf(job).Id : jobId);
            }

            if (h == null || !h.Undone)
            {
                return "Nothing to redo.";
            }

            return RedoEntry(h, 0);
        }

        public static bool IsKnownJob(int id)
        {
            return Jobs.ContainsKey(id) || UndoHistory.Find(id) != null;
        }

        /// <summary>One line per history entry, oldest first (tbm history).</summary>
        public static string HistoryReport()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var e in UndoHistory.All)
            {
                var spent = e.Totals();
                var cost = new List<string>();
                foreach (var kv in spent)
                {
                    cost.Add(kv.Value + " " + kv.Key);
                }

                sb.AppendLine((e.Undone ? "[undone]  " : "[applied] ") + "job " + e.RootId + ", player " + e.OwnerId + ", " + e.Trail.Count + " m, program '" + e.Program + "', spent " + (cost.Count > 0 ? string.Join(", ", cost.ToArray()) : "nothing"));
            }

            return sb.Length > 0 ? sb.ToString().TrimEnd() : "No programs run in this session.";
        }

        private static bool NearJournal(Dictionary<Vector3i, UndoJournal.Entry> map, Vector3i c, int rx, int below, int above)
        {
            for (var dx = -rx; dx <= rx; dx++)
            {
                for (var dz = -rx; dz <= rx; dz++)
                {
                    for (var dy = -below; dy <= above; dy++)
                    {
                        if (map.ContainsKey(new Vector3i(c.x + dx, c.y + dy, c.z + dz)))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Restoring rock around a player, a vehicle or a drone entombs it, so anything in or beside the cells about to change is first moved
        /// to the nearest open, flat, solid-floored spot that is not itself about to change: kept tunnel next to the cut point when there is
        /// one, else the surface. Riders move with their vehicle. Returns a description of what moved (empty if nothing), or null if
        /// something is in the way and no spot was found.
        /// </summary>
        private static string RelocateBlockers(World world, Dictionary<Vector3i, UndoJournal.Entry> map, UndoHistory.Entry h, List<Vector3> used, ICollection<int> skip = null, List<KeyValuePair<Entity, KeyValuePair<Vector3, Vector3>>> settle = null)
        {
            var movers = new List<Entity>();
            foreach (var entity in world.Entities.list)
            {
                if ((!(entity is EntityPlayer) && !(entity is EntityVehicle) && !(entity is EntityDrone)) || (skip != null && skip.Contains(entity.entityId)) || !NearJournal(map, new Vector3i(entity.position), 3, 2, 4))
                {
                    continue;
                }

                // A passenger goes where its vehicle goes.
                if (entity is EntityPlayer && ((EntityPlayer)entity).AttachedToEntity != null)
                {
                    continue;
                }

                movers.Add(entity);
            }

            movers.Sort((x, y) => (x is EntityPlayer ? 0 : 1).CompareTo(y is EntityPlayer ? 0 : 1));
            var names = new List<string>();
            foreach (var entity in movers)
            {
                var origin = h != null && h.HasCarrier ? h.CarrierPos : h != null && h.HasPlayer ? h.PlayerPos : entity.position;
                var big = entity is EntityVehicle;
                Vector3 spot;
                if (!SafeSpot(world, map, h, entity, big, used, out spot) && !FindOpenSpot(world, map, origin, big, used, out spot) && !FindFlatSpot(world, map, origin, big, used, out spot))
                {
                    return null;
                }

                PlaceEntity(entity, spot, entity.rotation);
                if (settle != null && entity is EntityVehicle)
                {
                    settle.Add(new KeyValuePair<Entity, KeyValuePair<Vector3, Vector3>>(entity, new KeyValuePair<Vector3, Vector3>(spot, entity.rotation)));
                }

                used.Add(spot);
                names.Add(entity is EntityPlayer ? "player " + ((EntityPlayer)entity).EntityName : entity is EntityDrone ? "a drone" : "a vehicle");
            }

            return names.Count > 0 ? string.Join(" and ", names.ToArray()) + " moved to the nearest open ground" : "";
        }

        /// <summary>
        /// A place the carrier drove through in the part of the tunnel that stays, nearest the cut: open by construction, even on a ramp.
        /// Kept clear of the carrier and player home spots (unless that is who is being moved) and of spots already handed out.
        /// </summary>
        private static bool SafeSpot(World world, Dictionary<Vector3i, UndoJournal.Entry> map, UndoHistory.Entry h, Entity entity, bool big, List<Vector3> used, out Vector3 spot)
        {
            spot = Vector3.zero;
            if (h == null)
            {
                return false;
            }

            var avoid = new List<Vector3>(used);
            if (h.HasCarrier && entity.entityId != h.CarrierId) { avoid.Add(h.CarrierPos); }
            if (h.HasPlayer && entity.entityId != h.OwnerId) { avoid.Add(h.PlayerPos); }
            foreach (var s in h.SafeSpots)
            {
                if (NearJournal(map, new Vector3i(s), 2, 1, 3))
                {
                    continue;
                }

                var clear = true;
                foreach (var u in avoid)
                {
                    if ((u.x - s.x) * (u.x - s.x) + (u.z - s.z) * (u.z - s.z) < 16f && Math.Abs(u.y - s.y) < 3f)
                    {
                        clear = false;
                        break;
                    }
                }

                if (clear)
                {
                    spot = big ? s : s + new Vector3(0f, -0.1f, 0f);
                    return true;
                }
            }

            return false;
        }

        private static bool Open(World world, Dictionary<Vector3i, UndoJournal.Entry> map, Vector3i c)
        {
            if (map.ContainsKey(c))
            {
                return false;
            }

            var b = world.GetBlock(c);
            return b.isair || (!b.Block.shape.IsTerrain() && !b.Block.IsCollideMovement); // ramps, frames and doors collide, so they are not open air
        }

        /// <summary>
        /// The open spot nearest to from, tunnel or surface: a flat floor of solid blocks (3x3 for a vehicle, 1x1 for a player) with clear air above
        /// (3 or 2 high), none of it in a cell that is about to change. Shells outward up to 24 cells; null-safe on unloaded chunks.
        /// </summary>
        private static bool FindOpenSpot(World world, Dictionary<Vector3i, UndoJournal.Entry> map, Vector3 from, bool vehicle, List<Vector3> used, out Vector3 spot)
        {
            const int Reach = 24;
            var half = vehicle ? 1 : 0;
            var height = vehicle ? 3 : 2;
            var fx = (int)Math.Floor(from.x);
            var fy = (int)Math.Floor(from.y);
            var fz = (int)Math.Floor(from.z);
            var best = float.MaxValue;
            var found = false;
            spot = from;
            for (var r = 0; r <= Reach && !(found && r * r > best); r++)
            {
                for (var dx = -r; dx <= r; dx++)
                {
                    for (var dy = -r; dy <= r; dy++)
                    {
                        var edge = Math.Abs(dx) == r || Math.Abs(dy) == r;
                        for (var dz = -r; dz <= r; dz += edge ? 1 : Math.Max(1, 2 * r))
                        {
                            var d = dx * dx + dy * dy + dz * dz;
                            if (d >= best)
                            {
                                continue;
                            }

                            var x = fx + dx;
                            var y = fy + dy;
                            var z = fz + dz;
                            var ok = true;
                            foreach (var u in used)
                            {
                                if ((u.x - x - 0.5f) * (u.x - x - 0.5f) + (u.z - z - 0.5f) * (u.z - z - 0.5f) < 25f && Math.Abs(u.y - y) < 4f)
                                {
                                    ok = false;
                                    break;
                                }
                            }

                            for (var ax = -half; ok && ax <= half; ax++)
                            {
                                for (var az = -half; ok && az <= half; az++)
                                {
                                    var cx = x + ax;
                                    var cz = z + az;
                                    if (world.GetChunkFromWorldPos(new Vector3i(cx, 0, cz)) == null)
                                    {
                                        ok = false;
                                        break;
                                    }

                                    var floor = new Vector3i(cx, y - 1, cz);
                                    ok = !map.ContainsKey(floor) && IsSolidGround(world.GetBlock(floor));
                                    for (var ay = 0; ok && ay < height; ay++)
                                    {
                                        ok = Open(world, map, new Vector3i(cx, y + ay, cz));
                                    }
                                }
                            }

                            if (ok)
                            {
                                best = d;
                                found = true;
                                spot = new Vector3(x + 0.5f, y + (vehicle ? 1.2f : 0.1f), z + 0.5f);
                            }
                        }
                    }
                }
            }

            return found;
        }

        private const float RedoCarrierDelay = 0.3f;
        private const float RedoPlayerDelay = 0.5f;

        private const float ReadyTimeout = 12f;

        private static List<Chunk> ChunksOf(World world, Dictionary<Vector3i, UndoJournal.Entry> map)
        {
            var seen = new HashSet<long>();
            var list = new List<Chunk>();
            foreach (var p in map.Keys)
            {
                var key = ((long)(p.x >> 4) << 32) ^ (uint)(p.z >> 4);
                if (seen.Add(key))
                {
                    var chunk = world.GetChunkFromWorldPos(p) as Chunk;
                    if (chunk != null)
                    {
                        list.Add(chunk);
                    }
                }
            }

            return list;
        }

        /// <summary>
        /// True once every chunk has rebuilt its mesh and collision after the block changes (the same state the vehicle "in ground" check waits for).
        /// A dedicated server shows no chunks, so it never reports ready and callers fall back to their minimum delay.
        /// </summary>
        private static bool ChunksReady(List<Chunk> chunks)
        {
            foreach (var c in chunks)
            {
                if (c.NeedsRegeneration || c.NeedsCopying || !c.IsCollisionMeshGenerated || !c.IsDisplayed)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Place an entity once the rebuilt chunks are ready (at least minSeconds, at most ReadyTimeout), instead of after a guessed wait.</summary>
        private static System.Collections.IEnumerator DelayedPlace(Entity entity, Vector3 spot, Vector3 rotation, float minSeconds, List<Chunk> chunks)
        {
            var start = Time.time;
            var steady = 0;
            var vehicle = entity as EntityVehicle;
            var groundSeen = float.NaN;
            var rawGround = float.NaN; // the last floor the ray found at all, whatever its height
            while (Time.time - start < ReadyTimeout)
            {
                var groundOk = true;
                if (vehicle != null && vehicle.PhysicsTransform != null)
                {
                    // The block meshes may be flagged ready before their colliders exist: a ray down from the spot must hit the floor at the spot height.
                    float gy;
                    Vector3 gn;
                    // The ray is in local coordinates. The floor may lie a little below the recorded height (natural terrain is smoothed, so the
                    // recorded spot can float above it): accept a floor up to 1.5 m under the spot, but not one far below (the real floor is not built yet).
                    var found = CarrierSpike.GroundAt(vehicle, spot - Origin.position, out gy, out gn);
                    rawGround = found ? gy + Origin.position.y : float.NaN;
                    groundOk = found && gy + Origin.position.y >= spot.y - 1.5f;
                    groundSeen = groundOk ? gy + Origin.position.y : float.NaN;
                }

                var chunksOk = ChunksReady(chunks);
                steady = chunksOk && groundOk ? steady + 1 : 0;
                if (Time.time - start >= minSeconds && steady >= 3)
                {
                    break;
                }

                yield return null;
            }

            if (steady < 3)
            {
                Tbm.Log.Out($"chunks did not settle within {ReadyTimeout:0}s, placing anyway; floor under the spot {(float.IsNaN(groundSeen) ? "not accepted" : groundSeen.ToString("0.00"))}, ray found {(float.IsNaN(rawGround) ? "nothing" : rawGround.ToString("0.00"))}, spot y {spot.y:0.00}");
            }

            if (vehicle != null && !float.IsNaN(groundSeen) && groundSeen + 0.1f > spot.y)
            {
                // The recorded height can lie inside the floor that is there now: set the vehicle just above the floor the ray found (at most 2 m up; the recorded spot already sits at floor level).
                spot.y = Math.Min(groundSeen + 0.1f, spot.y + 2f);
            }
            else if (vehicle != null && !float.IsNaN(groundSeen) && spot.y - groundSeen > 0.5f)
            {
                spot.y = groundSeen + 0.1f; // floating above smoothed terrain: set it down on the floor
            }

            if (entity != null && !entity.IsDead())
            {
                Tbm.Log.Out($"placing {entity.GetType().Name} {entity.entityId} at {spot}");
                PlaceEntity(entity, spot, rotation);
            }
        }

        /// <summary>True if a recorded spot lies inside the ground (an earlier tunnel), where it must be used as is rather than moved to the surface.</summary>
        private static bool Underground(World world, Vector3 p)
        {
            var x = (int)Math.Floor(p.x);
            var z = (int)Math.Floor(p.z);
            return world.GetChunkFromWorldPos(new Vector3i(x, 0, z)) != null && p.y < GroundTop(world, x, z) - 1;
        }

        private static bool Fixed(Vector3 p, out Vector3 spot)
        {
            spot = p;
            return true;
        }

        private static void PlaceEntity(Entity entity, Vector3 spot, Vector3 rotation)
        {
            var player = entity as EntityPlayer;
            if (player != null)
            {
                var client = SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(player.entityId);
                if (client != null)
                {
                    client.SendPackage(NetPackageManager.GetPackage<NetPackageTeleportPlayer>().Setup(spot, rotation));
                }
                else if (player is EntityPlayerLocal)
                {
                    // A plain Teleport respawns the player on the surface; this one sets the exact height once the respawn is done.
                    ((EntityPlayerLocal)player).TeleportToPosition(spot, false, rotation);
                }
                else
                {
                    player.Teleport(spot, rotation.y);
                }

                return;
            }

            entity.SetPosition(spot);
            entity.SetRotation(rotation);
            entity.motion = Vector3.zero;
            var vehicle = entity as EntityVehicle;
            if (vehicle != null)
            {
                // A vehicle lives in its rigidbody: moving only the entity leaves the body behind (where the ground is about to be refilled),
                // and the game's "in the ground" recovery then drags it back and kills it. Move the body too, and forget the old safe spot.
                vehicle.hasWorldValidPos = false;
                vehicle.worldTerrainFailCount = 0;
                var local = spot - Origin.position;
                if (vehicle.PhysicsTransform != null)
                {
                    vehicle.PhysicsTransform.position = local;
                    vehicle.PhysicsTransform.rotation = Quaternion.Euler(rotation);
                }

                if (vehicle.vehicleRB != null)
                {
                    vehicle.vehicleRB.position = local;
                    vehicle.vehicleRB.rotation = Quaternion.Euler(rotation);
                    vehicle.vehicleRB.velocity = Vector3.zero;
                    vehicle.vehicleRB.angularVelocity = Vector3.zero;
                }

                // A parked carrier is held at its stop position every physics tick; hold it at the new spot instead, or it is dragged back.
                CarrierDrive.States.Remove(vehicle.entityId);
                CarrierDrive.Parked[vehicle.entityId] = spot;
                Physics.SyncTransforms();
            }
        }

        /// <summary>
        /// The nearest spot to from where a footprint (3x3 for a player, 5x5 for a vehicle) stands on ground of one height with clear air above,
        /// away from the other spots already handed out and, if map is given, clear of every journaled cell. Searches outward in rings.
        /// </summary>
        private static bool FindFlatSpot(World world, Dictionary<Vector3i, UndoJournal.Entry> map, Vector3 from, bool vehicle, List<Vector3> used, out Vector3 spot)
        {
            var half = vehicle ? 2 : 1;
            for (var r = 0; r <= 80; r += 2)
            {
                var steps = r == 0 ? 1 : 16;
                for (var a = 0; a < steps; a++)
                {
                    var ang = a * Math.PI / 8;
                    var x = (int)Math.Floor(from.x + r * Math.Cos(ang));
                    var z = (int)Math.Floor(from.z + r * Math.Sin(ang));
                    if (FlatAt(world, map, x, z, half, used))
                    {
                        var top = GroundTop(world, x, z);
                        spot = new Vector3(x + 0.5f, top + (vehicle ? 1.2f : 1.1f), z + 0.5f);
                        return true;
                    }
                }
            }

            spot = from;
            return false;
        }

        private static bool FlatAt(World world, Dictionary<Vector3i, UndoJournal.Entry> map, int x, int z, int half, List<Vector3> used)
        {
            foreach (var u in used)
            {
                if ((u.x - x - 0.5f) * (u.x - x - 0.5f) + (u.z - z - 0.5f) * (u.z - z - 0.5f) < 25f)
                {
                    return false;
                }
            }

            var top = int.MinValue;
            for (var dx = -half; dx <= half; dx++)
            {
                for (var dz = -half; dz <= half; dz++)
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(x + dx, 0, z + dz)) == null)
                    {
                        return false;
                    }

                    var t = GroundTop(world, x + dx, z + dz);
                    if (top == int.MinValue)
                    {
                        top = t;
                    }

                    if (t != top || !IsSolidGround(world.GetBlock(new Vector3i(x + dx, t, z + dz))))
                    {
                        return false;
                    }

                    for (var y = 1; y <= 3; y++)
                    {
                        var above = world.GetBlock(new Vector3i(x + dx, t + y, z + dz));
                        if (!above.isair && above.Block.shape.IsTerrain())
                        {
                            return false;
                        }
                    }
                }
            }

            return map == null || !NearJournal(map, new Vector3i(x, top + 1, z), half + 3, 4, 6);
        }

        private static BoreJob RootOf(BoreJob job)
        {
            var root = job;
            while (root.ParentId != 0)
            {
                BoreJob up;
                if (!Jobs.TryGetValue(root.ParentId, out up))
                {
                    break;
                }

                root = up;
            }

            return root;
        }

        /// <summary>Apply block changes for a job, journaling what they replace so the job can be undone.</summary>
        private static void Apply(BoreJob job, List<BlockChangeInfo> changes)
        {
            var root = job;
            while (root.ParentId != 0)
            {
                BoreJob up;
                if (!Jobs.TryGetValue(root.ParentId, out up))
                {
                    break;
                }

                root = up;
            }

            UndoJournal.Record(GameManager.Instance.World, root.Id, changes);
            foreach (var placed in changes)
            {
                if (!placed.blockValue.isair)
                {
                    job.Own.Add(placed.blockValueRef.BlockPosition);
                    root.Own.Add(placed.blockValueRef.BlockPosition);
                }
            }

            GameManager.Instance.SetBlocksRPC(changes);
            StaleFalls.Cancel(GameManager.Instance.World, changes); // a frame set where rock was just dug would fall with the rock's late "fall" order
            LiftBuriedPlayers(GameManager.Instance.World, changes);
        }

        /// <summary>
        /// Floor, ramp and lining blocks are built behind the machine, and a player standing there (the floor rises under them on a climb)
        /// would be inside the new blocks. Anyone whose feet or head ended up inside a block just placed is set on top of it, on the first
        /// spot with two open cells above. Not a seated player: teleporting one drags the vehicle along (a carrier's rider was thrown to
        /// the surface), and a seated player's position can read low enough to look buried. The carrier's drive lifts itself over floors.
        /// </summary>
        private static void LiftBuriedPlayers(World world, List<BlockChangeInfo> changes)
        {
            if (world == null || world.Players == null || world.Players.list.Count == 0)
            {
                return;
            }

            HashSet<Vector3i> placed = null;
            foreach (var player in world.Players.list)
            {
                if (player == null || player.IsDead() || player.AttachedToEntity != null)
                {
                    continue;
                }

                var pos = player.position;
                var fx = Mathf.FloorToInt(pos.x);
                var fz = Mathf.FloorToInt(pos.z);
                var feet = new Vector3i(fx, Mathf.FloorToInt(pos.y + 0.05f), fz);
                var head = new Vector3i(fx, Mathf.FloorToInt(pos.y + 1.6f), fz);
                if (placed == null)
                {
                    placed = new HashSet<Vector3i>();
                    foreach (var c in changes)
                    {
                        if (!c.blockValue.isair)
                        {
                            placed.Add(c.blockValueRef.BlockPosition);
                        }
                    }

                    if (placed.Count == 0)
                    {
                        return;
                    }
                }

                var buried = (placed.Contains(feet) && !world.GetBlock(feet).isair) || (placed.Contains(head) && !world.GetBlock(head).isair);
                if (!buried)
                {
                    continue;
                }

                for (var y = feet.y; y <= feet.y + 6; y++)
                {
                    var here = new Vector3i(fx, y, fz);
                    var above = new Vector3i(fx, y + 1, fz);
                    if (world.GetChunkFromWorldPos(here) == null || world.GetChunkFromWorldPos(above) == null)
                    {
                        break;
                    }

                    if (world.GetBlock(here).isair && world.GetBlock(above).isair)
                    {
                        Tbm.Log.Out($"Player {player.EntityName} was inside new floor at {feet}: lifted to {y}");
                        PlaceEntity(player, new Vector3(pos.x, y + 0.02f, pos.z), player.rotation);
                        break;
                    }
                }
            }
        }

        public static void Save()
        {
            UndoJournal.SaveDirty();
            UndoHistory.SaveIfDirty();
            ProjectRecords.SaveIfDirty();
            BoreStore.Save(Jobs.Values, nextId, Events);
            ShaftDiggers.SaveIfDirty();
            dirty = false;
            lastSave = Time.time;
        }

        /// <summary>Server only: reload jobs saved for this save-game. Restored jobs start paused and resume when a player is near.</summary>
        public static void Load()
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            Jobs.Clear();
            Events.Clear();
            UndoHistory.Load();
            List<BoreJob> jobs;
            List<string> events;
            BoreStore.Load(out jobs, out nextId, out events);
            Events.AddRange(events);
            foreach (var job in jobs)
            {
                job.NextStep = Time.time;
                Jobs[job.Id] = job;
            }

            ShaftDiggers.Load();
            lastSave = Time.time;
            Tbm.Log.Out("Restored " + jobs.Count + " boring job(s)");
        }

        public static void Start(World world, Vector3i pos, string programText, int yawIndex, int ownerEntityId, int lining = 0, int frame = 0, int size = 0, int tunnel = 0)
        {
            if (!(world.GetBlock(pos).Block is BlockShaftDigger))
            {
                var unit = ShaftDiggers.At(pos);
                if (unit != null && unit.EntityId != 0)
                {
                    StartEntity(world, unit.EntityId, programText, ownerEntityId, lining);
                    return;
                }

                Tbm.Log.Warning($"Start rejected: no console at {pos}");
                return;
            }

            var already = FindJob(pos, 0);
            if (already != null)
            {
                if (!Halted(already))
                {
                    Notify(ownerEntityId, "The boring machine is already running.");
                    return;
                }

                Jobs.Remove(already.Id); // a stopped program is replaced by the new one
            }

            if (!BoreProgram.TryParse(programText, out var program, out var error))
            {
                Tbm.Log.Warning($"Start rejected at {pos}: bad program '{programText}': {error}");
                Notify(ownerEntityId, "Invalid boring program: " + error);
                return;
            }

            var yaw = (((yawIndex % 8) + 8) % 8) * 45.0;
            var job = new BoreJob
            {
                Id = nextId++,
                OwnerEntityId = ownerEntityId,
                ConsolePos = pos,
                Program = program,
                Walker = new PathWalker(program, new Cell(pos.x, pos.y, pos.z), yaw),
                NextStep = Time.time,
                Lining = Math.Max(0, Math.Min(lining, 2)),
                BaseLining = Math.Max(0, Math.Min(lining, 2)),
                Size = Math.Max(0, Math.Min(size, BoreProfile.LastSize)),
                TunnelLining = Math.Max(0, Math.Min(tunnel & 15, 2)),
                Bevel = ((tunnel >> 4) & 1) != 0,
                Profile = BoreProfile.ForSize(size),
            };
            GlobalSettings.EnsureLoaded();
            job.ShaftTorchEvery = GlobalSettings.Defaults[5]; // used only where the program digs a shaft
            Jobs[job.Id] = job;
            ShaftDiggers.Register(pos); // a console placed before the registry existed joins when it first runs
            UndoHistory.Begin(world, job);
            Tbm.Log.Out($"Job {job.Id} started at {pos}, heading {yaw:0}, program '{program}'");
            Tbm.Log.Out($"Job {job.Id} settings: size {job.Size}, tunnel lining {job.TunnelLining}, frame material {job.FrameMat}, shaft lining {job.Lining}, frames every {job.SupportEvery} m, torches every {job.TorchEvery} m");
            NotifyInfo(ownerEntityId, "Boring started: " + program);
        }

        /// <summary>Start a shaft job whose machine is a deployable digger entity: it stays where it stands and the job position moves as the drill head (no console block is placed or moved).</summary>
        private static void StartEntity(World world, int entityId, string programText, int ownerEntityId, int lining)
        {
            var digger = world.GetEntity(entityId) as EntityShaftDigger;
            if (digger == null)
            {
                Notify(ownerEntityId, "The digger is not available.");
                return;
            }

            var p = digger.position;
            var home = new Vector3i(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y + 0.2f), Mathf.FloorToInt(p.z));
            // The rig stands beside its hole: the shaft is dug RigShaftOffset metres straight ahead of it (the cell that contains that point), from the ground there.
            int sx, sz, side;
            ShaftCentre(p, digger.rotation.y, out sx, out sz, out side);

            // A shaft that is already dug here: within snap reach the rig takes its centre (and refits it); closer than a footprint but out of reach, it must be moved.
            var found = ShaftScan.FindNow(world, ShaftAim(p, digger.rotation.y));
            var refit = false;
            if (found != null)
            {
                if (found.Off <= ShaftScan.SnapReach)
                {
                    if (found.HasLid)
                    {
                        Notify(ownerEntityId, "The shaft here already has its lid on, so there is nothing to refit.");
                        return;
                    }

                    if (found.Face < 0)
                    {
                        Notify(ownerEntityId, "A shaft stands here but its ladder was not found, so it cannot be refitted.");
                        return;
                    }

                    sx = found.Cx;
                    sz = found.Cz;
                    refit = true;
                }
                else if (Math.Abs(found.Cx - sx) < 5 && Math.Abs(found.Cz - sz) < 5)
                {
                    Notify(ownerEntityId, "A shaft stands " + found.Off.ToString("0.0") + " m from the aim. Move the digger so the aim is within " + ShaftScan.SnapReach.ToString("0.0") + " m of its centre to refit it, or further away to dig a new one.");
                    return;
                }
            }

            if (world.GetChunkFromWorldPos(new Vector3i(sx, home.y, sz)) == null)
            {
                Notify(ownerEntityId, "The ground in front of the digger is not loaded.");
                return;
            }

            var surface = ShaftSurface(world, sx, sz, home.y);
            var pos = new Vector3i(sx, surface + 1, sz);
            var already = FindJob(home, 0);
            if (already != null)
            {
                if (!Halted(already))
                {
                    Notify(ownerEntityId, "The digger is already running.");
                    return;
                }

                RigPipe.Return(world, already);
                Jobs.Remove(already.Id); // a stopped program is replaced by the new one
            }

            if (!BoreProgram.TryParse(programText, out var program, out var error) || program.Segments.Count == 0 || !program.Segments[0].IsManhole)
            {
                Notify(ownerEntityId, "A deployable digger runs a shaft program only." + (error != null ? " " + error : ""));
                return;
            }

            // Ladders are needed by every shaft, so the rig must hold them (or wood for them) before it starts, rather than idle at the surface until it runs out.
            var supply = SupplyProblem(world, digger, program, refit ? found : null);
            if (supply != null)
            {
                Notify(ownerEntityId, supply);
                return;
            }

            if (refit && found.Round && RoundShaft.HasChambers(program.Segments[0]))
            {
                Notify(ownerEntityId, "This is a round shaft: levels cannot be added to it. Take them out of the plan.");
                return;
            }

            // The pad site is levelled before a down shaft that gets a lid, so the cover meets the ground (a shaft being refitted keeps its ground).
            PadLevel.Plan pad = null;
            var first = program.Segments[0];
            if (!refit && first.Dir == GoDir.ManholeDown && (first.ManLining >= 0 ? first.ManLining : lining) > 0)
            {
                pad = PadLevel.Make(world, sx, sz, GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(ownerEntityId), 1);
                if (!pad.Loaded)
                {
                    Notify(ownerEntityId, "The ground round the shaft is not loaded.");
                    return;
                }

                if (pad.Problem == null)
                {
                    pos = new Vector3i(sx, pad.Level + 1, sz);
                }
            }

            var job = new BoreJob
            {
                Id = nextId++,
                OwnerEntityId = ownerEntityId,
                ConsolePos = pos,
                HomePos = home,
                StartPos = pos,
                MachineEntityId = entityId,
                Refit = refit,
                RefitFace = refit ? found.Face : -1,
                RefitRound = refit && found.Round,
                RefitLadderL = refit ? found.LadderL : 0,
                Program = program,
                Walker = new PathWalker(program, new Cell(pos.x, pos.y, pos.z), side * 90.0),
                NextStep = Time.time,
                Lining = Math.Max(0, Math.Min(lining, 2)),
                BaseLining = Math.Max(0, Math.Min(lining, 2)),
                Profile = BoreProfile.ForSize(0),
            };
            GlobalSettings.EnsureLoaded();
            job.ShaftTorchEvery = GlobalSettings.Defaults[5]; // "torches every", as for tunnels
            Jobs[job.Id] = job;
            UndoHistory.Begin(world, job);
            if (pad != null)
            {
                LevelPad(world, job, pad);
                int under;
                if (pad.Problem == null && pad.NewGround(home.x, home.z, out under))
                {
                    // the rig stands on the pad: it goes up or down with the ground under it
                    Settling[digger.entityId] = new KeyValuePair<Vector3, float>(new Vector3(p.x, under + 1.02f, p.z), Time.time + RigSettleTime);
                    SettleRigs(world);
                    job.HomePos = new Vector3i(home.x, under + 1, home.z);
                }
            }

            if (refit)
            {
                RemoveLevels(world, job, found, LevelsToRemove(found, program));
                if (LadderNeedsMove(found, program))
                {
                    MoveLadder(world, job, found);
                    job.RefitLadderL = 1; // the finish pass fills the new column, paying from the ladders just taken down
                }
            }

            MarkOrClearStakes(world, job, pos, true); // up from the first dig: a stopped or cancelled run leaves a marked hole (a lined run takes them down at its finish)
            Tbm.Log.Out("Job " + job.Id + ": " + ShaftScan.Text(ShaftScan.FindNow(world, ShaftAim(p, digger.rotation.y))));
            Tbm.Log.Out($"Job {job.Id} started by digger entity {entityId} at {home}, shaft at {pos}, program '{program}'");
            NotifyInfo(ownerEntityId, refit ? "Refitting the shaft found here (" + found.Depth + " m deep): " + program : "Boring started: " + program + RigBonus.Roll(world, job, ShaftAim(p, digger.rotation.y)));
        }

        private const float RigSettleTime = 4f; // seconds the terrain mesh gets to catch up with a levelled pad

        private static readonly Dictionary<int, KeyValuePair<Vector3, float>> Settling = new Dictionary<int, KeyValuePair<Vector3, float>>(); // rig entity: its spot on the new ground, until when

        /// <summary>
        /// Puts rigs on their new ground. A turret only ever moves down, onto what its ray finds, and until the terrain mesh is rebuilt that
        /// is the old ground: a rig on a filled pad would sink back and end up buried.
        /// </summary>
        private static void SettleRigs(World world)
        {
            if (world == null || Settling.Count == 0)
            {
                return;
            }

            foreach (var id in new List<int>(Settling.Keys))
            {
                var spot = Settling[id].Key;
                var rig = world.GetEntity(id) as EntityShaftDigger;
                if (rig == null || Time.time > Settling[id].Value)
                {
                    Settling.Remove(id);
                }
                else if (Math.Abs(rig.position.y - spot.y) > 0.3f)
                {
                    rig.SetPosition(spot);
                    rig.transform.position = spot - Origin.position;
                }
            }
        }

        /// <summary>Sets the levelled pad (in the job's undo journal), or says why the ground is left as it is.</summary>
        private static void LevelPad(World world, BoreJob job, PadLevel.Plan pad)
        {
            if (pad.Problem != null)
            {
                Tbm.Log.Out($"Job {job.Id}: no pad levelled: {pad.Problem}");
                Notify(job.OwnerEntityId, "The ground was not levelled for the shaft cover: " + pad.Problem + ".");
                return;
            }

            if (pad.Changes.Count > 0)
            {
                Apply(job, pad.Changes);
            }

            Tbm.Log.Out($"Job {job.Id}: pad levelled at layer {pad.Level}: {pad.Cut} blocks cut, {pad.Filled} filled, {pad.Changes.Count} cells set");
        }

        /// <summary>Levels the ground over a shaft that is about to be dug upwards (hilltops come off first). False while the ground is not loaded.</summary>
        private static bool LevelForUpShaft(World world, BoreJob job, Vector3i pos)
        {
            var seg = job.Walker.SegIndex >= 0 && job.Walker.SegIndex < job.Program.Segments.Count ? job.Program.Segments[job.Walker.SegIndex] : null;
            if (seg == null || !seg.IsManhole || (seg.ManLining >= 0 ? seg.ManLining : job.BaseLining) <= 0)
            {
                return true; // no lid on this shaft
            }

            // never lower than a layer of rock over the hallway and its lining
            var pad = PadLevel.Make(world, pos.x, pos.z, GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(job.OwnerEntityId), pos.y + 4);
            if (!pad.Loaded)
            {
                return false;
            }

            if (seg.Length > 0 && pos.y + seg.Length + 3 < pad.Level)
            {
                return true; // it stops short of the surface
            }

            LevelPad(world, job, pad);
            return true;
        }

        /// <summary>The ground layer at a shaft's cell. An open hole has no ground in its middle, so the column scan would stop at the bottom of the hole (or 24 cells down); the ground just outside the ring is the surface: the lowest of the four cells 3 out, and the centre only if it is higher (a slope).</summary>
        internal static int ShaftSurface(World world, int sx, int sz, int y)
        {
            var surface = GroundTop(world, sx, sz);
            var rim = int.MaxValue;
            foreach (var d in new[] { new Vector2Int(3, 0), new Vector2Int(-3, 0), new Vector2Int(0, 3), new Vector2Int(0, -3) })
            {
                if (world.GetChunkFromWorldPos(new Vector3i(sx + d.x, y, sz + d.y)) != null)
                {
                    rim = Math.Min(rim, GroundTop(world, sx + d.x, sz + d.y));
                }
            }

            return rim != int.MaxValue && rim > surface ? rim : surface;
        }

        /// <summary>The cell the shaft of a rig standing at this position and facing this way is centred on, and the compass side it faces (0 N, 1 E, 2 S, 3 W).</summary>
        public static void ShaftCentre(Vector3 rig, float rotY, out int sx, out int sz, out int side)
        {
            side = ((Mathf.RoundToInt(rotY / 90f) % 4) + 4) % 4;
            var aim = ShaftAim(rig, rotY);
            sx = Mathf.FloorToInt(aim.x);
            sz = Mathf.FloorToInt(aim.y);
        }

        /// <summary>The exact point (x, z) the rig aims its shaft at: RigShaftOffset metres straight ahead of it, no snapping. The shaft is dug in the cell that contains it; the placement bonus measures from the point itself.</summary>
        public static Vector2 ShaftAim(Vector3 rig, float rotY)
        {
            var a = rotY * Mathf.Deg2Rad;
            return new Vector2(rig.x + Mathf.Sin(a) * RigShaftOffset, rig.z + Mathf.Cos(a) * RigShaftOffset);
        }

        private const float RigShaftOffset = 4.5f; // metres from the rig to the centre of its shaft (the shaft's ring reaches 2 out; 4.5 keeps it clear of the rig even on a diagonal)

        /// <summary>A deployable digger's job puts the cap on only when the dig is done (the drill pipe hangs through the hole until then): true while it still has to be built this tick.</summary>
        private static bool CapAtEnd(World world, BoreJob job)
        {
            if (job.MachineEntityId == 0 || job.ShaftCapY == int.MinValue || job.CapStage >= 3)
            {
                return false;
            }

            BuildCapStage(world, job);
            return true;
        }

        /// <summary>One deployable digger's drill, for drawing (RigDraw): where its rig stands, the cell its drill head is in, and whether the head is turning.</summary>
        public struct RigPose
        {
            public int EntityId;
            public Vector3 Rig;
            public Vector3i Head;
            public Vector3i Start;
            public bool Spinning;
        }

        /// <summary>The drills to draw: every deployable digger whose job is running, paused, blocked or stopped (a finished job has taken its pipe out again).</summary>
        public static List<RigPose> RigPoses(World world)
        {
            var list = new List<RigPose>();
            foreach (var j in Jobs.Values)
            {
                if (j.MachineEntityId == 0 || j.ParentId != 0 || j.State == JobState.Done || j.State == JobState.Aborted)
                {
                    continue;
                }

                var rig = world.GetEntity(j.MachineEntityId);
                if (rig == null)
                {
                    continue;
                }

                list.Add(new RigPose { EntityId = j.MachineEntityId, Rig = rig.position, Head = j.ConsolePos, Start = j.StartPos, Spinning = j.State == JobState.Running && !j.UpCapping && j.CapStage == 0 && string.IsNullOrEmpty(j.WaitingFor) });
            }

            return list;
        }

        /// <summary>True while a job is running or paused for this digger entity (it holds still then).</summary>
        public static bool EntityJobActive(int entityId)
        {
            foreach (var j in Jobs.Values)
            {
                if (j.MachineEntityId == entityId && j.ParentId == 0 && (j.State == JobState.Running || j.State == JobState.Paused))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Start a boring job whose machine is a TBM carrier vehicle (no console block).</summary>
        public static void StartCarrier(World world, int carrierId, string programText, int ownerEntityId, int supportEvery = 0, int torchEvery = 0, int lining = 0, int frame = 0, int size = 0, int tunnel = 0)
        {
            var vehicle = world.GetEntity(carrierId) as EntityVehicle;
            if (vehicle == null)
            {
                Notify(ownerEntityId, "The carrier is not available.");
                return;
            }

            foreach (var existing in new List<BoreJob>(Jobs.Values))
            {
                if (existing.CarrierId == carrierId && existing.ParentId == 0)
                {
                    if (!Halted(existing))
                    {
                        Notify(ownerEntityId, "The boring machine is already running.");
                        return;
                    }

                    Jobs.Remove(existing.Id); // a stopped program is replaced by the new one
                }
            }

            if (!BoreProgram.TryParse(programText, out var program, out var error))
            {
                Notify(ownerEntityId, "Invalid boring program: " + error);
                return;
            }

            var p = vehicle.position;
            var pos = new Vector3i(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y + 0.2f), Mathf.FloorToInt(p.z));
            // The carrier rests a cell or two behind the cutter when a program ends. A program started from there would dig those cells again and
            // its slope steps would fall out of step with the ramp before it, so start where the last program really ended.
            CarriedRamps carry;
            EnsureCarryLoaded();
            if (CarryOver.TryGetValue(carrierId, out carry) && Math.Abs(carry.End.x - pos.x) <= 3 && Math.Abs(carry.End.z - pos.z) <= 3 && Math.Abs(carry.End.y - pos.y) <= 2)
            {
                Tbm.Log.Out($"Carrier {carrierId} at {pos}: starting from the end of the last program at {carry.End}");
                pos = carry.End;
            }
            else
            {
                carry = null;
            }

            var fwd = vehicle.PhysicsTransform != null ? vehicle.PhysicsTransform.forward : vehicle.transform.forward;
            var yaw = (((Mathf.RoundToInt(Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg / 45f) % 8) + 8) % 8) * 45.0;
            if (BoreProfile.ForSize(size).Round)
            {
                var refusal = RoundBore.Refusal(program, yaw, tunnel & 15);
                if (refusal != null)
                {
                    Notify(ownerEntityId, refusal);
                    return;
                }
            }

            var job = new BoreJob
            {
                Id = nextId++,
                OwnerEntityId = ownerEntityId,
                ConsolePos = pos,
                Program = program,
                Walker = new PathWalker(program, new Cell(pos.x, pos.y, pos.z), yaw),
                NextStep = Time.time,
                CarrierId = carrierId,
                SupportEvery = Math.Max(0, Math.Min(supportEvery, 100)),
                TorchEvery = Math.Max(0, Math.Min(torchEvery, 100)),
                FrameMat = Math.Max(0, Math.Min(frame, 3)),
                Lining = Math.Max(0, Math.Min(lining, 2)),
                BaseLining = Math.Max(0, Math.Min(lining, 2)),
                Size = Math.Max(0, Math.Min(size, BoreProfile.LastSize)),
                TunnelLining = Math.Max(0, Math.Min(tunnel & 15, 2)),
                Bevel = ((tunnel >> 4) & 1) != 0,
                Profile = BoreProfile.ForSize(size),
            };
            Jobs[job.Id] = job;
            if (carry != null)
            {
                CarryOver.Remove(carrierId);
                SaveCarry();
                foreach (var kv in carry.Orders)
                {
                    var o = kv.Key;
                    o.ReleaseStep = job.Steps + kv.Value;
                    InsertByRelease(job, o);
                }

                if (carry.Orders.Count > 0)
                {
                    Tbm.Log.Out($"Job {job.Id} takes over {carry.Orders.Count} unfinished ramp orders from the previous program");
                }
            }

            UndoHistory.Begin(world, job);
            Tbm.Log.Out($"Job {job.Id} started with carrier {carrierId} at {pos}, heading {yaw:0}, program '{program}'");
            Tbm.Log.Out($"Job {job.Id} settings: size {job.Size}, tunnel lining {job.TunnelLining}, frame material {job.FrameMat}, shaft lining {job.Lining}, frames every {job.SupportEvery} m, torches every {job.TorchEvery} m");
            NotifyInfo(ownerEntityId, "Boring started: " + program);
        }

        /// <summary>True while a program is digging with this carrier (it must not be picked up then).</summary>
        public static bool CarrierBusy(int carrierId)
        {
            foreach (var job in Jobs.Values)
            {
                if (job.CarrierId == carrierId && job.ParentId == 0 && !Halted(job))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Halted(BoreJob job)
        {
            return job.State == JobState.Stopped || job.State == JobState.Blocked;
        }

        private static BoreJob HaltedJob(int carrierId, Vector3i pos)
        {
            BoreJob best = null;
            var bestDistSq = NearestStopRange * NearestStopRange;
            foreach (var job in Jobs.Values)
            {
                if (job.ParentId != 0 || !Halted(job))
                {
                    continue;
                }

                if (carrierId != 0)
                {
                    if (job.CarrierId == carrierId)
                    {
                        return job;
                    }

                    continue;
                }

                var d = job.Anchor - pos;
                var distSq = d.x * d.x + d.y * d.y + d.z * d.z;
                if (job.CarrierId == 0 && distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    best = job;
                }
            }

            return best;
        }

        private static int DistSq(Vector3i a, Vector3i b)
        {
            var d = a - b;
            return d.x * d.x + d.y * d.y + d.z * d.z;
        }

        private static readonly string[] Compass = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>Metres of tunnel a program digs (turn arcs counted, manholes skipped); known is false when a segment runs until stopped.</summary>
        public static long EstimateMetres(BoreProgram prog, out bool known)
        {
            long metres = 0;
            known = prog != null && prog.Segments.Count > 0;
            if (!known)
            {
                return 0;
            }

            foreach (var seg in prog.Segments)
            {

                if (seg.Disabled)

                {

                    continue;

                }

                if (seg.IsManhole)
                {
                    continue;
                }

                if (seg.Kind == SegmentKind.Turn)
                {
                    metres += (long)Math.Ceiling(seg.Radius * seg.Angle * Math.PI / 180.0);
                }
                else if (seg.Unlimited)
                {
                    known = false;
                }
                else
                {
                    metres += seg.Length;
                }
            }

            return metres;
        }

        /// <summary>One line describing a program: segments, tunnel length, turns, shafts and the net climb.</summary>
        public static string ProgramSummary(BoreProgram prog)
        {
            if (prog == null || prog.Segments.Count == 0)
            {
                return "Empty program.";
            }

            bool known;
            var metres = EstimateMetres(prog, out known);
            int turns = 0, shafts = 0;
            double climb = 0;
            foreach (var seg in prog.Segments)
            {
                if (seg.Disabled)
                {
                    continue;
                }

                if (seg.IsManhole)
                {
                    shafts++;
                }
                else if (seg.Kind == SegmentKind.Turn)
                {
                    turns++;
                }
                else if (seg.Kind == SegmentKind.Slope && seg.Length > 0)
                {
                    climb += (seg.Ascend ? 1 : -1) * (double)seg.Length * seg.Rise / seg.Run;
                }
            }

            var sb = new System.Text.StringBuilder();
            sb.Append(prog.Segments.Count).Append(prog.Segments.Count == 1 ? " segment" : " segments").Append(", ");
            sb.Append(known ? "about " + metres + " m" : "open-ended");
            if (turns > 0)
            {
                sb.Append(", ").Append(turns).Append(turns == 1 ? " turn" : " turns");
            }

            if (shafts > 0)
            {
                sb.Append(", ").Append(shafts).Append(shafts == 1 ? " shaft" : " shafts");
            }

            if (Math.Abs(climb) >= 0.5)
            {
                sb.Append(", net ").Append(climb > 0 ? "+" : "").Append((int)Math.Round(climb)).Append(" m height");
            }

            return sb.ToString();
        }

        /// <summary>
        /// A live line for the window's status strip: segment, distance, heading, level and what the machine waits for. Empty if
        /// nothing runs here. progress is 0..1 against the program's estimated length, or 0 if that is not known.
        /// </summary>
        public static string DescribeLive(int carrierId, Vector3i pos, out float progress)
        {
            progress = 0f;
            BoreJob found = null;
            foreach (var job in Jobs.Values)
            {
                if (job.ParentId != 0 || (job.State != JobState.Running && job.State != JobState.Paused))
                {
                    continue;
                }

                if (carrierId != 0 ? job.CarrierId == carrierId : job.CarrierId == 0 && DistSq(job.Anchor, pos) <= NearestStopRange * NearestStopRange)
                {
                    found = job;
                    break;
                }
            }

            if (found == null)
            {
                return "";
            }

            bool known;
            var total = EstimateMetres(found.Program, out known);
            if (known && total > 0)
            {
                progress = Math.Max(0f, Math.Min(1f, found.Steps / (float)total));
            }

            var seg = Math.Min(found.Walker.SegIndex + 1, found.Program.Segments.Count);
            var heading = Compass[((int)Math.Round(found.Walker.Yaw / 45.0) % 8 + 8) % 8];
            var line = (found.State == JobState.Paused ? "PAUSED" : "RUNNING") + "  segment " + seg + "/" + found.Program.Segments.Count + "  "
                + found.Steps + (known ? "/" + total : "") + " m  heading " + heading + "  level y" + found.Walker.Current.Y;
            if (found.WaitForId != 0)
            {
                line += "\nShaft drill at work beside the tunnel.";
            }
            else if (!string.IsNullOrEmpty(found.WaitingFor))
            {
                line += "\nWaiting: " + found.WaitingFor;
            }

            return line;
        }

        /// <summary>Which button the shaft panel shows for the digger at this position: 0 Start (idle), 1 Stop (running or paused), 2 Resume and Discard (stopped or blocked).</summary>
        public static int RigButton(Vector3i pos, int entityId = 0)
        {
            if (Tbm.Joined)
            {
                return RigNet.Button(pos, entityId);
            }

            BoreJob job = null;
            if (entityId != 0)
            {
                foreach (var j in Jobs.Values)
                {
                    if (j.MachineEntityId == entityId && j.ParentId == 0)
                    {
                        job = j;
                    }
                }
            }
            else
            {
                job = FindJob(pos, 0);
            }

            if (job == null || job.State == JobState.Done || job.State == JobState.Aborted)
            {
                return 0;
            }

            return Halted(job) ? 2 : 1;
        }

        /// <summary>The job of the console block at exactly this position (a stand-alone digger's or a tunnel's shaft drill's), or null.</summary>
        public static BoreJob JobAtConsole(Vector3i pos)
        {
            return FindJob(pos, 0);
        }

        /// <summary>One short line on what the shaft digger at this position is doing (child jobs included), and how far along it is (0..1, or 0 when unknown).</summary>
        public static string DescribeShaft(Vector3i pos, out float progress, int entityId = 0)
        {
            if (Tbm.Joined)
            {
                return RigNet.State(pos, entityId, out progress);
            }

            progress = 0f;
            var job = ShaftJob(pos, entityId);
            if (job == null)
            {
                return "Idle";
            }

            bool known;
            var total = EstimateMetres(job.Program, out known);
            if (known && total > 0)
            {
                progress = Math.Max(0f, Math.Min(1f, job.Steps / (float)total));
            }

            var reach = job.ShaftLo != int.MaxValue ? "  y" + job.ShaftLo + " to y" + job.ShaftHi : "";
            switch (job.State)
            {
                case JobState.Running:
                    return (string.IsNullOrEmpty(job.WaitingFor) ? "Digging " : "Waiting: " + job.WaitingFor + " ") + job.Steps + (known ? "/" + total : "") + " m" + reach;
                case JobState.Paused:
                    return "Paused " + job.Steps + " m" + reach;
                case JobState.Blocked:
                    return "Blocked: " + job.Reason;
                case JobState.Stopped:
                    return "Stopped after " + job.Steps + " m";
                case JobState.Done:
                    return "Done " + job.Steps + " m";
                default:
                    return "Ended " + job.Steps + " m";
            }
        }

        /// <summary>The status light of a carrier's row: 0 idle, 1 boring, 2 waiting, paused or stopped part way, 3 blocked.</summary>
        public static int CarrierLed(int carrierId)
        {
            foreach (var j in Jobs.Values)
            {
                if (j.CarrierId == carrierId && j.ParentId == 0)
                {
                    return JobLed(j);
                }
            }

            return 0;
        }

        /// <summary>The status light of a shaft digger's row (see <see cref="CarrierLed"/>).</summary>
        public static int ShaftLed(Vector3i pos, int entityId = 0)
        {
            if (Tbm.Joined)
            {
                return RigNet.Led(pos, entityId);
            }

            var job = ShaftJob(pos, entityId);
            return job == null ? 0 : JobLed(job);
        }

        /// <summary>The job of a shaft digger: a deployable rig is found by its entity (its position moves with the entity, the job's does not), a console block by its position.</summary>
        private static BoreJob ShaftJob(Vector3i pos, int entityId)
        {
            if (entityId != 0)
            {
                BoreJob byEntity = null;
                foreach (var j in Jobs.Values)
                {
                    if (j.MachineEntityId == entityId && j.ParentId == 0)
                    {
                        byEntity = j;
                    }
                }

                return byEntity ?? FindJob(pos, 0);
            }

            return FindJob(pos, 0);
        }

        private static int JobLed(BoreJob j)
        {
            switch (j.State)
            {
                case JobState.Running: return string.IsNullOrEmpty(j.WaitingFor) ? 1 : 2;
                case JobState.Paused:
                case JobState.Stopped: return 2;
                case JobState.Blocked: return 3;
                default: return 0;
            }
        }

        /// <summary>
        /// Which main button the carrier panel shows: 0 Start (idle), 1 Stop (running or paused), 2 Resume and Discard (stopped or blocked). A carrier's job is found by its carrier id
        /// (<see cref="RigButton"/> finds a digger rig's by its entity); a console block's by its position.
        /// </summary>
        public static int ControlState(int carrierId, Vector3i pos)
        {
            if (carrierId == 0)
            {
                return RigButton(pos);
            }

            foreach (var j in Jobs.Values)
            {
                if (j.CarrierId == carrierId && j.ParentId == 0 && j.State != JobState.Done && j.State != JobState.Aborted)
                {
                    return Halted(j) ? 2 : 1;
                }
            }

            return 0;
        }

        /// <summary>One short line on what the carrier is doing, and 1 when it needs attention (a blocked job), else 0.</summary>
        public static string DescribeCarrier(int carrierId, out int attention)
        {
            attention = 0;
            foreach (var j in Jobs.Values)
            {
                if (j.CarrierId != carrierId || j.ParentId != 0)
                {
                    continue;
                }

                switch (j.State)
                {
                    case JobState.Running: return string.IsNullOrEmpty(j.WaitingFor) ? "boring " + j.Steps + " m" : "waiting: " + j.WaitingFor;
                    case JobState.Paused: return "paused at " + j.Steps + " m";
                    case JobState.Blocked: attention = 1; return "blocked: " + j.Reason;
                    case JobState.Stopped: return "stopped at " + j.Steps + " m";
                    case JobState.Done: return "done, " + j.Steps + " m";
                    default: return "ended at " + j.Steps + " m";
                }
            }

            return "idle";
        }

        /// <summary>Text for the program window when a stopped or blocked program is waiting for a resume or a clear; empty if none.</summary>
        public static string DescribeHalted(int carrierId, Vector3i pos)
        {
            var job = HaltedJob(carrierId, pos);
            if (job == null)
            {
                return "";
            }

            return (job.State == JobState.Blocked ? "Blocked" : "Stopped") + " after " + job.Steps + " m (segment " + Math.Min(job.Walker.SegIndex + 1, job.Program.Segments.Count) + " of " + job.Program.Segments.Count + "): " + job.Reason + ". Resume continues, Clear discards, Undo restores the ground, Start begins a new program.";
        }

        /// <summary>Continue a stopped or blocked program where it left off.</summary>
        public static void Resume(int carrierId, Vector3i pos, int ownerEntityId, string programText = "")
        {
            var job = HaltedJob(carrierId, pos);
            if (job == null)
            {
                Notify(ownerEntityId, "There is no stopped program to resume.");
                return;
            }

            var world = GameManager.Instance?.World;
            if (world == null)
            {
                return;
            }

            if (job.CarrierId != 0)
            {
                var vehicle = world.GetEntity(job.CarrierId) as EntityVehicle;
                if (vehicle == null)
                {
                    Notify(ownerEntityId, "The carrier is not available.");
                    return;
                }

                if ((vehicle.position - job.ConsolePos.ToVector3Center()).sqrMagnitude > 36f)
                {
                    Notify(ownerEntityId, "Move the carrier back to where it stopped (" + job.ConsolePos + ") to resume.");
                    return;
                }
            }

            // The window may have switched segments on or off while the job was stopped: take those flags over (same list of segments only).
            BoreProgram edited;
            string editError;
            if (!string.IsNullOrEmpty(programText) && BoreProgram.TryParse(programText, out edited, out editError) && edited.Segments.Count == job.Program.Segments.Count)
            {
                for (var i = 0; i < edited.Segments.Count; i++)
                {
                    job.Program.Segments[i].Disabled = edited.Segments[i].Disabled;
                }

                job.Walker.SkipDisabled();
            }

            Seen.Remove(job.Id);
            job.State = JobState.Running;
            job.Reason = "";
            job.WaitingFor = "";
            job.MissingTicks = 0;
            job.NextStep = Time.time;
            AddEvent("Job " + job.Id + " resumed by player at " + job.Steps + " m");
            Tbm.Log.Out($"Job {job.Id} resumed by player after {job.Steps} steps");
            NotifyInfo(ownerEntityId, "Boring resumed.");
        }

        /// <summary>Picking a rig up: its stopped or blocked job is discarded (the pipe goes back into the rig's storage, the hole stays as it is). Returns how many jobs went.</summary>
        public static int DiscardHaltedForRig(int entityId)
        {
            var n = 0;
            foreach (var job in new List<BoreJob>(Jobs.Values))
            {
                if (job.MachineEntityId != entityId || job.ParentId != 0 || !Halted(job))
                {
                    continue;
                }

                if (GameManager.Instance?.World != null)
                {
                    RigPipe.Return(GameManager.Instance.World, job);
                }

                Jobs.Remove(job.Id);
                AddEvent("Job " + job.Id + " discarded when the rig was picked up, after " + job.Steps + " m");
                Tbm.Log.Out($"Job {job.Id} discarded: the rig was picked up while it was stopped");
                n++;
            }

            return n;
        }

        /// <summary>Throw away a stopped or blocked program.</summary>
        public static void ClearHalted(int carrierId, Vector3i pos, int ownerEntityId)
        {
            var job = HaltedJob(carrierId, pos);
            if (job == null)
            {
                Notify(ownerEntityId, "There is no stopped program to clear.");
                return;
            }

            if (job.MachineEntityId != 0 && GameManager.Instance?.World != null)
            {
                RigPipe.Return(GameManager.Instance.World, job);
            }

            Jobs.Remove(job.Id);
            AddEvent("Job " + job.Id + " cleared by player after " + job.Steps + " m");
            Tbm.Log.Out($"Job {job.Id} cleared by player");
            NotifyInfo(ownerEntityId, "Stopped program cleared.");
        }

        public static void StopCarrier(int carrierId)
        {
            foreach (var job in new List<BoreJob>(Jobs.Values))
            {
                if (job.CarrierId == carrierId)
                {
                    Stop(job.ConsolePos, job);
                    return;
                }
            }
        }

        public static void Stop(Vector3i pos)
        {
            Stop(pos, null);
        }

        private static void Stop(Vector3i pos, BoreJob given)
        {
            var job = given ?? FindJob(pos, NearestStopRange);
            if (job == null)
            {
                Tbm.Log.Out($"Stop requested at {pos}: no running job nearby");
                return;
            }

            if (job.ParentId != 0 || job.State == JobState.Stopped || job.State == JobState.Blocked)
            {
                if (job.MachineEntityId != 0 && GameManager.Instance?.World != null)
                {
                    RigPipe.Return(GameManager.Instance.World, job); // clearing a stopped rig job draws its pipe up
                }

                Jobs.Remove(job.Id);
            }
            else
            {
                job.State = JobState.Stopped; // kept: Resume continues where it left off, Clear discards it
                job.Reason = "stopped by the player";
                UndoHistory.Close(job.Id, "Stopped: stopped by the player");
                job.WaitForId = 0;
            }

            // A deployable rig's stopped job stays as it is, so Resume carries on: the hole stays open with the pipe in it and no lid, floor or ladder pass is built
            // (that is the job's end; FinishShaft would also reset the shaft's state and break the resume). Clearing it leaves the open hole as it is.
            if (job.MachineEntityId == 0)
            {
                RemoveShaftMachine(job);
                if (job.ManholeFace >= 0)
                {
                    FinishShaft(job);
                }
            }

            foreach (var child in new List<BoreJob>(Jobs.Values))
            {
                if (child.ParentId == job.Id)
                {
                    Jobs.Remove(child.Id);
                    RemoveShaftMachine(child);
                    if (child.ManholeFace >= 0)
                    {
                        FinishShaft(child);
                    }
                }
            }

            AddEvent("Job " + job.Id + " stopped by player after " + job.Steps + " m");
            Tbm.Log.Out($"Job {job.Id} stopped by player after {job.Steps} steps (requested at {pos})");
            NotifyInfo(job.OwnerEntityId, "Boring stopped after " + job.Steps + " m.");
        }

        /// <summary>The console moves every step, so a command can carry a stale position: match exactly, else the nearest job in range.</summary>
        private static BoreJob FindJob(Vector3i pos, int range)
        {
            BoreJob best = null;
            var bestDistSq = range * range;
            foreach (var job in Jobs.Values)
            {
                var d = job.Anchor - pos;
                var distSq = d.x * d.x + d.y * d.y + d.z * d.z;
                if (distSq == 0)
                {
                    return job;
                }

                if (distSq <= bestDistSq && range > 0)
                {
                    bestDistSq = distSq;
                    best = job;
                }
            }

            return best;
        }

        public static void OnGameUpdate(ref ModEvents.SGameUpdateData _data)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            SettleRigs(GameManager.Instance.World);

            if ((dirty || UndoHistory.Dirty || Jobs.Count > 0) && Time.time - lastSave >= SaveInterval)
            {
                Save();
            }

            // the game builds collision meshes in chunks only round entities, and an unloaded carrier is none: while a job waits for its carrier to come back, build them everywhere
            var waitingNow = Time.time - lastWaitAt < 3f || FarLook.AnyPending;
            if (waitingNow && ChunkManager.GenerateCollidersOnlyAroundEntites)
            {
                ChunkManager.GenerateCollidersOnlyAroundEntites = false;
                collidersFlagChanged = true;
                Tbm.Log.Out($"A carrier is to be made again: collision meshes are built in all observed chunks until it is back");
            }
            else if (!waitingNow && collidersFlagChanged)
            {
                ChunkManager.GenerateCollidersOnlyAroundEntites = true;
                collidersFlagChanged = false;
            }

            var world = GameManager.Instance?.World;
            if (world == null)
            {
                return;
            }

            if (pendingDoors.Count > 0)
            {
                TickDoors(world);
            }

            if (Jobs.Count > 0 || Anchors.Count > 0)
            {
                SyncAnchors();
            }

            CarrierDrive.ServerUpdate(world); // before the no-jobs return: a rider still has to hear that the last job ended

            if (Jobs.Count == 0)
            {
                return;
            }

            Finished.Clear();
            var snapshot = new List<BoreJob>(Jobs.Values);
            foreach (var job in snapshot)
            {
                if (Time.time < job.NextStep)
                {
                    continue;
                }

                if (Halted(job))
                {
                    continue; // stopped or blocked: waits for Resume or Clear
                }

                job.NextStep = Time.time + StepSeconds(job);
                Tick(world, job);
                for (var more = 0; more < 24 && job.Refit && job.State == JobState.Running && string.IsNullOrEmpty(job.WaitingFor); more++)
                {
                    Tick(world, job); // the open layers of a refit go by without the drill's pace
                }
                if (job.State == JobState.Done || job.State == JobState.Blocked || job.State == JobState.Aborted)
                {
                    if (!(job.State == JobState.Blocked && job.ParentId == 0))
                    {
                        Finished.Add(job.Id);
                    }

                    AddEvent("Job " + job.Id + " " + job.State + " after " + job.Steps + " m: " + job.Reason);
                    Tbm.Log.Out($"Job {job.Id} {job.State} after {job.Steps} steps: {job.Reason}");
                    (job.State == JobState.Done ? (Action<int, string>)NotifyInfo : Notify)(job.OwnerEntityId, $"Boring {job.State.ToString().ToLowerInvariant()}: {job.Reason} ({job.Steps} m)" + (job.State == JobState.Blocked && job.ParentId == 0 ? ". Resume or clear it in the program window." : ""));
                }
            }

            foreach (var id in Finished)
            {
                Jobs.Remove(id);
            }
        }

        private const string StorageOpen = "its storage to be closed";

        private static void Tick(World world, BoreJob job)
        {
            var near = AnyPlayerNear(world, job.ConsolePos) || Anchors.ContainsKey(job.Id);
            if (!near && job.State == JobState.Running)
            {
                job.State = JobState.Paused;
                AddEvent("Job " + job.Id + " paused: no player nearby");
                Tbm.Log.Out($"Job {job.Id} paused: no player within {PauseRange:0} m");
                return;
            }

            if (!near)
            {
                return;
            }

            if (job.State == JobState.Paused)
            {
                job.State = JobState.Running;
                AddEvent("Job " + job.Id + " resumed");
                Tbm.Log.Out($"Job {job.Id} resumed");
            }

            Step(world, job);
        }

        private static bool AnyPlayerNear(World world, Vector3i pos)
        {
            // Horizontal distance only: chunks load as whole columns, so a player standing at the top of a deep shaft keeps
            // the drill at the bottom running without having to follow it down.
            var center = pos.ToVector3Center();
            foreach (var player in world.Players.list)
            {
                if (player == null || player.IsDead())
                {
                    continue;
                }

                var dx = player.position.x - center.x;
                var dz = player.position.z - center.z;
                if (dx * dx + dz * dz <= PauseRange * PauseRange)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Floor and ceiling ramp orders still waiting when a carrier program ends: the last run of a slope is only partly dug, so only part of
        /// its pieces could be placed. The next program that starts at the same spot takes them over and finishes the ramp as it digs those cells.
        /// </summary>
        private sealed class CarriedRamps
        {
            public Vector3i End;
            public readonly List<KeyValuePair<SupplyOrder, int>> Orders = new List<KeyValuePair<SupplyOrder, int>>(); // order, steps still to dig before it is due
        }

        private static readonly Dictionary<int, CarriedRamps> CarryOver = new Dictionary<int, CarriedRamps>();
        private static string carryLoadedFrom = "";

        private static string CarryPath { get { return System.IO.Path.Combine(Tbm.SaveDir, "TunnelBoringMod.carry.txt"); } }

        /// <summary>Unfinished ramps survive a relog: they are kept in a small text file in the save folder (one line per carrier).</summary>
        private static void EnsureCarryLoaded()
        {
            var path = CarryPath;
            if (carryLoadedFrom == path)
            {
                return;
            }

            carryLoadedFrom = path;
            CarryOver.Clear();
            try
            {
                if (!System.IO.File.Exists(path))
                {
                    return;
                }

                foreach (var line in System.IO.File.ReadAllLines(path))
                {
                    var parts = line.Split(';');
                    if (parts.Length < 3)
                    {
                        continue;
                    }

                    var end = parts[1].Split(',');
                    var carried = new CarriedRamps { End = new Vector3i(int.Parse(end[0]), int.Parse(end[1]), int.Parse(end[2])) };
                    for (var i = 2; i < parts.Length; i++)
                    {
                        var f = parts[i].Split(',');
                        if (f.Length < 9)
                        {
                            continue;
                        }

                        var o = new SupplyOrder
                        {
                            Cell = new Vector3i(int.Parse(f[0]), int.Parse(f[1]), int.Parse(f[2])),
                            Step = new Vector3i(int.Parse(f[3]), 0, int.Parse(f[4])),
                            RampRun = int.Parse(f[5]),
                            RampAscend = f[6] == "1",
                            RampCeiling = f[7] == "1",
                            FloorRamp = true,
                        };
                        carried.Orders.Add(new KeyValuePair<SupplyOrder, int>(o, int.Parse(f[8])));
                    }

                    CarryOver[int.Parse(parts[0])] = carried;
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not read the unfinished ramps: {e.Message}");
            }
        }

        private static void SaveCarry()
        {
            try
            {
                var lines = new List<string>();
                foreach (var kv in CarryOver)
                {
                    var sb = new System.Text.StringBuilder();
                    sb.Append(kv.Key).Append(';').Append(kv.Value.End.x).Append(',').Append(kv.Value.End.y).Append(',').Append(kv.Value.End.z);
                    foreach (var ord in kv.Value.Orders)
                    {
                        var o = ord.Key;
                        sb.Append(';').Append(o.Cell.x).Append(',').Append(o.Cell.y).Append(',').Append(o.Cell.z).Append(',').Append(o.Step.x).Append(',').Append(o.Step.z)
                            .Append(',').Append(o.RampRun).Append(',').Append(o.RampAscend ? 1 : 0).Append(',').Append(o.RampCeiling ? 1 : 0).Append(',').Append(ord.Value);
                    }

                    lines.Add(sb.ToString());
                }

                System.IO.File.WriteAllLines(CarryPath, lines.ToArray());
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not save the unfinished ramps: {e.Message}");
            }
        }

        /// <summary>True while the program with this root job id is still running or paused (not finished, stopped or blocked).</summary>
        public static bool IsRunning(int rootId)
        {
            BoreJob job;
            return Jobs.TryGetValue(rootId, out job) && (job.State == JobState.Running || job.State == JobState.Paused);
        }

        private static void Finish(BoreJob job, JobState state, string reason)
        {
            if (job.MachineEntityId != 0 && GameManager.Instance?.World != null)
            {
                RigPipe.Return(GameManager.Instance.World, job); // the pipe is drawn up again
            }

            if (job.ParentId == 0)
            {
                UndoHistory.Close(job.Id, state + ": " + reason);
                ProjectRecords.End();
            }

            if (job.CarrierId != 0 && job.ParentId == 0)
            {
                EnsureCarryLoaded();
                CarryOver.Remove(job.CarrierId);
                var carried = new CarriedRamps { End = job.ConsolePos };
                foreach (var o in job.SupplyQueue)
                {
                    if (o.FloorRamp && o.ReleaseStep > job.Steps)
                    {
                        carried.Orders.Add(new KeyValuePair<SupplyOrder, int>(o, o.ReleaseStep - job.Steps));
                    }
                }

                CarryOver[job.CarrierId] = carried; // also without ramp orders: it remembers where the cutter really ended
                SaveCarry();
            }

            if (job.CarrierId != 0 && job.SupplyQueue.Count > 0)
            {
                var world = GameManager.Instance?.World;
                var vehicle = world?.GetEntity(job.CarrierId) as EntityVehicle;
                if (vehicle != null)
                {
                    ProcessSupplies(world, job, vehicle, true); // the last frames behind the machine
                }

                job.SupplyQueue.Clear();
            }

            RemoveShaftMachine(job);
            if (job.ManholeFace >= 0)
            {
                FinishShaft(job);
            }

            job.State = state;
            job.Reason = reason;
        }

        private static void Step(World world, BoreJob job)
        {
            var pos = job.ConsolePos;
            if (world.GetChunkFromWorldPos(pos) == null)
            {
                return; // chunk not loaded: wait
            }

            var consoleBv = world.GetBlock(pos);
            EntityVehicle carrier = null;
            if (job.CarrierId != 0)
            {
                carrier = world.GetEntity(job.CarrierId) as EntityVehicle;
                if (carrier == null)
                {
                    // Saved as unloaded by the game's VehicleManager: it makes the vehicle again once the chunk area round it has its collision meshes, which takes a while after a load. Wait for it.
                    var vm = VehicleManager.Instance;
                    var waiting = vm != null ? vm.vehiclesUnloaded.Find(e => e.id == job.CarrierId) : null;
                    if (waiting != null)
                    {
                        job.MissingTicks = 0;
                        LogWaiting(world, job, waiting.pos);
                        return;
                    }

                    // Unloaded with its chunk, or picked up. Give it a few seconds, then give up.
                    job.MissingTicks++;
                    if (job.MissingTicks > 20)
                    {
                        Finish(job, JobState.Aborted, "the carrier was removed");
                    }

                    return;
                }

                job.MissingTicks = 0;
                CarrierDrive.Bind(job, carrier);
            }
            else if (job.MachineEntityId != 0)
            {
                var machine = world.GetEntity(job.MachineEntityId) as EntityShaftDigger;
                if (machine == null)
                {
                    job.MissingTicks++;
                    if (job.MissingTicks > 20)
                    {
                        Finish(job, JobState.Aborted, "the digger was removed");
                    }

                    return;
                }

                job.MissingTicks = 0;

                // A joined player with the storage open sends their copy of it back, which would undo what the rig put in or took out meanwhile: it waits.
                if (LockManager.Instance.IsLockedServer(machine, 0) && !LockManager.Instance.IsLockedByLocalPlayer(machine))
                {
                    job.WaitingFor = StorageOpen;
                    return;
                }

                if (job.WaitingFor == StorageOpen)
                {
                    job.WaitingFor = "";
                }
            }
            else if (!(consoleBv.Block is BlockShaftDigger))
            {
                var belowPos = new Vector3i(pos.x, pos.y - 1, pos.z);
                Tbm.Log.Warning($"Job {job.Id}: console missing at {pos}; block there: {(consoleBv.isair ? "air" : consoleBv.Block.GetBlockName())}; below: {(world.GetChunkFromWorldPos(belowPos) == null ? "unloaded" : world.GetBlock(belowPos).isair ? "air" : world.GetBlock(belowPos).Block.GetBlockName())}; support voxels placed so far: {job.SupportBlocks}");
                Finish(job, JobState.Aborted, "the console was removed");
                return;
            }

            if (job.Steps >= MaxSteps)
            {
                Finish(job, JobState.Done, "reached the maximum job length");
                return;
            }

            if (job.WaitForId != 0)
            {
                if (Jobs.ContainsKey(job.WaitForId))
                {
                    return; // the shaft is being drilled; the tunnel resumes when it is done
                }

                job.WaitForId = 0;
            }

            if (job.UpCapping)
            {
                if (job.CapStage < 3)
                {
                    BuildCapStage(world, job); // footings, edges, lid: one stage per tick
                    return;
                }

                job.UpCapping = false;
                Finish(job, JobState.Done, "reached the surface");
                return;
            }

            if (carrier != null && !ProcessSupplies(world, job, carrier, false))
            {
                return; // waiting for wood or torches in the carrier's storage
            }

            if (!job.Pending.HasValue)
            {
                // A manhole in a tunnel program is drilled by its own shaft job beside the tunnel. The walker stops in front
                // of it (a manhole as the very first segment of a console job still runs in place).
                job.Walker.StopAtManhole = job.ParentId == 0 && (job.Walker.CellsWalked > 0 || job.CarrierId != 0);
                if (!job.Walker.TryNext(out var cell))
                {
                    if (job.Walker.Done)
                    {
                        if (CapAtEnd(world, job))
                        {
                            return;
                        }

                        Finish(job, JobState.Done, "program complete");
                        return;
                    }

                    if (TrySpawnShaft(world, job, job.Program.Segments[job.Walker.SegIndex], out var nudge))
                    {
                        job.Walker.SkipSegment();
                        return;
                    }

                    if (!nudge)
                    {
                        return;
                    }

                    // The hallway would break out into the open tunnel (right after a bend): bore one more cell along the heading and look again.
                    cell = job.Walker.Nudge();
                    job.Nudged++;
                    Tbm.Log.Out($"Job {job.Id}: shaft hallway would open into the tunnel, boring on one cell ({job.Nudged}/{MaxNudge})");
                }

                job.Pending = cell;
                job.PendingManhole = job.Walker.LastWasManhole;
                job.PendingDown = job.Walker.LastManholeDown;
            }
            var next = new Vector3i(job.Pending.Value.X, job.Pending.Value.Y, job.Pending.Value.Z);
            var manhole = job.PendingManhole;
            var down = manhole && job.PendingDown;

            // A shaft is lined in one final pass (bottom to top) once its segment ends. Lining rock that sits under
            // already-placed blocks makes the stability system collapse them, so nothing is lined while digging.
            if (!manhole && job.ManholeFace >= 0)
            {
                FinishShaft(job);
            }

            var profile = manhole ? BoreProfile.Bore3 : job.Profile; // shafts are always 3x3
            var surf = int.MaxValue;
            var atSurface = false;
            if (manhole)
            {
                if (job.ManholeFace < 0)
                {
                    if (!down && job.RefitFace < 0 && !LevelForUpShaft(world, job, pos))
                    {
                        return; // chunk not loaded: wait
                    }

                    // Square to the compass. An existing ladder next to us (a box we are continuing from) decides the side; else the tunnel heading, snapped.
                    job.ManholeFace = job.RefitFace >= 0 ? job.RefitFace : DetectFace(world, pos, job.Walker.Yaw);
                    var around = new Dictionary<string, int>(); // diagnostic: what the shaft cuts through (built blocks fall into it when their support is dug away)
                    for (var dy = -2; dy <= 8; dy++)
                    {
                        for (var dx = -2; dx <= 2; dx++)
                        {
                            for (var dz = -2; dz <= 2; dz++)
                            {
                                var ac = new Vector3i(pos.x + dx, pos.y + dy, pos.z + dz);
                                var an = world.GetChunkFromWorldPos(ac) == null ? "(unloaded)" : BlockName(world, ac);
                                around[an] = around.TryGetValue(an, out var n0) ? n0 + 1 : 1;
                            }
                        }
                    }

                    Tbm.Log.Out($"Job {job.Id}: shaft starts at {pos}; blocks within 2 m sideways, 2 below to 8 above: " + string.Join(", ", around.Select(kv => kv.Key + " x" + kv.Value).ToArray()));
                    var manSeg = job.Walker.SegIndex >= 0 && job.Walker.SegIndex < job.Program.Segments.Count ? job.Program.Segments[job.Walker.SegIndex] : null;
                    job.Lining = manSeg != null && manSeg.IsManhole && manSeg.ManLining >= 0 ? manSeg.ManLining : job.BaseLining;
                    job.LadderL = manSeg != null && manSeg.Levels.Exists(lv => lv.ExitOn(job.ManholeFace) != null) ? 1 : 0; // the ladder moves to the corner so it never stands in front of a doorway
                    if (job.RefitFace >= 0)
                    {
                        job.LadderL = job.RefitLadderL; // a shaft that is already dug keeps the ladder where it is
                    }

                    var hallWall = job.HallLen > 0 ? job.HallFace : -1; // a shaft off a tunnel: its hallway takes a wall too
                    job.Round = job.RefitFace >= 0 ? job.RefitRound && job.Lining > 0 : RoundShaft.Plans(manSeg, job.BaseLining) && RoundShaft.FreeWall(0, manSeg, hallWall) >= 0;
                    job.RoundLadder = RoundShaft.LadderName;
                    if (job.Round)
                    {
                        if (job.RefitFace < 0)
                        {
                            job.LadderL = 0; // a round wall has no corner: the ladder takes a wall without a doorway instead
                            job.ManholeFace = Math.Max(0, RoundShaft.FreeWall(hallWall >= 0 ? (hallWall + 2) % 4 : job.ManholeFace, manSeg, hallWall)); // off a tunnel: face the hallway if that wall is free
                        }

                        Tbm.Log.Out($"Job {job.Id}: round shaft, ladder {job.RoundLadder}, wall side {job.ManholeFace}");
                    }
                }

                if (down && next.y < MinY)
                {
                    if (job.ShaftHi < job.ShaftLo)
                    {
                        // Bedrock is too close to dig any shaft: close it as a lined chamber, so the hallway is still lined and the door still fitted.
                        job.ShaftLo = pos.y;
                        job.ShaftHi = pos.y + 1;
                        var room = new List<BlockChangeInfo>();
                        for (var l = -1; l <= 1; l++)
                        {
                            for (var u = -1; u <= 1; u++)
                            {
                                for (var y = pos.y; y <= pos.y + 1; y++)
                                {
                                    var rc = ShaftCell(pos, job.ManholeFace, l, u, y);
                                    if (world.GetChunkFromWorldPos(rc) == null)
                                    {
                                        continue;
                                    }

                                    var rbv = world.GetBlock(rc);
                                    if (IsSolidGround(rbv) && !(rbv.Block is BlockShaftDigger) && !IsLiningBlock(rbv) && (rbv.Block.blockMaterial == null || rbv.Block.blockMaterial.id != "Mbedrock"))
                                    {
                                        room.Add(new BlockChangeInfo(rc, BlockValue.Air, MarchingCubes.DensityAir));
                                    }
                                }
                            }
                        }

                        if (room.Count > 0)
                        {
                            Apply(job, room); // the chamber itself: the machine never got to dig it
                        }

                        Notify(job.OwnerEntityId, "Bedrock is too close for a shaft here: finished as a lined chamber with its hallway and door.");
                    }

                    if (CapAtEnd(world, job))
                    {
                        return;
                    }

                    Finish(job, JobState.Done, "reached the bedrock layer");
                    return;
                }

                if (down && job.ShaftCapY == int.MinValue && FromTunnel(job))
                {
                    // Dug down from inside a tunnel: the lid and hatch go over the shaft at the tunnel floor, so the chamber at the
                    // top of the shaft gets the manhole. Nothing is dug or built up to the surface.
                    job.ShaftCapY = job.HallY;
                }

                if (!down || job.ShaftCapY == int.MinValue)
                {
                    // Ground level = the real ground block under the machine's own (centre) column, so on a slope the
                    // cover sits on the ground where the shaft is, never floating above it. GetHeight is the layer of the
                    // topmost non-air block (plants and grass included), so GroundTop walks down to solid ground.
                    if (world.GetChunkFromWorldPos(next) == null)
                    {
                        return; // chunk not loaded: wait
                    }

                    var topLayer = FootprintTop(world, next, job.ManholeFace);
                    if (topLayer < 0)
                    {
                        return; // chunk not loaded: wait
                    }

                    if (down)
                    {
                        job.ShaftCapY = topLayer + 1; // plate layer: it lies on solid blocks in the top ground layer, so the plates are flush with the highest ground; the ladder reaches the layer below
                    }
                    else
                    {
                        surf = topLayer; // dig the interior up through the top ground layer; the plates lie on top of it
                        atSurface = next.y + profile.Height - 1 >= surf;
                        if (atSurface)
                        {
                            job.ShaftCapY = topLayer + 1;
                        }
                    }
                }
            }

            if (manhole && down && job.ShaftCapY != int.MinValue && job.CapStage < 3 && job.MachineEntityId == 0 && pos.y <= job.ShaftCapY - 2)
            {
                // The hole is open under the cover layer: build the cap now, one stage per tick (footings, edges, lid),
                // before digging any deeper, so it never has to stand over rock that is still being removed.
                BuildCapStage(world, job);
                return;
            }

            // a breaching slope (token ends in b) is an open cut where the rock over the roof is thin, and a climb goes on until its floor is level with the ground
            var stepSeg = job.Walker.StepSegment;
            var breach = !manhole && stepSeg != null && stepSeg.Kind == SegmentKind.Slope && stepSeg.Breach;
            if (!manhole && !breach && next.y > pos.y && world.GetChunkFromWorldPos(next) != null && GroundTop(world, next.x, next.z) < next.y + profile.Height + 1
                && EndSlope(job, pos, "the surface"))
            {
                return; // a climb stops while a layer of rock is still left over the ceiling
            }

            if (breach && next.y > pos.y && world.GetChunkFromWorldPos(next) != null && CutTop(world, job, next.x, next.z) < next.y
                && EndSlope(job, pos, "the surface (breached)"))
            {
                return; // the floor has come up level with the ground: the way out
            }

            if (!manhole && world.GetChunkFromWorldPos(next) != null && (breach ? CutTop(world, job, next.x, next.z) : GroundTop(world, next.x, next.z)) < next.y - 2)
            {
                if (EndSlope(job, pos, "the surface"))
                {
                    return;
                }

                // Out the other side of the hill: no ground at the machine's level. Stop at the portal instead of
                // pushing the console out into the open where there is nothing to hold it.
                Finish(job, JobState.Blocked, "broke out into open air (no ground under the machine)");
                return;
            }

            var owner = GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(job.OwnerEntityId);

            var cells = new List<Vector3i>();
            if (!job.HasPrevStamp)
            {
                AddStamp(cells, profile, pos, null, job.CarrierId != 0 ? (Vector3i?)null : pos);
            }

            AddStamp(cells, profile, next, pos, null); // the stamp around the console is already dug (or was added above)
            if (breach)
            {
                // The cut opens where the rock over the roof is thin and, on a climb, stays open to the way out (an undulating ground leaves no pits
                // with a roof between them); a dive's cut closes for good once the cover is deep.
                if (job.CutSeg != stepSeg)
                {
                    job.CutSeg = stepSeg;
                    job.CutState = 0;
                }

                var cutCover = CutTop(world, job, next.x, next.z) - (next.y + profile.Height - 1);
                if (job.CutState == 0 && cutCover <= CutCover)
                {
                    job.CutState = 1;
                }
                else if (job.CutState == 1 && !stepSeg.Ascend && cutCover > CutCover)
                {
                    job.CutState = 2;
                }

                if (job.CutState == 1)
                {
                    AddCut(world, job, cells, profile, next);
                }
            }

            if (manhole && down && job.ShaftCapY != int.MinValue && !FromTunnel(job))
            {
                cells.RemoveAll(c => c.y > job.ShaftCapY); // nothing is dug above the cover layer, even on uphill ground
            }

            if (manhole && !down)
            {
                cells.RemoveAll(c => c.y > surf);
            }

            var water = WaterNear(world, cells);
            if (water.HasValue)
            {
                // Digging into or next to water would flood the tunnel.
                Finish(job, JobState.Blocked, "water ahead at " + water.Value + ": stopped before it floods the tunnel");
                return;
            }

            if (job.MachineEntityId != 0)
            {
                // one length of drill pipe for each metre the head is from where it started
                if (!RigPipe.Pay(world, job, Math.Abs(next.y - job.StartPos.y)))
                {
                    WaitFor(job, "drill pipe (metal pipe)");
                    return;
                }

                if (job.WaitingFor.StartsWith("drill pipe"))
                {
                    ClearWaiting(job);
                }
            }

            if (job.Refit && manhole && down)
            {
                // A refit walks the head down through layers that are already open (air, or the existing ladder): nothing is dug, placed or paid for but the pipe.
                var open = true;
                foreach (var rc in cells)
                {
                    if (world.GetChunkFromWorldPos(rc) == null)
                    {
                        return; // chunk not loaded: wait
                    }

                    var rbv = world.GetBlock(rc);
                    if (!rbv.isair && !KeepFixture(world, job, next, rc, rbv))
                    {
                        open = false;
                        break;
                    }
                }

                if (open)
                {
                    job.ShaftLo = Math.Min(job.ShaftLo, Math.Min(pos.y, next.y));
                    job.ShaftHi = Math.Max(job.ShaftHi, Math.Max(pos.y, next.y) + 2);
                    job.ConsolePos = next;
                    job.Pending = null;
                    job.LadderPaidFor = null;
                    job.LadderKinds.Clear();
                    job.HasPrevStamp = true;
                    job.Steps++;
                    UndoHistory.AddTrail(world, job, next);
                    return;
                }

                job.Refit = false; // the first layer that is still rock: from here the head digs as usual
                Tbm.Log.Out($"Job {job.Id}: refit reaches rock at layer {next.y}, digging on");
            }

            if (manhole && job.ManholeFace >= 0 && job.LadderPaidFor != next)
            {
                var ladderCells = 0;
                foreach (var lc in cells)
                {
                    if (lc == ShaftCell(next, job.ManholeFace, job.LadderL, 1, lc.y) && (job.ShaftCapY == int.MinValue || lc.y < job.ShaftCapY))
                    {
                        ladderCells++;
                    }
                }

                job.LadderKinds.Clear();
                if (ladderCells > 0)
                {
                    var supplyBag = SupplyBag(world, job, out var supplyVehicle);
                    if (supplyBag != null)
                    {
                        var paidKinds = TakeLadders(supplyBag, ladderCells, job.Round ? job.RoundLadder : null, out var bagChangedByLadders);
                        if (bagChangedByLadders && supplyVehicle != null)
                        {
                            supplyVehicle.SetBagModified();
                        }

                        if (paidKinds == null)
                        {
                            WaitFor(job, job.Round ? "shaft ladders (or " + LadderIronCost + " forged iron each)" : "ladders (or " + LadderWoodCost + " wood or " + LadderIronCost + " forged iron each)");
                            return;
                        }

                        foreach (var kind in paidKinds)
                        {
                            job.LadderKinds.Enqueue(kind);
                        }
                    }
                }

                ClearWaiting(job);
                job.LadderPaidFor = next;
            }


            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            var order = new List<Vector3i>();
            var drops = new List<KeyValuePair<BlockValue, Vector3i>>();

            // A round bore is lined in the same change that digs it (an unlined hole that wide falls in), so each cell has a block to end up as.
            Dictionary<Vector3i, BlockValue> round = null;
            var roundCells = 0;
            if (!manhole && profile.Round)
            {
                var step = new Vector3i(Math.Sign(next.x - pos.x), 0, Math.Sign(next.z - pos.z));
                string missing;
                var mouths = new List<KeyValuePair<Vector3i, Vector3i>>();
                round = RoundBore.Targets(cells, next, step, profile.HalfWidth, job.TunnelLining,
                    (x, z) => world.GetChunkFromWorldPos(new Vector3i(x, next.y, z)) == null ? (int?)null : GroundTop(world, x, z), mouths, out missing);
                if (round == null && missing == null)
                {
                    return; // ground beside the bore not loaded: wait, keep the pending cell
                }

                if (round == null)
                {
                    Finish(job, JobState.Blocked, missing);
                    return;
                }

                foreach (var mouth in mouths)
                {
                    var cube = Block.GetBlockValue((job.TunnelLining == 2 ? "concreteShapes:" : "cobblestoneShapes:") + "cube");
                    if (!PortalSite.Add(world, round, mouth.Key, mouth.Value, profile.HalfWidth, cube))
                    {
                        return; // the site round a mouth is not loaded: wait
                    }
                }

                cells = new List<Vector3i>(round.Keys);
            }

            foreach (var cell in cells)
            {
                if (world.GetChunkFromWorldPos(cell) == null)
                {
                    return; // chunk not loaded: wait, keep the pending cell
                }

                if (cell.y < MinY)
                {
                    if (EndSlope(job, pos, "the bedrock layer"))
                    {
                        return;
                    }

                    Finish(job, JobState.Blocked, "reached the bedrock layer");
                    return;
                }

                var bv = world.GetBlock(cell);
                var target = BlockValue.Air;
                if (round != null)
                {
                    target = round[cell];
                    if (target.isair && !bv.isair && bv.Block.GetBlockName() == RoundBore.TorchName && RoundBore.HasWallBeside(round, cell))
                    {
                        continue; // a torch from an earlier run, still on its wall
                    }

                    if (!target.isair && bv.type == target.type && bv.rotation == target.rotation && (!target.Block.shape.IsTerrain() || world.GetDensity(cell.x, cell.y, cell.z) == MarchingCubes.DensityTerrain))
                    {
                        continue; // already lined: the end of an earlier program
                    }
                }

                if (!bv.isair && bv.Block.blockMaterial != null && bv.Block.blockMaterial.id == "Mbedrock")
                {
                    if (EndSlope(job, pos, "bedrock"))
                    {
                        return;
                    }

                    Finish(job, JobState.Blocked, "hit bedrock");
                    return;
                }

                if (world.IsWithinTraderArea(cell) || (owner != null && !world.CanPlaceBlockAt(cell, owner)))
                {
                    Finish(job, JobState.Blocked, "protected area ahead (trader or land claim)");
                    return;
                }

                if (world.IsWater(cell))
                {
                    Finish(job, JobState.Blocked, "water ahead");
                    return;
                }

                // Another tunnel, a track, a building: not ours to dig up. The cells over the roof of an open cut are left out (trees stand there).
                if (job.ParentId == 0 && !manhole && job.Steps >= 8 && cell.y < next.y + profile.Height && IsStructure(bv) && !job.Own.Contains(cell))
                {
                    Tbm.Log.Out($"Job {job.Id}: built structure ahead at {cell}: {BlockName(world, cell)}");
                    Finish(job, JobState.Blocked, "a built structure is ahead at " + cell + " (" + BlockName(world, cell) + "): stopped before it");
                    return;
                }

                if (bv.isair && target.isair)
                {
                    continue;
                }

                if (job.MachineEntityId != 0 && manhole && KeepFixture(world, job, next, cell, bv))
                {
                    continue; // a rig never digs up what a finish pass built in this shaft (ladders, torches, platforms): a refit keeps them, and pays for nothing twice
                }

                if (job.CarrierId != 0 && job.Steps < 8 && IsRampPiece(bv))
                {
                    continue; // a new program that starts on the end of a ramp drives over it instead of digging it away
                }

                if (!bv.isair && !bv.ischild && (round == null || bv.type != target.type))
                {
                    drops.Add(new KeyValuePair<BlockValue, Vector3i>(bv, cell));
                }

                if (!changes.ContainsKey(cell))
                {
                    order.Add(cell);
                }

                var ground = !target.isair && target.Block.shape.IsTerrain(); // the levelled site round a mouth
                changes[cell] = new BlockChangeInfo(cell, target, ground ? MarchingCubes.DensityTerrain : MarchingCubes.DensityAir);
                roundCells += target.isair || ground ? 0 : 1;
            }

            // Paid for before anything is dug: without the lining the machine does not move.
            if (roundCells > 0 && carrier != null)
            {
                var what = LiningName(TunnelMat(job)) + " for the round lining";
                if (LiningAvailable(carrier.bag, TunnelMat(job)) < roundCells * LiningPerCell)
                {
                    WaitFor(job, what);
                    return;
                }

                var paid = false;
                TakeLining(carrier.bag, TunnelMat(job), roundCells * LiningPerCell, ref paid);
                carrier.SetBagModified();
                ClearWaiting(job);
            }

            // Move the console: old cell -> air, new cell -> console.
            if (!(job.CarrierId != 0 && job.Steps < 8 && IsRampPiece(world.GetBlock(pos))))
            {
                if (!changes.ContainsKey(pos))
                {
                    order.Add(pos);
                }

                changes[pos] = new BlockChangeInfo(pos, BlockValue.Air, MarchingCubes.DensityAir);
            }

            var entityMachine = job.MachineEntityId != 0; // the digger stays where it stands: no console block moves and no support voxels are needed
            if (job.CarrierId == 0 && !entityMachine)
            {
                if (!changes.ContainsKey(next))
                {
                    order.Add(next);
                }

                changes[next] = new BlockChangeInfo(next, consoleBv, MarchingCubes.DensityAir);
            }

            // Support: the console must never be left floating (the stability system would collapse it into scrap).
            // Wherever the floor under the new position is air (climbing, or a cave below), fill it with terrain
            // voxels (exempt from structural stability). Level and sloped moves get a floor across the full bore width;
            // a vertical climb only gets the centre cell so the shaft stays open.
            Vector3i? newSupport = null;
            var vertical = next.x == pos.x && next.z == pos.z;
            if (next.y > pos.y)
            {
                job.LastRiseStep = job.Steps;
            }

            var level = !manhole && !vertical && next.y <= pos.y; // not climbing: the floor under the new position must be real ground
            if (level && next.y - 1 >= 1 && world.GetChunkFromWorldPos(new Vector3i(next.x, next.y - 1, next.z)) != null)
            {
                // Coming out of a hillside there is nothing to stand on: bridge a few cells with support voxels, then stop.
                // A carrier is long and tips when its front hangs over a drop, so it looks three cells ahead.
                var ahead = job.CarrierId != 0 ? 3 : 0;
                var hdx = Math.Sign(next.x - pos.x);
                var hdz = Math.Sign(next.z - pos.z);
                for (var k = 1; k <= ahead && (hdx != 0 || hdz != 0); k++)
                {
                    var ab = new Vector3i(next.x + hdx * k, next.y - 1, next.z + hdz * k);
                    if (world.GetChunkFromWorldPos(ab) != null && !IsSupport(world.GetBlock(ab)) && !(IsDebris(world.GetBlock(ab)) && IsSupport(world.GetBlock(new Vector3i(ab.x, ab.y - 1, ab.z))))
                        && !(job.Steps - job.LastRiseStep <= profile.HalfWidth + 2 && IsSupport(world.GetBlock(new Vector3i(ab.x, ab.y - 1, ab.z)))))
                    {
                        Tbm.Log.Out($"Job {job.Id}: floor check failed {k} cells ahead at {ab} ({DescribeBlock(world.GetBlock(ab))}), machine at {pos}, next {next}");
                        // Breaking out above the terrain surface (a hillside, a cliff) after a real stretch of tunnel is the end of it, not a fault;
                        // a machine that has not dug anything yet and stands at an edge is simply blocked.
                        if (job.Steps >= 4 && ab.y > GroundTop(world, ab.x, ab.z))
                        {
                            Finish(job, JobState.Done, "reached open air");
                            return;
                        }

                        Finish(job, JobState.Blocked, "open space ahead under the machine (edge of the ground)");
                        return;
                    }
                }

                var centreBelow = new Vector3i(next.x, next.y - 1, next.z);
                var centreAir = !IsSupport(changes.ContainsKey(centreBelow) ? changes[centreBelow].blockValue : world.GetBlock(centreBelow));
                if (centreAir && job.Steps - job.LastRiseStep <= profile.HalfWidth + 2
                    && IsSupport(world.GetBlock(new Vector3i(next.x, next.y - 2, next.z))))
                {
                    centreAir = false; // just after a climb the cell below was bored by the lower step; the ground is one cell further down
                }

                job.AirFloorSteps = centreAir ? job.AirFloorSteps + 1 : 0;
                if (job.AirFloorSteps > MaxBridgeSteps)
                {
                    Tbm.Log.Out($"Job {job.Id}: no ground under {centreBelow} ({DescribeBlock(world.GetBlock(centreBelow))}), machine at {pos}, next {next}");
                    Finish(job, JobState.Blocked, "no ground under the machine ahead (open air or a drop)");
                    return;
                }
            }

            // A carrier that climbs a step gets a real floor under the new level (support voxels over the bored air), so it never hovers
            // there when the climb is the last thing the program does, and the next program can start from it.
            var carrierRise = job.CarrierId != 0 && vertical && !manhole && next.y > pos.y;
            var reach = vertical && !carrierRise ? 0 : profile.HalfWidth;
            for (var dx = -reach; dx <= reach; dx++)
            {
                for (var dz = -reach; dz <= reach; dz++)
                {
                    var below = new Vector3i(next.x + dx, next.y - 1, next.z + dz);
                    if ((job.CarrierId != 0 && !carrierRise) || entityMachine || below.y < 1 || world.GetChunkFromWorldPos(below) == null)
                    {
                        continue; // a carrier vehicle needs no support voxels
                    }

                    if (level && dx * (next.x - pos.x) + dz * (next.z - pos.z) > 0)
                    {
                        continue; // never floor the row ahead: that is how the machine built a stone ramp out over a drop
                    }

                    // Anything that is not solid ground (air, grass, plants) cannot hold the console: a plant under it
                    // is how the machine fell when it came out of a hillside.
                    var belowIsSolid = IsSolidGround(changes.ContainsKey(below) ? changes[below].blockValue : world.GetBlock(below));
                    if (belowIsSolid)
                    {
                        continue;
                    }

                    if (!changes.ContainsKey(below))
                    {
                        order.Add(below);
                    }

                    changes[below] = new BlockChangeInfo(below, Block.GetBlockValue(SupportBlock), MarchingCubes.DensityTerrain);
                    job.SupportBlocks++;
                    if (manhole && vertical)
                    {
                        newSupport = below;
                    }
                }
            }

            // The console goes in last, so its support voxels exist before it does.
            if (changes.ContainsKey(next))
            {
                order.Remove(next);
                order.Add(next);
            }

            // Manhole: the machine rides on one support voxel that follows it up; the shaft behind stays open.
            if (job.SupportPos.HasValue && (!newSupport.HasValue || job.SupportPos.Value != newSupport.Value))
            {
                var old = job.SupportPos.Value;
                if (!changes.ContainsKey(old))
                {
                    order.Add(old);
                }

                changes[old] = new BlockChangeInfo(old, BlockValue.Air, MarchingCubes.DensityAir);
            }

            job.SupportPos = newSupport;

            // A climbing machine stands on one terrain voxel with the shaft's air under it. Every up shaft whose ladder stood beside the machine kept it up; the ones with the ladder
            // in the corner (a doorway on the ladder's wall) lost the machine to the game's falling blocks after two steps. So the machine also gets a voxel against the wall behind it.
            Vector3i? newBridge = null;
            if (manhole && vertical && !down && job.ManholeFace >= 0 && !entityMachine)
            {
                // the side whose wall (two cells out) is real ground: next to a tunnel one side of the shaft is open air, which holds nothing
                Vector3i? found = null;
                foreach (var side in new[] { new[] { 0, -1 }, new[] { -1, 0 }, new[] { 1, 0 }, new[] { 0, 1 } })
                {
                    if (side[0] == job.LadderL && side[1] == 1)
                    {
                        continue; // the ladder cell
                    }

                    var near = ShaftCell(next, job.ManholeFace, side[0], side[1], next.y);
                    var wall = ShaftCell(next, job.ManholeFace, side[0] * 2, side[1] * 2, next.y);
                    if (world.GetChunkFromWorldPos(near) != null && world.GetChunkFromWorldPos(wall) != null && !world.GetBlock(wall).isair && IsSolidGround(world.GetBlock(wall))
                        && !IsSolidGround(changes.ContainsKey(near) ? changes[near].blockValue : world.GetBlock(near)))
                    {
                        found = near;
                        break;
                    }
                }

                if (job.Steps <= 3)
                {
                    Tbm.Log.Out($"Job {job.Id}: step {job.Steps}, side voxel for the machine at {(found.HasValue ? found.Value.ToString() : "none (no solid wall beside it)")}");
                }

                if (found.HasValue)
                {
                    var bridge = found.Value;
                    if (!changes.ContainsKey(bridge))
                    {
                        order.Add(bridge);
                    }

                    changes[bridge] = new BlockChangeInfo(bridge, Block.GetBlockValue(SupportBlock), MarchingCubes.DensityTerrain);
                    newBridge = bridge;
                    if (changes.ContainsKey(next))
                    {
                        order.Remove(next); // the machine goes in last, after both of its supports
                        order.Add(next);
                    }
                }
            }

            if (job.BridgePos.HasValue && (!newBridge.HasValue || job.BridgePos.Value != newBridge.Value))
            {
                var oldBridge = job.BridgePos.Value;
                if (!changes.ContainsKey(oldBridge))
                {
                    order.Add(oldBridge);
                }

                changes[oldBridge] = new BlockChangeInfo(oldBridge, BlockValue.Air, MarchingCubes.DensityAir);
            }

            job.BridgePos = newBridge;

            if (manhole)
            {
                // Ladder up the centre of the back wall of the 3x3 interior. Lining, floor and lid come in the final pass.
                var face = job.ManholeFace;
                foreach (var cell in cells)
                {
                    if (cell == ShaftCell(next, face, job.LadderL, 1, cell.y) && (job.ShaftCapY == int.MinValue || cell.y < job.ShaftCapY))
                    {
                        var ladderBv = Block.GetBlockValue(job.LadderKinds.Count > 0 ? job.LadderKinds.Dequeue() : job.Round ? job.RoundLadder : LadderBlock);
                        // The ladder's open side faces the interior: rotation 0 faces +Z, 1 faces +X, 2 faces -Z, 3 faces -X.
                        ladderBv.rotation = LadderRot(face);
                        if (!changes.ContainsKey(cell))
                        {
                            order.Add(cell);
                        }

                        changes[cell] = new BlockChangeInfo(cell, ladderBv, MarchingCubes.DensityAir);
                    }
                }

                job.ShaftLo = Math.Min(job.ShaftLo, Math.Min(pos.y, next.y));
                job.ShaftHi = Math.Max(job.ShaftHi, Math.Max(pos.y, next.y) + 2);
            }

            var list = new List<BlockChangeInfo>(order.Count);
            foreach (var key in order)
            {
                list.Add(changes[key]);
            }

            // Where the drops go: the carrier's own storage, or for a shaft drill the storage of the carrier that spawned it.
            var storage = carrier;
            BoreJob parentJob;
            if (storage == null && job.ParentId != 0 && Jobs.TryGetValue(job.ParentId, out parentJob) && parentJob.CarrierId != 0)
            {
                storage = world.GetEntity(parentJob.CarrierId) as EntityVehicle;
            }

            // No carrier storage (a stand-alone console / shaft drill): put the drops in the owner's backpack when the
            // owner is the local player (single-player or host); a remote player cannot be reached from here yet.
            var ownerLocal = storage == null ? world.GetEntity(job.OwnerEntityId) as EntityPlayerLocal : null;
            var ownerAny = storage == null ? world.GetEntity(job.OwnerEntityId) as EntityPlayer : null;
            // A deployable rig has its own storage: the drops go there first, then to the owner's backpack, then to the ground.
            var rigBag = storage == null && job.MachineEntityId != 0 ? world.GetEntity(job.MachineEntityId)?.bag : null;
            var sinkBag = storage != null ? storage.bag : (rigBag ?? (ownerLocal != null ? ownerLocal.bag : null));
            var bagChanged = false;
            foreach (var drop in drops)
            {
                var center = World.blockToTransformPos(drop.Value);
                if (sinkBag != null)
                {
                    // Roll the drops without spawning them (overall probability 0), then put them in the carrier's storage.
                    var block = drop.Key.Block;
                    block.DropItemsOnEvent(world, drop.Key, EnumDropEvent.Harvest, 0f, center, Vector3.zero, 0f, -1, false);
                    foreach (var stack in block.itemsDropped.ToArray())
                    {
                        if (stack.IsEmpty())
                        {
                            continue;
                        }

                        if (sinkBag.AddItem(stack.Clone()))
                        {
                            bagChanged = true;
                        }
                        else if (rigBag != null && ownerLocal != null && ownerLocal.bag.AddItem(stack.Clone()))
                        {
                            // the rig's storage is full: the owner's backpack takes it
                        }
                        else
                        {
                            // Full: drop at the owner's feet (a shaft would swallow it), else where it was dug.
                            var at = ownerAny != null ? ownerAny.position : center;
                            GameManager.Instance.ItemDropServer(stack.Clone(), at, new Vector3(0.3f, 0f, 0.3f), -1, Constants.cItemExplosionLifetime);
                        }
                    }

                    continue;
                }

                drop.Key.Block.DropItemsOnEvent(world, drop.Key, EnumDropEvent.Harvest, 1f, center,
                    new Vector3(0.3f, 0f, 0.3f), Constants.cItemExplosionLifetime, -1, false);
            }

            if (sinkBag != null && BundleUp(sinkBag, world.GetEntity(job.OwnerEntityId) as EntityPlayer))
            {
                bagChanged = true;
            }

            if (bagChanged && storage != null)
            {
                storage.SetBagModified();
            }

            Apply(job, list);

            job.ConsolePos = next;
            if (job.MachineEntityId != 0)
            {
                RigBonus.Reached(world, job);
            }

            job.Pending = null;
            job.LadderPaidFor = null;
            job.LadderKinds.Clear();
            job.HasPrevStamp = true;
            job.Steps++;
            if (job.ParentId == 0)
            {
                UndoHistory.AddTrail(world, job, next);
            }
            else
            {
                ProjectRecords.ShaftCell(job.Id, next);
            }

            if (job.CarrierId != 0 && !manhole)
            {
                QueueSupplies(job, pos, next);
            }

            if (atSurface)
            {
                job.UpCapping = true; // the cap goes up in stages over the next ticks, then the shaft is lined
            }
        }

        // ---- manhole shaft geometry ----
        // Local frame: u runs toward the back wall (the tunnel's heading snapped to N/E/S/W), l runs across it.
        // Footprint l -2..2, u -2..2; interior l -1..1, u -1..1 (3x3); ring = the rest, one block thick.
        // The console sits at the centre (0,0); the ladder at (0,1), the middle of the 3-wide back wall.

        private static void Basis(int face, out int fx, out int fz, out int rx, out int rz)
        {
            fx = face == 1 ? 1 : face == 3 ? -1 : 0;
            fz = face == 0 ? 1 : face == 2 ? -1 : 0;
            rx = fz;
            rz = -fx;
        }

        internal static Vector3i ShaftCell(Vector3i center, int face, int l, int u, int y)
        {
            int fx, fz, rx, rz;
            Basis(face, out fx, out fz, out rx, out rz);
            return new Vector3i(center.x + u * fx + l * rx, y, center.z + u * fz + l * rz);
        }

        private static void AddShaftFloor(World world, Dictionary<Vector3i, BlockChangeInfo> changes, List<Vector3i> order, Vector3i center, int face, int y, BlockValue cube)
        {
            if (y < 1)
            {
                return;
            }

            for (var l = -1; l <= 1; l++)
            {
                for (var u = -1; u <= 1; u++)
                {
                    var cell = ShaftCell(center, face, l, u, y);
                    if (world.GetChunkFromWorldPos(cell) == null)
                    {
                        continue;
                    }

                    if (!world.GetBlock(cell).isair)
                    {
                        continue; // solid ground is already a floor; only fill open cells, level with the tunnel floor
                    }

                    if (!changes.ContainsKey(cell))
                    {
                        order.Add(cell);
                    }

                    changes[cell] = new BlockChangeInfo(cell, cube, MarchingCubes.DensityAir);
                }
            }
        }

        /// <summary>Ladder rotation: the wall is on the face side (u+), so the ladder faces the opposite way (face+2). Offset by "tbm ladder".</summary>
        private static byte HatchRot(int face)
        {
            return (byte)(((face + 2 + HatchRotation) % 4 + 4) % 4); // hinge over the ladder
        }

        /// <summary>Thin plate on the bottom face of its cell (rotation 0), resting on the blocks under it. Its material follows what pays for it: concrete, cobblestone, or wood (lining none).</summary>
        private static BlockValue Plate(int mat)
        {
            var bv = Block.GetBlockValue(mat == 1 ? PlateCobbleBlock : mat == 0 ? PlateWoodBlock : PlateBlock);
            if (bv.isair)
            {
                bv = Block.GetBlockValue(PlateBlock);
            }

            bv.rotation = (byte)PlateRotation;
            return bv;
        }

        internal static bool IsPlateName(string n)
        {
            return n == PlateBlock || n == PlateCobbleBlock || n == PlateWoodBlock;
        }

        internal static bool IsHatchName(string n)
        {
            return n == HatchBlock || n == HatchWoodBlock || n == RoundShaft.HatchName || n == RoundShaft.HatchWoodName;
        }

        /// <summary>Cap cells that the lining could not pay for are built in wood instead, as many as storage's wood covers (the rest stay bare). Returns the wooden changes.</summary>
        private static List<BlockChangeInfo> WoodenCap(World world, BoreJob job, List<BlockChangeInfo> dropped)
        {
            var result = new List<BlockChangeInfo>();
            if (dropped.Count == 0)
            {
                return result;
            }

            var bag = SupplyBag(world, job, out var vehicle);
            var woodItem = ItemClass.GetItem("resourceWood");
            var cube = Block.GetBlockValue("woodShapes:cube");
            if (bag == null || woodItem == null || cube.isair)
            {
                return result;
            }

            var affordable = CountWithBundles(bag, woodItem) / WoodPerCell;
            var n = Math.Min(affordable, dropped.Count);
            var changed = false;
            var taken = n > 0 ? TakeItems(bag, woodItem, n * WoodPerCell, ref changed) / WoodPerCell : 0;
            if (changed && vehicle != null)
            {
                vehicle.SetBagModified();
            }

            for (var i = 0; i < taken; i++)
            {
                var ch = dropped[i];
                var isPlate = IsPlateName(ch.blockValue.Block.GetBlockName());
                var wood = isPlate ? Plate(0) : cube;
                if (ch.blockValue.Block.GetBlockName().EndsWith(":plateHalf")) // a full plate here would cover the round hatch's opening
                {
                    wood = RoundShaft.HalfPlate(0, job.ManholeFace);
                }

                result.Add(new BlockChangeInfo(ch.blockValueRef.BlockPosition, wood, MarchingCubes.DensityAir));
            }

            Tbm.Log.Out($"Job {job.Id}: {taken} of {dropped.Count} cap cells the lining could not pay for were built in wood");
            return result;
        }

        /// <summary>A block somebody built or a prefab put there: not natural ground (terrain) and not loose decoration.</summary>
        internal static bool IsStructure(BlockValue bv)
        {
            if (bv.isair || bv.ischild)
            {
                return false;
            }

            var shape = bv.Block.shape;
            return !(shape != null && shape.IsTerrain()) && !IsDebris(bv);
        }

        /// <summary>
        /// A block of the shaft's own fit-out that a rig digging on must leave standing: the ladder, a shaft torch, the hatch, and a platform or lining block
        /// over the interior while the ladder cell on its layer is open (a level's platform). A layer whose ladder cell is solid is a floor or plug and is dug through.
        /// </summary>
        private static bool KeepFixture(World world, BoreJob job, Vector3i centre, Vector3i cell, BlockValue bv)
        {
            if (bv.isair)
            {
                return false;
            }

            var n = bv.Block.GetBlockName();
            if (RoundShaft.IsLadder(n) || n == "wallTorchLightPlayer" || n == RoundShaft.TorchName || IsHatchName(n))
            {
                return true;
            }

            if (job.ManholeFace >= 0 && (IsLiningBlock(bv) || IsPlateName(n)))
            {
                var lc = ShaftCell(centre, job.ManholeFace, job.LadderL, 1, cell.y);
                if (world.GetChunkFromWorldPos(lc) == null)
                {
                    return false;
                }

                var lbv = world.GetBlock(lc);
                return lbv.isair || RoundShaft.IsLadder(lbv.Block.GetBlockName());
            }

            return false;
        }

        internal static bool IsBedrock(BlockValue bv)
        {
            return !bv.isair && bv.Block.blockMaterial != null && bv.Block.blockMaterial.id == "Mbedrock";
        }

        /// <summary>One torch inside a shaft chamber at layer y, on the side wall (right of the ladder wall), paid from storage; skipped if there is none.</summary>
        private static void HangShaftTorch(World world, BoreJob job, Vector3i center, int face, int y, Dictionary<Vector3i, BlockChangeInfo> changes, List<Vector3i> order)
        {
            int fx, fz, rx, rz;
            Basis(face, out fx, out fz, out rx, out rz);
            var cell = ShaftCell(center, face, 1, 0, y);
            var wall = ShaftCell(center, face, 2, 0, y);
            if (world.GetChunkFromWorldPos(cell) == null || !world.GetBlock(cell).isair || changes.ContainsKey(cell))
            {
                Tbm.Log.Out($"Shaft torch at layer {y} skipped: cell {cell} is {(world.GetChunkFromWorldPos(cell) == null ? "not loaded" : changes.ContainsKey(cell) ? "already being changed" : DescribeBlock(world.GetBlock(cell)))}");
                return;
            }

            var wallBv = world.GetBlock(wall);
            if (!changes.ContainsKey(wall) && !IsSolidGround(wallBv) && !IsLiningBlock(wallBv))
            {
                Tbm.Log.Out($"Shaft torch at layer {y} skipped: wall {wall} is {DescribeBlock(wallBv)}");
                return;
            }

            var bag = SupplyBag(world, job, out var vehicle);
            var item = ItemClass.GetItem("meleeToolTorch");
            var changed = false;
            if (bag == null || item == null || !EnsureLoose(bag, item, 1, ref changed))
            {
                Tbm.Log.Out($"Shaft torch at layer {y} skipped: no torch in {(bag == null ? "any supply bag" : "the supplies")}");
                return;
            }

            Spend(bag, item, 1);
            if (vehicle != null)
            {
                vehicle.SetBagModified();
            }

            var wallFace = rz > 0 ? 0 : rx > 0 ? 1 : rz < 0 ? 2 : 3;
            var torch = Block.GetBlockValue(job.Round ? RoundShaft.TorchName : "wallTorchLightPlayer"); // a round wall stands half a block further out
            torch.rotation = (byte)(((wallFace + 2 + TorchRotation) % 4 + 4) % 4);
            order.Add(cell);
            changes[cell] = new BlockChangeInfo(cell, torch, MarchingCubes.DensityAir);
            Tbm.Log.Out($"Job {job.Id}: shaft torch at {cell}");
        }

        internal static byte LadderRot(int face)
        {
            return (byte)(((face + 2 + LadderRotation) % 4 + 4) % 4); // faces the interior, back flat against the wall block
        }

        private static string DescribeBlock(BlockValue bv)
        {
            return bv.isair ? "air" : bv.Block.GetBlockName();
        }

        /// <summary>
        /// Something a carrier can stand on: solid ground, or any block a player built (cubes of wood, metal, concrete and so on, ramps, stairs).
        /// Used for the "is there floor under the machine" checks only; digging decisions keep using IsSolidGround.
        /// </summary>
        private static bool IsSupport(BlockValue bv)
        {
            if (bv.isair)
            {
                return false;
            }

            return IsSolidGround(bv) || bv.Block.GetBlockName().EndsWith(":cube") || (bv.Block.IsCollideMovement && bv.Block.shape is BlockShapeNew);
        }

        private static bool IsSolidGround(BlockValue bv)
        {
            if (bv.isair)
            {
                return false;
            }

            var shape = bv.Block.shape;
            if (shape != null && (shape.IsTerrain() || shape.IsSolidCube))
            {
                return true;
            }

            var name = bv.Block.GetBlockName(); // lining cubes are ground too (the machine runs on a lined floor)
            return name == LiningBlock || name == "cobblestoneShapes:cube" || name == "concreteShapes:cube";
        }

        /// <summary>Layer of the topmost solid ground block in a column (skipping grass, plants, trees on top).</summary>
        internal static int GroundTop(World world, int x, int z)
        {
            var y = world.GetHeight(x, z);
            for (var n = 0; n < 24 && y > 1; n++, y--)
            {
                if (IsSolidGround(world.GetBlock(new Vector3i(x, y, z))))
                {
                    return y;
                }
            }

            return y;
        }

        /// <summary>One stage of the cap of a down shaft: 0 footings (wall from the ground up to the cover), 1 edges (cover layer on the downhill side), 2 lid with hatch.</summary>
        private static void BuildCapStage(World world, BoreJob job)
        {
            var face = job.ManholeFace;
            var capY = job.ShaftCapY;
            var center = job.ConsolePos;
            var cube = LiningCube(job);
            var plate = Plate(job.Lining);
            var changes = new List<BlockChangeInfo>();
            var stage = job.CapStage;
            if (job.Lining == 0)
            {
                job.CapStage = 3; // unlined shaft: nothing to hang a lid from, so no cap and no hatch
                return;
            }

            if (stage == 2 && !job.HatchPaid)
            {
                var hatchBag = SupplyBag(world, job, out var hatchVehicle);
                if (hatchBag != null)
                {
                    var hatchChanged = false;
                    var paid = TakeHatch(hatchBag, ref hatchChanged, out var hatchName);
                    if (paid)
                    {
                        job.HatchName = hatchName;
                    }
                    if (hatchChanged && hatchVehicle != null)
                    {
                        hatchVehicle.SetBagModified();
                    }

                    if (!paid)
                    {
                        WaitFor(job, "a hatch (a manhole or wooden one, or " + HatchWoodCost + " wood or " + HatchIronCost + " forged iron)");
                        return; // the lid waits for its hatch; the stage is retried next tick
                    }
                }

                ClearWaiting(job);
                job.HatchPaid = true;
            }

            job.CapStage++;
            if (stage < 2)
            {
                for (var y = stage == 0 ? 1 : capY; y <= capY; y++)
                {
                    if (stage == 1 && y != capY)
                    {
                        continue;
                    }

                    for (var l = -2; l <= 2; l++)
                    {
                        for (var u = -2; u <= 2; u++)
                        {
                            if (Math.Abs(l) <= 1 && Math.Abs(u) <= 1)
                            {
                                continue;
                            }

                            var cell = ShaftCell(center, face, l, u, y);
                            if (world.GetChunkFromWorldPos(cell) == null)
                            {
                                continue;
                            }

                            var bv = world.GetBlock(cell);
                            if (bv.Block is BlockShaftDigger || IsLiningBlock(bv) || IsSolidGround(bv))
                            {
                                continue;
                            }

                            if (y > GroundTop(world, cell.x, cell.z))
                            {
                                changes.Add(new BlockChangeInfo(cell, y == capY ? plate : job.Round ? RoundShaft.Piece(job.Lining, cell.x - center.x, cell.z - center.z) : cube, MarchingCubes.DensityAir));
                            }
                        }
                    }
                }
            }
            else
            {
                var hatch = Block.GetBlockValue(job.HatchName);
                hatch.rotation = HatchRot(face);
                for (var l = -1; l <= 1; l++)
                {
                    for (var u = -1; u <= 1; u++)
                    {
                        if (!(l == job.LadderL && u == 1))
                        {
                            var under = ShaftCell(center, face, l, u, capY - 1); // solid blocks for the plates to lie on
                            if (world.GetChunkFromWorldPos(under) != null && !(world.GetBlock(under).Block is BlockShaftDigger))
                            {
                                changes.Add(new BlockChangeInfo(under, cube, MarchingCubes.DensityAir));
                            }
                        }

                        var cell = ShaftCell(center, face, l, u, capY);
                        if (world.GetChunkFromWorldPos(cell) == null || world.GetBlock(cell).Block is BlockShaftDigger)
                        {
                            continue;
                        }

                        if (l == job.LadderL && u == 1 && job.Round)
                        {
                            changes.Add(new BlockChangeInfo(cell, RoundShaft.HalfPlate(job.Lining, face), MarchingCubes.DensityAir));
                            changes.Add(new BlockChangeInfo(ShaftCell(center, face, l, 2, capY), RoundShaft.Hatch(job.HatchName, hatch.rotation), MarchingCubes.DensityAir));
                            continue;
                        }

                        changes.Add(new BlockChangeInfo(cell, (l == job.LadderL && u == 1) ? hatch : plate, MarchingCubes.DensityAir));
                    }
                }
            }

            var cells = 0;
            var woodCap = new List<BlockChangeInfo>();
            foreach (var ch in changes)
            {
                if (IsLiningBlock(ch.blockValue) || IsPlateName(ch.blockValue.Block.GetBlockName()))
                {
                    cells++;
                }
            }

            if (cells > 0)
            {
                var liningBag = SupplyBag(world, job, out var liningVehicle);
                if (liningBag != null)
                {
                    if (LiningAvailable(liningBag, job.Lining) < cells * LiningPerCell)
                    {
                        if (job.MachineEntityId == 0)
                        {
                            job.CapStage = stage; // try this stage again once the machine is restocked
                            WaitFor(job, LiningName(job.Lining));
                            return;
                        }

                        // A rig was warned at Start and went on: it lines as many cells as storage covers, from the bottom up, and leaves the rest bare instead of stalling the job.
                        var affordable = LiningAvailable(liningBag, job.Lining) / LiningPerCell;
                        var kept = 0;
                        var capDropped = new List<BlockChangeInfo>();
                        changes.RemoveAll(ch =>
                        {
                            if (!(IsLiningBlock(ch.blockValue) || IsPlateName(ch.blockValue.Block.GetBlockName())))
                            {
                                return false;
                            }

                            if (++kept > affordable)
                            {
                                capDropped.Add(ch);
                                return true;
                            }

                            return false;
                        });
                        woodCap = WoodenCap(world, job, capDropped); // the lid still gets built, in wood, as far as the wood goes
                        Tbm.Log.Warning($"Job {job.Id}: only {affordable} of {cells} lining cells of the cap could be paid for ({LiningName(job.Lining)} ran short), the rest is left bare");
                        AddEvent("Job " + job.Id + ": lining ran short at the cap, " + (cells - affordable) + " cells left bare");
                        cells = affordable;
                    }

                    var liningChanged = false;
                    TakeLining(liningBag, job.Lining, cells * LiningPerCell, ref liningChanged);
                    if (liningChanged && liningVehicle != null)
                    {
                        liningVehicle.SetBagModified();
                    }
                }

                ClearWaiting(job);
            }

            changes.AddRange(woodCap);
            if (changes.Count > 0)
            {
                Apply(job, changes);
            }
        }

        private static List<Recipe> bundleRecipes;

        /// <summary>
        /// Packs raw resources into the game's bundle ("pallet") items whenever the owner has that recipe unlocked and the bag
        /// holds enough (6000 small rocks, wood, scrap iron, coal, ...). Returns true if the bag changed.
        /// </summary>
        private static void LoadBundleRecipes()
        {
            if (bundleRecipes != null)
            {
                return;
            }

            bundleRecipes = new List<Recipe>();
            foreach (var r in CraftingManager.GetAllRecipes())
            {
                var name = r.GetName();
                if (name != null && name.EndsWith("Bundle") && r.ingredients.Count == 1 && r.ingredients[0].count >= 1000)
                {
                    bundleRecipes.Add(r);
                }
            }
        }

        /// <summary>If the item is one of the game's bundle ("pallet") items: the raw item it packs and how many of it one bundle holds.</summary>
        internal static bool BundleInfo(ItemValue bundle, out ItemValue raw, out int units)
        {
            raw = null;
            units = 0;
            if (bundle == null)
            {
                return false;
            }

            LoadBundleRecipes();
            foreach (var r in bundleRecipes)
            {
                if (r.itemValueType == bundle.type)
                {
                    raw = r.ingredients[0].itemValue;
                    units = r.ingredients[0].count;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Make sure the bag holds at least <paramref name="need"/> of an item, unpacking bundles of it when the loose stock is
        /// short (vanilla only ever packs bundles, it never reads from them). Returns true when enough is available.
        /// </summary>
        private static bool EnsureLoose(Bag bag, ItemValue item, int need, ref bool changed)
        {
            if (bag.GetItemCount(item) >= need)
            {
                return true;
            }

            LoadBundleRecipes();
            foreach (var r in bundleRecipes)
            {
                var ing = r.ingredients[0];
                if (ing.itemValue.type != item.type)
                {
                    continue;
                }

                var bundle = new ItemValue(r.itemValueType);
                while (bag.GetItemCount(item) < need && bag.GetItemCount(bundle) > 0 && bag.DecItem(bundle, 1) == 1)
                {
                    var rest = ing.count;
                    while (rest > 0)
                    {
                        var part = Math.Min(rest, item.ItemClass.Stacknumber.Value);
                        if (!bag.AddItem(new ItemStack(item.Clone(), part)))
                        {
                            // No room to unpack: put the bundle back and give up.
                            bag.AddItem(new ItemStack(bundle.Clone(), 1));
                            return bag.GetItemCount(item) >= need;
                        }

                        rest -= part;
                    }

                    changed = true;
                }
            }

            return bag.GetItemCount(item) >= need;
        }

        internal static bool BundleUp(Bag bag, EntityPlayer owner)
        {
            if (bag == null || owner == null)
            {
                return false;
            }

            LoadBundleRecipes();
            var changed = false;
            foreach (var r in bundleRecipes)
            {
                var ing = r.ingredients[0];
                if (bag.GetItemCount(ing.itemValue) < ing.count || !r.IsUnlocked(owner))
                {
                    continue;
                }

                while (bag.GetItemCount(ing.itemValue) >= ing.count)
                {
                    var removed = bag.DecItem(ing.itemValue, ing.count);
                    if (removed != ing.count)
                    {
                        if (removed > 0)
                        {
                            bag.AddItem(new ItemStack(ing.itemValue.Clone(), removed));
                        }

                        break;
                    }

                    if (!bag.AddItem(new ItemStack(new ItemValue(r.itemValueType), r.count)))
                    {
                        bag.AddItem(new ItemStack(ing.itemValue.Clone(), ing.count));
                        break;
                    }

                    changed = true;
                }
            }

            return changed;
        }

        /// <summary>A shaft job removes its own console and support voxel when it finishes, so the shaft is clear to climb.</summary>
        private static void RemoveShaftMachine(BoreJob job)
        {
            if (job.ParentId == 0)
            {
                return;
            }

            var world = GameManager.Instance?.World;
            if (world == null)
            {
                return;
            }

            var list = new List<BlockChangeInfo>();
            if (world.GetChunkFromWorldPos(job.ConsolePos) != null && world.GetBlock(job.ConsolePos).Block is BlockShaftDigger)
            {
                list.Add(new BlockChangeInfo(job.ConsolePos, BlockValue.Air, MarchingCubes.DensityAir));
            }

            if (job.SupportPos.HasValue && world.GetChunkFromWorldPos(job.SupportPos.Value) != null)
            {
                list.Add(new BlockChangeInfo(job.SupportPos.Value, BlockValue.Air, MarchingCubes.DensityAir));
                job.SupportPos = null;
            }

            if (job.BridgePos.HasValue && world.GetChunkFromWorldPos(job.BridgePos.Value) != null)
            {
                list.Add(new BlockChangeInfo(job.BridgePos.Value, BlockValue.Air, MarchingCubes.DensityAir));
                job.BridgePos = null;
            }

            if (list.Count > 0)
            {
                Apply(job, list);
            }
        }

        /// <summary>
        /// A manhole in a tunnel program becomes its own job: a shaft drill (a second console block) set 5 m to the side of
        /// the tunnel, joined to it by a 2-cell doorway, while the tunnel machine waits where it is. Returns false to retry.
        /// </summary>
        private const int MaxNudge = 8;           // cells a tunnel may be bored on to get clear of a bend before a shaft hallway

        /// <summary>
        /// Is the hallway corridor on this side solid rock all round (walls, floor, ceiling)? Open cells there (the tunnel
        /// itself, right after a bend) would let the hallway lining and doorway poke into the tunnel. Returns -1 if a chunk is not loaded.
        /// </summary>
        private static int CorridorAir(World world, Vector3i pos, int side, int hw, int dist)
        {
            var air = 0;
            for (var k = hw + 1; k <= dist - 2; k++)
            {
                for (var l = -1; l <= 1; l++)
                {
                    for (var y = pos.y - 1; y <= pos.y + 2; y++)
                    {
                        if (l == 0 && (y == pos.y || y == pos.y + 1))
                        {
                            continue; // the walkway: carved by the shaft job
                        }

                        var c = ShaftCell(pos, side, l, k, y);
                        if (world.GetChunkFromWorldPos(c) == null)
                        {
                            return -1;
                        }

                        if (world.GetBlock(c).isair)
                        {
                            air++;
                        }
                    }
                }
            }

            return air;
        }

        private static bool TrySpawnShaft(World world, BoreJob parent, Segment seg, out bool nudge)
        {
            nudge = false;
            var pos = parent.ConsolePos;
            var heading = (((int)Math.Round(parent.Walker.Yaw / 90.0) % 4) + 4) % 4;
            var hall = seg.ManHall > 0 ? Math.Max(seg.ManHall, BoreProgram.MinHallway) : BoreProgram.MinHallway;
            var hw = parent.Profile.HalfWidth;
            var dist = hall + 4 + (hw - 1); // from the tunnel axis: tunnel half-width, hallway, the ring's front wall (with the doorway), then the shaft interior
            var left = (heading + 3) % 4;
            var right = (heading + 1) % 4;
            var candidates = seg.ManSide == 1 ? new[] { left } : seg.ManSide == 2 ? new[] { right } : new[] { right, left };
            var bestSide = -1;
            var bestAir = int.MaxValue;
            var clearSides = 0;
            var joined = false;
            foreach (var side in candidates)
            {
                var corridor = CorridorAir(world, pos, side, hw, dist);
                if (corridor < 0)
                {
                    return false; // chunk not loaded: wait
                }

                var centre = ShaftCell(pos, side, 0, dist, pos.y); // out along that side (u runs toward the face)
                var air = 0;
                var existing = false;
                for (var dx = -2; dx <= 2; dx++)
                {
                    for (var dz = -2; dz <= 2; dz++)
                    {
                        for (var y = pos.y - 1; y <= pos.y + 2; y++)
                        {
                            var c = new Vector3i(centre.x + dx, y, centre.z + dz);
                            if (world.GetChunkFromWorldPos(c) == null)
                            {
                                return false; // chunk not loaded: wait
                            }

                            var cbv = world.GetBlock(c);
                            if (cbv.isair)
                            {
                                air++;
                            }
                            else if (Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1 && cbv.Block.GetBlockName() == LadderBlock)
                            {
                                existing = true; // a shaft is already here: automatic side choice joins it
                            }
                        }
                    }
                }

                for (var k = 2; k <= dist - 2; k++)
                {
                    if (world.GetChunkFromWorldPos(ShaftCell(pos, side, 0, k, pos.y)) == null)
                    {
                        return false; // the hallway runs through an unloaded chunk: wait
                    }
                }

                if (existing)
                {
                    bestSide = side;
                    joined = true;
                    break;
                }

                // A side whose corridor is open to the tunnel loses to a clear one.
                var score = air + (corridor > 0 ? 100000 : 0);
                clearSides += corridor == 0 ? 1 : 0;
                if (score < bestAir)
                {
                    bestAir = score;
                    bestSide = side;
                }
            }

            if (!joined && clearSides == 0 && parent.Nudged < MaxNudge && Math.Abs(((parent.Walker.Yaw % 90.0) + 90.0) % 90.0) < 0.5)
            {
                nudge = true; // every side runs into the open tunnel (just after a bend): bore on a little first
                return false;
            }

            var shaftCentre = ShaftCell(pos, bestSide, 0, dist, pos.y);
            var lining = seg.ManLining >= 0 ? seg.ManLining : parent.BaseLining;
            var consoleBv = Block.GetBlockValue("tbmShaftDigger"); // the shaft drill is a shaft digger block (the tunnel machine may be a carrier)
            var changes = new List<BlockChangeInfo>();
            for (var k = 2; k <= dist - 2; k++)
            {
                for (var dy = 0; dy < 2; dy++)
                {
                    var d = ShaftCell(pos, bestSide, 0, k, pos.y + dy); // the hallway from the tunnel wall, and the doorway through the shaft ring
                    changes.Add(new BlockChangeInfo(d, BlockValue.Air, MarchingCubes.DensityAir));
                }
            }

            changes.Add(new BlockChangeInfo(shaftCentre, consoleBv, MarchingCubes.DensityAir));
            Apply(parent, changes);

            var program = new BoreProgram();
            program.Segments.Add(seg);
            var child = new BoreJob
            {
                Id = nextId++,
                OwnerEntityId = parent.OwnerEntityId,
                ConsolePos = shaftCentre,
                Program = program,
                Walker = new PathWalker(program, new Cell(shaftCentre.x, shaftCentre.y, shaftCentre.z), parent.Walker.Yaw),
                NextStep = Time.time + 1f,
                ParentId = parent.Id,
                Lining = lining,
                BaseLining = lining,
                HallFace = (bestSide + 2) % 4,
                HallLen = hall,
                HallY = pos.y,
                Door = seg.ManDoor,
                ShaftTorchEvery = parent.TorchEvery,
            };
            Jobs[child.Id] = child;
            ShaftDiggers.NoteSpawned(shaftCentre, parent.Id);
            ProjectRecords.BeginShaft(UndoHistory.Find(RootOf(parent).Id), child.Id, pos, shaftCentre);
            parent.ShaftSpots.Add(new KeyValuePair<Vector3i, Vector3i>(pos, shaftCentre));
            parent.SupplyQueue.RemoveAll(o => !o.Lining && !o.FloorRamp && NearShaft(new KeyValuePair<Vector3i, Vector3i>(pos, shaftCentre), o.Cell, 2 + hw)); // frames still waiting to be placed would block the doorway
            parent.WaitForId = child.Id;
            parent.Nudged = 0;
            AddEvent("Job " + parent.Id + " started shaft job " + child.Id + " " + hall + " m off the tunnel");
            Tbm.Log.Out($"Job {parent.Id}: manhole handed to shaft job {child.Id} at {shaftCentre} (side {bestSide}, hallway {hall}, lining {lining})");
            NotifyInfo(parent.OwnerEntityId, "Shaft drill started beside the tunnel.");
            return true;
        }

        /// <summary>Highest ground layer over the shaft's 5x5 footprint (the slope's upper edge), or -1 if a chunk is not loaded.</summary>
        private static int FootprintTop(World world, Vector3i center, int face)
        {
            var best = int.MinValue;
            for (var l = -2; l <= 2; l++)
            {
                for (var u = -2; u <= 2; u++)
                {
                    var c = ShaftCell(center, face, l, u, center.y);
                    if (world.GetChunkFromWorldPos(c) == null)
                    {
                        return -1;
                    }

                    best = Math.Max(best, GroundTop(world, c.x, c.z));
                }
            }

            return best;
        }

        /// <summary>For the shaft panel of a digger at <paramref name="pos"/>: {the digger's layer, the ground layer over its shaft, 0}, or null when the chunks around it are not loaded. The ground is the highest over the shaft's 5x5 footprint, which is what the engine ends an up shaft at.</summary>
        public static int[] ShaftGround(Vector3i pos)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return null;
            }

            var top = FootprintTop(world, pos, 0); // the footprint is a square about the digger, so the face does not matter
            return top < 0 ? null : new[] { pos.y, top, 0 };
        }

        /// <summary>Which wall the ladder is on: continue an existing ladder next to the console, else face the tunnel's heading.</summary>
        private static int DetectFace(World world, Vector3i pos, double yaw)
        {
            for (var y = pos.y - 2; y <= pos.y + 2; y++)
            {
                for (var f = 0; f < 4; f++)
                {
                    var c = ShaftCell(pos, f, 0, 1, y);
                    var corner = ShaftCell(pos, f, 1, 1, y);
                    if (world.GetChunkFromWorldPos(c) == null)
                    {
                        continue;
                    }

                    var bv = world.GetBlock(c);
                    if (!bv.isair && (bv.Block.GetBlockName() == LadderBlock || RoundShaft.IsShaftLadder(bv.Block.GetBlockName())))
                    {
                        return f;
                    }

                    if (world.GetChunkFromWorldPos(corner) != null)
                    {
                        var cbv = world.GetBlock(corner);
                        if (!cbv.isair && cbv.Block.GetBlockName() == LadderBlock)
                        {
                            return f; // a ladder in the corner column (a shaft with exits on its ladder wall)
                        }
                    }
                }
            }

            // No ladder yet: put it on a side wall that is solid, so it never blocks an existing tunnel. A tunnel opens
            // through the ring where the cells just outside the 3x3 are air. Prefer the sides of the heading (the way we
            // keep boring stays clear), then straight ahead, last the side we came from.
            var heading = (((int)Math.Round(yaw / 90.0) % 4) + 4) % 4;
            var order = new[] { (heading + 1) % 4, (heading + 3) % 4, heading, (heading + 2) % 4 };
            foreach (var f in order)
            {
                if (!WallOpen(world, pos, f))
                {
                    return f;
                }
            }

            return heading;
        }

        /// <summary>True if air (a tunnel) lies beyond the 3-wide wall on this side, at the layers the machine occupies.</summary>
        private static bool WallOpen(World world, Vector3i pos, int face)
        {
            for (var l = -1; l <= 1; l++)
            {
                for (var y = pos.y; y < pos.y + 3; y++)
                {
                    var c = ShaftCell(pos, face, l, 2, y);
                    if (world.GetChunkFromWorldPos(c) != null && world.GetBlock(c).isair)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Does this ring cell touch open air (the tunnel) on a side that points away from the shaft footprint?</summary>
        private static bool FacesOutsideAir(World world, Vector3i cell, Vector3i center, int face)
        {
            // Sides and diagonals, one layer down, level and one up: the smoothed rock surface around an opening reaches into the neighbouring cells.
            for (var k = 0; k < 27; k++)
            {
                var d = new Vector3i(k % 3 - 1, k / 9 - 1, (k / 3) % 3 - 1);
                if (d.x == 0 && d.z == 0)
                {
                    continue;
                }

                var n = new Vector3i(cell.x + d.x, cell.y + d.y, cell.z + d.z);
                var inside = false;
                for (var l = -2; l <= 2 && !inside; l++)
                {
                    for (var u = -2; u <= 2; u++)
                    {
                        if (ShaftCell(center, face, l, u, n.y) == n)
                        {
                            inside = true;
                            break;
                        }
                    }
                }

                if (!inside && world.GetChunkFromWorldPos(n) != null && world.GetBlock(n).isair && n.y <= GroundTop(world, n.x, n.z))
                {
                    // Only open space under the surface counts (a tunnel or cave); the sky over a slope does not, or the rock of a hillside would be skipped.
                    return true;
                }
            }

            return false;
        }

        /// <summary>Is there a doorway (two open cells high) through the lining ring at this layer?</summary>
        private static bool IsJunction(World world, Vector3i center, int face, int y)
        {
            for (var i = -1; i <= 1; i++)
            {
                var doors = new[] { ShaftCell(center, face, i, -2, y), ShaftCell(center, face, i, 2, y), ShaftCell(center, face, -2, i, y), ShaftCell(center, face, 2, i, y) };
                foreach (var d in doors)
                {
                    var up = new Vector3i(d.x, d.y + 1, d.z);
                    if (world.GetChunkFromWorldPos(d) != null && world.GetBlock(d).isair && world.GetBlock(up).isair)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private sealed class PendingDoor
        {
            public BoreJob Job;
            public BlockChangeInfo Change;
            public float Due;
            public bool Placed;
        }

        private static readonly List<PendingDoor> pendingDoors = new List<PendingDoor>();

        /// <summary>Doors of shaft hallways are placed a few seconds after the lining round them (placed in the same moment, they fell as rubble), then checked and logged.</summary>
        private static void QueueDoors(BoreJob job, List<BlockChangeInfo> doors)
        {
            foreach (var d in doors)
            {
                pendingDoors.Add(new PendingDoor { Job = job, Change = d, Due = Time.time + 3f });
            }
        }

        private static void TickDoors(World world)
        {
            for (var i = pendingDoors.Count - 1; i >= 0; i--)
            {
                var d = pendingDoors[i];
                var cell = d.Change.blockValueRef.BlockPosition;
                if (!d.Placed && Time.time >= d.Due)
                {
                    if (world.GetChunkFromWorldPos(cell) == null)
                    {
                        continue; // wait until the chunk is loaded
                    }

                    d.Placed = true;
                    d.Due = Time.time + 4f;
                    Apply(d.Job, new List<BlockChangeInfo> { d.Change });
                }
                else if (d.Placed && Time.time >= d.Due)
                {
                    var bv = world.GetBlock(cell);
                    Tbm.Log.Out($"Hallway door at {cell}: {(bv.isair ? "nothing there" : bv.Block.GetBlockName())}");
                    pendingDoors.RemoveAt(i);
                }
            }
        }

        /// <summary>Pay <paramref name="mat"/> lining for as many of these cells as storage covers (bottom of the list first); returns the cells that are paid for.</summary>
        private static List<BlockChangeInfo> PayLiningCells(BoreJob job, int mat, List<BlockChangeInfo> cells)
        {
            var world = GameManager.Instance.World;
            var bag = SupplyBag(world, job, out var vehicle);
            if (bag == null)
            {
                return cells;
            }

            var allowed = Math.Min(cells.Count, LiningAvailable(bag, mat) / LiningPerCell);
            var changed = false;
            TakeLining(bag, mat, allowed * LiningPerCell, ref changed);
            if (changed && vehicle != null)
            {
                vehicle.SetBagModified();
            }

            if (allowed < cells.Count)
            {
                AddEvent("Job " + job.Id + ": hallway lining ran short, " + (cells.Count - allowed) + " cells left unlined");
            }

            return cells.GetRange(0, allowed);
        }

        /// <summary>
        /// The levels of a shaft (the shaft program's stations): at each level's layer a platform over the shaft interior (the ladder cell stays open), a torch,
        /// and for each exit a 1 x 2 hallway from the doorway in the shaft ring, its walls lined (the exit's own lining, or the shaft's), and its door in the last cell.
        /// The hallway cells are cut in a first change of their own and returned, so the lining pass of the shaft leaves them open. Levels outside the dug part of the shaft are skipped.
        /// </summary>
        private static HashSet<Vector3i> AddLevels(World world, BoreJob job, Segment seg, Dictionary<Vector3i, BlockChangeInfo> changes, List<Vector3i> order, Vector3i center, int face, int lo, int hi, int top, int capY, BlockValue cube, out HashSet<int> ladderGaps, out List<BlockChangeInfo> doorChanges, List<int> torchAt)
        {
            var holes = new HashSet<Vector3i>();
            ladderGaps = new HashSet<int>();
            doorChanges = new List<BlockChangeInfo>();
            if (seg == null || seg.Levels.Count == 0)
            {
                return holes;
            }

            var down = seg.Dir == GoDir.ManholeDown;
            var carve = new List<BlockChangeInfo>();
            var walls = new Dictionary<int, List<BlockChangeInfo>>(); // lining cells of exits whose lining is not the shaft's, by material
            var doors = new List<KeyValuePair<Vector3i, KeyValuePair<int, int>>>(); // door cell, side and tier
            var stations = new List<int>();
            foreach (var lv in seg.Levels)
            {
                if (job.Round && !RoundShaft.IsChamber(lv))
                {
                    continue; // a bare bottom: the round shaft just ends on its floor
                }

                int y;
                if (lv.Bottom)
                {
                    y = down ? lo : (capY != int.MinValue ? capY - 2 : hi - 1);
                    if (down)
                    {
                        foreach (var ex in lv.Exits)
                        {
                            for (var k = 2; k <= 3; k++)
                            {
                                var bc = ShaftCell(center, ex.Side, 0, k, lo);
                                if (world.GetChunkFromWorldPos(bc) != null && IsBedrock(world.GetBlock(bc)))
                                {
                                    y = lo + 1; // a shaft that ends on bedrock cannot open the bottom layer of a doorway
                                }
                            }
                        }
                    }
                }
                else
                {
                    y = down ? hi - 2 - lv.Depth : lo + lv.Depth; // depth counts from where the shaft started (the console itself has moved to the far end by now; the shaft's top layer is its start plus the two layers of the stamp above the console)
                }

                if (y < 2 || y < lo || y + 1 > top)
                {
                    Tbm.Log.Warning($"Job {job.Id}: level at layer {y} is outside the dug shaft ({lo} to {top}), skipped");
                    continue;
                }

                stations.Add(y);
                for (var l = -1; l <= 1; l++)
                {
                    for (var u = -1; u <= 1; u++)
                    {
                        if (l == job.LadderL && u == 1)
                        {
                            continue; // the ladder stays open
                        }

                        var pc = ShaftCell(center, face, l, u, y - 1);
                        if (world.GetChunkFromWorldPos(pc) != null && world.GetBlock(pc).isair && !changes.ContainsKey(pc))
                        {
                            order.Add(pc);
                            changes[pc] = new BlockChangeInfo(pc, cube, MarchingCubes.DensityAir);
                        }
                    }
                }

                torchAt.Add(y + 2); // one per level, just above the doorway: hung once the walls are listed

                foreach (var ex in lv.Exits)
                {
                    var hall = ex.Hall > 0 ? Math.Max(ex.Hall, BoreProgram.MinHallway) : BoreProgram.MinHallway;
                    var mat = ex.Lining < 0 ? job.Lining : ex.Lining;
                    var wallCube = LiningCubeFor(mat);
                    var reached = 1; // the last k of the hallway that could be cut
                    for (var k = 2; k <= hall + 2; k++)
                    {
                        var lower = ShaftCell(center, ex.Side, 0, k, y);
                        var upper = ShaftCell(center, ex.Side, 0, k, y + 1);
                        if (world.GetChunkFromWorldPos(lower) == null || world.GetChunkFromWorldPos(upper) == null)
                        {
                            break;
                        }

                        var stop = false;
                        foreach (var c in new[] { lower, upper })
                        {
                            var bv = world.GetBlock(c);
                            if (IsBedrock(bv) || bv.Block is BlockShaftDigger)
                            {
                                stop = true;
                            }
                        }

                        if (stop)
                        {
                            Tbm.Log.Warning($"Job {job.Id}: the hallway on side {ex.Side} at layer {y} meets bedrock after {k - 2} m");
                            break;
                        }

                        reached = k;
                        foreach (var c in new[] { lower, upper })
                        {
                            holes.Add(c);
                            if (!world.GetBlock(c).isair)
                            {
                                carve.Add(new BlockChangeInfo(c, BlockValue.Air, MarchingCubes.DensityAir));
                            }
                        }
                    }

                    if (mat > 0)
                    {
                        for (var k = 2; k <= reached; k++) // k = 2 is the shaft ring: its frame round the doorway is lined here, because the ring pass skips rock that faces open air, and a cut doorway is open air
                        {
                            for (var l = -1; l <= 1; l++)
                            {
                                for (var dy = -1; dy <= 2; dy++)
                                {
                                    if (l == 0 && (dy == 0 || dy == 1))
                                    {
                                        continue; // the walkway itself
                                    }

                                    var wc = ShaftCell(center, ex.Side, l, k, y + dy);
                                    if (wc.y < 1 || world.GetChunkFromWorldPos(wc) == null || changes.ContainsKey(wc) || holes.Contains(wc))
                                    {
                                        continue;
                                    }

                                    var wbv = world.GetBlock(wc);
                                    if (!IsSolidGround(wbv) || IsLiningBlock(wbv) || IsBedrock(wbv))
                                    {
                                        continue;
                                    }

                                    if (job.Round && k == 2)
                                    {
                                        // In a round shaft the ring stays round round the doorway (the ring pass lays it). Only the sill is a full block, in the shaft's lining.
                                        if (l == 0 && dy == -1)
                                        {
                                            order.Add(wc);
                                            changes[wc] = new BlockChangeInfo(wc, cube, MarchingCubes.DensityAir);
                                            holes.Add(wc); // not for the ring pass to replace
                                        }
                                        else if (wc.y >= lo)
                                        {
                                            order.Add(wc);
                                            changes[wc] = new BlockChangeInfo(wc, RoundShaft.Piece(job.Lining, wc.x - center.x, wc.z - center.z), MarchingCubes.DensityAir);
                                        }
                                        else
                                        {
                                            order.Add(wc);
                                            changes[wc] = new BlockChangeInfo(wc, cube, MarchingCubes.DensityAir); // below the shaft: floor
                                        }
                                    }
                                    else if (mat == job.Lining)
                                    {
                                        order.Add(wc);
                                        changes[wc] = new BlockChangeInfo(wc, wallCube, MarchingCubes.DensityAir);
                                    }
                                    else
                                    {
                                        List<BlockChangeInfo> own;
                                        if (!walls.TryGetValue(mat, out own))
                                        {
                                            own = new List<BlockChangeInfo>();
                                            walls[mat] = own;
                                        }

                                        own.Add(new BlockChangeInfo(wc, wallCube, MarchingCubes.DensityAir));
                                    }
                                }
                            }
                        }
                    }

                    if (ex.Door > 0 && reached == hall + 2)
                    {
                        doors.Add(new KeyValuePair<Vector3i, KeyValuePair<int, int>>(ShaftCell(center, ex.Side, 0, hall + 2, y), new KeyValuePair<int, int>(ex.Side, ex.Door)));
                    }
                }
            }

            if (carve.Count > 0)
            {
                Apply(job, carve); // the doorways and hallways are open before the shaft is lined
            }

            foreach (var kv in walls)
            {
                var paid = PayLiningCells(job, kv.Key, kv.Value);
                if (paid.Count > 0)
                {
                    Apply(job, paid);
                }
            }

            foreach (var d in doors)
            {
                var door = PayDoor(world, job, d.Value.Value);
                if (!door.isair)
                {
                    door.rotation = (byte)(((d.Value.Key + DoorRotation) % 4 + 4) % 4);
                    doorChanges.Add(new BlockChangeInfo(d.Key, door, MarchingCubes.DensityAir)); // placed after all the lining, in a change of its own (the upper half is added by the block itself)
                }
            }

            Tbm.Log.Out($"Job {job.Id}: {stations.Count} shaft level(s) built at layers {string.Join(", ", stations.ConvertAll(s => s.ToString()).ToArray())}");
            return holes;
        }

        internal const string StakeBlock = "coneConstruction"; // marks the corners of an open, unfinished shaft (a vanilla construction cone: non-solid, nothing to lean on)

        /// <summary>The four corner columns of a shaft's 5 x 5 footprint.</summary>
        private static Vector3i[] StakeColumns(Vector3i centre)
        {
            return new[] { new Vector3i(centre.x - 2, 0, centre.z - 2), new Vector3i(centre.x + 2, 0, centre.z - 2), new Vector3i(centre.x - 2, 0, centre.z + 2), new Vector3i(centre.x + 2, 0, centre.z + 2) };
        }

        /// <summary>A dig-only run (no lining) leaves its hole open, so a stake stands on the ground at each corner of the footprint; any run that lines the shaft takes the stakes down first.</summary>
        private static void MarkOrClearStakes(World world, BoreJob job, Vector3i centre, bool place)
        {
            var cone = Block.GetBlockValue(StakeBlock);
            var changes = new List<BlockChangeInfo>();
            foreach (var col in StakeColumns(centre))
            {
                if (world.GetChunkFromWorldPos(new Vector3i(col.x, centre.y, col.z)) == null)
                {
                    continue;
                }

                var ground = GroundTop(world, col.x, col.z);
                if (place)
                {
                    var at = new Vector3i(col.x, ground + 1, col.z);
                    var bv = world.GetBlock(at);
                    if (!cone.isair && (bv.isair || !IsSolidGround(bv)) && bv.Block.GetBlockName() != StakeBlock)
                    {
                        changes.Add(new BlockChangeInfo(at, cone, MarchingCubes.DensityAir));
                    }
                }
                else
                {
                    for (var y = ground - 1; y <= ground + 4; y++)
                    {
                        var at = new Vector3i(col.x, y, col.z);
                        var bv = world.GetBlock(at);
                        if (!bv.isair && bv.Block.GetBlockName() == StakeBlock)
                        {
                            changes.Add(new BlockChangeInfo(at, BlockValue.Air, MarchingCubes.DensityAir));
                        }
                    }
                }
            }

            if (changes.Count > 0)
            {
                Apply(job, changes);
                Tbm.Log.Out($"Job {job.Id}: {changes.Count} stake(s) {(place ? "put up round" : "taken down from")} the shaft at {centre}");
            }
        }

        /// <summary>
        /// The room over the lid of a round shaft dug down from a tunnel. The round shaft's hatch opens half over the wall line, so rock
        /// there would stop the climber: the room runs one block past it on the ladder's side, 3 high, with lined walls and ceiling
        /// (bare rock bulges into the room). Plates floor the added row beside the hatch.
        /// </summary>
        private static void AddHatchRoom(World world, BoreJob job, Dictionary<Vector3i, BlockChangeInfo> changes, List<Vector3i> order, HashSet<Vector3i> overLid, Vector3i center, int face, int capY, BlockValue cube)
        {
            for (var y = capY; y <= capY + 3; y++)
            {
                for (var l = -2; l <= 2; l++)
                {
                    for (var u = -2; u <= 3; u++)
                    {
                        var wall = Math.Abs(l) == 2 || u == -2 || u == 3;
                        var floor = y == capY && !wall && u == 2;
                        var headroom = y > capY && y < capY + 3 && !wall && u == 2;
                        var ceiling = y == capY + 3 && !wall;
                        if (!(wall && y < capY + 3) && !floor && !headroom && !ceiling)
                        {
                            continue;
                        }

                        if (floor && l == job.LadderL)
                        {
                            continue; // the hatch, placed with the lid
                        }

                        var cell = ShaftCell(center, face, l, u, y);
                        if (world.GetChunkFromWorldPos(cell) == null)
                        {
                            continue;
                        }

                        var bv = world.GetBlock(cell);
                        if (!IsSolidGround(bv) || IsLiningBlock(bv) || IsBedrock(bv) || bv.Block is BlockShaftDigger)
                        {
                            continue; // the doorway and open ground stay open
                        }

                        if (!changes.ContainsKey(cell))
                        {
                            order.Add(cell);
                        }

                        overLid.Add(cell);
                        changes[cell] = new BlockChangeInfo(cell, headroom ? BlockValue.Air : floor ? Plate(job.Lining) : cube, MarchingCubes.DensityAir);
                    }
                }
            }
        }

        /// <summary>
        /// Final pass for a shaft: concrete lining on the ring (bottom to top, so nothing is ever placed under a block
        /// that is already standing), a lined floor, and a lid with a hatch over the ladder. Open cells stay open.
        /// </summary>
        private static void FinishShaft(BoreJob job)
        {
            var world = GameManager.Instance?.World;
            var face = job.ManholeFace;
            var lo = job.ShaftLo;
            var hi = job.ShaftHi;
            var capY = job.ShaftCapY;
            var capBuilt = job.CapStage >= 3;
            job.CapStage = 0;
            job.UpCapping = false;
            job.ManholeFace = -1;
            job.ShaftLo = int.MaxValue;
            job.ShaftHi = int.MinValue;
            job.ShaftCapY = int.MinValue;
            if (world == null || face < 0 || hi < lo)
            {
                return;
            }

            var center = job.ConsolePos;
            if (job.MachineEntityId != 0)
            {
                MarkOrClearStakes(world, job, center, job.Lining == 0);
            }

            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            var order = new List<Vector3i>();
            var cube = LiningCube(job);

            AddShaftFloor(world, changes, order, center, face, lo - 1, cube);
            var top = capY != int.MinValue ? capY - 1 : hi;
            HashSet<int> ladderGaps;
            List<BlockChangeInfo> doorChanges;
            var torchAt = new List<int>(); // the chambers' torches
            var holes = AddLevels(world, job, job.Program != null && job.Program.Segments.Count > 0 ? job.Program.Segments[0] : null, changes, order, center, face, lo, hi, top, capY, cube, out ladderGaps, out doorChanges, torchAt);

            // Uphill of where the machine started: open the interior through solid ground up to the cover.
            for (var y = Math.Max(hi + 1, 1); y <= top; y++)
            {
                for (var l = -1; l <= 1; l++)
                {
                    for (var u = -1; u <= 1; u++)
                    {
                        var ic = ShaftCell(center, face, l, u, y);
                        if (world.GetChunkFromWorldPos(ic) == null)
                        {
                            continue;
                        }

                        var ibv = world.GetBlock(ic);
                        if (IsSolidGround(ibv) && !(ibv.Block is BlockShaftDigger) && !IsLiningBlock(ibv))
                        {
                            order.Add(ic);
                            changes[ic] = new BlockChangeInfo(ic, BlockValue.Air, MarchingCubes.DensityAir);
                        }
                    }
                }
            }

            // One continuous ladder up the middle of the back wall, including layers the machine did not dig itself
            // (the tunnel level at the start of a shaft, or a box we are continuing from).
            // A deployable digger pays for the ladders it fills in here from its storage (a ladder item, wood or iron); the carrier's shafts get them free as before.
            var ladder = Block.GetBlockValue(job.Round ? job.RoundLadder : LadderBlock);
            ladder.rotation = LadderRot(face);
            var gapBag = job.MachineEntityId != 0 ? SupplyBag(world, job, out var gapVehicle) : null;
            var gapsFilled = 0;
            var gapsLeft = 0;
            for (var y = lo; y <= top; y++)
            {
                var lc = ShaftCell(center, face, job.LadderL, 1, y);
                if (y >= 1 && !ladderGaps.Contains(y) && world.GetChunkFromWorldPos(lc) != null && (world.GetBlock(lc).isair || changes.ContainsKey(lc)))
                {
                    var gapLadder = ladder;
                    if (gapBag != null)
                    {
                        var paid = TakeLadders(gapBag, 1, job.Round ? job.RoundLadder : null, out _);
                        if (paid == null)
                        {
                            gapsLeft++;
                            continue; // storage is out of ladders: this cell stays open
                        }

                        gapLadder = Block.GetBlockValue(paid[0]);
                        gapLadder.rotation = LadderRot(face);
                        gapsFilled++;
                    }

                    order.Add(lc);
                    changes[lc] = new BlockChangeInfo(lc, gapLadder, MarchingCubes.DensityAir);
                }
            }

            if (gapBag != null && (gapsFilled > 0 || gapsLeft > 0))
            {
                Tbm.Log.Out($"Job {job.Id}: {gapsFilled} ladder gap(s) filled from the digger's storage, {gapsLeft} left open for want of ladders");
                if (gapsLeft > 0)
                {
                    AddEvent("Job " + job.Id + ": " + gapsLeft + " ladder cell(s) left open, the digger's storage ran out of ladders");
                }
            }

            // Platforms: where a tunnel opens into the shaft, floor over the interior except the ladder cell, so you can
            // step off the ladder, walk through the doorway and climb on (or arrive and carry on down).
            for (var y = lo + 1; y <= top; y++)
            {
                if (job.Round || !IsJunction(world, center, face, y) || IsJunction(world, center, face, y - 1))
                {
                    continue; // not a doorway, or not its lowest layer (the platform belongs at the tunnel floor, never inside the tunnel)
                }

                for (var l = -1; l <= 1; l++)
                {
                    for (var u = -1; u <= 1; u++)
                    {
                        if (l == job.LadderL && u == 1)
                        {
                            continue; // the ladder stays open
                        }

                        var pc = ShaftCell(center, face, l, u, y - 1);
                        if (world.GetChunkFromWorldPos(pc) != null && world.GetBlock(pc).isair && !changes.ContainsKey(pc))
                        {
                            order.Add(pc);
                            changes[pc] = new BlockChangeInfo(pc, cube, MarchingCubes.DensityAir);
                        }
                    }
                }
            }

            // A round shaft off a tunnel: a full block as the hallway doorway's sill. Before the ring pass, which would lay a round piece there.
            if (job.Round && job.HallLen > 0 && job.HallY > lo)
            {
                var sill = ShaftCell(new Vector3i(center.x, job.HallY, center.z), job.HallFace, 0, 2, job.HallY - 1);
                if (world.GetChunkFromWorldPos(sill) != null && !changes.ContainsKey(sill) && IsSolidGround(world.GetBlock(sill)) && !IsBedrock(world.GetBlock(sill)))
                {
                    order.Add(sill);
                    changes[sill] = new BlockChangeInfo(sill, cube, MarchingCubes.DensityAir);
                    holes.Add(sill); // not for the ring pass to replace
                }
            }

            for (var y = lo; y <= (capY != int.MinValue ? capY : top); y++)
            {
                for (var l = -2; l <= 2; l++)
                {
                    for (var u = -2; u <= 2; u++)
                    {
                        if (Math.Abs(l) <= 1 && Math.Abs(u) <= 1)
                        {
                            continue; // the open interior
                        }

                        var cell = ShaftCell(center, face, l, u, y);
                        if (job.Round && y == capY && l == job.LadderL && u == 2)
                        {
                            continue; // the round shaft's hatch goes here, placed with the lid
                        }

                        if (y < 1 || world.GetChunkFromWorldPos(cell) == null || holes.Contains(cell))
                        {
                            continue;
                        }

                        var bv = world.GetBlock(cell);
                        var skirt = capY != int.MinValue && y > GroundTop(world, cell.x, cell.z) && !(bv.Block is BlockShaftDigger);
                        if (y > top && !skirt)
                        {
                            continue; // cover layer: only the downhill side is filled, so the lid has neighbours to hang from
                        }

                        if (skirt && !IsLiningBlock(bv))
                        {
                            order.Add(cell); // downhill: close the wall from the ground up to the cover (plants included)
                            var wallPiece = job.Round ? RoundShaft.Piece(job.Lining, cell.x - center.x, cell.z - center.z) : cube;
                            changes[cell] = new BlockChangeInfo(cell, y > top ? Plate(job.Lining) : wallPiece, MarchingCubes.DensityAir);
                            continue;
                        }

                        if (!IsSolidGround(bv) || IsLiningBlock(bv) || (bv.Block.blockMaterial != null && bv.Block.blockMaterial.id == "Mbedrock"))
                        {
                            continue; // open (tunnel entry, caves), plants, or bedrock: leave it
                        }

                        if (FacesOutsideAir(world, cell, center, face))
                        {
                            continue; // this rock is the wall of the tunnel that meets the shaft: a full block there would stick out into the tunnel
                        }

                        if (!changes.ContainsKey(cell))
                        {
                            order.Add(cell); // a doorway's frame is already listed: once only, it is paid for by the cell
                        }

                        changes[cell] = new BlockChangeInfo(cell, job.Round ? RoundShaft.Piece(job.Lining, cell.x - center.x, cell.z - center.z) : cube, MarchingCubes.DensityAir);
                    }
                }

                // The ring's four inner pieces stand in the corners of the 3x3 interior. Under the lid those corners stay full blocks: the plates lie on them.
                if (job.Round && job.Lining > 0 && y >= 1 && (capY == int.MinValue || y < capY - 1))
                {
                    foreach (var dx in new[] { -1, 1 })
                    {
                        foreach (var dz in new[] { -1, 1 })
                        {
                            var cell = new Vector3i(center.x + dx, y, center.z + dz);
                            if (world.GetChunkFromWorldPos(cell) == null)
                            {
                                continue;
                            }

                            var bv = world.GetBlock(cell);
                            if (bv.Block is BlockShaftDigger || IsBedrock(bv) || IsLiningBlock(bv))
                            {
                                continue;
                            }

                            if (!changes.ContainsKey(cell))
                            {
                                order.Add(cell);
                            }

                            changes[cell] = new BlockChangeInfo(cell, RoundShaft.Piece(job.Lining, dx, dz), MarchingCubes.DensityAir);
                        }
                    }
                }
            }

            // Bottom chamber of a down shaft from a tunnel: the 3x3 base is the room. A doorway on the side the tunnel heads (never the
            // ladder wall or the hallway) leads into a short lined stub where the next tunnel can start, and one torch hangs inside.
            var seg0 = job.Program != null && job.Program.Segments.Count > 0 ? job.Program.Segments[0] : null;
            if (seg0 != null && seg0.Dir == GoDir.ManholeDown && FromTunnel(job) && hi - lo >= 4 && lo >= 2)
            {
                var heading = (((int)Math.Round(job.Walker.Yaw / 90.0) % 4) + 4) % 4;
                var dir = -1;
                foreach (var cand in new[] { heading, (heading + 1) % 4, (heading + 3) % 4, (heading + 2) % 4 })
                {
                    if (cand != face && cand != job.HallFace)
                    {
                        dir = cand;
                        break;
                    }
                }

                if (dir >= 0)
                {
                    // A shaft that ends on bedrock cannot open the bottom layer of the doorway: raise it one layer (the room has no floor to line there).
                    var yd = lo;
                    for (var k = 2; k <= 3; k++)
                    {
                        var bc = ShaftCell(center, dir, 0, k, lo);
                        if (world.GetChunkFromWorldPos(bc) != null && IsBedrock(world.GetBlock(bc)))
                        {
                            yd = lo + 1;
                        }
                    }

                    for (var y = yd; y <= yd + 1; y++)
                    {
                        for (var k = 2; k <= 3; k++)
                        {
                            var dc = ShaftCell(center, dir, 0, k, y);
                            if (world.GetChunkFromWorldPos(dc) == null)
                            {
                                continue;
                            }

                            var dbv = world.GetBlock(dc);
                            if (dbv.isair || (dbv.Block.blockMaterial != null && dbv.Block.blockMaterial.id == "Mbedrock") || dbv.Block is BlockShaftDigger)
                            {
                                continue;
                            }

                            if (changes.ContainsKey(dc))
                            {
                                order.Remove(dc);
                            }

                            order.Add(dc);
                            changes[dc] = new BlockChangeInfo(dc, BlockValue.Air, MarchingCubes.DensityAir);
                        }
                    }

                    // Walls of the stub: both sides, floor, ceiling at k = 3, and the end wall at k = 4.
                    for (var l = -1; l <= 1; l++)
                    {
                        for (var y = yd - 1; y <= yd + 2; y++)
                        {
                            foreach (var k in new[] { 3, 4 })
                            {
                                var inside = k == 3 && l == 0 && (y == yd || y == yd + 1);
                                if (inside)
                                {
                                    continue;
                                }

                                var wc = ShaftCell(center, dir, l, k, y);
                                if (y < 1 || world.GetChunkFromWorldPos(wc) == null || changes.ContainsKey(wc))
                                {
                                    continue;
                                }

                                var wbv = world.GetBlock(wc);
                                if (!IsSolidGround(wbv) || IsLiningBlock(wbv) || (wbv.Block.blockMaterial != null && wbv.Block.blockMaterial.id == "Mbedrock"))
                                {
                                    continue;
                                }

                                order.Add(wc);
                                changes[wc] = new BlockChangeInfo(wc, cube, MarchingCubes.DensityAir);
                            }
                        }
                    }

                    torchAt.Add(lo + 1);

                    Tbm.Log.Out($"Job {job.Id}: bottom chamber doorway on side {dir} at layer {yd}");
                }
            }

            // The hallway to the tunnel: lined on its walls, floor and ceiling from the doorway in the shaft ring to the wall around the door, with the door in the last cell.
            var hallCells = new HashSet<Vector3i>(); // hallway cells are not subject to the shaft's height limit below
            if (job.Round && job.HallLen > 0 && capY != int.MinValue && capY == job.HallY)
            {
                AddHatchRoom(world, job, changes, order, hallCells, center, face, capY, cube); // above the lid too, so exempt like the hallway
            }

            if (job.HallLen > 0 && job.HallFace >= 0)
            {
                var hc = new Vector3i(center.x, job.HallY, center.z);
                for (var k = 2; job.Lining > 0 && k <= job.HallLen + 2; k++) // k = 2 is the doorway through the shaft ring, k = HallLen + 2 the wall plane around the door
                {
                    for (var l = -1; l <= 1; l++)
                    {
                        for (var dy = -1; dy <= 2; dy++)
                        {
                            if (l == 0 && (dy == 0 || dy == 1))
                            {
                                continue; // the walkway itself
                            }

                            var wc = ShaftCell(hc, job.HallFace, l, k, job.HallY + dy);
                            if (wc.y < 1 || world.GetChunkFromWorldPos(wc) == null || changes.ContainsKey(wc))
                            {
                                continue;
                            }

                            var wbv = world.GetBlock(wc);
                            if (!IsSolidGround(wbv) || IsLiningBlock(wbv) || (wbv.Block.blockMaterial != null && wbv.Block.blockMaterial.id == "Mbedrock"))
                            {
                                continue;
                            }

                            // In a round shaft the ring stays round round the doorway; the sill, anything under the shaft and the square landing over a lid are full blocks.
                            var piece = job.Round && k == 2 && !(l == 0 && dy == -1) && wc.y >= lo && (capY == int.MinValue || wc.y < capY) ? RoundShaft.Piece(job.Lining, wc.x - center.x, wc.z - center.z) : cube;
                            order.Add(wc);
                            hallCells.Add(wc);
                            changes[wc] = new BlockChangeInfo(wc, piece, MarchingCubes.DensityAir);
                        }
                    }
                }

                var doorCell = ShaftCell(hc, job.HallFace, 0, job.HallLen + 2, job.HallY); // the tunnel end of the hallway
                if (job.Door > 0 && world.GetChunkFromWorldPos(doorCell) != null && world.GetBlock(doorCell).isair)
                {
                    var door = PayDoor(world, job);
                    if (!door.isair)
                    {
                        door.rotation = (byte)(((job.HallFace + DoorRotation) % 4 + 4) % 4);
                        hallCells.Add(doorCell);
                        order.Add(doorCell); // the upper half is added by the block itself (a 1 x 2 multi-block)
                        changes[doorCell] = new BlockChangeInfo(doorCell, door, MarchingCubes.DensityAir);
                    }
                }
            }

            if (capY != int.MinValue && seg0 != null && seg0.Dir == GoDir.Manhole && capY - 2 > lo)
            {
                torchAt.Add(capY - 2); // the chamber under the hatch
            }

            // The chambers' torches, then more wherever a stretch is longer than the torch spacing. After the walls, so each has one to hang on.
            torchAt.AddRange(ShaftTorchMath.Between(lo, top, torchAt, job.ShaftTorchEvery));
            foreach (var y in torchAt)
            {
                HangShaftTorch(world, job, center, face, y, changes, order);
            }

            if (capY != int.MinValue)
            {
                var hatch = Block.GetBlockValue(HatchBlock); // replaced by the paid kind (job.HatchName) below
                hatch.rotation = HatchRot(face); // turns with the shaft, so it is the same relative to the ladder wall
                for (var l = -1; l <= 1; l++)
                {
                    for (var u = -1; u <= 1; u++)
                    {
                        if (!(l == job.LadderL && u == 1))
                        {
                            var under = ShaftCell(center, face, l, u, capY - 1); // solid blocks for the plates to lie on
                            if (world.GetChunkFromWorldPos(under) != null && !(world.GetBlock(under).Block is BlockShaftDigger) && (!capBuilt || world.GetBlock(under).isair))
                            {
                                if (!changes.ContainsKey(under))
                                {
                                    order.Add(under);
                                }

                                changes[under] = new BlockChangeInfo(under, cube, MarchingCubes.DensityAir);
                            }
                        }

                        var cell = ShaftCell(center, face, l, u, capY);
                        if (world.GetChunkFromWorldPos(cell) == null || world.GetBlock(cell).Block is BlockShaftDigger || (capBuilt && !world.GetBlock(cell).isair))
                        {
                            continue; // when the stage-built cap already stands, only the hole the machine left is filled
                        }

                        if (l == job.LadderL && u == 1)
                        {
                            PayHatchIfPossible(world, job); // a carrier's final pass cannot wait: it places a hatch either way; a rig's hatch is only placed once paid
                            if (job.MachineEntityId != 0 && !job.HatchPaid)
                            {
                                Tbm.Log.Warning($"Job {job.Id}: no hatch, wood or forged iron in storage: the lid is left without a hatch");
                                continue;
                            }

                            hatch = Block.GetBlockValue(job.HatchName);
                            hatch.rotation = HatchRot(face);
                        }

                        var piece = (l == job.LadderL && u == 1) ? hatch : Plate(job.Lining);
                        if (l == job.LadderL && u == 1 && job.Round)
                        {
                            var hatchCell = ShaftCell(center, face, l, 2, capY);
                            if (!changes.ContainsKey(hatchCell))
                            {
                                order.Add(hatchCell);
                            }

                            changes[hatchCell] = new BlockChangeInfo(hatchCell, RoundShaft.Hatch(job.HatchName, hatch.rotation), MarchingCubes.DensityAir);
                            piece = RoundShaft.HalfPlate(job.Lining, face);
                        }

                        if (!changes.ContainsKey(cell))
                        {
                            order.Add(cell);
                        }

                        changes[cell] = new BlockChangeInfo(cell, piece, MarchingCubes.DensityAir);
                    }
                }
            }

            if (order.Count == 0)
            {
                if (doorChanges.Count > 0)
                {
                    QueueDoors(job, doorChanges);
                }

                return;
            }

            var list = new List<BlockChangeInfo>(order.Count);
            foreach (var key in order)
            {
                if (capY != int.MinValue && key.y > capY && !hallCells.Contains(key))
                {
                    continue; // hard limit: the cover layer is as high as the shaft ever builds
                }

                list.Add(changes[key]);
            }

            // Lining is paid for from storage: an unlined shaft gets no lining, plates or hatch; otherwise as many cells as the
            // stock covers are lined (bottom to top) and the rest are left as they are.
            var liningCells = 0;
            foreach (var ch in list)
            {
                if (IsLiningBlock(ch.blockValue) || IsPlateName(ch.blockValue.Block.GetBlockName()))
                {
                    liningCells++;
                }
            }

            var liningAllowed = liningCells;
            if (job.Lining == 0)
            {
                liningAllowed = 0;
            }
            else if (liningCells > 0)
            {
                var liningBag = SupplyBag(world, job, out var liningVehicle);
                if (liningBag != null)
                {
                    liningAllowed = Math.Min(liningCells, LiningAvailable(liningBag, job.Lining) / LiningPerCell);
                    var liningChanged = false;
                    TakeLining(liningBag, job.Lining, liningAllowed * LiningPerCell, ref liningChanged);
                    if (liningChanged && liningVehicle != null)
                    {
                        liningVehicle.SetBagModified();
                    }
                }

                if (liningAllowed < liningCells)
                {
                    Tbm.Log.Warning($"Job {job.Id}: only {liningAllowed} of {liningCells} lining cells could be paid for ({LiningName(job.Lining)} ran short)");
                    AddEvent("Job " + job.Id + ": lining ran short, " + (liningCells - liningAllowed) + " cells left unlined");
                }
            }

            var droppedCap = new List<BlockChangeInfo>();
            list.RemoveAll(ch =>
            {
                var bname = ch.blockValue.Block.GetBlockName();
                if (IsHatchName(bname))
                {
                    return job.Lining == 0;
                }

                if (!IsLiningBlock(ch.blockValue) && !IsPlateName(bname))
                {
                    return false;
                }

                if (liningAllowed > 0)
                {
                    liningAllowed--;
                    return false;
                }

                if (job.Lining != 0 && capY != int.MinValue && ch.blockValueRef.BlockPosition.y >= capY - 1)
                {
                    droppedCap.Add(ch); // the lid and what it lies on: built in wood below, if wood is there
                }

                return true;
            });

            list.AddRange(WoodenCap(world, job, droppedCap));

            if (list.Count == 0)
            {
                if (doorChanges.Count > 0)
                {
                    QueueDoors(job, doorChanges);
                }

                return;
            }

            Apply(job, list);
            if (doorChanges.Count > 0)
            {
                QueueDoors(job, doorChanges);
            }

            if (capY != int.MinValue && job.Lining > 0)
            {
                MeetGround(world, job, center, face, capY - 1);
            }

            AddEvent("Shaft lined: " + (hi - lo + 1) + " layers");
        }

        /// <summary>
        /// Lets the ground run in under the edge of the cover. Beside a block cell the terrain mesh bevels its edge down half a metre, a
        /// groove round the plates that a thin round wall leaves open to look down. The wall cells in the top ground layer are given solid
        /// density (the blocks stay), so the bevel falls inside the shaft's top, hidden by the blocks the plates lie on. The wall cell under
        /// the hatch is left alone: ground there would poke into the way out.
        /// </summary>
        private static void MeetGround(World world, BoreJob job, Vector3i center, int face, int layer)
        {
            var changes = new List<BlockChangeInfo>();
            for (var l = -2; l <= 2; l++)
            {
                for (var u = -2; u <= 2; u++)
                {
                    if ((Math.Abs(l) < 2 && Math.Abs(u) < 2) || (l == job.LadderL && u == 2))
                    {
                        continue;
                    }

                    var cell = ShaftCell(center, face, l, u, layer);
                    if (world.GetChunkFromWorldPos(cell) == null)
                    {
                        continue;
                    }

                    var bv = world.GetBlock(cell);
                    var dx = cell.x - center.x;
                    var dz = cell.z - center.z;
                    var outside = new Vector3i(cell.x + (Math.Abs(dx) == 2 ? dx / 2 : 0), layer, cell.z + (Math.Abs(dz) == 2 ? dz / 2 : 0));
                    var ground = world.GetBlock(outside);
                    if (!bv.isair && !bv.Block.shape.IsTerrain() && !ground.isair && ground.Block.shape.IsTerrain())
                    {
                        changes.Add(DensityOnly(cell, bv, MarchingCubes.DensityTerrain, true));
                    }
                }
            }

            if (changes.Count > 0)
            {
                Apply(job, changes);
            }
        }

        /// <summary>Add the stamp's cells around <paramref name="center"/>, skipping ones already inside the previous stamp.</summary>
        /// <summary>Open cut: over each column of the stamp, the rock between the roof and the ground goes too where no more than <see cref="CutCover"/> layers lie over the roof, so the way out is a trench, not a tube under a skin of rock.</summary>
        private static void AddCut(World world, BoreJob job, List<Vector3i> cells, BoreProfile profile, Vector3i center)
        {
            for (var dx = -profile.HalfWidth; dx <= profile.HalfWidth; dx++)
            {
                for (var dz = -profile.HalfWidth; dz <= profile.HalfWidth; dz++)
                {
                    var x = center.x + dx;
                    var z = center.z + dz;
                    if (world.GetChunkFromWorldPos(new Vector3i(x, center.y, z)) == null)
                    {
                        continue;
                    }

                    var top = CutTop(world, job, x, z);
                    var roof = center.y + profile.Height - 1;
                    job.CutCols.Add(new Vector3i(x, 0, z));

                    for (var y = roof + 1; y <= top; y++)
                    {
                        var cell = new Vector3i(x, y, z);
                        if (!cells.Contains(cell))
                        {
                            cells.Add(cell);
                        }
                    }
                }
            }
        }

        /// <summary>The ground height of a column as it was before the cut took the rock off it (the cut lowers the height the world reports, which would end the climb at once).</summary>
        private static int CutTop(World world, BoreJob job, int x, int z)
        {
            var key = new Vector3i(x, 0, z);
            int top;
            if (!job.CutGround.TryGetValue(key, out top))
            {
                top = GroundTop(world, x, z);
                job.CutGround[key] = top;
            }

            return top;
        }

        /// <summary>Layers of rock over the roof at which a breaching slope opens the cut.</summary>
        public const int CutCover = 3;

        private static void AddStamp(List<Vector3i> cells, BoreProfile profile, Vector3i center, Vector3i? previous, Vector3i? exclude)
        {
            for (var dx = -profile.HalfWidth; dx <= profile.HalfWidth; dx++)
            {
                for (var dz = -profile.HalfWidth; dz <= profile.HalfWidth; dz++)
                {
                    for (var dy = 0; dy < profile.Height; dy++)
                    {
                        var cell = new Vector3i(center.x + dx, center.y + dy, center.z + dz);
                        if (exclude.HasValue && cell == exclude.Value)
                        {
                            continue;
                        }

                        if (previous.HasValue && profile.Contains(cell, previous.Value))
                        {
                            continue;
                        }

                        cells.Add(cell);
                    }
                }
            }
        }

        // ---- supplies: timber frames and torches from the carrier's storage ----

        /// <summary>Is the cell within 3 of the shaft's hallway (the box from the tunnel to the shaft centre)?</summary>
        private static bool NearShaft(KeyValuePair<Vector3i, Vector3i> spot, Vector3i cell, int margin)
        {
            var from = spot.Key;
            var to = spot.Value;
            return cell.x >= Math.Min(from.x, to.x) - margin && cell.x <= Math.Max(from.x, to.x) + margin
                && cell.z >= Math.Min(from.z, to.z) - margin && cell.z <= Math.Max(from.z, to.z) + margin
                && Math.Abs(from.y - cell.y) <= 6;
        }

        private static bool NearAnyShaft(BoreJob job, Vector3i cell)
        {
            foreach (var spot in job.ShaftSpots)
            {
                if (NearShaft(spot, cell, 2 + job.Profile.HalfWidth))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The hallway to a shaft beside this tunnel, outside the tunnel's own bore: the walkway strip (one cell wide, two high) from the tunnel
        /// wall to the shaft. The tunnel lining leaves it alone because the hallway is carved through it; the rest of the tunnel
        /// next to a shaft (floor, ceiling, walls beside the hallway) is lined like everywhere else.
        /// </summary>
        private static bool InHallwayZone(BoreJob job, Vector3i cell)
        {
            var hw = job.Profile.HalfWidth;
            foreach (var spot in job.ShaftSpots)
            {
                var from = spot.Key;
                var to = spot.Value;
                if (cell.y - from.y < 0 || cell.y - from.y > 1)
                {
                    continue; // only the two layers of the walkway are carved by the hallway; everything else around it is lined like the rest of the tunnel
                }

                int along, perp, length;
                if (to.x != from.x)
                {
                    along = (cell.x - from.x) * Math.Sign(to.x - from.x);
                    perp = Math.Abs(cell.z - from.z);
                    length = Math.Abs(to.x - from.x);
                }
                else
                {
                    along = (cell.z - from.z) * Math.Sign(to.z - from.z);
                    perp = Math.Abs(cell.x - from.x);
                    length = Math.Abs(to.z - from.z);
                }

                if (along >= hw + 1 && along <= length && perp == 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static Vector3i DiagHeading(double yaw)
        {
            var rad = yaw * Math.PI / 180.0;
            return new Vector3i((int)Math.Round(Math.Sin(rad)), 0, (int)Math.Round(Math.Cos(rad)));
        }

        // Diagonal frames are switched off: stock pole shapes cannot make a continuous diagonal beam. Needs custom models (see Roadmap).
        private const bool DiagonalFrames = false;

        // Beveled bore edges are switched off: a 1 m ramp is too coarse for a 3 to 5 m bore (play-test 2026-11-25: slabs). Needs smaller shapes.
        private const bool BevelEdges = false;

        private const int StraightNeeded = 3;  // steps in a row along one axis before a frame or torch is placed

        private static void QueueSupplies(BoreJob job, Vector3i from, Vector3i to)
        {
            // Frame pieces are axis-aligned blocks, so they only fit a tunnel that runs along X or Z. On diagonals and in curves
            // a due frame or torch waits for the next straight stretch.
            var dx = to.x - from.x;
            var dz = to.z - from.z;
            var cardinal = (dx == 0) != (dz == 0);
            var dir = new Vector3i(Math.Sign(dx), 0, Math.Sign(dz));
            if (cardinal && dir == job.StraightDir)
            {
                job.StraightRun++;
            }
            else
            {
                job.StraightDir = dir;
                job.StraightRun = cardinal ? 1 : 0;
            }

            var straight = cardinal && job.StraightRun >= StraightNeeded && !NearAnyShaft(job, to);
            var yaw = job.Walker.Yaw;
            var diagYaw = Math.Abs((((yaw % 90.0) + 90.0) % 90.0) - 45.0) < 0.5;
            if (diagYaw && job.DiagRun > 0 && Math.Abs(job.DiagYaw - yaw) < 0.5)
            {
                job.DiagRun++;
            }
            else
            {
                job.DiagYaw = yaw;
                job.DiagRun = diagYaw ? 1 : 0;
            }

            var diagonal = diagYaw && job.DiagRun >= StraightNeeded && !NearAnyShaft(job, to);
            if (job.TunnelLining > 0 && job.CarrierId != 0 && !job.Profile.Round)
            {
                // The lining and smoothing lag is shorter than the frame lag: slot the order in by release step, so it runs before
                // the frame that was queued earlier (a frame first would leave its posts standing in the bevel as loose triangles).
                if (to.y != from.y)
                {
                    job.LastYStep = job.Steps;
                }

                // Edge bevels only go in a long flat straight stretch: in curves and on slopes the ramps pile up into slabs and the
                // runs end in loose triangles, so there the staircase smoothing alone is used.
                var flatStraight = cardinal && job.StraightRun >= 2 * job.Profile.HalfWidth + 3 && job.Steps - job.LastYStep > 2 * job.Profile.HalfWidth + 3;
                // Rail-grade slopes (1:6 and 1:8) get floor ramps of the vanilla ramp6m0k / ramp8m0k pieces where the rail ramps will sit,
                // so the 45 degree staircase smoothing is left out there.
                var stepSeg = job.Walker.StepSegment;
                var railRun = stepSeg != null && stepSeg.Kind == SegmentKind.Slope && SlopePieceName(stepSeg.Run, 1) != null ? stepSeg.Run : 0;
                // A level run that has been straight since its start (or for a few metres) has flat walls: staircase smoothing there only finds false
                // corners at the open mouth, where the roof starts or stops, and puts wedges on the wall tops.
                var levelStraight = cardinal && to.y == from.y && job.Steps - job.LastYStep > 2 * job.Profile.HalfWidth + 3
                    && (job.StraightRun >= 2 * job.Profile.HalfWidth + 3 || job.StraightRun >= job.Steps);
                var lining = new SupplyOrder { Cell = to, Lining = true, Bevel = BevelEdges && job.Bevel && flatStraight, ReleaseStep = job.Steps + LiningLag, Step = dir, NoSmooth = railRun > 0 || levelStraight };
                InsertByRelease(job, lining);
                if (railRun > 0 && to.y != from.y)
                {
                    var rad = job.Walker.Yaw * Math.PI / 180.0;
                    int hx = (int)Math.Round(Math.Sin(rad)), hz = (int)Math.Round(Math.Cos(rad));
                    if (Math.Abs(hx) + Math.Abs(hz) == 1)
                    {
                        // The new level's floor starts HalfWidth cells behind the machine (the bore reaches back that far). The ramp lies on
                        // the low side of that step: before it when climbing (already bored), after it when diving (bored RunLength cells on).
                        var ascend = to.y > from.y;
                        var hw = job.Profile.HalfWidth;
                        var first = new Vector3i(to.x - hw * hx, ascend ? from.y : to.y, to.z - hw * hz);
                        InsertByRelease(job, new SupplyOrder { Cell = first, FloorRamp = true, RampRun = railRun, RampAscend = ascend, Step = new Vector3i(hx, 0, hz), ReleaseStep = job.Steps + LiningLag + (ascend ? 0 : railRun) });

                        // The ceiling ramp lies over the floor ramp, in the lining layer above the low level: the ceiling rises as the floor
                        // does, so the clearance stays the full tunnel height (a ceiling ramp on the high side would pinch it by a block).
                        var lowY = ascend ? from.y : to.y;
                        InsertByRelease(job, new SupplyOrder { Cell = new Vector3i(first.x, lowY + job.Profile.Height, first.z), FloorRamp = true, RampCeiling = true, RampRun = railRun, RampAscend = ascend, Step = new Vector3i(hx, 0, hz), ReleaseStep = job.Steps + LiningLag + (ascend ? 0 : railRun) });
                    }
                }
            }

            else if (job.CarrierId != 0 && job.TunnelLining == 0 && SmoothUnlinedSlopes && to.y != from.y && cardinal)
            {
                // An unlined slope: the same floor and ceiling ramp orders, shaped by densities (BuildDensityRamp) for any grade.
                var seg = job.Walker.StepSegment;
                if (seg != null && seg.Kind == SegmentKind.Slope && seg.Rise >= 1 && seg.Run % seg.Rise == 0)
                {
                    var effRun = seg.Run / seg.Rise;
                    var hx = dir.x;
                    var hz = dir.z;
                    var ascend = to.y > from.y;
                    var hw = job.Profile.HalfWidth;
                    var first = new Vector3i(to.x - hw * hx, ascend ? from.y : to.y, to.z - hw * hz);
                    var release = job.Steps + LiningLag + (ascend ? 0 : effRun);
                    InsertByRelease(job, new SupplyOrder { Cell = first, FloorRamp = true, RampRun = effRun, RampAscend = ascend, Step = new Vector3i(hx, 0, hz), ReleaseStep = release });
                    var lowY = ascend ? from.y : to.y;
                    InsertByRelease(job, new SupplyOrder { Cell = new Vector3i(first.x, lowY + job.Profile.Height, first.z), FloorRamp = true, RampCeiling = true, RampRun = effRun, RampAscend = ascend, Step = new Vector3i(hx, 0, hz), ReleaseStep = release });
                }
            }

            var alongX = dx != 0;
            if (job.SupportEvery > 0 && job.Steps % job.SupportEvery == 0)
            {
                job.FrameDue = true;
            }

            if (job.TorchEvery > 0 && job.Steps % job.TorchEvery == 0)
            {
                job.TorchDue = true;
            }

            if (job.TunnelLining > 0)
            {
                job.FrameDue = false; // a lined tunnel needs no timber frames
            }

            if (job.FrameDue && straight)
            {
                job.FrameDue = false;
                job.SupplyQueue.Add(new SupplyOrder { Cell = to, AlongX = alongX, ReleaseStep = job.Steps + SupplyLag });
            }
            else if (job.FrameDue && diagonal && DiagonalFrames)
            {
                job.FrameDue = false;
                job.SupplyQueue.Add(new SupplyOrder { Cell = to, Diag = true, ReleaseStep = job.Steps + SupplyLag, Step = DiagHeading(yaw) });
            }

            if (job.TorchDue && straight)
            {
                job.TorchDue = false;
                // On a lined slope the floor ramps go in up to LiningLag + 8 metres behind the machine; the torch waits for them so it can
                // be hung at mid-wall height above the ramp instead of the flat floor.
                var torchLag = job.TunnelLining > 0 && HasSlope(job.Program) ? LiningLag + 9 : SupplyLag;
                InsertByRelease(job, new SupplyOrder { Cell = to, AlongX = alongX, Torch = true, ReleaseStep = job.Steps + torchLag, Step = dir });
            }
            else if (job.TorchDue && diagonal)
            {
                job.TorchDue = false;
                job.SupplyQueue.Add(new SupplyOrder { Cell = to, Torch = true, Diag = true, ReleaseStep = job.Steps + SupplyLag, Step = DiagHeading(yaw) });
            }
        }

        private static void InsertByRelease(BoreJob job, SupplyOrder order)
        {
            var at = job.SupplyQueue.Count;
            while (at > 0 && job.SupplyQueue[at - 1].ReleaseStep > order.ReleaseStep)
            {
                at--;
            }

            job.SupplyQueue.Insert(at, order);
        }

        /// <summary>Place the queued frames and torches that are due. Returns false while the machine must wait for supplies.</summary>
        private static bool ProcessSupplies(World world, BoreJob job, EntityVehicle carrier, bool final)
        {
            UndoHistory.LedgerRoot = RootOf(job).Id;
            var bag = carrier.bag;
            var changed = false;
            var ok = true;
            while (job.SupplyQueue.Count > 0)
            {
                var order = job.SupplyQueue[0];
                if (!final && job.Steps < order.ReleaseStep)
                {
                    break;
                }

                if (world.GetChunkFromWorldPos(order.Cell) == null)
                {
                    break; // not loaded: try again next tick
                }

                UndoHistory.LedgerCell = order.Cell;
                var changes = new List<BlockChangeInfo>();
                if (order.Lining || order.FloorRamp)
                {
                    int cells;
                    job.PortalDrops.Clear();
                    if (order.FloorRamp)
                    {
                        cells = BuildFloorRamp(world, job, order, changes);
                    }
                    else
                    {
                        cells = BuildTunnelLining(world, job, order.Cell, order.Step, changes);
                        if (!order.NoSmooth)
                        {
                            cells += BuildSmoothing(world, job, order.Cell, order.Step, order.Bevel, changes);
                        }
                    }

                    if (cells > 0)
                    {
                        if (LiningAvailable(bag, TunnelMat(job)) < cells * LiningPerCell)
                        {
                            if (final)
                            {
                                job.SupplyQueue.RemoveAt(0);
                                continue;
                            }

                            var what = LiningName(TunnelMat(job)) + " for the tunnel lining";
                            if (job.WaitingFor != what)
                            {
                                job.WaitingFor = what;
                                AddEvent("Job " + job.Id + " waiting: out of " + what);
                                Notify(job.OwnerEntityId, "The TBM is out of " + what + ". Add some to its storage.");
                            }

                            ok = false;
                            break;
                        }

                        TakeLining(bag, TunnelMat(job), cells * LiningPerCell, ref changed);
                        changed = true;
                    }

                    if (changes.Count > 0)
                    {
                        Apply(job, changes);
                        HarvestPortalDrops(world, job, bag, ref changed);
                    }

                    job.PortalDrops.Clear();
                    job.SupplyQueue.RemoveAt(0);
                    continue;
                }

                ItemValue item;
                int need;
                if (order.Torch)
                {
                    need = BuildTorch(world, job, order, changes);
                    item = ItemClass.GetItem("meleeToolTorch");
                    if (need == 0 && changes.Count == 0 && (job.Profile.Round || HasCover(world, order.Cell, job.Profile.Height)) && order.Tries < 3 && (order.Step.x != 0 || order.Step.z != 0))
                    {
                        // Both side cells are taken (a frame stands here): try the next cell along the tunnel.
                        order.Cell = order.Cell + order.Step;
                        order.Tries++;
                        job.SupplyQueue[0] = order;
                        continue;
                    }
                }
                else
                {
                    var pieces = order.Diag
                        ? BuildDiagonalFrame(world, order.Cell, order.Step, changes, job.FrameMat, job.Profile.HalfWidth, job.Profile.Height)
                        : BuildFrame(world, order.Cell, order.AlongX, changes, true, job.FrameMat, job.Profile.HalfWidth, job.Profile.Height);
                    need = pieces * (job.FrameMat == 0 ? WoodPerTimber : FramePieceUnits);
                    item = ItemClass.GetItem("resourceWood");
                }

                if (changes.Count > 0 && need > 0)
                {
                    // Bundled stock counts too: bundles are unpacked when the loose stock runs short.
                    var frameOrder = !order.Torch;
                    var paid = frameOrder ? FrameAvailable(bag, job.FrameMat) >= need : EnsureLoose(bag, item, need, ref changed);
                    if (!paid)
                    {
                        if (final)
                        {
                            job.SupplyQueue.RemoveAt(0);
                            continue;
                        }

                        var what = order.Torch ? "torches (1)" : FrameMaterialName(job.FrameMat) + " (" + need + ")";
                        if (job.WaitingFor != what)
                        {
                            job.WaitingFor = what;
                            AddEvent("Job " + job.Id + " waiting: out of " + what);
                            Notify(job.OwnerEntityId, "The TBM is out of " + what + ". Add some to its storage.");
                        }

                        ok = false;
                        break;
                    }

                    if (frameOrder)
                    {
                        TakeFrameMaterial(bag, job.FrameMat, need, ref changed);
                    }
                    else
                    {
                        Spend(bag, item, need);
                    }

                    changed = true;
                    Diag.Out($"[{Tbm.Tag}] Job {job.Id}: placed {(order.Torch ? "a torch" : changes.Count + " frame pieces")} at {order.Cell}, used {need} {(order.Torch ? "torch" : FrameMaterialName(job.FrameMat))}");
                    Apply(job, changes);
                    job.TorchCount += order.Torch ? 1 : 0;
                }

                job.SupplyQueue.RemoveAt(0);
            }

            if (ok && job.WaitingFor.Length > 0)
            {
                job.WaitingFor = "";
                AddEvent("Job " + job.Id + " supplies restocked, continuing");
            }

            if (changed)
            {
                carrier.SetBagModified();
            }

            return ok;
        }

        // ---- support frames: vanilla wood pole shapes, fitted by their real geometry ----
        // A frame piece has to touch the rock: a post stands flush against the side wall, the beam lies flush under the
        // ceiling, the corners hug the wall/ceiling edge. Shapes that are centred in their block never reach the rock, so each
        // piece is chosen by scoring candidate shapes in all 24 rotations against where the piece has to sit (read from the
        // game's loaded meshes), and the best fit is used.

        private static readonly string[] FramePrefix = { "woodShapes", "cobblestoneShapes", "concreteShapes", "steelShapes" };

        private static string[] PostShapes(int mat) { var p = FramePrefix[mat]; return new[] { p + ":poleSideCentered", p + ":pole" }; }
        private static string[] BeamShapes(int mat) { return PostShapes(mat); }
        private static string[] CornerShapes(int mat) { var p = FramePrefix[mat]; return new[] { p + ":poleSquareSideCenteredCorner", p + ":poleTwoWayCorner" }; }

        public const int FramePieceUnits = 2;      // stone, concrete or steel units per frame piece (wood: WoodPerTimber)

        public static string FrameMaterialName(int mat)
        {
            return mat == 3 ? "forged steel" : mat == 2 ? "concrete mix" : mat == 1 ? "cobblestones (or clay and rock)" : "wood";
        }

        /// <summary>Frame material units the bag holds: wood, cobblestone (or clay/rock pairs), concrete mix, forged steel (bundles included).</summary>
        private static int FrameAvailable(Bag bag, int mat)
        {
            return mat == 0 ? CountWithBundles(bag, ItemClass.GetItem("resourceWood"))
                : mat == 3 ? CountWithBundles(bag, ItemClass.GetItem("resourceForgedSteel"))
                : LiningAvailable(bag, mat);
        }

        private static int TakeFrameMaterial(Bag bag, int mat, int units, ref bool changed)
        {
            return mat == 0 ? TakeItems(bag, ItemClass.GetItem("resourceWood"), units, ref changed)
                : mat == 3 ? TakeItems(bag, ItemClass.GetItem("resourceForgedSteel"), units, ref changed)
                : TakeLining(bag, mat, units, ref changed);
        }

        private const float MaxFitError = 0.25f;
        private static readonly Dictionary<string, List<Vector3>> ShapePoints = new Dictionary<string, List<Vector3>>();
        private static readonly Dictionary<string, BlockValue> FitCache = new Dictionary<string, BlockValue>();
        private static readonly Dictionary<string, string> FitReport = new Dictionary<string, string>();

        /// <summary>A shape's mesh vertices in cell-centred coordinates (-0.5..0.5), read from the game's loaded model.</summary>
        private static List<Vector3> MeshPoints(string blockName)
        {
            List<Vector3> cached;
            if (ShapePoints.TryGetValue(blockName, out cached))
            {
                return cached;
            }

            var points = new List<Vector3>();
            var bv = Block.GetBlockValue(blockName);
            var shape = bv.isair ? null : bv.Block.shape as BlockShapeNew;
            if (shape != null)
            {
                var field = typeof(BlockShapeNew).GetField("visualMeshes", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var meshes = field != null ? field.GetValue(shape) as System.Array : null;
                if (meshes != null)
                {
                    foreach (var mesh in meshes)
                    {
                        var vf = mesh == null ? null : mesh.GetType().GetField("Vertices", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        var verts = vf != null ? vf.GetValue(mesh) as List<Vector3> : null;
                        if (verts != null)
                        {
                            points.AddRange(verts);
                        }
                    }
                }
            }

            if (points.Count > 0)
            {
                var min = points[0];
                var max = points[0];
                foreach (var p in points)
                {
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }

                // Models are either centred on the cell or span 0..1; bring them to cell-centred coordinates.
                var shifted = min.x >= -0.01f && min.y >= -0.01f && min.z >= -0.01f && max.x <= 1.01f && max.y <= 1.01f && max.z <= 1.01f;
                if (shifted)
                {
                    for (var i = 0; i < points.Count; i++)
                    {
                        points[i] = points[i] - new Vector3(0.5f, 0.5f, 0.5f);
                    }
                }

                Diag.Out($"[{Tbm.Tag}] Mesh {blockName}: {points.Count} vertices, bounds {min.x:0.00},{min.y:0.00},{min.z:0.00} .. {max.x:0.00},{max.y:0.00},{max.z:0.00}{(shifted ? " (0..1 model, shifted to centred)" : "")}");
            }
            else
            {
                Tbm.Log.Warning($"Mesh {blockName}: no vertices found");
            }

            ShapePoints[blockName] = points;
            return points;
        }

        private static float Sq(float v)
        {
            return v * v;
        }

        /// <summary>
        /// How badly a rotated shape misses its role (0 = perfect). Roles: 0 post (upright, flush against the wall on the
        /// <paramref name="outward"/> side), 1 beam (spans across, flush under the ceiling), 2 corner (hugs the ceiling/wall edge,
        /// one arm down the wall, one along the ceiling). <paramref name="tunnel"/> is the tunnel direction; the frame is thin and centred along it.
        /// </summary>
        private static float FitError(List<Vector3> points, Quaternion q, int role, Vector3 outward, Vector3 tunnel)
        {
            var up = Vector3.up;
            float maxUp = -9f, minUp = 9f, maxOut = -9f, minOut = 9f, maxT = -9f, minT = 9f;
            var centroid = Vector3.zero;
            foreach (var p0 in points)
            {
                var p = q * p0;
                centroid += p;
                maxUp = Math.Max(maxUp, Vector3.Dot(p, up));
                minUp = Math.Min(minUp, Vector3.Dot(p, up));
                maxOut = Math.Max(maxOut, Vector3.Dot(p, outward));
                minOut = Math.Min(minOut, Vector3.Dot(p, outward));
                maxT = Math.Max(maxT, Vector3.Dot(p, tunnel));
                minT = Math.Min(minT, Vector3.Dot(p, tunnel));
            }

            centroid /= points.Count;
            var cUp = Vector3.Dot(centroid, up);
            var cOut = Vector3.Dot(centroid, outward);
            var cT = Vector3.Dot(centroid, tunnel);
            var thinT = Sq(Math.Max(0f, (maxT - minT) - 0.5f)); // the frame is a thin slice across the tunnel
            var err = Sq(cT) * 4f + thinT;
            switch (role)
            {
                case 0: // post
                    err += Sq(maxUp - 0.5f) + Sq(minUp + 0.5f) + Sq(maxOut - 0.5f) + Sq(Math.Max(0f, (maxOut - minOut) - 0.5f)) + Sq(Math.Max(0f, 0.2f - cOut)) + Sq(cUp);
                    break;
                case 1: // beam: spans across (the outward axis), lies against the ceiling
                    err += Sq(maxOut - 0.5f) + Sq(minOut + 0.5f) + Sq(maxUp - 0.5f) + Sq(Math.Max(0f, (maxUp - minUp) - 0.5f)) + Sq(Math.Max(0f, 0.2f - cUp)) + Sq(cOut);
                    break;
                default: // corner: both arms reach the far faces, the bend sits at the ceiling/wall edge
                    err += Sq(maxUp - 0.5f) + Sq(minUp + 0.5f) + Sq(maxOut - 0.5f) + Sq(minOut + 0.5f) + Sq(Math.Max(0f, 0.1f - cUp)) + Sq(Math.Max(0f, 0.1f - cOut));
                    break;
            }

            return err;
        }

        /// <summary>The best (shape, rotation) for a role; cached per role and wall direction.</summary>
        private static BlockValue FitPiece(string role, int roleId, Vector3 outward, Vector3 tunnel, string[] candidates, int rotations = 24)
        {
            var key = candidates[0] + role + rotations + outward.x.ToString("0.0") + outward.y.ToString("0.0") + outward.z.ToString("0.0") + tunnel.x.ToString("0.0") + tunnel.z.ToString("0.0");
            BlockValue cached;
            if (FitCache.TryGetValue(key, out cached))
            {
                return cached;
            }

            var best = BlockValue.Air;
            var bestErr = float.MaxValue;
            var bestName = "";
            foreach (var name in candidates)
            {
                var points = MeshPoints(name);
                var bv = Block.GetBlockValue(name);
                if (points.Count == 0 || bv.isair)
                {
                    continue;
                }

                for (var r = 0; r < rotations; r++)
                {
                    var e = FitError(points, BlockShapeNew.rotationsToQuats[r], roleId, outward, tunnel);
                    if (e < bestErr)
                    {
                        bestErr = e;
                        best = bv;
                        best.rotation = (byte)r;
                        bestName = name + " rotation " + r;
                    }
                }
            }

            if (bestErr > MaxFitError)
            {
                // A poor fit would put crooked timber in the tunnel: place nothing for this role instead.
                Tbm.Log.Warning($"Frame fit for {role} is too poor (error {bestErr:0.000}, best {bestName}); that piece is skipped");
                best = BlockValue.Air;
            }

            FitCache[key] = best;
            var report = role + " (wall " + outward.x.ToString("0") + "," + outward.z.ToString("0") + "): " + (best.isair ? "no usable shape" : bestName + ", error " + bestErr.ToString("0.000"));
            FitReport[key] = report;
            Diag.Out($"[{Tbm.Tag}] Frame fit: {report}");
            return best;
        }

        /// <summary>The fit for every role in both tunnel directions (console command "tbm shapes").</summary>
        public static string FrameFitReport()
        {
            foreach (var alongX in new[] { true, false })
            {
                var cross = alongX ? Vector3.forward : Vector3.right;
                var tunnel = alongX ? Vector3.right : Vector3.forward;
                FitPiece("post", 0, cross, tunnel, PostShapes(0));
                FitPiece("beam", 1, cross, tunnel, BeamShapes(0));
                FitPiece("corner", 2, cross, tunnel, CornerShapes(0));
            }

            return string.Join("; ", new List<string>(FitReport.Values).ToArray());
        }

        /// <summary>
        /// Two posts, two corners and a beam across the bore at the order's cell, each fitted flush to the rock. Fills the
        /// change list; returns the number of pieces placed.
        /// </summary>
        public static int BuildFrame(World world, Vector3i c, bool alongX, List<BlockChangeInfo> changes, bool requireCover = true, int mat = 0, int half = 1, int height = 3)
        {
            var postShapes = PostShapes(mat);
            var beamShapes = BeamShapes(mat);
            var cornerShapes = CornerShapes(mat);
            // On a slope the bore at this column is taller than 3: it reaches down to the lowest floor and up to the highest ceiling of
            // the neighbouring steps. The posts run the whole way down to the floor and the beam sits at the real ceiling.
            var yBottom = c.y;
            while (yBottom > c.y - 5 && world.GetChunkFromWorldPos(new Vector3i(c.x, yBottom - 1, c.z)) != null && world.GetBlock(new Vector3i(c.x, yBottom - 1, c.z)).isair)
            {
                yBottom--;
            }

            var yTop = c.y + height - 1;
            while (yTop < c.y + height + 4 && world.GetChunkFromWorldPos(new Vector3i(c.x, yTop + 1, c.z)) != null && world.GetBlock(new Vector3i(c.x, yTop + 1, c.z)).isair)
            {
                yTop++;
            }

            var coverCell = new Vector3i(c.x, yTop + 1, c.z);
            if (requireCover && !(world.GetChunkFromWorldPos(coverCell) != null && IsSolidGround(world.GetBlock(coverCell))))
            {
                return 0;
            }

            var cross = alongX ? Vector3.forward : Vector3.right; // the frame spans the bore across the tunnel
            var tunnel = alongX ? Vector3.right : Vector3.forward;
            // A frame is all or nothing: if any piece has no good fit, build none of it (and spend no wood).
            for (var wall = -1; wall <= 1; wall += 2)
            {
                if (FitPiece("post", 0, cross * wall, tunnel, postShapes).isair || FitPiece("corner", 2, cross * wall, tunnel, cornerShapes).isair)
                {
                    return 0;
                }
            }

            if (FitPiece("beam", 1, cross, tunnel, beamShapes).isair)
            {
                return 0;
            }

            var count = 0;
            for (var side = -half; side <= half; side++)
            {
                for (var yy = yBottom; yy <= yTop; yy++)
                {
                    var dy = yy == yTop ? 2 : 0;
                    BlockValue piece;
                    if (dy == 2 && Math.Abs(side) < half)
                    {
                        piece = FitPiece("beam", 1, cross, tunnel, beamShapes);
                    }
                    else if (dy == 2)
                    {
                        piece = FitPiece("corner", 2, cross * Math.Sign(side), tunnel, cornerShapes);
                    }
                    else if (Math.Abs(side) == half)
                    {
                        piece = FitPiece("post", 0, cross * Math.Sign(side), tunnel, postShapes);
                    }
                    else
                    {
                        continue; // the middle column stays open for the machine
                    }

                    if (piece.isair)
                    {
                        continue;
                    }

                    var cell = new Vector3i(c.x + (alongX ? 0 : side), yy, c.z + (alongX ? side : 0));
                    if (world.GetChunkFromWorldPos(cell) == null || !world.GetBlock(cell).isair)
                    {
                        continue;
                    }

                    changes.Add(new BlockChangeInfo(cell, piece, MarchingCubes.DensityAir));
                    count++;
                }
            }

            return count;
        }

        /// <summary>The air span of a column: down to the floor and up to the ceiling, starting from a bore of <paramref name="height"/> cells at <paramref name="y"/>.</summary>
        private static bool ColumnSpan(World world, int x, int y, int z, int height, out int yBottom, out int yTop)
        {
            yBottom = y;
            yTop = y + height - 1;
            if (world.GetChunkFromWorldPos(new Vector3i(x, y, z)) == null)
            {
                return false;
            }

            while (yBottom > y - 5 && world.GetChunkFromWorldPos(new Vector3i(x, yBottom - 1, z)) != null && world.GetBlock(new Vector3i(x, yBottom - 1, z)).isair)
            {
                yBottom--;
            }

            while (yTop < y + height + 4 && world.GetChunkFromWorldPos(new Vector3i(x, yTop + 1, z)) != null && world.GetBlock(new Vector3i(x, yTop + 1, z)).isair)
            {
                yTop++;
            }

            return true;
        }

        /// <summary>
        /// A frame in a diagonal tunnel (heading is one of the four (+-1, +-1) directions). The cross-section is a diagonal band:
        /// cells P(s) = centre + s * perpendicular, s from -half to +half. The game has four extra block rotations (45, 135, 225, 315
        /// degrees about the vertical), so the beam across the ceiling is a pole turned 45 degrees in each P(s) cell, and the two
        /// ends are a corner piece (turned the same way) over a post flush to the staircase wall. Returns the number of pieces placed.
        /// </summary>
        public static int BuildDiagonalFrame(World world, Vector3i c, Vector3i heading, List<BlockChangeInfo> changes, int mat, int half, int height)
        {
            if (heading.x == 0 || heading.z == 0)
            {
                return 0;
            }

            var postShapes = PostShapes(mat);
            var beamShapes = BeamShapes(mat);
            var cornerShapes = CornerShapes(mat);
            var px = -heading.z;
            var pz = heading.x;

            // The bore must be the regular diagonal band: solid staircase wall at both ends, rock over the centre.
            int yb0, yt0;
            if (!ColumnSpan(world, c.x, c.y, c.z, height, out yb0, out yt0))
            {
                return 0;
            }

            var cover = new Vector3i(c.x, yt0 + 1, c.z);
            if (!(world.GetChunkFromWorldPos(cover) != null && IsSolidGround(world.GetBlock(cover))))
            {
                return 0;
            }

            var lo = new Vector3i(c.x - px * half, c.y + 1, c.z - pz * half);
            var hi = new Vector3i(c.x + px * half, c.y + 1, c.z + pz * half);
            if (!SolidWall(world, new Vector3i(lo.x - px, lo.y, lo.z)) || !SolidWall(world, new Vector3i(lo.x, lo.y, lo.z - pz))
                || !SolidWall(world, new Vector3i(hi.x + px, hi.y, hi.z)) || !SolidWall(world, new Vector3i(hi.x, hi.y, hi.z + pz)))
            {
                return 0;
            }

            var perp = new Vector3(px, 0, pz).normalized;
            var along = new Vector3(heading.x, 0, heading.z).normalized;
            var beam = FitPiece("beam", 1, perp, along, beamShapes, 28);
            var cornerLo = FitPiece("corner", 2, -perp, along, cornerShapes, 28);   // the end at -half, wall behind it
            var cornerHi = FitPiece("corner", 2, perp, along, cornerShapes, 28);
            var postLo = FitPiece("post", 0, new Vector3(-px, 0, 0), new Vector3(0, 0, 1), postShapes);   // flush to the wall on the x side
            var postHi = FitPiece("post", 0, new Vector3(0, 0, pz), new Vector3(1, 0, 0), postShapes);    // flush to the wall on the z side
            if (beam.isair || cornerLo.isair || cornerHi.isair || postLo.isair || postHi.isair)
            {
                return 0; // a frame is all or nothing
            }

            var count = 0;
            for (var s = -half; s <= half; s++)
            {
                var x = c.x + px * s;
                var z = c.z + pz * s;
                int yb, yt;
                if (!ColumnSpan(world, x, c.y, z, height, out yb, out yt))
                {
                    return 0;
                }

                var end = s == -half ? 0 : s == half ? 1 : -1;
                var top = new Vector3i(x, yt, z);
                if (world.GetBlock(top).isair)
                {
                    changes.Add(new BlockChangeInfo(top, end == 0 ? cornerLo : end == 1 ? cornerHi : beam, MarchingCubes.DensityAir));
                    count++;
                }

                if (end >= 0)
                {
                    for (var y = yb; y < yt; y++)
                    {
                        var cell = new Vector3i(x, y, z);
                        if (world.GetBlock(cell).isair)
                        {
                            changes.Add(new BlockChangeInfo(cell, end == 0 ? postLo : postHi, MarchingCubes.DensityAir));
                            count++;
                        }
                    }
                }
            }

            return count;
        }

        /// <summary>Frames and torches only go where the tunnel is underground: at least one solid block (soil, rock) over the bore.</summary>
        private static bool HasCover(World world, Vector3i c, int height)
        {
            // The layer over the bore, or the one above it: where the next level up of a climb has been bored back over this column
            // the top bore cell is air and the lining (or a ceiling ramp piece) sits one layer higher.
            for (var up = 0; up <= 1; up++)
            {
                var above = new Vector3i(c.x, c.y + height + up, c.z);
                if (world.GetChunkFromWorldPos(above) == null)
                {
                    return false;
                }

                var bv = world.GetBlock(above);
                if (!bv.isair && (IsSolidGround(bv) || IsLiningBlock(bv)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A block a torch can hang on: a full cube, or terrain that is solid through (not a thin or partial surface).</summary>
        private static bool SolidWall(World world, Vector3i p)
        {
            if (world.GetChunkFromWorldPos(p) == null)
            {
                return false;
            }

            var bv = world.GetBlock(p);
            if (!IsSolidGround(bv))
            {
                return false;
            }

            return !bv.Block.shape.IsTerrain() || world.GetDensity(p.x, p.y, p.z) <= -64;
        }

        /// <summary>The first water cell in or touching the cells about to be dug, if any.</summary>
        private static Vector3i? WaterNear(World world, List<Vector3i> cells)
        {
            foreach (var c in cells)
            {
                for (var d = 0; d < 7; d++)
                {
                    var p = c;
                    switch (d)
                    {
                        case 1: p.x++; break;
                        case 2: p.x--; break;
                        case 3: p.y++; break;
                        case 4: p.y--; break;
                        case 5: p.z++; break;
                        case 6: p.z--; break;
                    }

                    if (world.GetChunkFromWorldPos(p) != null && world.IsWater(p))
                    {
                        return p;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// A torch in a diagonal tunnel: walk from the tunnel's centre across to each side; the last open cell before the rock gets
        /// the torch, hung on the solid cardinal neighbour (the wall of a diagonal tunnel is a staircase).
        /// </summary>
        /// <summary>
        /// Lining behind the machine: every solid rock cell in the one-cell shell around the bored square at c (walls, ceiling, floor, edges)
        /// becomes a lining cube. Works on any heading, because the tunnel is the sweep of that square. Air, water and cells that
        /// are already lined are left alone. Returns the number of cells placed.
        /// </summary>
        private static int BuildTunnelLining(World world, BoreJob job, Vector3i c, Vector3i step, List<BlockChangeInfo> changes)
        {
            var hw = job.Profile.HalfWidth;
            var height = job.Profile.Height;
            var cube = LiningCubeFor(TunnelMat(job));
            var count = 0;
            for (var dx = -hw - 1; dx <= hw + 1; dx++)
            {
                for (var dz = -hw - 1; dz <= hw + 1; dz++)
                {
                    for (var dy = -1; dy <= height; dy++)
                    {
                        var outX = Math.Abs(dx) > hw;
                        var outZ = Math.Abs(dz) > hw;
                        var outY = dy < 0 || dy >= height;
                        if (!outX && !outZ && !outY)
                        {
                            // Debris (ember piles, burnt wood) lying in the open mouth of a tunnel would block the opening: clear it.
                            var inCell = new Vector3i(c.x + dx, c.y + dy, c.z + dz);
                            if (world.GetChunkFromWorldPos(inCell) != null && IsDebris(world.GetBlock(inCell)) && IsPortalCell(world, job, inCell, c.y, step, c, false))
                            {
                                job.PortalDrops.Add(new KeyValuePair<BlockValue, Vector3i>(world.GetBlock(inCell), inCell));
                                changes.Add(new BlockChangeInfo(inCell, BlockValue.Air, MarchingCubes.DensityAir));
                            }

                            continue; // inside the bore (faces, edges and corners around it are all lined, so a bend has no gaps)
                        }

                        // The face straight ahead of a cardinal run is not wall: it is the rock still to be bored.
                        if ((outX && dx == Math.Sign(step.x) * (hw + 1) && step.z == 0) || (outZ && dz == Math.Sign(step.z) * (hw + 1) && step.x == 0))
                        {
                            continue;
                        }

                        var cell = new Vector3i(c.x + dx, c.y + dy, c.z + dz);
                        if (world.GetChunkFromWorldPos(cell) == null || InHallwayZone(job, cell))
                        {
                            continue;
                        }

                        var bv = world.GetBlock(cell);
                        // The cap rows (one past the bore along the heading) would close the tunnel: they are never part of a collar.
                        var along = step.x != 0 ? dx : dz;
                        if (!bv.isair && !IsSolidGround(bv) && !IsLiningBlock(bv) && !IsDebris(bv) && dy >= 0 && Math.Abs(along) <= hw && IsPortalCell(world, job, cell, c.y, step, c, true) && job.PortalSkipLogged.Add(cell))
                        {
                            Tbm.Log.Out($"Portal cell {cell} skipped: {BlockName(world, cell)} is not clearable debris");
                        }

                        if ((bv.isair || IsDebris(bv)) && dy >= 0 && Math.Abs(along) <= hw && IsPortalCell(world, job, cell, c.y, step, c, true))
                        {
                            if (!bv.isair)
                            {
                                job.PortalDrops.Add(new KeyValuePair<BlockValue, Vector3i>(bv, cell));
                            }

                            job.PortalCols.Add(new Vector3i(cell.x, 0, cell.z));
                            changes.Add(new BlockChangeInfo(cell, cube, MarchingCubes.DensityAir));
                            count++;
                            continue;
                        }

                        // A thin skin of terrain (a terrain block with too little density to count as solid) on a hillside would show through the
                        // wall as a gap with a rock wedge in it: line it like rock.
                        var weakTerrain = !bv.isair && !IsLiningBlock(bv) && bv.Block.shape.IsTerrain() && !IsSolidGround(bv);
                        if ((!IsSolidGround(bv) && !weakTerrain) || IsLiningBlock(bv))
                        {
                            continue;
                        }

                        changes.Add(new BlockChangeInfo(cell, cube, MarchingCubes.DensityAir));
                        count++;
                    }
                }
            }

            return count + BuildCutWalls(world, job, c, step, cube, changes);
        }

        /// <summary>
        /// The walls of an open cut: where the rock over the roof was cut away, the ground beside the bore is lined up to the surface, so the
        /// lining replaces ground blocks and the cut is a lined channel, with no tube standing above the ground.
        /// </summary>
        private static int BuildCutWalls(World world, BoreJob job, Vector3i c, Vector3i step, BlockValue cube, List<BlockChangeInfo> changes)
        {
            if (job.CutGround.Count == 0)
            {
                return 0;
            }

            var hw = job.Profile.HalfWidth;
            var roof = c.y + job.Profile.Height - 1;
            var count = 0;
            for (var dx = -hw - 1; dx <= hw + 1; dx++)
            {
                for (var dz = -hw - 1; dz <= hw + 1; dz++)
                {
                    var outX = Math.Abs(dx) > hw;
                    var outZ = Math.Abs(dz) > hw;
                    if (outX == outZ)
                    {
                        continue; // inside the bore, or a corner
                    }

                    if ((outX && dx == Math.Sign(step.x) * (hw + 1) && step.z == 0) || (outZ && dz == Math.Sign(step.z) * (hw + 1) && step.x == 0))
                    {
                        continue; // straight ahead: rock still to be bored
                    }

                    // the bore column next to this wall column
                    var inner = new Vector3i(c.x + (outX ? dx - Math.Sign(dx) : dx), 0, c.z + (outZ ? dz - Math.Sign(dz) : dz));
                    int innerTop;
                    if (!job.CutCols.Contains(inner) || !job.CutGround.TryGetValue(inner, out innerTop) || innerTop <= roof)
                    {
                        continue; // that column was not cut
                    }

                    var x = c.x + dx;
                    var z = c.z + dz;
                    if (world.GetChunkFromWorldPos(new Vector3i(x, roof, z)) == null)
                    {
                        continue;
                    }

                    var top = GroundTop(world, x, z);
                    for (var y = roof + 1; y <= top; y++)
                    {
                        var cell = new Vector3i(x, y, z);
                        if (InHallwayZone(job, cell))
                        {
                            continue;
                        }

                        var bv = world.GetBlock(cell);
                        if (IsSolidGround(bv) && !IsLiningBlock(bv))
                        {
                            changes.Add(new BlockChangeInfo(cell, cube, MarchingCubes.DensityAir));
                            count++;
                        }
                    }
                }
            }

            if (count > 0)
            {
                Tbm.Log.Out($"Job {job.Id}: cut walls lined at {c}: {count} cells, step {job.Steps}");
            }

            return count;
        }

        /// <summary>Loose decoration the surface leaves around (burnt forest ember piles and burnt wood): safe to replace or clear at a tunnel mouth.</summary>
        internal static bool IsDebris(BlockValue bv)
        {
            if (bv.isair || IsSolidGround(bv) || IsLiningBlock(bv))
            {
                return false;
            }

            var block = bv.Block;
            var n = block.GetBlockName();
            if (n.StartsWith("tbm"))
            {
                return false;
            }

            // Never anything a player or the machine put there: containers, signs, doors, ladders, hatches, workstations, torches, our own pieces.
            var type = block.GetType().Name;
            foreach (var bad in new[] { "Loot", "Sign", "Door", "Ladder", "Console", "Workstation", "Trader", "Hatch", "Torch", "Vehicle", "Spawn", "Powered", "Trigger" })
            {
                if (type.Contains(bad) || n.Contains("Torch") || n.Contains("Shapes:"))
                {
                    return false;
                }
            }

            return n.StartsWith("emberPile") || n.StartsWith("burntWood") || n.StartsWith("treeBurnt") || n.StartsWith("terrDestroyedWoodDebris")
                || block.IsDecoration || block.IsTerrainDecoration || block.IsPlant();
        }

        /// <summary>Puts what the cleared debris drops (vanilla Harvest drops) into the carrier's storage, or at its feet if the storage is full.</summary>
        private static void HarvestPortalDrops(World world, BoreJob job, Bag bag, ref bool changed)
        {
            foreach (var d in job.PortalDrops)
            {
                var block = d.Key.Block;
                var center = World.blockToTransformPos(d.Value);
                block.DropItemsOnEvent(world, d.Key, EnumDropEvent.Harvest, 0f, center, Vector3.zero, 0f, -1, false);
                foreach (var stack in block.itemsDropped.ToArray())
                {
                    if (stack.IsEmpty())
                    {
                        continue;
                    }

                    if (bag != null && bag.AddItem(stack.Clone()))
                    {
                        changed = true;
                    }
                    else
                    {
                        GameManager.Instance.ItemDropServer(stack.Clone(), center, new Vector3(0.3f, 0f, 0.3f), -1, Constants.cItemExplosionLifetime);
                    }
                }
            }

            job.PortalDrops.Clear();
        }

        /// <summary>Is the cell in or next to a portal collar column? Smoothing ramps there would only block the opening.</summary>
        private static bool NearPortal(BoreJob job, Vector3i q)
        {
            if (job.PortalCols.Count == 0)
            {
                return false;
            }

            for (var x = -1; x <= 1; x++)
            {
                for (var z = -1; z <= 1; z++)
                {
                    if (job.PortalCols.Contains(new Vector3i(q.x + x, 0, q.z + z)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>How far along the heading (cells) a portal collar reaches from the rock into the open.</summary>
        public const int PortalLen = 4;

        /// <summary>
        /// Portal collar: an open shell cell (wall or ceiling) at a tunnel mouth, where the bore meets the open air at a hillside entrance
        /// or a slope exit. It is above the ground surface of its column (so a tunnel or cave under the surface is never plugged) and
        /// has rock or lining within <see cref="PortalLen"/> cells along the heading, so the lined tunnel continues out to a short porch.
        /// Cardinal level runs only.
        /// </summary>
        private static bool IsPortalCell(World world, BoreJob job, Vector3i cell, int baseY, Vector3i step, Vector3i centre, bool shell)
        {
            if (job.TunnelLining == 0)
            {
                return false;
            }

            if (step.y != 0 || Math.Abs(step.x) + Math.Abs(step.z) != 1 || cell.y <= GroundTop(world, cell.x, cell.z))
            {
                return false;
            }

            if (shell)
            {
                // Nothing is built on top of the open ground: no roof where no terrain is overhead, and a wall only where the ground beside it
                // stands as high as the cell (a cutting wall). On flat soil that leaves no porch at all: the walls of the cut are the ground itself.
                if (cell.y >= baseY + job.Profile.Height)
                {
                    return false;
                }

                var lateral = step.x != 0 ? cell.z - centre.z : cell.x - centre.x;
                var side = Math.Sign(lateral);
                var bx = cell.x + (step.x != 0 ? 0 : side);
                var bz = cell.z + (step.x != 0 ? side : 0);
                if (side == 0 || world.GetChunkFromWorldPos(new Vector3i(bx, cell.y, bz)) == null || GroundTop(world, bx, bz) < cell.y)
                {
                    return false;
                }
            }

            for (var k = 1; k <= PortalLen; k++)
            {
                foreach (var sign in new[] { 1, -1 })
                {
                    // Rock at any height of the tunnel counts, so the porch is a full-height box (like the exit) and not a staircase that follows the hillside.
                    for (var y = baseY - 1; y <= baseY + job.Profile.Height; y++)
                    {
                        var n = new Vector3i(cell.x + sign * k * step.x, y, cell.z + sign * k * step.z);
                        if (world.GetChunkFromWorldPos(n) == null)
                        {
                            continue;
                        }

                        var nb = world.GetBlock(n);
                        if (IsSolidGround(nb) && !IsBedrock(nb) || IsLiningBlock(nb))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        // ---- smoothing: a lookup table from the neighbourhood of an air cell to a vanilla ramp ----
        // The bore is a sweep of squares, so any turn, diagonal or slope leaves a staircase. Every air cell of the bore is looked at
        // through its 26 neighbours (a 26-bit "solid" mask). A cell is an inside corner of a staircase when, in the plane across
        // one axis, the neighbours a, b and a+b are solid, the cells opposite a and b are open, and the staircase continues
        // (the cell a-b or b-a is open: a flat wall or floor fails this, so straight tunnels are left alone). Such a cell gets a
        // standard ramp turned so its solid corner is in that corner, which makes the step a 45 degree face. The mask -> template
        // table fills in lazily (there are only a few hundred masks that ever occur) and the ramp rotation of each template is
        // fitted from the game's real mesh, so no orientations are written by hand.

        private sealed class SmoothTemplate
        {
            public Vector3i Axis, A, B;   // extrusion axis and the in-plane directions of the two solid neighbours
            public int Solid;             // mask of a, b, a+b
            public int Open;              // mask of -a, -b
            public int ContinueA, ContinueB; // mask bits of a-b and b-a (one of them must be open)
        }

        private static List<SmoothTemplate> smoothTemplates;
        private static readonly Dictionary<int, int> SmoothTable = new Dictionary<int, int>();
        private static readonly Vector3i[] AxisDirs = { new Vector3i(1, 0, 0), new Vector3i(0, 1, 0), new Vector3i(0, 0, 1) };

        private static int NeighbourBit(Vector3i d)
        {
            return 1 << ((d.x + 1) + 3 * (d.y + 1) + 9 * (d.z + 1));
        }

        private static Vector3i Neg(Vector3i v) { return new Vector3i(-v.x, -v.y, -v.z); }

        private static List<SmoothTemplate> SmoothTemplates()
        {
            if (smoothTemplates != null)
            {
                return smoothTemplates;
            }

            smoothTemplates = new List<SmoothTemplate>();
            for (var axis = 0; axis < 3; axis++)
            {
                var p1 = AxisDirs[(axis + 1) % 3];
                var p2 = AxisDirs[(axis + 2) % 3];
                for (var s1 = -1; s1 <= 1; s1 += 2)
                {
                    for (var s2 = -1; s2 <= 1; s2 += 2)
                    {
                        var a = new Vector3i(p1.x * s1, p1.y * s1, p1.z * s1);
                        var b = new Vector3i(p2.x * s2, p2.y * s2, p2.z * s2);
                        var ab = new Vector3i(a.x + b.x, a.y + b.y, a.z + b.z);
                        var amb = new Vector3i(a.x - b.x, a.y - b.y, a.z - b.z);
                        smoothTemplates.Add(new SmoothTemplate
                        {
                            Axis = AxisDirs[axis],
                            A = a,
                            B = b,
                            Solid = NeighbourBit(a) | NeighbourBit(b) | NeighbourBit(ab),
                            Open = NeighbourBit(Neg(a)) | NeighbourBit(Neg(b)),
                            ContinueA = NeighbourBit(amb),
                            ContinueB = NeighbourBit(Neg(amb)),
                        });
                    }
                }
            }

            return smoothTemplates;
        }

        /// <summary>The template index for a neighbourhood mask (bit set = solid), or -1 (cached).</summary>
        private static int SmoothLookup(int mask, int bevelAxis)
        {
            var key = mask | ((bevelAxis + 1) << 27);
            int cached;
            if (SmoothTable.TryGetValue(key, out cached))
            {
                return cached;
            }

            var found = -1;
            var templates = SmoothTemplates();
            for (var i = 0; i < templates.Count && found < 0; i++)
            {
                var t = templates[i];
                var alongEdge = bevelAxis >= 0 && (bevelAxis == 0 ? t.Axis.x : bevelAxis == 1 ? t.Axis.y : t.Axis.z) != 0; // a bevel on a long edge of the bore
                if ((mask & t.Solid) == t.Solid && (mask & t.Open) == 0 && (alongEdge || (mask & t.ContinueA) == 0 || (mask & t.ContinueB) == 0))
                {
                    found = i;
                }
            }

            SmoothTable[key] = found;
            return found;
        }

        /// <summary>
        /// Smoothing for the bore cells around <paramref name="c"/>: ramps in every inside corner of a staircase (diagonal and curved
        /// walls, slope floors and ceilings). Returns the number of ramps placed.
        /// </summary>
        private static int BuildSmoothing(World world, BoreJob job, Vector3i c, Vector3i step, bool bevel, List<BlockChangeInfo> changes)
        {
            var cardinal = (step.x == 0) != (step.z == 0);
            var bevelAxis = bevel && cardinal ? (step.x != 0 ? 0 : 2) : -1; // straight runs may bevel the edges along them
            var hw = job.Profile.HalfWidth;
            var mat = TunnelMat(job);
            var count = 0;
            for (var dx = -hw; dx <= hw; dx++)
            {
                for (var dz = -hw; dz <= hw; dz++)
                {
                    for (var dy = 0; dy < job.Profile.Height; dy++)
                    {
                        var q = new Vector3i(c.x + dx, c.y + dy, c.z + dz);
                        if (world.GetChunkFromWorldPos(q) == null || !world.GetBlock(q).isair || NearAnyShaft(job, q) || NearPortal(job, q))
                        {
                            continue;
                        }

                        var mask = 0;
                        var loaded = true;
                        for (var nx = -1; nx <= 1 && loaded; nx++)
                        {
                            for (var ny = -1; ny <= 1 && loaded; ny++)
                            {
                                for (var nz = -1; nz <= 1; nz++)
                                {
                                    if (nx == 0 && ny == 0 && nz == 0)
                                    {
                                        continue;
                                    }

                                    var p = new Vector3i(q.x + nx, q.y + ny, q.z + nz);
                                    if (world.GetChunkFromWorldPos(p) == null)
                                    {
                                        loaded = false;
                                        break;
                                    }

                                    if (IsSolidGround(world.GetBlock(p)))
                                    {
                                        mask |= NeighbourBit(new Vector3i(nx, ny, nz));
                                    }
                                }
                            }
                        }

                        if (!loaded)
                        {
                            continue;
                        }

                        var index = SmoothLookup(mask, bevelAxis);
                        if (index < 0)
                        {
                            continue;
                        }

                        var ramp = FitSmoothRamp(mat, index);
                        if (!ramp.isair)
                        {
                            changes.Add(new BlockChangeInfo(q, ramp, MarchingCubes.DensityAir));
                            count++;
                        }
                    }
                }
            }

            return count;
        }

        /// <summary>The standard ramp, rotated so its solid corner is toward a+b of the template and its prism runs along the template's axis (cached).</summary>
        private static BlockValue FitSmoothRamp(int mat, int index)
        {
            var t = SmoothTemplates()[index];
            var prefix = FramePrefix[mat];
            var key = "smooth" + prefix + index;
            BlockValue cached;
            if (FitCache.TryGetValue(key, out cached))
            {
                return cached;
            }

            var a = new Vector3(t.A.x, t.A.y, t.A.z);
            var b = new Vector3(t.B.x, t.B.y, t.B.z);
            var e = new Vector3(t.Axis.x, t.Axis.y, t.Axis.z);
            var corners = new List<Vector3>();
            foreach (var along in new[] { -0.5f, 0.5f })
            {
                corners.Add((a + b) * 0.5f + e * along);   // the right-angle corner
                corners.Add((b - a) * 0.5f + e * along);   // the end of the leg along b
                corners.Add((a - b) * 0.5f + e * along);   // the end of the leg along a
            }

            var best = BlockValue.Air;
            var bestErr = float.MaxValue;
            var bestName = "";
            var name = prefix + ":ramp";
            var points = MeshPoints(name);
            var bv = Block.GetBlockValue(name);
            if (points.Count > 0 && !bv.isair)
            {
                for (var r = 0; r < 24; r++)
                {
                    var q = BlockShapeNew.rotationsToQuats[r];
                    var spread = 0f;
                    var near = new float[corners.Count];
                    for (var i = 0; i < near.Length; i++)
                    {
                        near[i] = 9f;
                    }

                    foreach (var p0 in points)
                    {
                        var pr = q * p0;
                        var d = 9f;
                        for (var i = 0; i < corners.Count; i++)
                        {
                            var di = (pr - corners[i]).sqrMagnitude;
                            near[i] = Math.Min(near[i], di);
                            d = Math.Min(d, di);
                        }

                        spread += d;
                    }

                    var err = spread / points.Count;
                    foreach (var n in near)
                    {
                        err += n;
                    }

                    if (err < bestErr)
                    {
                        bestErr = err;
                        best = bv;
                        best.rotation = (byte)r;
                        bestName = name + " rotation " + r;
                    }
                }
            }

            if (bestErr > MaxFitError)
            {
                Tbm.Log.Warning($"Ramp fit is too poor (error {bestErr:0.000}, best {bestName}) for smoothing template {index}; skipped");
                best = BlockValue.Air;
            }

            FitCache[key] = best;
            Diag.Out($"[{Tbm.Tag}] Frame fit: smoothing template {index} (axis {t.Axis.x}{t.Axis.y}{t.Axis.z}, a {t.A.x},{t.A.y},{t.A.z}, b {t.B.x},{t.B.y},{t.B.z}): " + (best.isair ? "no usable shape" : bestName + ", error " + bestErr.ToString("0.000")));
            return best;
        }

        /// <summary>Unlined tunnels: smooth each step of a slope into a ramp by changing terrain densities (see FloorSmoothMath). On by default; "tbm smoothslopes off".</summary>
        public static bool SmoothUnlinedSlopes = true;

        private static bool IsSmallPiece(BlockValue bv)
        {
            return bv.isair || (!bv.Block.shape.IsTerrain() && !bv.Block.shape.IsSolidCube);
        }

        /// <summary>A density-only change that still carries the cell's block, so the undo journal can tell what the cell held.</summary>
        private static BlockChangeInfo DensityOnly(Vector3i pos, BlockValue bv, sbyte density, bool force)
        {
            var info = new BlockChangeInfo(pos, density, force);
            info.blockValue = bv;
            return info;
        }

        /// <summary>
        /// The unlined counterpart of <see cref="BuildFloorRamp"/>: the same columns on the low side of the step, but the floor (or ceiling, over it) is
        /// shaped by densities instead of placed pieces, so any grade works and nothing is consumed. Column k of the ramp lies k/run of the rise
        /// above the low floor (the ceiling follows it so the headroom stays whole). Cells that hold small pieces (uprights, torches) get a density
        /// change only. Returns 0: nothing is paid for.
        /// </summary>
        private static int BuildDensityRamp(World world, BoreJob job, SupplyOrder order, List<BlockChangeInfo> changes)
        {
            var h = order.Step;
            var hw = job.Profile.HalfWidth;
            var run = order.RampRun;
            var perp = new Vector3i(-h.z, 0, h.x);
            var ceiling = order.RampCeiling;
            var shaped = 0;
            for (var k = 1; k <= run; k++)
            {
                var s = FloorSmoothMath.ColumnHeight(k - 1, run, 1.0);
                bool solid;
                var d = ceiling ? FloorSmoothMath.DensityLowered(s, out solid) : FloorSmoothMath.DensityAbove(s, out solid);
                var along = order.RampAscend ? -(run - k + 1) : run - k;
                for (var l = -hw; l <= hw; l++)
                {
                    var c = new Vector3i(order.Cell.x + along * h.x + l * perp.x, order.Cell.y, order.Cell.z + along * h.z + l * perp.z);
                    var below = c + Vector3i.down;
                    var above = c + Vector3i.up;
                    if (world.GetChunkFromWorldPos(c) == null || world.GetChunkFromWorldPos(below) == null || world.GetChunkFromWorldPos(above) == null)
                    {
                        continue;
                    }

                    var there = world.GetBlock(c);
                    if (ceiling)
                    {
                        // the first rock cell over the bore, with rock over it too (a thin roof or an open cut is left alone)
                        if (there.isair || !there.Block.shape.IsTerrain() || !world.GetBlock(above).Block.shape.IsTerrain() || world.GetBlock(below).Block.shape.IsTerrain())
                        {
                            continue;
                        }

                        changes.Add(solid ? DensityOnly(c, there, d, false) : new BlockChangeInfo(c, BlockValue.Air, d));
                        shaped++;
                        continue;
                    }

                    var floor = world.GetBlock(below);
                    if (!floor.Block.shape.IsTerrain() || !IsSmallPiece(there))
                    {
                        continue;
                    }

                    if (there.isair)
                    {
                        changes.Add(new BlockChangeInfo(c, solid ? floor : BlockValue.Air, d));
                    }
                    else
                    {
                        changes.Add(DensityOnly(c, there, d, true));
                    }

                    shaped++;
                }
            }

            // The top of a climb: the old level's bore reached into the columns of the new level, leaving a pit one block deep under the new floor.
            if (!ceiling && order.RampAscend)
            {
                for (var n = 0; n <= hw; n++)
                {
                    for (var l = -hw; l <= hw; l++)
                    {
                        var f = new Vector3i(order.Cell.x + n * h.x + l * perp.x, order.Cell.y, order.Cell.z + n * h.z + l * perp.z);
                        var below = f + Vector3i.down;
                        if (world.GetChunkFromWorldPos(f) == null || world.GetChunkFromWorldPos(below) == null || !world.GetBlock(f).isair)
                        {
                            continue;
                        }

                        var floor = world.GetBlock(below);
                        if (floor.Block.shape.IsTerrain())
                        {
                            changes.Add(new BlockChangeInfo(f, floor, MarchingCubes.DensityTerrain));
                            shaped++;
                        }
                    }
                }
            }

            Diag.Out($"[{Tbm.Tag}] Smooth ramp {(ceiling ? "ceiling" : "floor")} at {order.Cell}: run {run}, {(order.RampAscend ? "ascending" : "descending")}, heading {h}, {shaped} cells shaped");
            return 0;
        }

        /// <summary>
        /// The floor ramp of a rail-grade step: RampRun pieces (ramp6m01..06 or ramp8m01..08), each rising 1/RampRun, across the bore width
        /// on the low side of the step, the tallest piece against the step so the ramp meets the upper floor flush. Returns the pieces placed.
        /// </summary>
        private static int BuildFloorRamp(World world, BoreJob job, SupplyOrder order, List<BlockChangeInfo> changes)
        {
            if (job.TunnelLining == 0)
            {
                return BuildDensityRamp(world, job, order, changes);
            }

            var h = order.Step;
            var hw = job.Profile.HalfWidth;
            var run = order.RampRun;
            var mat = TunnelMat(job);
            var perp = new Vector3i(-h.z, 0, h.x);
            var ceiling = order.RampCeiling;
            // Both ramps lie on the low side of the step, in the same columns. The floor rises toward the step; the ceiling over it rises
            // with it, so its pieces are thickest away from the step (piece m of the ceiling sits over floor piece run - m + 1).
            var rising = order.RampAscend ? h : new Vector3i(-h.x, 0, -h.z);
            if (ceiling)
            {
                rising = new Vector3i(-rising.x, 0, -rising.z);
            }
            var prefix = FramePrefix[mat] + ":";
            var count = 0;
            for (var k = 1; k <= run; k++)
            {
                var piece = FitSlopePiece(mat, run, ceiling ? run - k + 1 : k, rising.x, rising.z, ceiling);
                if (piece.isair)
                {
                    continue;
                }

                // Floor piece k is k/run thick; the thickest (k = run) touches the step. The ceiling piece over it has the same column.
                var along = order.RampAscend ? -(run - k + 1) : run - k;

                for (var l = -hw; l <= hw; l++)
                {
                    var c = new Vector3i(order.Cell.x + along * h.x + l * perp.x, order.Cell.y, order.Cell.z + along * h.z + l * perp.z);
                    if (world.GetChunkFromWorldPos(c) == null)
                    {
                        Diag.Out($"[{Tbm.Tag}] Floor ramp {(ceiling ? "ceiling" : "floor")} piece {k} at {c} skipped: chunk not loaded");
                        continue;
                    }

                    var there = world.GetBlock(c);
                    if (there.type == piece.type && there.rotation == piece.rotation)
                    {
                        continue; // already placed (a ramp carried over from the previous program)
                    }

                    // A ceiling piece replaces the lining block of its own material in that layer; anything else is left alone. Where there is no
                    // block to replace (open air: an open cut, or ground that is not over the tunnel) there is no ceiling.
                    // The first piece of a descent lies over the old level's last bore cell: air, with the roof one layer above it. That is a
                    // real ceiling too (rock or lining right over it); an open cut has nothing over it.
                    var roofed = false;
                    if (ceiling && there.isair)
                    {
                        var above = new Vector3i(c.x, c.y + 1, c.z);
                        if (world.GetChunkFromWorldPos(above) != null)
                        {
                            var ab = world.GetBlock(above);
                            roofed = !ab.isair && (IsSolidGround(ab) || IsLiningBlock(ab));
                        }
                    }

                    if (ceiling ? !(roofed || (!there.isair && Block.list[there.type].GetBlockName().StartsWith(prefix))) : !there.isair)
                    {
                        Diag.Out($"[{Tbm.Tag}] Floor ramp {(ceiling ? "ceiling" : "floor")} piece {k} at {c} skipped: cell holds {Block.list[there.type].GetBlockName()}");
                        continue;
                    }

                    if (ceiling)
                    {
                        // The wedge leaves the lower part of its cell open, so what lies above it loses its support: loose ground (gravel) there
                        // would fall into the tunnel. A lining cube goes in over the wedge first, in the same batch.
                        var over = new Vector3i(c.x, c.y + 1, c.z);
                        if (world.GetChunkFromWorldPos(over) != null)
                        {
                            var ob = world.GetBlock(over);
                            if (IsSolidGround(ob) && !IsLiningBlock(ob))
                            {
                                changes.Add(new BlockChangeInfo(over, LiningCubeFor(mat), MarchingCubes.DensityAir));
                                count++;
                            }
                        }
                    }

                    changes.Add(new BlockChangeInfo(c, piece, MarchingCubes.DensityAir));
                    count++;
                }
            }

            // The top of a climb: the new level's floor starts here, but the old level's bore reached these columns, so the floor cells under the
            // new bore are air, and the lining only turns rock into lining. Without a cube there the ramp ends in a pit (a row per metre of reach).
            if (!ceiling && order.RampAscend)
            {
                var cube = LiningCubeFor(mat);
                for (var n = 0; n <= hw; n++)
                {
                    for (var l = -hw; l <= hw; l++)
                    {
                        var f = new Vector3i(order.Cell.x + n * h.x + l * perp.x, order.Cell.y, order.Cell.z + n * h.z + l * perp.z);
                        if (world.GetChunkFromWorldPos(f) != null && world.GetBlock(f).isair)
                        {
                            changes.Add(new BlockChangeInfo(f, cube, MarchingCubes.DensityAir));
                            count++;
                        }
                    }
                }
            }

            Diag.Out($"[{Tbm.Tag}] Floor ramp {(ceiling ? "ceiling" : "floor")} order at {order.Cell}: run {run}, {(order.RampAscend ? "ascending" : "descending")}, heading {h}, {count} pieces placed");
            return count;
        }

        /// <summary>
        /// The vanilla shape (without material prefix) that is piece k of a smooth slope of the given run, or null if vanilla has none.
        /// Piece k is k/run thick, so run pieces side by side make a continuous 1-in-run ramp. Extend this as the shape scan finds more.
        /// </summary>
        private static string SlopePieceName(int run, int k)
        {
            if (k < 1 || k > run)
            {
                return null;
            }

            switch (run)
            {
                case 1:
                    return "ramp";                                                      // 1:1, the standard 45 degree ramp
                case 2:
                    return k == 1 ? "wedge60Tip" : "wedge60";                           // 1:2
                case 4:
                    return new[] { "wedgeNarrowTip", "wedgeNarrowLow", "wedgeNarrowMid", "wedgeNarrowHigh" }[k - 1]; // 1:4
                case 6:
                case 8:
                    return "ramp" + run + "m0" + k;                                     // 1:6 and 1:8
                default:
                    return null;                                                        // 1:3 has no exact vanilla pieces (findslopes): custom model needed
            }
        }

        /// <summary>Piece k of the rail-grade ramp of the given run, rotated so its height rises toward (ux, uz); fitted by its real mesh (cached).</summary>
        private static BlockValue FitSlopePiece(int mat, int run, int k, int ux, int uz, bool ceiling)
        {
            var prefix = FramePrefix[mat];
            var key = "slopepiece" + prefix + run + "," + k + "," + ux + "," + uz + (ceiling ? "c" : "f");
            BlockValue cached;
            if (FitCache.TryGetValue(key, out cached))
            {
                return cached;
            }

            var u = new Vector3(ux, 0, uz);
            var p = new Vector3(-uz, 0, ux);
            var thin = (k - 1f) / run;
            var thick = (float)k / run;
            var corners = new List<Vector3>();
            foreach (var pp in new[] { -0.5f, 0.5f })
            {
                // Floor: flat bottom, top rising toward u. Ceiling: flat top, underside dropping toward u.
                var flat = ceiling ? 0.5f : -0.5f;
                var sign = ceiling ? -1f : 1f;
                corners.Add(u * 0.5f + p * pp + Vector3.up * flat);
                corners.Add(u * -0.5f + p * pp + Vector3.up * flat);
                corners.Add(u * 0.5f + p * pp + Vector3.up * (flat + sign * thick));
                corners.Add(u * -0.5f + p * pp + Vector3.up * (flat + sign * thin));
            }

            var baseName = SlopePieceName(run, k);
            var name = baseName == null ? prefix + ":(none)" : prefix + ":" + baseName;
            var best = BlockValue.Air;
            var bestErr = float.MaxValue;
            var points = MeshPoints(name);
            var bv = Block.GetBlockValue(name);
            if (points.Count > 0 && !bv.isair)
            {
                for (var r = 0; r < 24; r++)
                {
                    var q = BlockShapeNew.rotationsToQuats[r];
                    var spread = 0f;
                    var near = new float[corners.Count];
                    for (var i = 0; i < near.Length; i++)
                    {
                        near[i] = 9f;
                    }

                    foreach (var p0 in points)
                    {
                        var pr = q * p0;
                        var d = 9f;
                        for (var i = 0; i < corners.Count; i++)
                        {
                            var di = (pr - corners[i]).sqrMagnitude;
                            near[i] = Math.Min(near[i], di);
                            d = Math.Min(d, di);
                        }

                        spread += d;
                    }

                    var err = spread / points.Count;
                    foreach (var n in near)
                    {
                        err += n;
                    }

                    if (err < bestErr)
                    {
                        bestErr = err;
                        best = bv;
                        best.rotation = (byte)r;
                    }
                }
            }

            var report = name + (ceiling ? " ceiling" : " floor") + " rising (" + ux + "," + uz + "): " + (best.isair ? "shape not found or has no mesh" : "rotation " + best.rotation + ", error " + bestErr.ToString("0.000"));
            if (!best.isair && bestErr > MaxFitError)
            {
                Tbm.Log.Warning($"Slope piece fit is too poor, piece skipped: {report}");
                best = BlockValue.Air;
            }

            FitCache[key] = best;
            Diag.Out($"[{Tbm.Tag}] Frame fit: slope piece {report}");
            return best;
        }

        /// <summary>Material of the tunnel lining and smoothing blocks: 0 none, 1 cobblestone, 2 concrete.</summary>
        private static int TunnelMat(BoreJob job)
        {
            return job.TunnelLining;
        }

        /// <summary>
        /// Console "tbm findslopes": for every grade a tunnel can have, finds the vanilla shape (any cobblestone shape, any of the 24 rotations) that
        /// best matches each floor piece of a smooth slope (piece k of run n is k/n thick), and reports the fit error (0.000 = exact).
        /// Grades with no exact match need a custom model.
        /// </summary>
        public static string FindSlopes()
        {
            var names = new List<string>();
            foreach (var kv in Block.nameToBlock)
            {
                if (kv.Key.StartsWith("cobblestoneShapes:"))
                {
                    names.Add(kv.Key);
                }
            }

            var report = new System.Text.StringBuilder();
            report.Append(names.Count).Append(" shapes scanned.\n");
            foreach (var run in new[] { 1, 2, 3, 4, 6, 8 })
            {
                var exact = 0;
                var lines = new List<string>();
                for (var k = 1; k <= run; k++)
                {
                    var u = new Vector3(1, 0, 0);
                    var p = new Vector3(0, 0, 1);
                    var thin = (k - 1f) / run;
                    var thick = (float)k / run;
                    var corners = new List<Vector3>();
                    foreach (var pp in new[] { -0.5f, 0.5f })
                    {
                        corners.Add(u * 0.5f + p * pp + Vector3.up * -0.5f);
                        corners.Add(u * -0.5f + p * pp + Vector3.up * -0.5f);
                        corners.Add(u * 0.5f + p * pp + Vector3.up * (-0.5f + thick));
                        corners.Add(u * -0.5f + p * pp + Vector3.up * (-0.5f + thin));
                    }

                    var bestName = "";
                    var bestErr = float.MaxValue;
                    foreach (var name in names)
                    {
                        var points = MeshPoints(name);
                        if (points.Count == 0)
                        {
                            continue;
                        }

                        for (var r = 0; r < 24; r++)
                        {
                            var q = BlockShapeNew.rotationsToQuats[r];
                            var spread = 0f;
                            var near = new float[corners.Count];
                            for (var i = 0; i < near.Length; i++)
                            {
                                near[i] = 9f;
                            }

                            foreach (var p0 in points)
                            {
                                var pr = q * p0;
                                var d = 9f;
                                for (var i = 0; i < corners.Count; i++)
                                {
                                    var di = (pr - corners[i]).sqrMagnitude;
                                    near[i] = Math.Min(near[i], di);
                                    d = Math.Min(d, di);
                                }

                                spread += d;
                            }

                            var err = spread / points.Count;
                            foreach (var n in near)
                            {
                                err += n;
                            }

                            if (err < bestErr)
                            {
                                bestErr = err;
                                bestName = name.Substring("cobblestoneShapes:".Length) + " r" + r;
                            }
                        }
                    }

                    if (bestErr < 0.01f)
                    {
                        exact++;
                    }

                    lines.Add("k" + k + " " + bestName + " " + bestErr.ToString("0.000"));
                }

                report.Append("1:").Append(run).Append(": ").Append(exact).Append(" of ").Append(run).Append(" exact - ").Append(string.Join("; ", lines.ToArray())).Append('\n');
            }

            var text = report.ToString();
            Tbm.Log.Out($"findslopes: {text}");
            return text;
        }

        /// <summary>Console "tbm findprism": lists cobblestone shapes whose floor plan has exactly three corners at cell corners (a vertical diagonal half cube).</summary>
        public static string FindPrisms()
        {
            var found = new List<string>();
            foreach (var kv in Block.nameToBlock)
            {
                if (!kv.Key.StartsWith("cobblestoneShapes:"))
                {
                    continue;
                }

                var points = MeshPoints(kv.Key);
                var plan = new HashSet<string>();
                var flat = true;
                foreach (var p in points)
                {
                    plan.Add(p.x.ToString("0.00") + "," + p.z.ToString("0.00"));
                    flat &= Math.Abs(Math.Abs(p.y) - 0.5f) < 0.02f;
                }

                if (flat && plan.Count == 3)
                {
                    found.Add(kv.Key + " [" + string.Join(" ", new List<string>(plan).ToArray()) + "]");
                }
            }

            var text = found.Count + " candidates: " + string.Join("; ", found.ToArray());
            Tbm.Log.Out($"findprism: {text}");
            return text;
        }

        private static int BuildDiagonalTorch(World world, BoreJob job, SupplyOrder o, List<BlockChangeInfo> changes)
        {
            var c = o.Cell;
            var hw = job.Profile.HalfWidth;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var side = ((job.TorchCount + attempt) & 1) == 0 ? 1 : -1;
                var px = -o.Step.z * side;
                var pz = o.Step.x * side;
                Vector3i? spot = null;
                for (var s = 1; s <= hw + 3; s++)
                {
                    var cell = new Vector3i(c.x + px * s, c.y + 1, c.z + pz * s);
                    if (world.GetChunkFromWorldPos(cell) == null)
                    {
                        break;
                    }

                    if (!world.GetBlock(cell).isair)
                    {
                        if (s > 1)
                        {
                            spot = new Vector3i(c.x + px * (s - 1), c.y + 1, c.z + pz * (s - 1));
                        }

                        break;
                    }
                }

                if (!spot.HasValue)
                {
                    continue;
                }

                // The wall: a solid cardinal neighbour of the torch cell, toward the side the tunnel was crossed in.
                var cells = spot.Value;
                var walls = new[] { new Vector3i(px, 0, 0), new Vector3i(0, 0, pz) };
                foreach (var w in walls)
                {
                    if (w.x == 0 && w.z == 0)
                    {
                        continue;
                    }

                    var wall = new Vector3i(cells.x + w.x, cells.y, cells.z + w.z);
                    if (!SolidWall(world, wall))
                    {
                        continue;
                    }

                    var face = w.z > 0 ? 0 : w.x > 0 ? 1 : w.z < 0 ? 2 : 3; // the direction of the wall: 0 N(+Z), 1 E(+X), 2 S(-Z), 3 W(-X)
                    var torch = Block.GetBlockValue("wallTorchLightPlayer");
                    torch.rotation = (byte)(((face + 2 + TorchRotation) % 4 + 4) % 4);
                    changes.Add(new BlockChangeInfo(cells, torch, MarchingCubes.DensityAir));
                    return 1;
                }
            }

            return 0;
        }

        private static string BlockName(World world, Vector3i p)
        {
            if (world.GetChunkFromWorldPos(p) == null)
            {
                return "unloaded";
            }

            var bv = world.GetBlock(p);
            return bv.isair ? "air" : bv.Block.GetBlockName();
        }

        private static bool HasSlope(BoreProgram prog)
        {
            if (prog != null)
            {
                foreach (var seg in prog.Segments)
                {
                    if (seg.Disabled)
                    {
                        continue;
                    }

                    if (seg.Kind == SegmentKind.Slope)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>1 if the block in this floor-level cell is a floor ramp piece at least half a block thick, else 0.</summary>
        private static int FloorRise(World world, Vector3i floorCell)
        {
            if (world.GetChunkFromWorldPos(floorCell) == null)
            {
                return 0;
            }

            var bv = world.GetBlock(floorCell);
            if (bv.isair)
            {
                return 0;
            }

            var points = MeshPoints(bv.Block.GetBlockName());
            if (points.Count == 0)
            {
                return 0;
            }

            var q = BlockShapeNew.rotationsToQuats[bv.rotation & 31];
            var top = -1f;
            foreach (var p in points)
            {
                top = Math.Max(top, (q * p).y);
            }

            return top + 0.5f >= 0.5f ? 1 : 0;
        }

        /// <summary>One wall torch halfway up the side wall; alternates sides. Returns 1 if there is room, else 0.</summary>
        private static int BuildTorch(World world, BoreJob job, SupplyOrder o, List<BlockChangeInfo> changes)
        {
            var c = o.Cell;
            var hw = job.Profile.HalfWidth;
            if (job.Profile.Round)
            {
                return BuildRoundTorch(world, job, o, changes); // the ring is its own roof, so no cover is asked for
            }

            if (!HasCover(world, c, job.Profile.Height))
            {
                Diag.Out($"[{Tbm.Tag}] Torch at {c} skipped: no solid cover above (block {BlockName(world, new Vector3i(c.x, c.y + job.Profile.Height, c.z))})");
                return 0;
            }

            if (o.Diag)
            {
                return BuildDiagonalTorch(world, job, o, changes);
            }

            for (var attempt = 0; attempt < 2; attempt++)
            {
                var side = ((job.TorchCount + attempt) & 1) == 0 ? 1 : -1;
                var cell = new Vector3i(c.x + (o.AlongX ? 0 : side * hw), c.y, c.z + (o.AlongX ? side * hw : 0));
                // Mid-wall height above the real floor: one block higher where a floor ramp has risen half a block or more here.
                var rise = FloorRise(world, cell);
                cell.y = c.y + 1 + Math.Min(rise, Math.Max(0, job.Profile.Height - 2));
                if (world.GetChunkFromWorldPos(cell) == null || !world.GetBlock(cell).isair)
                {
                    Diag.Out($"[{Tbm.Tag}] Torch at {c} side {side}: spot {cell} is taken by {BlockName(world, cell)}");
                    continue;
                }

                var wall = new Vector3i(cell.x + (o.AlongX ? 0 : side), cell.y, cell.z + (o.AlongX ? side : 0));
                if (!SolidWall(world, wall))
                {
                    Diag.Out($"[{Tbm.Tag}] Torch at {c} side {side}: wall {wall} is not solid ({BlockName(world, wall)}), rise {rise}");
                    continue; // nothing solid to hang on (a gap, or a partial block with air in it)
                }

                // The wall the torch hangs on lies in direction "face": 0 N(+Z), 1 E(+X), 2 S(-Z), 3 W(-X).
                var face = o.AlongX ? (side > 0 ? 0 : 2) : (side > 0 ? 1 : 3);
                var torch = Block.GetBlockValue("wallTorchLightPlayer");
                torch.rotation = (byte)(((face + 2 + TorchRotation) % 4 + 4) % 4);
                changes.Add(new BlockChangeInfo(cell, torch, MarchingCubes.DensityAir));
                return 1;
            }

            return 0;
        }

        /// <summary>A torch on the curved wall of a round bore, alternating sides: the cell next to the ring, its model pushed back to the wall.</summary>
        private static int BuildRoundTorch(World world, BoreJob job, SupplyOrder o, List<BlockChangeInfo> changes)
        {
            var hw = job.Profile.HalfWidth;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var side = ((job.TorchCount + attempt) & 1) == 0 ? 1 : -1;
                var across = o.AlongX ? new Vector3i(0, 0, side) : new Vector3i(side, 0, 0);
                var cell = o.Cell + across * (hw - 1) + new Vector3i(0, RoundBore.TorchRise, 0);
                var wall = cell + across;
                if (world.GetChunkFromWorldPos(cell) == null || !world.GetBlock(cell).isair || !IsLiningBlock(world.GetBlock(wall)))
                {
                    Diag.Out($"[{Tbm.Tag}] Torch at {o.Cell} side {side}: no room or no wall at {cell}");
                    continue;
                }

                var face = o.AlongX ? (side > 0 ? 0 : 2) : (side > 0 ? 1 : 3);
                var torch = Block.GetBlockValue(RoundBore.TorchName);
                torch.rotation = (byte)(((face + 2 + TorchRotation) % 4 + 4) % 4);
                changes.Add(new BlockChangeInfo(cell, torch, MarchingCubes.DensityAir));
                return 1;
            }

            return 0;
        }

        // ---- lining: made of cobblestone or concrete, paid from the supply bag ----

        /// <summary>One of our own slope pieces (a floor or ceiling ramp of cobblestone or concrete shapes).</summary>
        private static bool IsRampPiece(BlockValue bv)
        {
            if (!IsLiningBlock(bv))
            {
                return false;
            }

            var n = bv.Block.GetBlockName();
            return n.Contains(":ramp") || n.Contains(":wedge");
        }

        internal static bool IsLiningBlock(BlockValue bv)
        {
            if (bv.isair)
            {
                return false;
            }

            var n = bv.Block.GetBlockName();
            return n == LiningBlock || n.StartsWith("cobblestoneShapes") || n.StartsWith("concreteShapes");
        }

        /// <summary>The solid lining block for the job's material (the mod's own block if the vanilla shape is missing).</summary>
        /// <summary>A shaft drill that was handed a manhole by a tunnel job (it starts underground, beside the tunnel, not at the surface).</summary>
        private static bool FromTunnel(BoreJob job)
        {
            return job.ParentId != 0 && job.HallLen > 0;
        }

        private static BlockValue LiningCube(BoreJob job)
        {
            return LiningCubeFor(job.Lining);
        }

        private static BlockValue LiningCubeFor(int mat)
        {
            var bv = Block.GetBlockValue(mat == 2 ? "concreteShapes:cube" : mat == 1 ? "cobblestoneShapes:cube" : LiningBlock);
            return bv.isair ? Block.GetBlockValue(LiningBlock) : bv;
        }

        public static string LiningName(int mode)
        {
            return mode == 2 ? "concrete mix" : mode == 1 ? "cobblestones (or clay and rock)" : "lining";
        }

        /// <summary>What a player holds of an item: loose and in bundles, on the toolbelt and in the bag (a bundle is a pack of the loose item).</summary>
        public static int PlayerHolds(EntityPlayer player, ItemValue item)
        {
            var n = player.inventory.GetItemCount(item) + CountWithBundles(player.bag, item);
            LoadBundleRecipes();
            foreach (var r in bundleRecipes)
            {
                var ing = r.ingredients[0];
                if (ing.itemValue.type == item.type)
                {
                    n += player.inventory.GetItemCount(new ItemValue(r.itemValueType)) * ing.count;
                }
            }

            return n;
        }

        /// <summary>Take items from a player: loose ones on the toolbelt first, then those in the bag; bundles (toolbelt or bag) are unpacked into the bag when the loose stock is short.</summary>
        public static int TakeFromPlayer(EntityPlayer player, ItemValue item, int count)
        {
            if (count <= 0)
            {
                return 0;
            }

            var taken = player.inventory.DecItem(item, count);
            var rest = count - taken;
            if (rest <= 0)
            {
                return taken;
            }

            LoadBundleRecipes();
            foreach (var r in bundleRecipes)
            {
                var ing = r.ingredients[0];
                if (ing.itemValue.type != item.type)
                {
                    continue;
                }

                var bundle = new ItemValue(r.itemValueType);
                while (player.bag.GetItemCount(item) < rest && player.inventory.GetItemCount(bundle) > 0 && player.inventory.DecItem(bundle, 1) == 1)
                {
                    var left = ing.count;
                    while (left > 0)
                    {
                        var part = Math.Min(left, item.ItemClass.Stacknumber.Value);
                        if (!player.bag.AddItem(new ItemStack(item.Clone(), part)))
                        {
                            player.inventory.AddItem(new ItemStack(bundle.Clone(), 1)); // no room to unpack: put the bundle back
                            left = -1;
                            break;
                        }

                        left -= part;
                    }

                    if (left < 0)
                    {
                        break;
                    }
                }
            }

            var changed = false;
            EnsureLoose(player.bag, item, rest, ref changed);
            return taken + player.bag.DecItem(item, rest);
        }

        internal static int CountWithBundles(Bag bag, ItemValue item)
        {
            if (item == null)
            {
                return 0;
            }

            var n = bag.GetItemCount(item);
            LoadBundleRecipes();
            foreach (var r in bundleRecipes)
            {
                var ing = r.ingredients[0];
                if (ing.itemValue.type == item.type)
                {
                    n += bag.GetItemCount(new ItemValue(r.itemValueType)) * ing.count;
                }
            }

            return n;
        }

        /// <summary>How many lining units the bag can supply: cobblestones plus clay/rock pairs, or concrete mix (bundles included).</summary>
        private static int LiningAvailable(Bag bag, int mode)
        {
            if (mode == 2)
            {
                return CountWithBundles(bag, ItemClass.GetItem("resourceConcreteMix"));
            }

            if (mode == 1)
            {
                return CountWithBundles(bag, ItemClass.GetItem("resourceCobblestones"))
                    + Math.Min(CountWithBundles(bag, ItemClass.GetItem("resourceClayLump")), CountWithBundles(bag, ItemClass.GetItem("resourceRockSmall")));
            }

            return 0;
        }

        private static int TakeItems(Bag bag, ItemValue item, int want, ref bool changed)
        {
            if (item == null || want <= 0)
            {
                return 0;
            }

            EnsureLoose(bag, item, want, ref changed);
            var n = Math.Min(want, bag.GetItemCount(item));
            if (n > 0)
            {
                n = Spend(bag, item, n);
                changed = true;
            }

            return n;
        }

        /// <summary>Take up to <paramref name="units"/> lining units (made items first, then clay and rock pairs); returns how many were taken.</summary>
        private static int TakeLining(Bag bag, int mode, int units, ref bool changed)
        {
            if (mode == 2)
            {
                return TakeItems(bag, ItemClass.GetItem("resourceConcreteMix"), units, ref changed);
            }

            if (mode != 1)
            {
                return 0;
            }

            var got = TakeItems(bag, ItemClass.GetItem("resourceCobblestones"), units, ref changed);
            var rest = units - got;
            if (rest > 0)
            {
                var clay = ItemClass.GetItem("resourceClayLump");
                var rock = ItemClass.GetItem("resourceRockSmall");
                var pairs = Math.Min(rest, Math.Min(CountWithBundles(bag, clay), CountWithBundles(bag, rock)));
                var c = TakeItems(bag, clay, pairs, ref changed);
                var r = TakeItems(bag, rock, c, ref changed);
                got += r;
            }

            return got;
        }

        /// <summary>The traffic-light dot; with a colour blind palette on it is the mark (+ ! x) in the palette colour, so it reads without colour.</summary>
        private static string Dot(Tone tone, string off)
        {
            return Led.Text(tone == Tone.Good ? Led.Good : tone == Tone.Warn ? Led.Warn : Led.Bad, true);
        }

        /// <summary>What the supply bag can pay for, as two lines of text for the program window.</summary>
        private static string Light(long have, long need, bool known)
        {
            if (!known)
            {
                return have == 0 ? Dot(Tone.Bad, "C0392B") : Led.Text(Led.Idle, true); // need unknown: empty is surely short, stocked is unjudged
            }

            return have >= need ? Dot(Tone.Good, "6FAE6A") : have * 2 >= need ? Dot(Tone.Warn, "D6A028") : Dot(Tone.Bad, "C0392B");
        }

        /// <summary>
        /// One line per supply, with a traffic light: green when storage holds what the program needs, amber when it holds at least half,
        /// red below that. Needs are estimated from the program (turn arcs counted, manhole shafts and "*" lengths unknown).
        /// </summary>
        public static string SupplyLights(Bag bag, BoreProgram prog, int size, int tunnel, int frame, int support, int torch)
        {
            if (bag == null)
            {
                return "No storage to draw supplies from.";
            }

            long metres = 0;
            var known = prog != null && prog.Segments.Count > 0;
            if (known)
            {
                foreach (var seg in prog.Segments)
                {
                    if (seg.Disabled)
                    {
                        continue;
                    }

                    if (seg.IsManhole)
                    {
                        continue;
                    }

                    if (seg.Kind == SegmentKind.Turn)
                    {
                        metres += (long)Math.Ceiling(seg.Radius * seg.Angle * Math.PI / 180.0);
                    }
                    else if (seg.Unlimited)
                    {
                        known = false;
                    }
                    else
                    {
                        metres += seg.Length;
                    }
                }
            }

            var prof = BoreProfile.ForSize(size);
            var hw = prof.HalfWidth;
            var wood = CountWithBundles(bag, ItemClass.GetItem("resourceWood"));
            var steel = CountWithBundles(bag, ItemClass.GetItem("resourceForgedSteel"));
            var torches = bag.GetItemCount(ItemClass.GetItem("meleeToolTorch"));
            var sb = new System.Text.StringBuilder();
            sb.Append(known ? "Need is estimated for " + metres + " m of tunnel.\n\n" : "Open-ended program (*): needs cannot be estimated.\n\n");

            long ringCells = prof.Round ? RoundBore.CellsPerMetre(2 * hw + 1) : (2 * hw + 3) * (prof.Height + 2) - (2 * hw + 1) * prof.Height;
            if (tunnel > 0)
            {
                var have = LiningAvailable(bag, tunnel) / LiningPerCell;
                var need = metres * ringCells / LiningPerCell;
                sb.Append(Light(have, need, known)).Append("  Lining (").Append(tunnel == 1 ? "cobblestone" : "concrete").Append("): ").Append(have).Append(known ? " of about " + need : "").Append(" cells\n");
            }

            var pieces = 2 * (prof.Height - 1) + 2 * hw + 1;
            if (tunnel == 0 && support > 0)
            {
                var perFrame = (long)pieces * (frame == 0 ? WoodPerTimber : FramePieceUnits);
                var have = (frame == 0 ? wood : frame == 3 ? steel : LiningAvailable(bag, frame)) / perFrame;
                var need = metres / support;
                var kind = frame == 0 ? "timber" : frame == 1 ? "cobblestone" : frame == 2 ? "concrete" : "steel";
                sb.Append(Light(have, need, known)).Append("  Frames (").Append(kind).Append("): ").Append(have).Append(known ? " of about " + need : "").Append("\n");
            }

            if (torch > 0)
            {
                var need = metres / torch;
                sb.Append(Light(torches, need, known)).Append("  Torches: ").Append(torches).Append(known ? " of about " + need : "").Append("\n");
            }

            var ladders = LaddersIn(bag);

            var hatches = HatchesIn(bag);

            var shafts = 0;
            if (prog != null)
            {
                foreach (var seg in prog.Segments)
                {
                    if (seg.Disabled)
                    {
                        continue;
                    }

                    if (seg.IsManhole)
                    {
                        shafts++;
                    }
                }
            }

            sb.Append(shafts > 0 ? Light(hatches, shafts, true) : Led.Text(Led.Idle, true)).Append("  Hatches: ").Append(hatches).Append(shafts > 0 ? " (" + shafts + " shafts planned)" : "").Append("\n");
            sb.Append(shafts > 0 ? Light(ladders, shafts * 10L, true) : Led.Text(Led.Idle, true)).Append("  Ladders: ").Append(ladders).Append(shafts > 0 ? " (shafts need about 10 each)" : "").Append("\n");
            return sb.ToString();
        }

        /// <summary>
        /// What a shaft digger needs for its shaft (the SHAFTS app's Supplies tab): a ladder per metre, the hatch, the lining of the shaft walls, and the
        /// doors its exits ask for, each against what <paramref name="bag"/> holds. A shaft with no depth of its own (to bedrock or the surface) has an
        /// unknown need, so the lights only show empty or stocked. Hallway lining and door materials are not counted.
        /// </summary>
        /// <summary>Ladders this storage can supply: ladder items, plus wood at LadderWoodCost each and forged iron at LadderIronCost each.</summary>
        /// <summary>
        /// A rig's Start check for ladders and drill pipe: null when its storage holds what the shaft needs, else a sentence naming the shortfall (the host refuses to start on it, the panel greys START on it).
        /// <paramref name="refitFound"/> is the shaft being refitted, whose ladder covers the dug part; null scans for one only when the ladders fall short.
        /// </summary>
        internal static string SupplyProblem(World world, EntityShaftDigger digger, BoreProgram program, ShaftInfo refitFound)
        {
            if (digger == null || digger.bag == null || program == null || program.Segments.Count == 0)
            {
                return null;
            }

            var seg0 = program.Segments[0];
            var fullLadders = seg0.Length > 0 ? seg0.Length : 1;
            var needLadders = fullLadders;
            var round = refitFound != null ? refitFound.Round : RoundShaft.Plans(seg0, 1); // the lining is not known here; an unlined shaft is rare and only asks for more
            var haveLadders = LaddersIn(digger.bag, round);
            if (refitFound == null && haveLadders < fullLadders && world != null)
            {
                var f = ShaftScan.FindNow(world, ShaftAim(digger.position, digger.rotation.y));
                if (f != null && f.Off <= ShaftScan.SnapReach && !f.HasLid && f.Face >= 0)
                {
                    refitFound = f;
                }
            }

            if (refitFound != null)
            {
                needLadders = Math.Max(0, needLadders - refitFound.Depth); // the existing ladder covers the dug part
            }

            var needPipe = RigPipe.Needed(seg0.Length);
            var havePipe = RigPipe.Held(digger.bag);
            var lacks = new List<string>();
            if (haveLadders < needLadders)
            {
                lacks.Add(haveLadders + " of the " + needLadders + (round
                    ? " shaft ladders (a step iron or standoff shaft ladder item, or " + LadderIronCost + " forged iron each)"
                    : " ladders (a ladder item, " + LadderWoodCost + " wood or " + LadderIronCost + " forged iron each)"));
            }

            if (havePipe < needPipe)
            {
                lacks.Add(havePipe + " of the " + needPipe + " lengths of metal pipe");
            }

            return lacks.Count > 0 ? "The digger's storage holds " + string.Join(" and ", lacks.ToArray()) + " this shaft needs. Open its Storage and add them." : null;
        }

        private static string[] RoundLadderItems(string chosen)
        {
            return new[] { chosen, chosen == StandoffLadder.StepsName ? StandoffLadder.BlockName : StandoffLadder.StepsName };
        }

        private static long LaddersIn(Bag bag, bool round = false)
        {
            var ladders = (round ? 0 : CountWithBundles(bag, ItemClass.GetItem("resourceWood")) / LadderWoodCost) + CountWithBundles(bag, ItemClass.GetItem("resourceForgedIron")) / LadderIronCost;
            foreach (var name in round ? RoundLadderItems(RoundShaft.LadderName) : LadderKinds)
            {
                var item = ItemClass.GetItem(name);
                if (item != null)
                {
                    ladders += bag.GetItemCount(item);
                }
            }

            return ladders;
        }

        /// <summary>
        /// A rig's Start check: does its storage hold the lining the shaft will ask for? Null when it does (or the shaft is unlined), else a sentence for the panel.
        /// The need is an estimate: 16 ring cells a layer for the layers still bare (a shaft it snaps to counts its lined layers as done), plus about 25 for the floor, the plates and the cap, 8 a platform and about 10 a metre of each hallway.
        /// The finish pass lines bottom first, so a shortfall is left at the top.
        /// </summary>
        public static string LiningCheck(World world, Entity rig, BoreProgram prog, int lining)
        {
            var bag = rig != null ? rig.bag : null;
            var seg = prog != null && prog.Segments.Count > 0 ? prog.Segments[0] : null;
            if (world == null || bag == null || seg == null || lining <= 0)
            {
                return null;
            }

            var aim = ShaftAim(rig.position, rig.rotation.y);
            var found = ShaftScan.FindNow(world, aim);
            int sx, sz, side;
            ShaftCentre(rig.position, rig.rotation.y, out sx, out sz, out side);
            int surface;
            var done = 0;
            if (found != null && found.Off <= ShaftScan.SnapReach && found.Face >= 0 && !found.HasLid)
            {
                surface = found.Surface;
                done = found.LinedLayers;
            }
            else
            {
                surface = ShaftSurface(world, sx, sz, world.GetHeight(sx, sz));
            }

            var layers = seg.Length > 0 ? seg.Length + 3 : surface + 1 - MinY + 1; // a set depth ends in a 3 m chamber; otherwise the shaft runs to the bedrock layer
            layers = Math.Max(0, layers - done);
            var round = found != null && found.Off <= ShaftScan.SnapReach && found.Face >= 0 && !found.HasLid ? found.Round : RoundShaft.Plans(seg, lining);
            var ringCells = round ? 20 : 16;
            var need = layers * ringCells + 25;
            foreach (var l in seg.Levels)
            {
                need += l.Bottom ? 0 : 8; // the platform (the bottom level's is the floor, counted above)
                foreach (var x in l.Exits)
                {
                    if (x.Lining != 0)
                    {
                        need += ((x.Hall > 0 ? Math.Max(x.Hall, BoreProgram.MinHallway) : BoreProgram.MinHallway) + 1) * 10; // the hallway's walls, floor and roof, a 3 x 4 frame round the walkway
                    }
                }
            }
            var have = LiningAvailable(bag, lining) / LiningPerCell;
            if (have >= need)
            {
                return null;
            }

            var bare = (need - have + ringCells - 1) / ringCells;
            return "Storage holds " + have + " of about " + need + " lining cells: the top " + bare + " layers stay bare.";
        }

        /// <summary>
        /// A rig's Start check for a plan that ends above the bottom of the shaft it would refit (a level deleted from the plan, or a shorter depth set). The refit stops at the plan's depth and the finish pass
        /// works only down to there: lining, platforms, hallways and torches of the plan, and a lined run's floor across the shaft (its ladder cell stays open). What lies below is left as it is, nothing is removed.
        /// Null when the plan reaches the bottom, runs to bedrock, or there is no shaft to refit.
        /// </summary>
        /// <summary>The levels the shaft has in the world that the plan no longer lists (nothing when the plan has no levels, or ends in a bottom level that may stand for the deepest one).</summary>
        internal static List<ShaftLevel> LevelsToRemove(ShaftInfo found, BoreProgram prog)
        {
            var gone = new List<ShaftLevel>();
            var seg = prog != null && prog.Segments.Count > 0 ? prog.Segments[0] : null;
            if (found == null || seg == null || seg.Dir != GoDir.ManholeDown || seg.Levels.Count == 0 || found.Levels.Count == 0)
            {
                return gone;
            }

            var deepest = int.MaxValue;
            foreach (var f in found.Levels)
            {
                deepest = Math.Min(deepest, f.Layer);
            }

            foreach (var f in found.Levels)
            {
                var kept = false;
                foreach (var p in seg.Levels)
                {
                    if (p.Bottom ? (f.Bottom || f.Layer == deepest) : (!f.Bottom && p.Depth == f.Depth))
                    {
                        kept = true;
                    }
                }

                if (!kept)
                {
                    gone.Add(f);
                }
            }

            return gone;
        }

        /// <summary>A shaft dug with its ladder mid-wall, and a plan that now puts an exit on that wall: the ladder would stand in the doorway, so it goes to the corner like a new shaft's.</summary>
        internal static bool LadderNeedsMove(ShaftInfo found, BoreProgram prog)
        {
            var seg = prog != null && prog.Segments.Count > 0 ? prog.Segments[0] : null;
            return found != null && seg != null && seg.Dir == GoDir.ManholeDown && found.Face >= 0 && found.LadderL == 0 && seg.Levels.Exists(lv => lv.ExitOn(found.Face) != null);
        }

        /// <summary>Takes the shaft's ladders down from the mid-wall column and puts them into the rig's storage (they are laid again in the corner column by the finish pass).</summary>
        private static void MoveLadder(World world, BoreJob job, ShaftInfo found)
        {
            var centre = new Vector3i(found.Cx, found.Surface, found.Cz);
            var taken = new Dictionary<string, int>();
            var changes = new List<BlockChangeInfo>();
            for (var y = found.Bottom; y <= found.Surface + 2; y++)
            {
                var c = ShaftCell(centre, found.Face, 0, 1, y);
                if (world.GetChunkFromWorldPos(c) == null)
                {
                    continue;
                }

                var bv = world.GetBlock(c);
                if (!bv.isair && bv.Block.GetBlockName().StartsWith("ladder"))
                {
                    var n = bv.Block.GetBlockName();
                    taken[n] = taken.TryGetValue(n, out var have) ? have + 1 : 1;
                    changes.Add(new BlockChangeInfo(c, BlockValue.Air, MarchingCubes.DensityAir));
                }
            }

            if (changes.Count == 0)
            {
                return;
            }

            Apply(job, changes);
            var bag = SupplyBag(world, job, out var vehicle);
            foreach (var kv in taken)
            {
                var item = ItemClass.GetItem(kv.Key);
                if (item == null)
                {
                    continue;
                }

                var stack = new ItemStack(item.Clone(), kv.Value);
                if (bag == null || !bag.AddItem(stack))
                {
                    GameManager.Instance.ItemDropServer(stack, world.GetEntity(job.MachineEntityId)?.position ?? Vector3.zero, new Vector3(0.3f, 0f, 0.3f), -1, Constants.cItemExplosionLifetime);
                }
            }

            if (vehicle != null)
            {
                vehicle.SetBagModified();
            }

            Tbm.Log.Out($"Job {job.Id}: the plan has an exit on the ladder's wall, so {changes.Count} ladder(s) were taken down from the middle of the wall to be laid again in the corner column");
        }

        /// <summary>The Start warning for levels the plan leaves out of a shaft the rig snapped to.</summary>
        public static string RemovalCheck(World world, Entity rig, BoreProgram prog)
        {
            if (world == null || rig == null)
            {
                return null;
            }

            var found = ShaftScan.FindNow(world, ShaftAim(rig.position, rig.rotation.y));
            if (found == null || found.Off > ShaftScan.SnapReach || found.Face < 0 || found.HasLid)
            {
                return null;
            }

            var gone = LevelsToRemove(found, prog);
            var text = "";
            if (gone.Count > 0)
            {
                var names = gone.ConvertAll(l => l.Bottom ? "bottom" : l.Depth + " m");
                text = "The plan leaves out the " + string.Join(", ", names.ToArray()) + " level" + (gone.Count > 1 ? "s" : "") + ": " + (gone.Count > 1 ? "they are" : "it is") + " filled in and removed.";
            }

            if (LadderNeedsMove(found, prog))
            {
                text += (text.Length > 0 ? " " : "") + "An exit is on the ladder's wall: the ladder moves to the corner.";
            }

            return text.Length > 0 ? text : null;
        }

        /// <summary>
        /// Takes a dug level out of the shaft: the platform over the interior (lining blocks only), the torch and the hallways on every exit (door included) are replaced by stone.
        /// A ring that is lined later is lined over the stone again by the finish pass. Hallway length is bounded by what the scan measured, so a cave behind it is not filled.
        /// </summary>
        private static void RemoveLevels(World world, BoreJob job, ShaftInfo found, List<ShaftLevel> gone)
        {
            if (gone == null || gone.Count == 0)
            {
                return;
            }

            var stone = Block.GetBlockValue(SupportBlock);
            var centre = new Vector3i(found.Cx, found.Surface, found.Cz);
            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            foreach (var lv in gone)
            {
                var y = lv.Layer;
                for (var l = -1; l <= 1; l++)
                {
                    for (var u = -1; u <= 1; u++)
                    {
                        var pc = ShaftCell(centre, found.Face, l, u, y - 1);
                        if (!(l == found.LadderL && u == 1) && world.GetChunkFromWorldPos(pc) != null && IsLiningBlock(world.GetBlock(pc)))
                        {
                            changes[pc] = new BlockChangeInfo(pc, BlockValue.Air, MarchingCubes.DensityAir);
                        }
                    }
                }

                var torch = ShaftCell(centre, found.Face, 1, 0, y + 2);
                if (world.GetChunkFromWorldPos(torch) != null)
                {
                    var tbv = world.GetBlock(torch);
                    if (!tbv.isair && (tbv.Block.GetBlockName() == "wallTorchLightPlayer" || tbv.Block.GetBlockName() == RoundShaft.TorchName))
                    {
                        changes[torch] = new BlockChangeInfo(torch, BlockValue.Air, MarchingCubes.DensityAir);
                    }
                }

                foreach (var ex in lv.Exits)
                {
                    for (var k = 2; k <= Math.Min(ex.Hall, BoreProgram.MaxHallway) + 2; k++)
                    {
                        for (var dy = 0; dy <= 1; dy++)
                        {
                            var c = ShaftCell(centre, ex.Side, 0, k, y + dy);
                            if (world.GetChunkFromWorldPos(c) == null)
                            {
                                continue;
                            }

                            var bv = world.GetBlock(c);
                            if (bv.isair || (!IsSolidGround(bv) && !IsBedrock(bv)))
                            {
                                changes[c] = new BlockChangeInfo(c, stone, MarchingCubes.DensityTerrain);
                            }
                        }
                    }
                }
            }

            if (changes.Count > 0)
            {
                Apply(job, new List<BlockChangeInfo>(changes.Values));
            }

            Tbm.Log.Out($"Job {job.Id}: {gone.Count} level(s) the plan leaves out taken out of the shaft ({changes.Count} cells): " + string.Join(", ", gone.ConvertAll(l => (l.Bottom ? "bottom" : l.Depth + " m") + " at layer " + l.Layer).ToArray()));
        }

        public static string DepthCheck(World world, Entity rig, BoreProgram prog, int lining)
        {
            var seg = prog != null && prog.Segments.Count > 0 ? prog.Segments[0] : null;
            if (world == null || rig == null || seg == null || seg.Length <= 0)
            {
                return null;
            }

            var found = ShaftScan.FindNow(world, ShaftAim(rig.position, rig.rotation.y));
            if (found == null || found.Off > ShaftScan.SnapReach || found.Face < 0 || found.HasLid || seg.Length >= found.Depth)
            {
                return null;
            }

            return "Plan ends at " + seg.Length + " m, shaft is " + found.Depth + " m: the lower " + (found.Depth - seg.Length) + " m stay as they are.";
        }

        public static string ShaftSupplies(Bag bag, BoreProgram prog, int lining, string source = "your backpack", bool pipe = false)
        {
            if (bag == null)
            {
                return "No storage to draw supplies from.";
            }

            var seg = prog != null && prog.Segments.Count > 0 ? prog.Segments[0] : null;
            var known = seg != null && seg.Length > 0;
            var metres = known ? seg.Length : 0;
            var wood = CountWithBundles(bag, ItemClass.GetItem("resourceWood"));
            var round = RoundShaft.Plans(seg, lining);
            var ladders = LaddersIn(bag, round);

            var hatches = HatchesIn(bag);

            var sb = new System.Text.StringBuilder();
            sb.Append(known ? "Need is estimated for a shaft " + metres + " m deep.\n\n" : "No depth set (to bedrock or the surface): needs cannot be estimated.\n\n");
            sb.Append(Light(ladders, metres, known)).Append(round ? "  Shaft ladders (or 5 forged iron each): " : "  Ladders: ").Append(ladders).Append(known ? " of about " + metres : "").Append("\n");
            sb.Append(Light(hatches, 1, true)).Append("  Hatches: ").Append(hatches).Append(" of 1\n");
            if (pipe)
            {
                var pipes = RigPipe.Held(bag);
                var pipeNeed = RigPipe.Needed(metres);
                sb.Append(Light(pipes, pipeNeed, known)).Append("  Metal pipe: ").Append(pipes).Append(known ? " of " + pipeNeed : "").Append("\n");
            }

            var torchItem = ItemClass.GetItem("meleeToolTorch");
            var torches = torchItem != null ? CountWithBundles(bag, torchItem) : 0;
            GlobalSettings.EnsureLoaded();
            var every = GlobalSettings.Defaults[5];
            var torchNeed = (seg != null ? seg.Levels.Count : 0) + 1 + (known && every > 0 ? metres / every : 0); // one per level, one under the hatch, and along the way
            sb.Append(Light(torches, torchNeed, true)).Append("  Torches: ").Append(torches).Append(" of about ").Append(torchNeed).Append("\n");
            if (lining > 0)
            {
                var ringCellsPerMetre = round ? 20 : 16; // the wall ring: 5x5 minus the 3x3 inside, and the round one's four inner corners
                var have = LiningAvailable(bag, lining) / LiningPerCell;
                var need = (long)metres * ringCellsPerMetre / LiningPerCell;
                sb.Append(Light(have, need, known)).Append("  Lining (").Append(lining == 1 ? "cobblestone" : "concrete").Append("): ").Append(have).Append(known ? " of about " + need : "").Append(" cells\n");
            }

            if (seg != null)
            {
                int hallways = 0, wood1 = 0, iron = 0, steel = 0;
                foreach (var l in seg.Levels)
                {
                    foreach (var x in l.Exits)
                    {
                        hallways++;
                        wood1 += x.Door == 1 ? 1 : 0;
                        iron += x.Door == 2 ? 1 : 0;
                        steel += x.Door == 3 ? 1 : 0;
                    }
                }

                sb.Append("\nLevels: ").Append(seg.Levels.Count).Append("   Hallways: ").Append(hallways);
                if (wood1 + iron + steel > 0)
                {
                    sb.Append("   Doors: ").Append(wood1).Append(" wood, ").Append(iron).Append(" iron, ").Append(steel).Append(" steel");
                }

                sb.Append("\n");
            }

            sb.Append("\nSupplies come from " + source + ".");
            return sb.ToString();
        }

        public static string SupplyTally(Bag bag, int size = 0)
        {
            if (bag == null)
            {
                return "No storage to draw supplies from.";
            }

            var woodItem = ItemClass.GetItem("resourceWood");
            var wood = CountWithBundles(bag, woodItem);
            var torches = bag.GetItemCount(ItemClass.GetItem("meleeToolTorch"));
            var ladders = LaddersIn(bag);

            var hatches = HatchesIn(bag);

            var steel = CountWithBundles(bag, ItemClass.GetItem("resourceForgedSteel"));
            var prof = BoreProfile.ForSize(size);
            var pieces = 2 * (prof.Height - 1) + 2 * prof.HalfWidth + 1; // two posts per wall row, plus the top row across the bore
            var perFrame = FramePieceUnits * pieces;
            return "Lining cells: " + LiningAvailable(bag, 1) / LiningPerCell + " cobblestone, " + LiningAvailable(bag, 2) / LiningPerCell + " concrete\n"
                + "Frames: " + wood / (WoodPerTimber * pieces) + " wood, " + LiningAvailable(bag, 1) / perFrame + " stone, " + LiningAvailable(bag, 2) / perFrame + " concrete, " + steel / perFrame + " steel   Torches: " + torches + "   Ladders: " + ladders + "   Hatches: " + hatches;
        }

        /// <summary>Why a program cannot start: it asks for steel (vault) doors that neither storage nor the owner's recipes can supply. Null if fine.</summary>
        public static string SteelDoorProblem(Bag bag, EntityPlayer owner, BoreProgram program)
        {
            var wanted = 0;
            foreach (var seg in program.Segments)
            {
                if (seg.Disabled)
                {
                    continue;
                }

                if (seg.IsManhole && seg.ManDoor == 3)
                {
                    wanted++;
                }
            }

            if (wanted == 0 || bag == null)
            {
                return null;
            }

            var have = 0;
            var doorItem = ItemClass.GetItem("vaultDoor01");
            if (doorItem != null)
            {
                have += bag.GetItemCount(doorItem);
            }

            var canCraft = RecipeUnlocked("vaultDoor01", owner);
            if (canCraft)
            {
                var most = int.MaxValue;
                foreach (var name in new[] { "resourceForgedSteel", "resourceSpring", "resourceMechanicalParts" })
                {
                    most = Math.Min(most, CountWithBundles(bag, ItemClass.GetItem(name)) / DoorMaterialCost);
                }

                have += Math.Max(0, most);
            }

            if (have >= wanted)
            {
                return null;
            }

            return "steel door" + (wanted > 1 ? "s" : "") + ": storage has " + have + " of " + wanted + (canCraft
                ? " (each needs a vault door, or " + DoorMaterialCost + " each of forged steel, springs and mechanical parts)"
                : " (no vault door in storage and the recipe is not unlocked)");
        }

        private static bool RecipeUnlocked(string name, EntityPlayer owner)
        {
            if (owner == null)
            {
                return false;
            }

            foreach (var r in CraftingManager.GetAllRecipes())
            {
                if (r.GetName() == name)
                {
                    return r.IsUnlocked(owner);
                }
            }

            return false;
        }

        /// <summary>The door for the hallway, paid from the supply bag: a door item, else its materials (wood 10 wood, iron 10 forged iron, steel vault door 10 steel + 10 springs + 10 mechanical parts, if the owner can craft it). Air if it cannot be paid.</summary>
        private static BlockValue PayDoor(World world, BoreJob job)
        {
            return PayDoor(world, job, job.Door);
        }

        private static BlockValue PayDoor(World world, BoreJob job, int tier)
        {
            var blockName = tier == 1 ? "oldWoodDoor" : tier == 2 ? "ironDoorWhite" : "vaultDoor01";
            var itemName = tier == 1 ? "oldWoodDoor" : tier == 2 ? "ironDoorBlockVariantHelper" : "vaultDoor01";
            var door = Block.GetBlockValue(blockName);
            if (door.isair)
            {
                Tbm.Log.Warning($"Door block not found ({blockName})");
                return BlockValue.Air;
            }

            var bag = SupplyBag(world, job, out var vehicle);
            if (bag == null)
            {
                return door;
            }

            var changed = false;
            var paid = false;
            var what = tier == 1 ? "a wood door (or " + DoorMaterialCost + " wood)"
                : tier == 2 ? "an iron door (or " + DoorMaterialCost + " forged iron)"
                : "a vault door (or " + DoorMaterialCost + " each of forged steel, springs and mechanical parts)";
            var item = ItemClass.GetItem(itemName);
            if (item != null && bag.GetItemCount(item) >= 1 && Spend(bag, item, 1) == 1)
            {
                paid = true;
                changed = true;
            }
            else if (tier == 3)
            {
                var owner = world.GetEntity(job.OwnerEntityId) as EntityPlayer;
                if (!RecipeUnlocked("vaultDoor01", owner))
                {
                    what = "a vault door (the recipe is not unlocked, and none is in storage)";
                }
                else
                {
                    var parts = new[] { ItemClass.GetItem("resourceForgedSteel"), ItemClass.GetItem("resourceSpring"), ItemClass.GetItem("resourceMechanicalParts") };
                    var enough = true;
                    foreach (var part in parts)
                    {
                        enough = enough && part != null && CountWithBundles(bag, part) >= DoorMaterialCost;
                    }

                    if (enough)
                    {
                        foreach (var part in parts)
                        {
                            TakeItems(bag, part, DoorMaterialCost, ref changed);
                        }

                        paid = true;
                    }
                }
            }
            else
            {
                var material = ItemClass.GetItem(tier == 1 ? "resourceWood" : "resourceForgedIron");
                if (material != null && EnsureLoose(bag, material, DoorMaterialCost, ref changed) && Spend(bag, material, DoorMaterialCost) == DoorMaterialCost)
                {
                    paid = true;
                    changed = true;
                }
            }

            if (changed && vehicle != null)
            {
                vehicle.SetBagModified();
            }

            if (!paid)
            {
                AddEvent("Job " + job.Id + ": no door placed, out of " + what);
                Notify(job.OwnerEntityId, "No door was placed on the shaft hallway: out of " + what + ".");
                return BlockValue.Air;
            }

            return door;
        }

        // ---- supplies for shafts: ladders and the hatch come from the carrier's storage (or the owner's backpack) ----

        /// <summary>Take items out of a bag and charge them to the program being run (see UndoHistory.Record).</summary>
        private static int Spend(Bag bag, ItemValue item, int count)
        {
            var taken = bag.DecItem(item, count);
            if (taken > 0 && item.ItemClass != null)
            {
                UndoHistory.Record(item.ItemClass.Name, taken);
            }

            return taken;
        }

        /// <summary>Undo: give the supplies a program took back, into the carrier storage, else at the carrier or the player.</summary>
        private static string RefundSpent(UndoHistory.Entry h, Entity carrierEnt, EntityPlayer owner)
        {
            var totals = h.Totals();
            if (totals.Count == 0)
            {
                return "";
            }

            var vehicle = carrierEnt as EntityVehicle;
            var bag = vehicle != null ? vehicle.bag : null;
            var at = carrierEnt != null ? carrierEnt.position : owner != null ? owner.position : Vector3.zero;
            var parts = new List<string>();
            var dropped = 0;
            foreach (var kv in totals)
            {
                var item = ItemClass.GetItem(kv.Key);
                if (item == null)
                {
                    continue;
                }

                var left = kv.Value;
                var stackMax = Math.Max(1, item.ItemClass.Stacknumber.Value);
                while (left > 0)
                {
                    var n = Math.Min(left, stackMax);
                    if (bag == null || !bag.AddItem(new ItemStack(item.Clone(), n)))
                    {
                        GameManager.Instance.ItemDropServer(new ItemStack(item.Clone(), n), at + Vector3.up, new Vector3(0.3f, 0f, 0.3f), -1, Constants.cItemExplosionLifetime);
                        dropped += n;
                    }

                    left -= n;
                }

                parts.Add(kv.Value + " " + item.ItemClass.GetLocalizedItemName());
            }

            if (vehicle != null)
            {
                vehicle.SetBagModified();
            }

            return "Refunded " + string.Join(", ", parts.ToArray()) + (dropped > 0 ? " (" + dropped + " did not fit and were dropped at the carrier)" : "");
        }

        /// <summary>Redo: take the supplies again from the carrier storage. Whatever is missing is reported; the redo goes ahead.</summary>
        private static string RepaySpent(UndoHistory.Entry h, Entity carrierEnt)
        {
            var totals = h.Totals();
            if (totals.Count == 0)
            {
                return "";
            }

            var vehicle = carrierEnt as EntityVehicle;
            if (vehicle == null)
            {
                return "No carrier to take the supplies from";
            }

            var parts = new List<string>();
            var missing = new List<string>();
            var changed = false;
            foreach (var kv in totals)
            {
                var item = ItemClass.GetItem(kv.Key);
                if (item == null)
                {
                    continue;
                }

                var got = TakeItems(vehicle.bag, item, kv.Value, ref changed);
                var name = item.ItemClass.GetLocalizedItemName();
                parts.Add(got + " " + name);
                if (got < kv.Value)
                {
                    missing.Add((kv.Value - got) + " " + name);
                }
            }

            if (changed)
            {
                vehicle.SetBagModified();
            }

            return "Took " + string.Join(", ", parts.ToArray()) + (missing.Count > 0 ? " (short by " + string.Join(", ", missing.ToArray()) + ")" : "");
        }

        /// <summary>The bag a job draws supplies from: its carrier's storage, the storage of the carrier that spawned a shaft drill, a deployable rig's own storage, else the local owner's backpack (null: free).</summary>
        private static Bag SupplyBag(World world, BoreJob job, out EntityVehicle vehicle)
        {
            UndoHistory.LedgerRoot = RootOf(job).Id;
            UndoHistory.LedgerCell = job.ConsolePos;
            vehicle = null;
            if (job.CarrierId != 0)
            {
                vehicle = world.GetEntity(job.CarrierId) as EntityVehicle;
            }

            BoreJob parent;
            if (vehicle == null && job.ParentId != 0 && Jobs.TryGetValue(job.ParentId, out parent) && parent.CarrierId != 0)
            {
                vehicle = world.GetEntity(parent.CarrierId) as EntityVehicle;
            }

            if (vehicle != null)
            {
                return vehicle.bag;
            }

            if (job.MachineEntityId != 0)
            {
                var rigBag = world.GetEntity(job.MachineEntityId)?.bag; // a deployable rig draws from its own storage, not the owner's backpack
                if (rigBag != null)
                {
                    return rigBag;
                }
            }

            var local = world.GetEntity(job.OwnerEntityId) as EntityPlayerLocal;
            return local != null ? local.bag : null;
        }

        private static void WaitFor(BoreJob job, string what)
        {
            if (job.WaitingFor != what)
            {
                job.WaitingFor = what;
                AddEvent("Job " + job.Id + " waiting: out of " + what);
                Notify(job.OwnerEntityId, "The boring machine is out of " + what + ". Add some to its storage.");
            }
        }

        private static void ClearWaiting(BoreJob job)
        {
            if (job.WaitingFor.Length > 0)
            {
                job.WaitingFor = "";
                AddEvent("Job " + job.Id + " supplies restocked, continuing");
            }
        }

        /// <summary>Take <paramref name="count"/> ladders: ladder items first (wood, metal, steel), else 3 wood each (bundles are unpacked). Null, with nothing taken, if there are not enough.</summary>
        /// <summary>Ladders from storage. A round shaft (roundLadder set) takes only our ladder items, the chosen one first, or forged iron at their recipe's price.</summary>
        private static List<string> TakeLadders(Bag bag, int count, string roundLadder, out bool changed)
        {
            changed = false;
            var names = roundLadder == null ? LadderKinds : RoundLadderItems(roundLadder);
            var taken = new List<KeyValuePair<string, string>>(); // ladder block name, the raw material it was made from (null for a ladder item)
            var wood = ItemClass.GetItem("resourceWood");
            var iron = ItemClass.GetItem("resourceForgedIron");
            for (var i = 0; i < count; i++)
            {
                string kind = null;
                string raw = null;
                foreach (var name in names)
                {
                    var item = ItemClass.GetItem(name);
                    if (item != null && bag.GetItemCount(item) >= 1 && Spend(bag, item, 1) == 1)
                    {
                        kind = name;
                        break;
                    }
                }

                if (kind == null && roundLadder == null && EnsureLoose(bag, wood, LadderWoodCost, ref changed) && Spend(bag, wood, LadderWoodCost) == LadderWoodCost)
                {
                    kind = "ladderWood";
                    raw = "resourceWood";
                }

                if (kind == null && iron != null && EnsureLoose(bag, iron, LadderIronCost, ref changed) && Spend(bag, iron, LadderIronCost) == LadderIronCost)
                {
                    kind = roundLadder ?? "ladderMetal";
                    raw = "resourceForgedIron";
                }

                if (kind == null)
                {
                    foreach (var t in taken)
                    {
                        var rawCost = t.Value == "resourceWood" ? LadderWoodCost : LadderIronCost;
                        bag.AddItem(t.Value != null ? new ItemStack(ItemClass.GetItem(t.Value).Clone(), rawCost) : new ItemStack(ItemClass.GetItem(t.Key).Clone(), 1));
                        UndoHistory.Record(t.Value ?? t.Key, t.Value != null ? -rawCost : -1);
                    }

                    return null;
                }

                taken.Add(new KeyValuePair<string, string>(kind, raw));
                changed = true;
            }

            var kinds = new List<string>();
            foreach (var t in taken)
            {
                kinds.Add(t.Key);
            }

            return kinds;
        }

        private static float nextWaitLog, lastWaitAt = -100f;
        private static bool collidersFlagChanged;

        /// <summary>While a job waits for the game to make its carrier again: every 10 s, how far the chunk area round the carrier has got (the game needs the 3x3 chunks round it to have their collision meshes).</summary>
        private static void LogWaiting(World world, BoreJob job, Vector3 pos)
        {
            lastWaitAt = Time.time;
            if (Time.time < nextWaitLog)
            {
                return;
            }

            nextWaitLog = Time.time + 10f;
            int loaded = 0, meshes = 0;
            var cx = World.toChunkXZ(Mathf.FloorToInt(pos.x));
            var cz = World.toChunkXZ(Mathf.FloorToInt(pos.z));
            for (var x = cx - 1; x <= cx + 1; x++)
            {
                for (var z = cz - 1; z <= cz + 1; z++)
                {
                    var chunk = world.GetChunkSync(x, z) as Chunk;
                    if (chunk != null)
                    {
                        loaded++;
                        meshes += chunk.IsCollisionMeshGenerated ? 1 : 0;
                    }
                }
            }

            Tbm.Log.Out($"Job {job.Id}: waiting for carrier {job.CarrierId} to come back at {pos}: {loaded} of 9 chunks round it loaded, {meshes} with collision");
        }

        /// <summary>Hatches this storage can supply: hatch items (manhole and wooden), plus wood at HatchWoodCost each and forged iron at HatchIronCost each (an estimate: ladders draw on the same wood and iron).</summary>
        internal static int HatchesIn(Bag bag)
        {
            var n = CountWithBundles(bag, ItemClass.GetItem("resourceWood")) / HatchWoodCost + CountWithBundles(bag, ItemClass.GetItem("resourceForgedIron")) / HatchIronCost;
            foreach (var name in new[] { HatchBlock, HatchWoodBlock })
            {
                var item = ItemClass.GetItem(name);
                if (item != null)
                {
                    n += bag.GetItemCount(item);
                }
            }

            return n;
        }

        /// <summary>The stages of a hatch, like the ladders: a manhole hatch item, a wooden hatch item, then wood for a wooden one, then forged iron for a manhole hatch. False, with nothing taken, if none is there.</summary>
        private static bool TakeHatch(Bag bag, ref bool changed, out string block)
        {
            block = HatchBlock;
            foreach (var name in new[] { HatchBlock, HatchWoodBlock })
            {
                var item = ItemClass.GetItem(name);
                if (item != null && bag.GetItemCount(item) >= 1 && Spend(bag, item, 1) == 1)
                {
                    block = name;
                    changed = true;
                    return true;
                }
            }

            var wood = ItemClass.GetItem("resourceWood");
            if (wood != null && EnsureLoose(bag, wood, HatchWoodCost, ref changed) && Spend(bag, wood, HatchWoodCost) == HatchWoodCost)
            {
                block = HatchWoodBlock;
                changed = true;
                return true;
            }

            var iron = ItemClass.GetItem("resourceForgedIron");
            if (EnsureLoose(bag, iron, HatchIronCost, ref changed) && Spend(bag, iron, HatchIronCost) == HatchIronCost)
            {
                changed = true;
                return true;
            }

            return false;
        }

        private static void PayHatchIfPossible(World world, BoreJob job)
        {
            if (job.HatchPaid)
            {
                return;
            }

            var bag = SupplyBag(world, job, out var vehicle);
            if (bag == null)
            {
                return;
            }

            var changed = false;
            if (TakeHatch(bag, ref changed, out var hatchName))
            {
                job.HatchPaid = true;
                job.HatchName = hatchName;
            }
            else
            {
                Tbm.Log.Warning($"Job {job.Id}: no hatch or forged iron in storage; placing the hatch anyway so the shaft is not left open");
            }

            if (changed && vehicle != null)
            {
                vehicle.SetBagModified();
            }
        }

        /// <summary>
        /// A slope that meets bedrock (diving) or the surface (climbing) ends by itself and the program carries on with the next segment at the
        /// new level. Returns false when the step is not part of a slope (then the caller stops the job as before).
        /// </summary>
        private static bool EndSlope(BoreJob job, Vector3i standing, string why)
        {
            var seg = job.Walker.StepSegment;
            if (seg == null || seg.Kind != SegmentKind.Slope || job.PendingManhole)
            {
                return false;
            }

            job.Pending = null;
            var here = new Cell(standing.x, standing.y, standing.z);
            if (job.Walker.Done || job.Program.Segments[job.Walker.SegIndex] != seg)
            {
                // the step that was refused was the last of this slope, so the walker is in the next segment already (the breach that is meant to follow a plain climb): do not skip that one too
                job.Walker.MoveTo(here);
            }
            else
            {
                job.Walker.EndSlopeAt(here);
            }

            Tbm.Log.Out($"Job {job.Id}: slope ended after {job.Steps} m, {why}; carrying on at y {standing.y}");
            NotifyInfo(job.OwnerEntityId, "The slope ended at " + why + ", " + job.Steps + " m in. Carrying on with the next segment at this level.");
            return true;
        }

        /// <summary>A routine message (started, resumed, undone, slope ended): left out when the messages setting is "problems only".</summary>
        internal static void NotifyInfo(int entityId, string text)
        {
            GlobalSettings.EnsureLoaded();
            if (!GlobalSettings.ProblemsOnly)
            {
                Notify(entityId, text);
            }
        }

        internal static void Notify(int entityId, string text)
        {
            var world = GameManager.Instance?.World;
            var player = world?.GetEntity(entityId) as EntityPlayer;
            if (player != null)
            {
                GameManager.ShowTooltipMP(player, text);
            }
        }
    }
}

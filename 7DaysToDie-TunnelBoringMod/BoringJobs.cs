using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>Cross-section of the bore, stamped around the console (which sits on the tunnel floor, centred).</summary>
    public sealed class BoreProfile
    {
        public static readonly BoreProfile Bore3 = new BoreProfile(1, 3);

        public readonly int HalfWidth;
        public readonly int Height;

        public BoreProfile(int halfWidth, int height)
        {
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

    public enum JobState { Running, Paused, Done, Blocked, Aborted }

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
        private const int MinY = 3;                  // stay clear of the bedrock layer
        private const float PauseRange = 48f;        // a player must be this close to keep the machine running
        private const int MaxSteps = 4000;           // hard cap per job, for unlimited segments
        private const int NearestStopRange = 24;

        private static readonly Dictionary<int, BoreJob> Jobs = new Dictionary<int, BoreJob>();
        private static readonly List<int> Finished = new List<int>();
        private const float SaveInterval = 15f;
        private const int MaxEvents = 50;

        private static readonly List<string> Events = new List<string>();
        private static int nextId = 1;
        private static bool dirty;
        private static float lastSave;

        public static IEnumerable<BoreJob> All => Jobs.Values;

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

        public static void Clear()
        {
            Jobs.Clear();
            Events.Clear();
            nextId = 1;
            dirty = false;
        }

        public static void Save()
        {
            BoreStore.Save(Jobs.Values, nextId, Events);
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
            List<BoreJob> jobs;
            List<string> events;
            BoreStore.Load(out jobs, out nextId, out events);
            Events.AddRange(events);
            foreach (var job in jobs)
            {
                job.NextStep = Time.time;
                Jobs[job.Id] = job;
            }

            lastSave = Time.time;
            Log.Out("[" + TunnelBoringModApi.ModId + "] Restored " + jobs.Count + " boring job(s)");
        }

        public static void Start(World world, Vector3i pos, string programText, int yawIndex, int ownerEntityId)
        {
            if (!(world.GetBlock(pos).Block is BlockTunnelBoringConsole))
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Start rejected: no console at {pos}");
                return;
            }

            if (FindJob(pos, 0) != null)
            {
                Notify(ownerEntityId, "The boring machine is already running.");
                return;
            }

            if (!BoreProgram.TryParse(programText, out var program, out var error))
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Start rejected at {pos}: bad program '{programText}': {error}");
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
            };
            Jobs[job.Id] = job;
            Log.Out($"[{TunnelBoringModApi.ModId}] Job {job.Id} started at {pos}, heading {yaw:0}, program '{program}'");
            Notify(ownerEntityId, "Boring started: " + program);
        }

        public static void Stop(Vector3i pos)
        {
            var job = FindJob(pos, NearestStopRange);
            if (job == null)
            {
                Log.Out($"[{TunnelBoringModApi.ModId}] Stop requested at {pos}: no running job nearby");
                return;
            }

            Jobs.Remove(job.Id);
            AddEvent("Job " + job.Id + " stopped by player after " + job.Steps + " m");
            Log.Out($"[{TunnelBoringModApi.ModId}] Job {job.Id} stopped by player after {job.Steps} steps (requested at {pos})");
            Notify(job.OwnerEntityId, "Boring stopped after " + job.Steps + " m.");
        }

        /// <summary>The console moves every step, so a command can carry a stale position: match exactly, else the nearest job in range.</summary>
        private static BoreJob FindJob(Vector3i pos, int range)
        {
            BoreJob best = null;
            var bestDistSq = range * range;
            foreach (var job in Jobs.Values)
            {
                var d = job.ConsolePos - pos;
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

            if ((dirty || Jobs.Count > 0) && Time.time - lastSave >= SaveInterval)
            {
                Save();
            }

            if (Jobs.Count == 0)
            {
                return;
            }

            var world = GameManager.Instance?.World;
            if (world == null)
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

                job.NextStep = Time.time + StepInterval;
                Tick(world, job);
                if (job.State == JobState.Done || job.State == JobState.Blocked || job.State == JobState.Aborted)
                {
                    Finished.Add(job.Id);
                    AddEvent("Job " + job.Id + " " + job.State + " after " + job.Steps + " m: " + job.Reason);
                    Log.Out($"[{TunnelBoringModApi.ModId}] Job {job.Id} {job.State} after {job.Steps} steps: {job.Reason}");
                    Notify(job.OwnerEntityId, $"Boring {job.State.ToString().ToLowerInvariant()}: {job.Reason} ({job.Steps} m)");
                }
            }

            foreach (var id in Finished)
            {
                Jobs.Remove(id);
            }
        }

        private static void Tick(World world, BoreJob job)
        {
            var near = AnyPlayerNear(world, job.ConsolePos);
            if (!near && job.State == JobState.Running)
            {
                job.State = JobState.Paused;
                AddEvent("Job " + job.Id + " paused: no player nearby");
                Log.Out($"[{TunnelBoringModApi.ModId}] Job {job.Id} paused: no player within {PauseRange:0} m");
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
                Log.Out($"[{TunnelBoringModApi.ModId}] Job {job.Id} resumed");
            }

            Step(world, job);
        }

        private static bool AnyPlayerNear(World world, Vector3i pos)
        {
            var center = pos.ToVector3Center();
            foreach (var player in world.Players.list)
            {
                if (player != null && !player.IsDead() && (player.position - center).sqrMagnitude <= PauseRange * PauseRange)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Finish(BoreJob job, JobState state, string reason)
        {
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
            if (!(consoleBv.Block is BlockTunnelBoringConsole))
            {
                Finish(job, JobState.Aborted, "the console was removed");
                return;
            }

            if (job.Steps >= MaxSteps)
            {
                Finish(job, JobState.Done, "reached the maximum job length");
                return;
            }

            if (!job.Pending.HasValue)
            {
                if (!job.Walker.TryNext(out var cell))
                {
                    Finish(job, JobState.Done, "program complete");
                    return;
                }

                job.Pending = cell;
            }

            var next = new Vector3i(job.Pending.Value.X, job.Pending.Value.Y, job.Pending.Value.Z);
            var profile = job.Profile;
            var owner = GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(job.OwnerEntityId);

            var cells = new List<Vector3i>();
            if (!job.HasPrevStamp)
            {
                AddStamp(cells, profile, pos, null, pos);
            }

            AddStamp(cells, profile, next, pos, null); // the stamp around the console is already dug (or was added above)

            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            var order = new List<Vector3i>();
            var drops = new List<KeyValuePair<BlockValue, Vector3i>>();

            foreach (var cell in cells)
            {
                if (world.GetChunkFromWorldPos(cell) == null)
                {
                    return; // chunk not loaded: wait, keep the pending cell
                }

                if (cell.y < MinY)
                {
                    Finish(job, JobState.Blocked, "reached the bedrock layer");
                    return;
                }

                var bv = world.GetBlock(cell);
                if (!bv.isair && bv.Block.blockMaterial != null && bv.Block.blockMaterial.id == "Mbedrock")
                {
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

                if (bv.isair)
                {
                    continue;
                }

                if (!bv.ischild)
                {
                    drops.Add(new KeyValuePair<BlockValue, Vector3i>(bv, cell));
                }

                if (!changes.ContainsKey(cell))
                {
                    order.Add(cell);
                }

                changes[cell] = new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir);
            }

            // Move the console: old cell -> air, new cell -> console.
            if (!changes.ContainsKey(pos))
            {
                order.Add(pos);
            }

            changes[pos] = new BlockChangeInfo(pos, BlockValue.Air, MarchingCubes.DensityAir);

            if (!changes.ContainsKey(next))
            {
                order.Add(next);
            }

            changes[next] = new BlockChangeInfo(next, consoleBv);

            var list = new List<BlockChangeInfo>(order.Count);
            foreach (var key in order)
            {
                list.Add(changes[key]);
            }

            foreach (var drop in drops)
            {
                var center = World.blockToTransformPos(drop.Value);
                drop.Key.Block.DropItemsOnEvent(world, drop.Key, EnumDropEvent.Harvest, 1f, center,
                    new Vector3(0.3f, 0f, 0.3f), Constants.cItemExplosionLifetime, -1, false);
            }

            GameManager.Instance.SetBlocksRPC(list);

            job.ConsolePos = next;
            job.Pending = null;
            job.HasPrevStamp = true;
            job.Steps++;
        }

        /// <summary>Add the stamp's cells around <paramref name="center"/>, skipping ones already inside the previous stamp.</summary>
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

        private static void Notify(int entityId, string text)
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

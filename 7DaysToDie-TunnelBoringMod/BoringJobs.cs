using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Server-side boring jobs (Phase 1: fixed 3x3 bore heading north (+Z), in-memory only).
    /// Each step digs the slice ahead (dropping the vanilla Harvest drops of each block), then moves the
    /// console one voxel forward into the opened slice.
    /// </summary>
    public static class BoringJobs
    {
        private const int BoreHalfWidth = 1;   // 3 wide: x-1..x+1
        private const int BoreHeight = 3;      // y..y+2 (console sits on the tunnel floor)
        private const int MaxSlices = 20;
        private const float StepInterval = 0.5f;
        private const int MinY = 3;            // stay clear of the bedrock layer

        private class Job
        {
            public Vector3i Pos;
            public int Remaining = MaxSlices;
            public bool SideCellsDone;
            public float NextStep;
        }

        private static readonly Dictionary<Vector3i, Job> Jobs = new Dictionary<Vector3i, Job>();
        private static readonly List<Vector3i> Finished = new List<Vector3i>();

        public static void Handle(World world, Vector3i pos, bool start)
        {
            if (!start)
            {
                var key = FindJobKey(pos);
                if (key.HasValue && Jobs.Remove(key.Value))
                {
                    Log.Out($"[{TunnelBoringModApi.ModId}] Job at {key.Value} stopped by player (requested at {pos})");
                }
                else
                {
                    Log.Out($"[{TunnelBoringModApi.ModId}] Stop requested at {pos}: no running job nearby");
                }
                return;
            }

            var bv = world.GetBlock(pos);
            if (!(bv.Block is BlockTunnelBoringConsole))
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Start rejected: no console at {pos}");
                return;
            }

            if (Jobs.ContainsKey(pos))
            {
                return;
            }

            Jobs[pos] = new Job { Pos = pos, NextStep = Time.time };
            Log.Out($"[{TunnelBoringModApi.ModId}] Job started at {pos} ({MaxSlices} slices)");
        }

        /// <summary>
        /// The console moves every step, so a command issued from a radial menu can carry a stale position.
        /// Match the exact job first, otherwise the nearest job within reach of the requested position.
        /// </summary>
        private static Vector3i? FindJobKey(Vector3i pos)
        {
            if (Jobs.ContainsKey(pos))
            {
                return pos;
            }

            Vector3i? best = null;
            var bestDistSq = (MaxSlices + 2) * (MaxSlices + 2);
            foreach (var key in Jobs.Keys)
            {
                var d = key - pos;
                var distSq = d.x * d.x + d.y * d.y + d.z * d.z;
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    best = key;
                }
            }

            return best;
        }

        public static void Clear()
        {
            Jobs.Clear();
        }

        public static void OnGameUpdate(ref ModEvents.SGameUpdateData _data)
        {
            if (Jobs.Count == 0 || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            var world = GameManager.Instance?.World;
            if (world == null)
            {
                return;
            }

            Finished.Clear();
            var snapshot = new List<Job>(Jobs.Values);
            foreach (var job in snapshot)
            {
                if (Time.time < job.NextStep)
                {
                    continue;
                }

                job.NextStep = Time.time + StepInterval;
                var startPos = job.Pos;
                if (!Step(world, job))
                {
                    Finished.Add(startPos);
                    continue;
                }

                if (job.Pos != startPos)
                {
                    // The console moved: re-key the job under its new position.
                    Jobs.Remove(startPos);
                    Jobs[job.Pos] = job;
                }
            }

            foreach (var pos in Finished)
            {
                Jobs.Remove(pos);
            }
        }

        /// <returns>false when the job is finished or must be aborted.</returns>
        private static bool Step(World world, Job job)
        {
            var pos = job.Pos;
            var next = new Vector3i(pos.x, pos.y, pos.z + 1);
            if (world.GetChunkFromWorldPos(pos) == null || world.GetChunkFromWorldPos(next) == null)
            {
                return true; // chunk not loaded: wait
            }

            var consoleBv = world.GetBlock(pos);
            if (!(consoleBv.Block is BlockTunnelBoringConsole))
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Console at {pos} is gone, job aborted");
                return false;
            }

            var changes = new List<BlockChangeInfo>();
            var drops = new List<KeyValuePair<BlockValue, Vector3i>>();

            if (!job.SideCellsDone && !CollectSlice(world, pos.z, pos, null, changes, drops))
            {
                return false;
            }

            if (!CollectSlice(world, next.z, pos, consoleBv, changes, drops))
            {
                return false;
            }

            changes.Add(new BlockChangeInfo(pos, BlockValue.Air, MarchingCubes.DensityAir));

            foreach (var drop in drops)
            {
                var center = World.blockToTransformPos(drop.Value);
                drop.Key.Block.DropItemsOnEvent(world, drop.Key, EnumDropEvent.Harvest, 1f, center,
                    new Vector3(0.3f, 0f, 0.3f), Constants.cItemExplosionLifetime, -1, false);
            }

            GameManager.Instance.SetBlocksRPC(changes);

            job.SideCellsDone = true;
            job.Pos = next;
            job.Remaining--;
            if (job.Remaining <= 0)
            {
                Log.Out($"[{TunnelBoringModApi.ModId}] Job finished at {job.Pos}");
                return false;
            }

            return true;
        }

        /// <summary>
        /// Queue removal of one 3x3 slice at <paramref name="z"/>. The console's own column is skipped when
        /// <paramref name="consoleMovesIn"/> is null, otherwise the console block is placed there.
        /// </summary>
        private static bool CollectSlice(World world, int z, Vector3i consolePos, BlockValue? consoleMovesIn,
            List<BlockChangeInfo> changes, List<KeyValuePair<BlockValue, Vector3i>> drops)
        {
            for (var dx = -BoreHalfWidth; dx <= BoreHalfWidth; dx++)
            {
                for (var dy = 0; dy < BoreHeight; dy++)
                {
                    var cell = new Vector3i(consolePos.x + dx, consolePos.y + dy, z);
                    var isConsoleCell = dx == 0 && dy == 0;

                    if (isConsoleCell && consoleMovesIn == null)
                    {
                        continue; // the console itself (current slice)
                    }

                    if (cell.y < MinY || world.IsWithinTraderArea(cell))
                    {
                        Log.Out($"[{TunnelBoringModApi.ModId}] Protected area / bedrock guard at {cell}, job stopped");
                        return false;
                    }

                    var bv = world.GetBlock(cell);
                    if (!bv.isair && !bv.ischild)
                    {
                        drops.Add(new KeyValuePair<BlockValue, Vector3i>(bv, cell));
                    }

                    if (isConsoleCell)
                    {
                        changes.Add(new BlockChangeInfo(cell, consoleMovesIn.Value));
                    }
                    else if (!bv.isair)
                    {
                        changes.Add(new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir));
                    }
                }
            }

            return true;
        }
    }
}

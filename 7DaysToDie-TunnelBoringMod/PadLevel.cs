using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The pad-site levelling done before a shaft is dug, so its cover meets the ground: works out the block changes and leaves setting
    /// them to the job (which journals them for undo). The surface comes out flat at the top face of the pad's level, where the underside
    /// of the cover plates lies. Anything built on the pad (or water, a trader area, a land claim) leaves the whole site alone; in the
    /// shoulder round it, only that column.
    /// </summary>
    internal static class PadLevel
    {
        internal sealed class Plan
        {
            public bool Loaded;      // false: a column is not loaded, try again later
            public string Problem;   // not null: the ground is left as it is, and why
            public int Level;        // layer of the top terrain cell of the pad
            public int Cut, Filled;  // blocks of ground taken away and put in
            public readonly List<BlockChangeInfo> Changes = new List<BlockChangeInfo>();
            public readonly Dictionary<long, int> Ground = new Dictionary<long, int>(); // columns whose height changes, with the new one

            public bool NewGround(int x, int z, out int y)
            {
                return Ground.TryGetValue(Key(x, z), out y);
            }
        }

        private static long Key(int x, int z)
        {
            return ((long)x << 32) ^ (uint)z;
        }

        public static Plan Make(World world, int cx, int cz, PersistentPlayerData owner, int minLevel)
        {
            var plan = new Plan();
            var edge = new List<int>();
            for (var dx = -PadMath.Reach; dx <= PadMath.Reach; dx++)
            {
                for (var dz = -PadMath.Reach; dz <= PadMath.Reach; dz++)
                {
                    int top;
                    if (world.GetChunkFromWorldPos(new Vector3i(cx + dx, 64, cz + dz)) == null)
                    {
                        return plan;
                    }

                    if (PadMath.Distance(dx, dz) == PadMath.EdgeRadius)
                    {
                        var s = Runway.SurfaceOf(world, cx + dx, cz + dz, out top);
                        if (s >= 0)
                        {
                            edge.Add(s);
                        }
                    }
                }
            }

            plan.Loaded = true;
            plan.Level = PadMath.Level(edge, minLevel);
            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            for (var dx = -PadMath.Reach; dx <= PadMath.Reach; dx++)
            {
                for (var dz = -PadMath.Reach; dz <= PadMath.Reach; dz++)
                {
                    var problem = Column(world, plan, owner, cx + dx, cz + dz, PadMath.Distance(dx, dz), changes);
                    if (problem != null && PadMath.Distance(dx, dz) <= PadMath.PadRadius)
                    {
                        plan.Problem = problem;
                        plan.Ground.Clear();
                        return plan;
                    }
                }
            }

            plan.Changes.AddRange(changes.Values);
            plan.Changes.Sort((a, b) => a.blockValueRef.BlockPosition.y.CompareTo(b.blockValueRef.BlockPosition.y)); // bottom up
            return plan;
        }

        /// <summary>One column of the site. A text when it cannot be touched (the column then gets no changes).</summary>
        private static string Column(World world, Plan plan, PersistentPlayerData owner, int x, int z, int distance, Dictionary<Vector3i, BlockChangeInfo> changes)
        {
            int top;
            var surface = Runway.SurfaceOf(world, x, z, out top);
            var where = " at " + x + ", " + z;
            if (surface < 0)
            {
                return "no ground" + where;
            }

            var target = PadMath.Target(surface, plan.Level, distance);
            if (distance > PadMath.PadRadius && target == surface)
            {
                return null; // the land already fits the slope
            }

            if (Math.Abs(target - surface) > PadMath.MaxDepth)
            {
                return "the ground is too steep" + where;
            }

            var probe = new Vector3i(x, target, z);
            if (world.IsWithinTraderArea(probe) || (owner != null && !world.CanPlaceBlockAt(probe, owner)))
            {
                return "a trader area or a land claim" + where;
            }

            if (world.IsWater(new Vector3i(x, surface + 1, z)) || world.IsWater(probe))
            {
                return "water" + where;
            }

            var last = Math.Max(top, Math.Max(surface, target));
            for (var y = Math.Min(surface, target) + 1; y <= last; y++)
            {
                var bv = world.GetBlock(x, y, z);
                if (!IsNatural(bv))
                {
                    return bv.Block.GetBlockName() + where + ", " + y;
                }
            }

            var ground = world.GetBlock(x, surface, z);
            var fill = Block.GetBlockValue("terrDirt");
            for (var y = surface; y < target; y++)
            {
                Set(changes, new Vector3i(x, y, z), y == surface ? ground : fill, MarchingCubes.DensityTerrain);
            }

            var skin = target < surface ? ground : target > surface ? ground : world.GetBlock(x, target, z);
            Set(changes, probe, skin, MarchingCubes.DensityTerrain);
            Set(changes, new Vector3i(x, target + 1, z), BlockValue.Air, MarchingCubes.DensityAir);
            for (var y = target + 2; y <= last; y++)
            {
                if (!world.GetBlock(x, y, z).isair)
                {
                    Set(changes, new Vector3i(x, y, z), BlockValue.Air, MarchingCubes.DensityAir);
                }
            }

            if (target != surface)
            {
                plan.Ground[Key(x, z)] = target;
                plan.Cut += Math.Max(0, surface - target);
                plan.Filled += Math.Max(0, target - surface);
            }

            return null;
        }

        private static void Set(Dictionary<Vector3i, BlockChangeInfo> changes, Vector3i cell, BlockValue bv, sbyte density)
        {
            changes[cell] = new BlockChangeInfo(cell, bv, density);
        }

        /// <summary>What may be cleared or covered: air, ground, wild growth, boulders and loose debris. Anything else was built or put there.</summary>
        internal static bool IsNatural(BlockValue bv)
        {
            if (bv.isair || bv.Block == null || (bv.Block.shape != null && bv.Block.shape.IsTerrain()) || BoringJobs.IsDebris(bv))
            {
                return true;
            }

            var n = bv.Block.GetBlockName();
            if (n.StartsWith("planted"))
            {
                return false; // somebody's crops
            }

            return bv.Block is BlockModelTree || bv.Block.IsPlant() || bv.Block.IsTerrainDecoration && !Camp.IsCampBlock(bv.Block) || n.StartsWith("tree") || n == BoringJobs.StakeBlock
                   || n.StartsWith("resourceRock") || (n.StartsWith("rock") && n.Length <= 7) || (n.StartsWith("ore") && n.EndsWith("Boulder"));
        }
    }
}

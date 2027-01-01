using System.Collections.Generic;
using HarmonyLib;

namespace TunnelBoringMod
{
    /// <summary>
    /// Wild oak, mountain pine and winter pine grow one size per stage, as planted ones do (the chains and the rate are in Mod/Config/blocks.xml).
    /// A taller trunk overwrites any non-terrain block in its way (<c>MultiBlockArray.AddChilds</c>), so a wild tree only grows when every cell
    /// the bigger trunk adds is air. A blocked tree waits and tries again a stage later. Planted trees keep the game's behaviour.
    /// </summary>
    public static class WildTrees
    {
        public static readonly HashSet<string> Growing = new HashSet<string>
        {
            "treeOakSml01", "treeOakMed01", "treeOakMed02",
            "treeMountainPine12m", "treeMountainPine19m", "treeMountainPine27m",
            "treeWinterPine13m", "treeWinterPine19m",
        };

        public static bool HasRoom(WorldBase world, Vector3i pos, Block now, Block next)
        {
            var have = now.isMultiBlock ? now.multiBlockPos.dim.y : 1;
            var want = next.isMultiBlock ? next.multiBlockPos.dim.y : 1;
            if (pos.y + want > 254)
            {
                return false;
            }

            for (var y = have; y < want; y++)
            {
                if (!world.GetBlock(pos + new Vector3i(0, y, 0)).isair)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Test aid: grows each wild tree within the radius one stage now, through the same headroom rule.</summary>
        public static string GrowNear(World world, Vector3i centre, int radius)
        {
            var found = new List<Vector3i>();
            for (var x = centre.x - radius; x <= centre.x + radius; x++)
            {
                for (var z = centre.z - radius; z <= centre.z + radius; z++)
                {
                    for (var y = System.Math.Max(centre.y - 20, 1); y <= System.Math.Min(centre.y + 20, 254); y++)
                    {
                        var pos = new Vector3i(x, y, z);
                        var bv = world.GetBlock(pos);
                        if (!bv.isair && !bv.ischild && Growing.Contains(bv.Block.GetBlockName()))
                        {
                            found.Add(pos);
                        }
                    }
                }
            }

            var grown = 0;
            foreach (var pos in found)
            {
                var bv = world.GetBlock(pos);
                var next = ((BlockPlantGrowing)bv.Block).ForceNextGrowStage(world, pos, bv);
                if (next.type != bv.type)
                {
                    world.SetBlockRPC(pos, next);
                    grown++;
                }
            }

            return $"{found.Count} wild trees that can grow within {radius} m: {grown} grew a stage, {found.Count - grown} had something above them.";
        }

        [HarmonyPatch(typeof(BlockPlantGrowing), nameof(BlockPlantGrowing.UpdateTick))]
        private static class GrowthNeedsRoom
        {
            private static bool Prefix(BlockPlantGrowing __instance, BlockValue ___nextPlant, WorldBase _world, Vector3i _blockPos, bool _bRandomTick, ref bool __result)
            {
                // A random tick only puts the growth on the schedule; the check belongs to the growth itself.
                if (_bRandomTick || ___nextPlant.isair || !Growing.Contains(__instance.GetBlockName()) || !Worksites.Covers(_blockPos) && HasRoom(_world, _blockPos, __instance, ___nextPlant.Block))
                {
                    return true;
                }

                __result = true;
                return false;
            }
        }

        /// <summary>The other way a plant grows: a game event's "grow crops" action.</summary>
        [HarmonyPatch(typeof(BlockPlantGrowing), nameof(BlockPlantGrowing.ForceNextGrowStage))]
        private static class ForcedGrowthNeedsRoom
        {
            private static bool Prefix(BlockPlantGrowing __instance, BlockValue ___nextPlant, World _world, Vector3i _blockPos, BlockValue _blockValue, ref BlockValue __result)
            {
                if (___nextPlant.isair || !Growing.Contains(__instance.GetBlockName()) || !Worksites.Covers(_blockPos) && HasRoom(_world, _blockPos, __instance, ___nextPlant.Block))
                {
                    return true;
                }

                __result = _blockValue;
                return false;
            }
        }
    }
}

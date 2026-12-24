using System.Collections.Generic;
using HarmonyLib;

namespace TunnelBoringMod
{
    /// <summary>
    /// A planted mushroom that ripens in the wasteland cleans its 3x3: destroyed ground becomes forest ground and those columns become pine forest
    /// (which ends the hazard there). It turns into a radiated mushroom, which does nothing further. Anywhere else it ripens normally.
    /// Mushrooms planted next to each other ripen, and so clean, faster.
    /// </summary>
    public static class MushroomCleanup
    {
        private const string Sprout = "plantedMushroom1";
        private const string Growth = "plantedMushroom2";
        private const string Radiated = "mushroomRadiated02";

        /// <summary>Each planted mushroom in the eight cells around one adds this much to its growth speed.</summary>
        public const float SpeedPerNeighbour = 0.5f;

        /// <summary>Ticks to wait when part of the 3x3 is in a chunk that is not loaded yet.</summary>
        private const ulong Retry = 100;

        private static bool IsPlanted(Block block)
        {
            var name = block.GetBlockName();
            return name == Sprout || name == Growth;
        }

        private static List<Vector3i> Neighbours(WorldBase world, Vector3i pos)
        {
            var found = new List<Vector3i>();
            for (var x = -1; x <= 1; x++)
            {
                for (var z = -1; z <= 1; z++)
                {
                    // One step up or down still counts, for slopes.
                    for (var y = -1; y <= 1; y++)
                    {
                        var p = pos + new Vector3i(x, y, z);
                        if ((x != 0 || z != 0) && IsPlanted(world.GetBlock(p).Block))
                        {
                            found.Add(p);
                        }
                    }
                }
            }

            return found;
        }

        private static float Speed(int neighbours)
        {
            return 1f + SpeedPerNeighbour * neighbours;
        }

        /// <summary>Cleans the 3x3 around a ripening mushroom. Null: part of it is not loaded. Otherwise the number of wasteland columns cleaned.</summary>
        private static int? Clean(World world, Vector3i centre)
        {
            var wasteland = world.Biomes.GetBiome("wasteland");
            var forest = world.Biomes.GetBiome("pine_forest");
            if (wasteland == null || forest == null)
            {
                return 0;
            }

            var columns = new List<Vector3i>();
            for (var x = -1; x <= 1; x++)
            {
                for (var z = -1; z <= 1; z++)
                {
                    var p = centre + new Vector3i(x, 0, z);
                    if (!(world.GetChunkFromWorldPos(p) is Chunk chunk))
                    {
                        return null;
                    }

                    if (chunk.GetBiomeId(World.toBlockXZ(p.x), World.toBlockXZ(p.z)) == wasteland.m_Id)
                    {
                        columns.Add(p);
                    }
                }
            }

            // Changing terrain marks the top soil broken here and in the four neighbouring columns, which changes how they are drawn: keep it as it was.
            var soil = new Dictionary<Chunk, byte[]>();
            for (var x = -2; x <= 2; x++)
            {
                for (var z = -2; z <= 2; z++)
                {
                    if (world.GetChunkFromWorldPos(centre + new Vector3i(x, 0, z)) is Chunk near && !soil.ContainsKey(near))
                    {
                        soil.Add(near, (byte[])near.GetTopSoil().Clone());
                    }
                }
            }

            var ground = Block.GetBlockValue("terrForestGround");
            var changed = new List<Chunk>();
            foreach (var p in columns)
            {
                for (var y = p.y + 2; y >= p.y - 3 && y > 0; y--)
                {
                    var at = new Vector3i(p.x, y, p.z);
                    var block = world.GetBlock(at).Block;
                    if (!block.shape.IsTerrain())
                    {
                        continue;
                    }

                    var name = block.GetBlockName();
                    if (name == "terrDestroyedGrass" || name == "terrDestroyedStone")
                    {
                        world.SetBlockRPC(at, ground);
                    }

                    break;
                }

                var chunk = (Chunk)world.GetChunkFromWorldPos(p);
                chunk.SetBiomeId(World.toBlockXZ(p.x), World.toBlockXZ(p.z), forest.m_Id);
                chunk.isModified = true;
                if (!changed.Contains(chunk))
                {
                    changed.Add(chunk);
                }
            }

            foreach (var pair in soil)
            {
                pair.Key.SetTopSoil(pair.Value);
                MushroomGround.Refresh(world, pair.Key);
            }

            BiomesChanged(world, changed);
            return columns.Count;
        }

        /// <summary>After columns of these chunks changed biome: save them, recount their spawns and send them to clients.</summary>
        internal static void BiomesChanged(World world, List<Chunk> changed)
        {
            var keys = new HashSetLong();
            foreach (var chunk in changed)
            {
                chunk.isModified = true;
                keys.Add(chunk.Key);
                var before = chunk.DominantBiome;
                chunk.CalcDominantBiome();
                if (chunk.DominantBiome != before)
                {
                    RecountSpawnArea(world, chunk);
                }
            }

            if (keys.Count > 0)
            {
                world.m_ChunkManager.ResendChunksToClients(keys);
            }
        }

        /// <summary>
        /// Spawns go by one biome per area, worked out once and saved: the area master chunk (both coordinates a multiple of 5) reads the 4x4 chunks
        /// from two before it to one after. Forgetting its answer makes the game work it out again.
        /// </summary>
        private static void RecountSpawnArea(World world, Chunk chunk)
        {
            for (var x = chunk.X - 1; x <= chunk.X + 2; x++)
            {
                for (var z = chunk.Z - 1; z <= chunk.Z + 2; z++)
                {
                    if (x % 5 == 0 && z % 5 == 0 && world.GetChunkSync(x, z) is Chunk master)
                    {
                        master.AreaMasterDominantBiome = byte.MaxValue;
                        master.biomeSpawnData = null;
                        master.isModified = true;
                    }
                }
            }
        }

        /// <summary>Test aid: moves each planted mushroom within the radius on by one growth stage now.</summary>
        public static string RipenNear(World world, Vector3i centre, int radius)
        {
            var found = new List<Vector3i>();
            for (var x = centre.x - radius; x <= centre.x + radius; x++)
            {
                for (var z = centre.z - radius; z <= centre.z + radius; z++)
                {
                    for (var y = System.Math.Max(centre.y - 8, 1); y <= System.Math.Min(centre.y + 8, 254); y++)
                    {
                        var pos = new Vector3i(x, y, z);
                        if (IsPlanted(world.GetBlock(pos).Block))
                        {
                            found.Add(pos);
                        }
                    }
                }
            }

            foreach (var pos in found)
            {
                var bv = world.GetBlock(pos);
                bv.Block.UpdateTick(world, pos, bv, false, 0uL, world.GetGameRandom());
            }

            return $"{found.Count} planted mushrooms within {radius} m moved on one stage (sprout, growing, ripe).";
        }

        [HarmonyPatch(typeof(BlockPlantGrowing), nameof(BlockPlantGrowing.UpdateTick))]
        private static class RipenAndClean
        {
            private static bool Prefix(BlockPlantGrowing __instance, WorldBase _world, Vector3i _blockPos, BlockValue _blockValue, bool _bRandomTick, ref bool __result)
            {
                if (_bRandomTick || __instance.GetBlockName() != Growth || !(_world is World world))
                {
                    return true;
                }

                var cleaned = Clean(world, _blockPos);
                if (cleaned == 0)
                {
                    return true;
                }

                if (cleaned == null)
                {
                    // Keep it at this stage (a catch-up after loading arrives here still showing the sprout) and try again shortly.
                    world.SetBlockRPC(_blockPos, _blockValue);
                    world.GetWBT().AddScheduledBlockUpdate(_blockPos, _blockValue.type, Retry);
                }
                else
                {
                    var radiated = Block.GetBlockValue(Radiated);
                    radiated.rotation = _blockValue.rotation;
                    world.SetBlockRPC(_blockPos, radiated);
                }

                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(BlockPlantGrowing), nameof(BlockPlantGrowing.addScheduledTick))]
        private static class NeighboursSpeedGrowth
        {
            private static bool Prefix(BlockPlantGrowing __instance, WorldBase _world, Vector3i _blockPos)
            {
                if (!IsPlanted(__instance))
                {
                    return true;
                }

                var ticks = (ulong)(__instance.GetTickRate() / Speed(Neighbours(_world, _blockPos).Count));
                _world.GetWBT().AddScheduledBlockUpdate(_blockPos, __instance.blockID, ticks);
                return false;
            }
        }

        /// <summary>A newly planted mushroom also shortens the wait of the ones already beside it.</summary>
        [HarmonyPatch(typeof(BlockPlantGrowing), nameof(BlockPlantGrowing.OnBlockAdded))]
        private static class PlantingSpeedsNeighbours
        {
            private static void Postfix(BlockPlantGrowing __instance, WorldBase _world, Vector3i _blockPos)
            {
                // Only the sprout: the next stage is "added" too, and would speed the neighbours a second time.
                if (_world.IsRemote() || __instance.GetBlockName() != Sprout)
                {
                    return;
                }

                var ticker = _world.GetWBT();
                var now = GameTimer.Instance.ticks;
                foreach (var pos in Neighbours(_world, _blockPos))
                {
                    var id = _world.GetBlock(pos).type;
                    if (!ticker.scheduledTicksDict.TryGetValue(WorldBlockTickerEntry.ToHashCode(pos, id), out var entry) || entry.scheduledTime <= now)
                    {
                        continue;
                    }

                    var count = Neighbours(_world, pos).Count;
                    var left = (ulong)((entry.scheduledTime - now) * (Speed(count - 1) / Speed(count)));
                    ticker.AddScheduledBlockUpdate(pos, id, left);
                }
            }
        }
    }
}

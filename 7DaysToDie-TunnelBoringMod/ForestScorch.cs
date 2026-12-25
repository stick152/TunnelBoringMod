using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// What a real fire leaves on the ground: the soil round whatever burnt out turns to burnt soil, and where that comes to more than half of a
    /// chunk the burnt columns become burnt forest biome, with its hazard and spawns. Both recover as the rest of the burnt ground does
    /// (ForestCycle.cs). Only pine forest scorches, and never land claims, bedroll surroundings, POIs or trader areas.
    /// </summary>
    public static partial class ForestRecovery
    {
        /// <summary>Burnt columns out of a chunk's 256 before its biome goes over.</summary>
        private const int BurntChunkColumns = 128;

        private const float ScorchEvery = 2f;

        private static readonly List<Vector3i> ToScorch = new List<Vector3i>();   // x, reach, z
        private static float nextScorch;
        private static int scorched;

        /// <summary>Marks the ground round a burnt-out plant or tree; it is scorched in the next pass, many at once.</summary>
        private static void Scorch(Vector3i pos, int height)
        {
            // A tree drops burning litter further than a tuft or a bush reaches.
            ToScorch.Add(new Vector3i(pos.x, height >= 5 ? 2 : 1, pos.z));
        }

        private static void ScorchTick(World world)
        {
            if (ToScorch.Count == 0 || Time.time < nextScorch)
            {
                return;
            }

            nextScorch = Time.time + ScorchEvery;
            var forest = world.Biomes.GetBiome("pine_forest");
            var burnt = world.Biomes.GetBiome("burnt_forest");
            if (forest == null || burnt == null)
            {
                ToScorch.Clear();
                return;
            }

            var changes = new List<BlockChangeInfo>();
            var done = new HashSet<Vector2i>();
            var chunks = new HashSet<Chunk>();
            var soil = Block.GetBlockValue(BurntGround);
            foreach (var spot in ToScorch)
            {
                var reach = spot.y;
                for (var x = -reach; x <= reach; x++)
                {
                    for (var z = -reach; z <= reach; z++)
                    {
                        var wx = spot.x + x;
                        var wz = spot.z + z;
                        if (x * x + z * z > reach * reach + 1 || !done.Add(new Vector2i(wx, wz)))
                        {
                            continue;
                        }

                        var pos = new Vector3i(wx, world.GetTerrainHeight(wx, wz), wz);
                        if (!(world.GetChunkFromWorldPos(pos) is Chunk chunk))
                        {
                            continue;
                        }

                        int cx = World.toBlockXZ(wx), cz = World.toBlockXZ(wz);
                        if (chunk.GetBiomeId(cx, cz) != forest.m_Id || world.GetBlock(pos).Block.GetBlockName() != ForestGround
                            || Protected(world, pos + Vector3i.up, 4))
                        {
                            continue;
                        }

                        changes.Add(new BlockChangeInfo(pos, soil, true));
                        chunks.Add(chunk);
                        RestBurnt(world, chunk, cx + cz * 16);
                    }
                }
            }

            ToScorch.Clear();
            if (changes.Count == 0)
            {
                return;
            }

            GameManager.Instance.SetBlocksRPC(changes);
            scorched += changes.Count;
            dirty = true;

            var over = new List<Chunk>();
            var columns = new List<int>();
            foreach (var chunk in chunks)
            {
                columns.Clear();
                var black = 0;
                for (var i = 0; i < 256; i++)
                {
                    if (chunk.GetBiomeId(i % 16, i / 16) == burnt.m_Id)
                    {
                        black++;
                    }
                    else if (chunk.GetBiomeId(i % 16, i / 16) == forest.m_Id && Read(chunk, i % 16, i / 16)?.Ground == BurntGround)
                    {
                        columns.Add(i);
                    }
                }

                if (columns.Count == 0 || black + columns.Count <= BurntChunkColumns)
                {
                    continue;
                }

                foreach (var i in columns)
                {
                    chunk.SetBiomeId(i % 16, i / 16, burnt.m_Id);
                }

                over.Add(chunk);
                Tbm.Log.Out($"Forest: chunk at {chunk.X * 16}, {chunk.Z * 16} burned over; {columns.Count} columns are burnt forest now");
            }

            if (over.Count > 0)
            {
                MushroomCleanup.BiomesChanged(world, over);
            }
        }

        /// <summary>Starts a column's rest before it may recover, counted from now.</summary>
        private static void RestBurnt(World world, Chunk chunk, int column)
        {
            var key = Key(chunk.X, chunk.Z);
            if (!Patches.TryGetValue(key, out var patch))
            {
                Patches[key] = patch = new Patch { Step = Target(chunk, Days(world)) };
            }

            if (patch.Heal == null)
            {
                patch.Heal = new int[256];
            }

            patch.Far = false;
            patch.Heal[column] = -Math.Max(1, patch.Step);
        }
    }
}

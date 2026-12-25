using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Makes ground whose biome has changed look it (mushroom cleanup, forest fires and their recovery), and scorched forest ground look burnt. In a world with splat maps, undisturbed ground
    /// is not drawn from its block: the terrain shader paints it from a biome picture built from the world's biome map (one dot per 8x8 columns), and
    /// forest, burnt and destroyed ground draw the same once disturbed. So changed columns are painted into our own, finer copy of that picture and their
    /// top soil is marked whole. Which columns those are comes from comparing the chunk with the world's map, so nothing extra is saved.
    /// Recovering burnt ground that is forest ground again is left disturbed, so it draws green.
    /// </summary>
    public static class MushroomGround
    {
        /// <summary>Columns per dot of our picture, each way.</summary>
        private const int Dot = 4;

        private const int ChunksPerFrame = 2;

        private static ChunkProviderGenerateWorldFromRaw provider;
        private static Texture2D mask1, mask2;
        private static Vector3i min;
        private static int width;
        private static bool dirty;
        private static float nextApply;
        private static List<Chunk> queue;
        private static int queueAt;
        private static readonly Dictionary<Vector2i, byte> painted = new Dictionary<Vector2i, byte>();

        public static void Clear()
        {
            provider = null;
            mask1 = mask2 = null; // the game destroys whatever its provider holds
            queue = null;
            dirty = false;
            painted.Clear();
        }

        public static void Tick()
        {
            var world = GameManager.Instance.World;
            if (world == null || GameManager.IsDedicatedServer || !(world.ChunkCache?.ChunkProvider is ChunkProviderGenerateWorldFromRaw current))
            {
                return;
            }

            if (current != provider)
            {
                Clear();
                provider = current;
            }

            if (queue == null || queueAt >= queue.Count)
            {
                queue = world.ChunkCache.GetChunkArrayCopySync();
                queueAt = 0;
            }

            for (var i = 0; i < ChunksPerFrame && queueAt < queue.Count; i++)
            {
                Refresh(world, queue[queueAt++]);
            }

            if (dirty && Time.time >= nextApply)
            {
                dirty = false;
                nextApply = Time.time + 0.5f;
                mask1.Apply(false, false);
                mask2.Apply(false, false);
            }
        }

        /// <summary>Paints any changed columns of a chunk and gives them whole top soil again.</summary>
        public static void Refresh(World world, Chunk chunk)
        {
            var biomes = provider?.GetBiomeProvider();
            var forest = world.Biomes.GetBiome("pine_forest");
            var burnt = world.Biomes.GetBiome("burnt_forest");
            if (chunk == null || biomes == null || forest == null || burnt == null)
            {
                return;
            }

            byte[] soil = null;
            for (var x = 0; x < 16; x++)
            {
                for (var z = 0; z < 16; z++)
                {
                    var here = chunk.GetBiomeId(x, z);
                    if (here != forest.m_Id && here != burnt.m_Id)
                    {
                        continue;
                    }

                    var wx = chunk.X * 16 + x;
                    var wz = chunk.Z * 16 + z;
                    var map = biomes.GetBiomeAt(wx, wz);
                    if (map == null)
                    {
                        continue;
                    }

                    var column = new Vector2i(wx, wz);
                    var was = painted.ContainsKey(column);
                    // Scorched soil looks burnt while its biome is still forest.
                    var scorch = here == forest.m_Id && chunk.GetBlock(x, chunk.GetTerrainHeight(x, z), z).Block.GetBlockName() == "terrBurntForestGround";
                    var shown = scorch ? burnt.m_Id : here;
                    if (shown == forest.m_Id && map.m_Id == shown && !was)
                    {
                        continue;
                    }

                    var ground = scorch ? "terrBurntForestGround" : TopGround(chunk, x, z);
                    var whole = ground == (shown == burnt.m_Id ? "terrBurntForestGround" : "terrForestGround");
                    var index = x + z * 16;
                    if (whole && !chunk.IsTopSoil(x, z))
                    {
                        if (soil == null)
                        {
                            soil = (byte[])chunk.GetTopSoil().Clone();
                        }

                        soil[index / 8] &= (byte)~(1 << (index % 8));
                    }

                    // Paint where the picture should differ from the world's map, and take the paint off again where it should not.
                    var want = map.m_Id != shown && (shown == forest.m_Id || whole);
                    if (want && (!was || painted[column] != shown))
                    {
                        painted[column] = shown;
                        Paint(biomes, wx, wz);
                        if (painted.Count % 64 == 1)
                        {
                            Tbm.Log.Out($"ground: repainted column at {wx}, {wz} ({painted.Count} painted so far)");
                        }
                    }
                    else if (!want && was)
                    {
                        painted.Remove(column);
                        Paint(biomes, wx, wz);
                    }
                }
            }

            if (soil != null)
            {
                chunk.SetTopSoil(soil);
                chunk.NeedsRegeneration = true;
            }
        }

        private static string TopGround(Chunk chunk, int x, int z)
        {
            int top = chunk.GetHeight(x, z);
            for (var y = top; y >= top - 4 && y > 0; y--)
            {
                var block = chunk.GetBlock(x, y, z).Block;
                if (block.shape.IsTerrain())
                {
                    return block.GetBlockName();
                }
            }

            return null;
        }

        private static void Paint(IBiomeProvider biomes, int wx, int wz)
        {
            if (mask1 == null)
            {
                Build(biomes);
            }

            var tx = (wx - min.x) / Dot;
            var tz = (wz - min.z) / Dot;
            var was = biomes.GetBiomeAt(min.x + tx * Dot, min.z + tz * Dot);
            Colours(was == null ? 0 : was.m_Id, out var baseFirst, out var baseSecond);

            // The dot is a blend of its columns: each shows its new biome if painted, otherwise what the map had.
            float r1 = 0, g1 = 0, b1 = 0, a1 = 0, r2 = 0;
            for (var x = 0; x < Dot; x++)
            {
                for (var z = 0; z < Dot; z++)
                {
                    var first = baseFirst;
                    var second = baseSecond;
                    if (painted.TryGetValue(new Vector2i(min.x + tx * Dot + x, min.z + tz * Dot + z), out var id))
                    {
                        Colours(id, out first, out second);
                    }

                    r1 += first.r;
                    g1 += first.g;
                    b1 += first.b;
                    a1 += first.a;
                    r2 += second.r;
                }
            }

            const float share = 1f / (Dot * Dot);
            mask1.SetPixel(tx, tz, new Color32((byte)(r1 * share), (byte)(g1 * share), (byte)(b1 * share), (byte)(a1 * share)));
            mask2.SetPixel(tx, tz, new Color32((byte)(r2 * share), 0, 0, 0));
            dirty = true;
        }

        /// <summary>The same channels the game gives each biome (<c>ChunkProviderGenerateWorldFromRaw</c>).</summary>
        private static void Colours(int biome, out Color32 first, out Color32 second)
        {
            first = new Color32(0, 0, 0, 0);
            second = new Color32(0, 0, 0, 0);
            switch (biome)
            {
                case 1: first.r = 255; break;
                case 3: first.g = 255; break;
                case 9: first.b = 255; break;
                case 8: first.a = 255; break;
                case 5: second.r = 255; break;
            }
        }

        private static void Build(IBiomeProvider biomes)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            provider.GetWorldExtent(out min, out var max);
            width = (max.x - min.x) / Dot;
            var height = (max.z - min.z) / Dot;
            var first = new Color32[width * height];
            var second = new Color32[width * height];
            for (var z = 0; z < height; z++)
            {
                for (var x = 0; x < width; x++)
                {
                    Colours(biomes.GetBiomeAt(min.x + x * Dot, min.z + z * Dot)?.m_Id ?? 0, out first[x + z * width], out second[x + z * width]);
                }
            }

            mask1 = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            mask2 = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            mask1.SetPixels32(first);
            mask2.SetPixels32(second);
            mask1.Apply(false, false);
            mask2.Apply(false, false);

            // New terrain meshes take the picture from the provider; the shared materials already in use are told here.
            provider.procBiomeMask1 = mask1;
            provider.procBiomeMask2 = mask2;
            var terrain = MeshDescription.meshes[5];
            foreach (var material in new[] { terrain.material, terrain.materialDistant })
            {
                material.SetTexture("_ProcTexBiomeMask", mask1);
                material.SetTexture("_ProcTexBiomeMask2", mask2);
            }

            Tbm.Log.Out($"ground: built a {width}x{height} biome picture for changed ground in {clock.ElapsedMilliseconds} ms");
        }
    }
}

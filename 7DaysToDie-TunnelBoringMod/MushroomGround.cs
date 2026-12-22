using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Makes cleaned ground look clean. In a world with splat maps, undisturbed ground is not drawn from its block: the terrain shader paints it from
    /// a biome picture built from the world's biome map (one dot per 8x8 columns), and forest ground and destroyed grass draw the same once disturbed.
    /// So cleaned columns are painted into our own, finer copy of that picture and their top soil is marked whole. A column counts as cleaned when its
    /// chunk says pine forest but the world's biome map says wasteland, so nothing extra is saved; it is found again as chunks load.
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
        private static readonly HashSet<Vector2i> cleaned = new HashSet<Vector2i>();

        public static void Clear()
        {
            provider = null;
            mask1 = mask2 = null; // the game destroys whatever its provider holds
            queue = null;
            dirty = false;
            cleaned.Clear();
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

        /// <summary>Paints any cleaned columns of a chunk and gives them whole top soil again.</summary>
        public static void Refresh(World world, Chunk chunk)
        {
            var biomes = provider?.GetBiomeProvider();
            var wasteland = world.Biomes.GetBiome("wasteland");
            var forest = world.Biomes.GetBiome("pine_forest");
            if (chunk == null || biomes == null || wasteland == null || forest == null)
            {
                return;
            }

            byte[] soil = null;
            for (var x = 0; x < 16; x++)
            {
                for (var z = 0; z < 16; z++)
                {
                    if (chunk.GetBiomeId(x, z) != forest.m_Id)
                    {
                        continue;
                    }

                    var wx = chunk.X * 16 + x;
                    var wz = chunk.Z * 16 + z;
                    if (biomes.GetBiomeAt(wx, wz)?.m_Id != wasteland.m_Id)
                    {
                        continue;
                    }

                    var index = x + z * 16;
                    if (!chunk.IsTopSoil(x, z) && OnForestGround(chunk, x, z))
                    {
                        if (soil == null)
                        {
                            soil = (byte[])chunk.GetTopSoil().Clone();
                        }

                        soil[index / 8] &= (byte)~(1 << (index % 8));
                    }

                    if (cleaned.Add(new Vector2i(wx, wz)))
                    {
                        Paint(biomes, wx, wz);
                        if (cleaned.Count % 9 == 1)
                        {
                            Tbm.Log.Out($"ground: cleaned column at {wx}, {wz} ({cleaned.Count} painted so far)");
                        }
                    }
                }
            }

            if (soil != null)
            {
                chunk.SetTopSoil(soil);
                chunk.NeedsRegeneration = true;
            }
        }

        private static bool OnForestGround(Chunk chunk, int x, int z)
        {
            int top = chunk.GetHeight(x, z);
            for (var y = top; y >= top - 4 && y > 0; y--)
            {
                var block = chunk.GetBlock(x, y, z).Block;
                if (block.shape.IsTerrain())
                {
                    return block.GetBlockName() == "terrForestGround";
                }
            }

            return false;
        }

        private static void Paint(IBiomeProvider biomes, int wx, int wz)
        {
            if (mask1 == null)
            {
                Build(biomes);
            }

            var tx = (wx - min.x) / Dot;
            var tz = (wz - min.z) / Dot;
            var count = 0;
            for (var x = 0; x < Dot; x++)
            {
                for (var z = 0; z < Dot; z++)
                {
                    if (cleaned.Contains(new Vector2i(min.x + tx * Dot + x, min.z + tz * Dot + z)))
                    {
                        count++;
                    }
                }
            }

            // The dot is a blend: the wasteland it was, and pine forest for the share of it that has been cleaned.
            var share = count / (float)(Dot * Dot);
            Colours(biomes.GetBiomeAt(min.x + tx * Dot, min.z + tz * Dot), out var a, out var b);
            var forest = new Color32(0, 255, 0, 0);
            var none = new Color32(0, 0, 0, 0);
            mask1.SetPixel(tx, tz, Color32.Lerp(a, forest, share));
            mask2.SetPixel(tx, tz, Color32.Lerp(b, none, share));
            dirty = true;
        }

        /// <summary>The same channels the game gives each biome (<c>ChunkProviderGenerateWorldFromRaw</c>).</summary>
        private static void Colours(BiomeDefinition biome, out Color32 first, out Color32 second)
        {
            first = new Color32(0, 0, 0, 0);
            second = new Color32(0, 0, 0, 0);
            switch (biome == null ? 0 : biome.m_Id)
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
                    Colours(biomes.GetBiomeAt(min.x + x * Dot, min.z + z * Dot), out first[x + z * width], out second[x + z * width]);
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

            Tbm.Log.Out($"ground: built a {width}x{height} biome picture for cleaned ground in {clock.ElapsedMilliseconds} ms");
        }
    }
}

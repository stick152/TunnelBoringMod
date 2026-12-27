using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TunnelBoringMod
{
    /// <summary>
    /// Roads seen from far away. The game colours its ground, near and far, from the world's road map (splat3: red asphalt, green gravel, blue
    /// concrete), which never learns about paving laid in play. We write our recorded paving into the copy the game holds on the graphics card;
    /// the world's files are not touched. That copy cannot be read back by the processor, so all writing and putting back is texture copies.
    /// </summary>
    public static class FarPaint
    {
        private const int ChunksPerFrame = 40;

        private static readonly Queue<long> Waiting = new Queue<long>();
        private static readonly HashSet<long> InQueue = new HashSet<long>();
        private static readonly Dictionary<long, Texture2D> Under = new Dictionary<long, Texture2D>(); // what each painted chunk looked like before
        private static Texture2D[] solids;
        private static bool refused;

        public static void Queue(long chunkKey)
        {
            if (InQueue.Add(chunkKey))
            {
                Waiting.Enqueue(chunkKey);
            }
        }

        public static void Tick(Func<long, byte[]> paintFor)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            // the map is still being made until there is a player to see it
            if (Waiting.Count == 0 || world == null || world.GetPrimaryPlayer() == null)
            {
                return;
            }

            if (!(world.ChunkCache.ChunkProvider is ChunkProviderGenerateWorldFromRaw provider) || provider.splats[0] == null)
            {
                return;
            }

            var map = provider.splats[0];
            var size = provider.GetWorldSize().x;
            var metres = size / map.width; // 2 at the usual texture quality, 1 at full
            if (map.format != TextureFormat.ARGB4444 || metres < 1 || metres > FarTerrainMath.Step || (SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.Basic) == 0)
            {
                if (!refused)
                {
                    Tbm.Log.Out($"Far terrain: cannot paint this road map ({map.format}, {map.width} px for {size} m).");
                    refused = true;
                }

                return;
            }

            for (var i = 0; i < ChunksPerFrame && Waiting.Count > 0; i++)
            {
                var key = Waiting.Dequeue();
                InQueue.Remove(key);
                Paint(map, size, metres, key, paintFor(key));
            }
        }

        private static void Paint(Texture2D map, int size, int metres, long key, byte[] paint)
        {
            var pixels = 16 / metres;
            var left = (WorldChunkCache.extractX(key) * 16 + size / 2) / metres;
            var bottom = (WorldChunkCache.extractZ(key) * 16 + size / 2) / metres;
            if (left < 0 || bottom < 0 || left + pixels > map.width || bottom + pixels > map.height)
            {
                return;
            }

            var painted = Under.TryGetValue(key, out var before);
            if (painted)
            {
                Graphics.CopyTexture(before, 0, 0, 0, 0, pixels, pixels, map, 0, 0, left, bottom);
            }

            if (!FarTerrainMath.AnyPaint(paint))
            {
                return;
            }

            if (!painted)
            {
                before = new Texture2D(pixels, pixels, TextureFormat.ARGB4444, mipChain: false);
                before.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                Graphics.CopyTexture(map, 0, 0, left, bottom, pixels, pixels, before, 0, 0, 0, 0);
                Under[key] = before;
            }

            if (solids == null)
            {
                solids = new[] { Solid(new Color32(255, 0, 0, 0)), Solid(new Color32(0, 255, 0, 0)), Solid(new Color32(0, 0, 255, 0)) };
            }

            var perSample = FarTerrainMath.Step / metres;
            for (var z = 0; z < pixels; z++)
            {
                for (var x = 0; x < pixels; x++)
                {
                    var kind = paint[z / perSample * FarTerrainMath.PerChunk + x / perSample];
                    if (kind >= FarTerrainMath.Asphalt && kind <= FarTerrainMath.Concrete)
                    {
                        Graphics.CopyTexture(solids[kind - 1], 0, 0, 0, 0, 1, 1, map, 0, 0, left + x, bottom + z);
                    }
                }
            }
        }

        private static Texture2D Solid(Color32 colour)
        {
            var texture = new Texture2D(1, 1, TextureFormat.ARGB4444, mipChain: false);
            texture.SetPixels32(new[] { colour });
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return texture;
        }

        /// <summary>The world is going: its road map goes with it.</summary>
        public static void Forget()
        {
            Waiting.Clear();
            InQueue.Clear();
            refused = false;
            foreach (var texture in Under.Values)
            {
                Object.Destroy(texture);
            }

            Under.Clear();
        }
    }
}

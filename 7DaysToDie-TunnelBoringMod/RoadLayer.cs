using System;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The roads and trails the world generator made, read from the world's own road picture (splat3_half.png: red is a highway, green a country road or trail, one pixel for two blocks).
    /// Loaded once per world, kept as a flag per pixel. The pixel rows run the same way as the world's z (checked: 92 % of the world's prefabs lie within 16 blocks of a marked pixel
    /// this way round, 34 % the other way, 25 % for random places).
    /// </summary>
    internal static class RoadLayer
    {
        private static string loadedFor;
        private static byte[] mask;
        private static int side;
        private static int worldSize;

        public static bool Ready { get { return mask != null; } }

        /// <summary>Reads the picture for the world being played (a second or so, the first time); false when the world has none.</summary>
        public static bool Load()
        {
            try
            {
                var world = GameManager.Instance != null ? GameManager.Instance.World : null;
                if (world == null)
                {
                    return false;
                }

                var name = GamePrefs.GetString(EnumGamePrefs.GameWorld);
                if (name == loadedFor)
                {
                    return mask != null;
                }

                loadedFor = name;
                mask = null;
                var location = PathAbstractions.WorldsSearchPaths.GetLocation(name);
                var path = location.FullPath + "/splat3_half.png";
                if (!System.IO.File.Exists(path))
                {
                    Tbm.Log.Out("Road layer: " + path + " not found; existing roads are not used.");
                    return false;
                }

                var tex = TextureUtils.LoadTexture(path);
                if (tex == null)
                {
                    return false;
                }

                var pixels = tex.GetPixels32();
                side = tex.width;
                UnityEngine.Object.Destroy(tex);
                var size = world.ChunkCache != null && world.ChunkCache.ChunkProvider != null ? world.ChunkCache.ChunkProvider.GetWorldSize().x : side * 2;
                worldSize = size > 0 ? size : side * 2;
                var m = new byte[pixels.Length];
                var roads = 0;
                for (var i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].r > 127 || pixels[i].g > 127)
                    {
                        m[i] = 1;
                        roads++;
                    }
                }

                mask = m;
                Tbm.Log.Out("Road layer: " + side + " x " + side + " pixels for a world of " + worldSize + " blocks, " + roads + " marked as road or trail.");
                return true;
            }
            catch (Exception e)
            {
                Tbm.Log.Out("Road layer: could not be read (" + e.Message + "); existing roads are not used.");
                mask = null;
                return false;
            }
        }

        /// <summary>True when there is a road or trail at this column or within about 4 blocks of it.</summary>
        public static bool IsRoad(int x, int z)
        {
            if (mask == null)
            {
                return false;
            }

            return Marked(x, z) || Marked(x + 4, z) || Marked(x - 4, z) || Marked(x, z + 4) || Marked(x, z - 4);
        }

        private static bool Marked(int x, int z)
        {
            var scale = worldSize / (double)side;
            var px = (int)Math.Floor((x + worldSize / 2.0) / scale);
            var pz = (int)Math.Floor((z + worldSize / 2.0) / scale);
            return px >= 0 && pz >= 0 && px < side && pz < side && mask[pz * side + px] != 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Earthworks seen from far away (experiment). Past the loaded chunks the game draws a heightmap made from the world's files, which never learns
    /// about digging or filling. We read the ground of the chunks on screen, and where it no longer matches we write the new heights into that
    /// heightmap; the game draws them when the chunk unloads. Paving (asphalt, gravel, concrete) is painted into the world's road map by FarPaint. Kept per save in our own file, on each computer that draws (a joined player records
    /// what it has seen; a dedicated server draws nothing).
    /// </summary>
    public static class FarTerrain
    {
        private sealed class Chunked
        {
            public float[] Original; // the world's own heights, to put back
            public float[] Now;
            public byte[] Paint;
        }

        private const string FileName = "TunnelBoringMod.farterrain.txt";
        private const int ChunksPerFrame = 3;
        private const float SaveEverySeconds = 30f;

        private static readonly Dictionary<long, Chunked> Records = new Dictionary<long, Chunked>();
        private static readonly Queue<long> ToRead = new Queue<long>();
        private static TileArea<float[,]> heights;
        private static string file;
        private static bool dirty;
        private static float nextSave;

        public static bool On = true;
        private static bool paintOn = true;

        /// <summary>One point in numbers: what the world's files say, what we put in the heightmap and what the drawn far mesh holds there.</summary>
        private static string Probe(List<string> args)
        {
            if (heights == null || args.Count < 4 || !int.TryParse(args[2], out var x) || !int.TryParse(args[3], out var z))
            {
                return "Usage: tbm farterrain probe <x> <z>";
            }

            int tx = FarTerrainMath.Tile(x), tz = FarTerrainMath.Tile(z), ix = FarTerrainMath.Index(x), iz = FarTerrainMath.Index(z);
            var tile = Tile(tx, tz);
            if (tile == null)
            {
                return "Outside the world.";
            }

            var text = $"{x},{z}: held {tile[iz, ix] * FarTerrainMath.Height:0.00}";
            var chunkX = World.toChunkXZ(x);
            var chunkZ = World.toChunkXZ(z);
            if (Records.TryGetValue(WorldChunkCache.MakeChunkKey(chunkX, chunkZ), out var record))
            {
                var i = ((z - chunkZ * 16) / FarTerrainMath.Step) * FarTerrainMath.PerChunk + (x - chunkX * 16) / FarTerrainMath.Step;
                text += $", world's own {record.Original[i] * FarTerrainMath.Height:0.00}";
            }
            else
            {
                text += ", chunk unchanged";
            }

            if (record != null)
            {
                var cell = ((z - chunkZ * 16) / FarTerrainMath.Step) * FarTerrainMath.PerChunk + (x - chunkX * 16) / FarTerrainMath.Step;
                text += $", paving {record.Paint[cell]}";
            }

            var name = "Terrain " + tx + "/" + tz;
            foreach (var drawn in Terrain.activeTerrains)
            {
                if (drawn.name == name)
                {
                    return text + $", drawn {drawn.terrainData.GetHeight(ix, iz):0.00}";
                }
            }

            return text + ", tile not drawn";
        }

        public static string Command(List<string> args)
        {
            var what = args.Count > 1 ? args[1].ToLowerInvariant() : "status";
            switch (what)
            {
                case "probe":
                    return Probe(args);
                case "paint":
                    paintOn = args.Count < 3 || args[2].ToLowerInvariant() != "off";
                    foreach (var pair in Records)
                    {
                        FarPaint.Queue(pair.Key);
                    }

                    return paintOn ? "Far terrain: painting recorded roads." : "Far terrain: paint off until you turn it on or rejoin.";
                case "on":
                    On = true;
                    return "Far terrain: recording the ground you see.";
                case "off":
                    On = false;
                    return "Far terrain: not recording. What is recorded still shows.";
                case "clear":
                    var count = Records.Count;
                    foreach (var pair in Records)
                    {
                        Write(WorldChunkCache.extractX(pair.Key), WorldChunkCache.extractZ(pair.Key), pair.Value.Original);
                        FarPaint.Queue(pair.Key);
                    }

                    Records.Clear();
                    dirty = true;
                    Save();
                    On = false;
                    return $"Far terrain: {count} chunks forgotten and recording off. Rejoin the world to redraw.";
                case "status":
                    return heights == null
                        ? "Far terrain: not available (no far terrain is drawn here)."
                        : $"Far terrain: recording {(On ? "on" : "off")}, {Records.Count} changed chunks kept, {Records.Values.Count(r => FarTerrainMath.AnyPaint(r.Paint))} of them paved{(paintOn ? "" : " (paint off)")}.";
                default:
                    return "Usage: tbm farterrain [on|off|status|clear|probe x z|paint on|paint off]";
            }
        }

        public static void Tick()
        {
            if (heights == null)
            {
                return;
            }

            if (dirty && Time.realtimeSinceStartup > nextSave)
            {
                Save();
            }

            FarPaint.Tick(PaintFor);

            var cluster = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.ChunkCache : null;
            if (!On || cluster == null)
            {
                return;
            }

            if (ToRead.Count == 0)
            {
                lock (cluster.DisplayedChunkGameObjects)
                {
                    foreach (var key in cluster.DisplayedChunkGameObjects.Dict.Keys)
                    {
                        ToRead.Enqueue(key);
                    }
                }
            }

            for (var i = 0; i < ChunksPerFrame && ToRead.Count > 0; i++)
            {
                var chunk = cluster.GetChunkSync(ToRead.Dequeue());
                if (chunk != null)
                {
                    Read(chunk);
                }
            }
        }

        /// <summary>Compare one loaded chunk's ground with the world's and keep the difference.</summary>
        private static void Read(Chunk chunk)
        {
            var key = WorldChunkCache.MakeChunkKey(chunk.X, chunk.Z);
            Records.TryGetValue(key, out var record);
            var original = record != null ? record.Original : Current(chunk.X, chunk.Z);
            if (original == null)
            {
                return;
            }

            var provider = GameManager.Instance.World.ChunkCache.ChunkProvider as ChunkProviderGenerateWorldFromRaw;
            var measured = new float[FarTerrainMath.Samples];
            var paint = new byte[FarTerrainMath.Samples];
            var changed = false;
            var moved = false;
            for (var z = 0; z < FarTerrainMath.PerChunk; z++)
            {
                for (var x = 0; x < FarTerrainMath.PerChunk; x++)
                {
                    var i = z * FarTerrainMath.PerChunk + x;
                    int cx = x * FarTerrainMath.Step, cz = z * FarTerrainMath.Step;
                    measured[i] = Measure(chunk, cx, cz, original[i]);
                    paint[i] = FarTerrainMath.CellPaint(Paving(chunk, provider, cx, cz), Paving(chunk, provider, cx + 1, cz),
                        Paving(chunk, provider, cx, cz + 1), Paving(chunk, provider, cx + 1, cz + 1));
                    changed |= FarTerrainMath.Differs(measured[i], original[i], FarTerrainMath.ChangeMetres);
                    moved |= record != null && (FarTerrainMath.Differs(measured[i], record.Now[i], 0.1f) || paint[i] != record.Paint[i]);
                }
            }

            var keep = changed || FarTerrainMath.AnyPaint(paint);
            if (keep && (record == null || moved))
            {
                Records[key] = new Chunked { Original = original, Now = measured, Paint = paint };
                Write(chunk.X, chunk.Z, measured);
                FarPaint.Queue(key);
                dirty = true;
            }
            else if (!keep && record != null)
            {
                Records.Remove(key);
                Write(chunk.X, chunk.Z, original);
                FarPaint.Queue(key);
                dirty = true;
            }
        }

        private static byte[] PaintFor(long key) => paintOn && Records.TryGetValue(key, out var record) ? record.Paint : null;

        /// <summary>The y of a column's topmost terrain block, or -1.</summary>
        private static int TopTerrain(Chunk chunk, int x, int z, out BlockValue block)
        {
            for (var y = Math.Min((int)chunk.GetHeight(x, z), 254); y >= 0; y--)
            {
                block = chunk.GetBlockNoDamage(x, y, z);
                if (!block.isair && block.Block.shape.IsTerrain())
                {
                    return y;
                }
            }

            block = BlockValue.Air;
            return -1;
        }

        /// <summary>How a column is paved, leaving out the world's own roads: its road map has those already.</summary>
        private static byte Paving(Chunk chunk, ChunkProviderGenerateWorldFromRaw provider, int x, int z)
        {
            if (TopTerrain(chunk, x, z, out var block) < 0)
            {
                return FarTerrainMath.Unpaved;
            }

            var paint = FarTerrainMath.PaintOf(block.Block.GetSideTextureId(block, BlockFace.Top, 0));
            if (paint == FarTerrainMath.Unpaved || provider == null)
            {
                return paint;
            }

            var generated = provider.GetPOIBlockIdOverride(chunk.X * 16 + x, chunk.Z * 16 + z);
            return generated == block.type ? FarTerrainMath.Unpaved : paint;
        }

        private static float Measure(Chunk chunk, int x, int z, float original)
        {
            var y = TopTerrain(chunk, x, z, out _);
            if (y < 0)
            {
                return original;
            }

            var value = FarTerrainMath.ToValue(FarTerrainMath.SurfaceY(y, chunk.GetDensity(x, y, z), chunk.GetDensity(x, y + 1, z)));
            return FarTerrainMath.BuiltOver(value, original, chunk.GetHeight(x, z)) ? original : value;
        }

        /// <summary>The heights the far terrain holds for a chunk, or null outside the world.</summary>
        private static float[] Current(int chunkX, int chunkZ)
        {
            var values = new float[FarTerrainMath.Samples];
            for (var z = 0; z < FarTerrainMath.PerChunk; z++)
            {
                for (var x = 0; x < FarTerrainMath.PerChunk; x++)
                {
                    var wx = chunkX * 16 + x * FarTerrainMath.Step;
                    var wz = chunkZ * 16 + z * FarTerrainMath.Step;
                    var tile = Tile(FarTerrainMath.Tile(wx), FarTerrainMath.Tile(wz));
                    if (tile == null)
                    {
                        return null;
                    }

                    values[z * FarTerrainMath.PerChunk + x] = tile[FarTerrainMath.Index(wz), FarTerrainMath.Index(wx)];
                }
            }

            return values;
        }

        private static void Write(int chunkX, int chunkZ, float[] values)
        {
            for (var z = 0; z < FarTerrainMath.PerChunk; z++)
            {
                for (var x = 0; x < FarTerrainMath.PerChunk; x++)
                {
                    var wx = chunkX * 16 + x * FarTerrainMath.Step;
                    var wz = chunkZ * 16 + z * FarTerrainMath.Step;
                    int tx = FarTerrainMath.Tile(wx), tz = FarTerrainMath.Tile(wz), ix = FarTerrainMath.Index(wx), iz = FarTerrainMath.Index(wz);
                    var value = values[z * FarTerrainMath.PerChunk + x];
                    Put(tx, tz, ix, iz, value);
                    // a sample on a tile's edge is also the last one of the tile before it
                    if (ix == 0)
                    {
                        Put(tx - 1, tz, FarTerrainMath.LastIndex, iz, value);
                    }

                    if (iz == 0)
                    {
                        Put(tx, tz - 1, ix, FarTerrainMath.LastIndex, value);
                    }

                    if (ix == 0 && iz == 0)
                    {
                        Put(tx - 1, tz - 1, FarTerrainMath.LastIndex, FarTerrainMath.LastIndex, value);
                    }
                }
            }
        }

        private static void Put(int tileX, int tileZ, int ix, int iz, float value)
        {
            var tile = Tile(tileX, tileZ);
            if (tile != null)
            {
                tile[iz, ix] = value;
            }
        }

        private static float[,] Tile(int tileX, int tileZ)
        {
            var config = heights.config;
            if (tileX < config.tileStart.x || tileX > config.tileEnd.x || tileZ < config.tileStart.y || tileZ > config.tileEnd.y)
            {
                return null;
            }

            return heights[tileX, tileZ];
        }

        /// <summary>The game has just built its far heightmap and no tile of it is drawn yet: put our recorded ground into it.</summary>
        private static void OnTerrainLoaded(UnityDistantTerrain loaded)
        {
            Forget();
            heights = AccessTools.Field(typeof(UnityDistantTerrain), "terrainHeights").GetValue(loaded) as TileArea<float[,]>;
            if (heights == null)
            {
                Tbm.Log.Out("Far terrain: the heightmap is not held in memory on this platform; earthworks will not show far away.");
                return;
            }

            var joined = !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer;
            var dir = joined ? GameIO.GetSaveGameLocalDir() : GameIO.GetSaveGameDir();
            file = Path.Combine(dir, FileName);
            if (!File.Exists(file))
            {
                return;
            }

            foreach (var line in File.ReadAllLines(file))
            {
                if (!FarTerrainMath.TryParse(line, out var chunkX, out var chunkZ, out var values, out var paint))
                {
                    continue;
                }

                var original = Current(chunkX, chunkZ);
                if (original == null)
                {
                    continue;
                }

                var key = WorldChunkCache.MakeChunkKey(chunkX, chunkZ);
                Records[key] = new Chunked { Original = original, Now = values, Paint = paint };
                Write(chunkX, chunkZ, values);
                FarPaint.Queue(key);
            }

            Tbm.Log.Out($"Far terrain: {Records.Count} changed chunks put back.");
        }

        private static void Save()
        {
            nextSave = Time.realtimeSinceStartup + SaveEverySeconds;
            if (!dirty || file == null)
            {
                return;
            }

            try
            {
                var lines = new List<string>(Records.Count);
                foreach (var pair in Records)
                {
                    lines.Add(FarTerrainMath.Line(WorldChunkCache.extractX(pair.Key), WorldChunkCache.extractZ(pair.Key), pair.Value.Now, pair.Value.Paint));
                }

                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(file, lines);
                dirty = false;
            }
            catch (Exception e)
            {
                Tbm.Log.Out($"Far terrain: could not save: {e.Message}");
            }
        }

        public static void WorldGone()
        {
            Save();
            Forget();
        }

        private static void Forget()
        {
            Records.Clear();
            ToRead.Clear();
            FarPaint.Forget();
            paintOn = true;
            heights = null;
            file = null;
            dirty = false;
        }

        [HarmonyPatch(typeof(UnityDistantTerrainTest), nameof(UnityDistantTerrainTest.LoadTerrain))]
        private static class LoadTerrainPatch
        {
            private static void Postfix(UnityDistantTerrainTest __instance)
            {
                try
                {
                    OnTerrainLoaded(__instance.unityTerrain);
                }
                catch (Exception e)
                {
                    Tbm.Log.Out($"Far terrain: off for this world: {e}");
                    Forget();
                }
            }
        }
    }
}

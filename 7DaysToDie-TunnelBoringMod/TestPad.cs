using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A developer test bed for the site machines ("tbm testpad ..."): a square of the spot's own ground cut and filled dead level, with every tree, plant and prop on it removed.
    /// "redo" levels the last pad again once it has been dug up; "undo" puts the ground back as it was before the first pad.
    /// </summary>
    internal static class TestPad
    {
        private const int Journal = 950000000; // shares the undo journal's files, in a range of its own
        private const int DefaultSize = 64, MinSize = 16, MaxSize = 128;
        private const int Ahead = 4;  // the near edge starts this far ahead, so nobody stands in the ground being moved
        private const int MaxCut = 8; // the deepest cut or fill a column may need

        private static string PathFor()
        {
            return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.testpad.txt");
        }

        public static string Command(List<string> p)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world?.GetPrimaryPlayer();
            if (player == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "tbm testpad works in single-player, in the world.";
            }

            var verb = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (verb == "undo")
            {
                return Undo(world);
            }

            if (verb == "redo")
            {
                return Redo(world, player);
            }

            var size = DefaultSize;
            if (verb.Length > 0 && (!int.TryParse(verb, out size) || size < MinSize || size > MaxSize))
            {
                return "tbm testpad [size " + MinSize + "-" + MaxSize + "] | redo | undo";
            }

            // the square lies ahead of the player, squared to the block grid
            var quarter = ((int)Math.Round(player.rotation.y / 90f) % 4 + 4) % 4;
            int fx = quarter == 1 ? 1 : quarter == 3 ? -1 : 0;
            int fz = quarter == 0 ? 1 : quarter == 2 ? -1 : 0;
            var px = Mathf.FloorToInt(player.position.x);
            var pz = Mathf.FloorToInt(player.position.z);
            var midX = px + fx * (Ahead + size / 2);
            var midZ = pz + fz * (Ahead + size / 2);
            return Build(world, player, midX - size / 2, midZ - size / 2, size, null);
        }

        private static string Redo(World world, EntityPlayer player)
        {
            try
            {
                var f = File.ReadAllText(PathFor()).Split(' ');
                return Build(world, player, int.Parse(f[0], CultureInfo.InvariantCulture), int.Parse(f[1], CultureInfo.InvariantCulture),
                    int.Parse(f[2], CultureInfo.InvariantCulture), int.Parse(f[3], CultureInfo.InvariantCulture));
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is IndexOutOfRangeException)
            {
                return "No test pad on record to level again.";
            }
        }

        private static string Build(World world, EntityPlayer player, int x0, int z0, int size, int? wanted)
        {
            var surfaces = new int[size, size];
            var tops = new int[size, size];
            var heights = new List<int>(size * size);
            var grounds = new Dictionary<int, int>(); // how often each ground block is on top
            int unloaded = 0, wet = 0, guarded = 0;
            var owner = GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(player.entityId);
            for (var i = 0; i < size; i++)
            {
                for (var j = 0; j < size; j++)
                {
                    int x = x0 + i, z = z0 + j;
                    var s = Runway.SurfaceOf(world, x, z, out var top);
                    if (s < 0)
                    {
                        unloaded++;
                        continue;
                    }

                    surfaces[i, j] = s;
                    tops[i, j] = top;
                    heights.Add(s);
                    var ground = world.GetBlock(new Vector3i(x, s, z));
                    grounds.TryGetValue(ground.type, out var n);
                    grounds[ground.type] = n + 1;
                    if (world.IsWater(new Vector3i(x, s, z)) || world.IsWater(new Vector3i(x, s + 1, z)))
                    {
                        wet++;
                    }

                    var probe = new Vector3i(x, s + 1, z);
                    if (world.IsWithinTraderArea(probe) || (owner != null && !world.CanPlaceBlockAt(probe, owner)))
                    {
                        guarded++;
                    }
                }
            }

            if (unloaded > 0)
            {
                return "Part of the pad (" + unloaded + " columns) is not loaded: stand nearer.";
            }

            if (wet > 0 || guarded > 0)
            {
                return "The pad would take in " + wet + " columns of water and " + guarded + " in a trader area or land claim: pick another spot.";
            }

            var area = new Bounds(new Vector3(x0 + size / 2f, 128f, z0 + size / 2f), new Vector3(size, 256f, size));
            foreach (var e in world.Entities.list)
            {
                if (e is EntityVehicle && area.Contains(e.position))
                {
                    return "A vehicle stands on the pad's ground: drive it off first.";
                }
            }

            heights.Sort();
            var level = wanted ?? heights[heights.Count / 2]; // the middle height: the least earth to move
            var most = Math.Max(level - heights[0], heights[heights.Count - 1] - level);
            if (wanted == null && most > MaxCut)
            {
                return "Too uneven here: a column needs " + most + " blocks of cutting or filling (at most " + MaxCut + "). Pick a flatter spot or a smaller pad.";
            }

            var common = 0;
            var best = 0;
            foreach (var kv in grounds)
            {
                if (kv.Value > best)
                {
                    best = kv.Value;
                    common = kv.Key;
                }
            }

            var surface = new BlockValue((uint)common);
            var dirt = Block.GetBlockValue("terrDirt");
            var changes = new List<BlockChangeInfo>();
            int cut = 0, filled = 0, cleared = 0;
            for (var i = 0; i < size; i++)
            {
                for (var j = 0; j < size; j++)
                {
                    int x = x0 + i, z = z0 + j, s = surfaces[i, j];
                    for (var y = s; y < level; y++)
                    {
                        changes.Add(new BlockChangeInfo(new Vector3i(x, y, z), dirt, MarchingCubes.DensityTerrain));
                        if (y > s)
                        {
                            filled++;
                        }
                    }

                    if (s < level)
                    {
                        filled++;
                    }

                    changes.Add(new BlockChangeInfo(new Vector3i(x, level, z), surface, MarchingCubes.DensityTerrain));
                    for (var y = level + 1; y <= Math.Max(tops[i, j], level + 1); y++)
                    {
                        var cell = new Vector3i(x, y, z);
                        var empty = world.GetBlock(cell).isair;
                        if (empty && y > level + 1)
                        {
                            continue;
                        }

                        changes.Add(new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir));
                        if (!empty)
                        {
                            if (y <= s)
                            {
                                cut++;
                            }
                            else
                            {
                                cleared++;
                            }
                        }
                    }
                }
            }

            UndoJournal.Record(world, Journal, changes);
            RoadBuild.Apply(changes, "test pad");
            UndoJournal.SaveDirty();
            try
            {
                File.WriteAllText(PathFor(), string.Join(" ", new[] { x0, z0, size, level }));
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not save the test pad's place: {e.Message}");
            }

            var ground0 = surface.Block.GetBlockName();
            Tbm.Log.Out($"Test pad: {size} x {size} from {x0} {z0}, level y {level}, ground {ground0}; {filled} filled, {cut} cut, {cleared} cleared");
            return "Test pad: " + size + " x " + size + " m of " + ground0 + ", level at y " + level + ". " + filled + " blocks filled, " + cut + " cut, " + cleared + " cleared. tbm testpad redo levels it again; undo puts the ground back.";
        }

        private static string Undo(World world)
        {
            var map = UndoJournal.Get(Journal);
            if (map.Count == 0)
            {
                return "No test pad to undo.";
            }

            foreach (var kv in map)
            {
                if (world.GetChunkFromWorldPos(kv.Key) == null)
                {
                    return "Part of the pad is not loaded: stand nearer and undo again.";
                }
            }

            var cells = new List<KeyValuePair<Vector3i, UndoJournal.Entry>>(map);
            cells.Sort((a, b) => a.Key.y.CompareTo(b.Key.y)); // the ground comes back first, then what stood on it
            var batch = new List<BlockChangeInfo>(cells.Count);
            foreach (var kv in cells)
            {
                var bv = new BlockValue(kv.Value.OldRaw);
                bv.damage = kv.Value.OldDamage;
                batch.Add(new BlockChangeInfo(kv.Key, bv, kv.Value.OldDensity));
            }

            RoadBuild.Apply(batch, "test pad undo", false);
            UndoJournal.Discard(Journal);
            File.Delete(PathFor());
            Tbm.Log.Out($"Test pad undone: {batch.Count} cells put back");
            return "Test pad undone: " + batch.Count + " cells put back as they were, digging included.";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Clears what a building fire leaves hanging in the air. The game does not bring down beds, baths, sinks and the like when what
    /// they stood on goes, so a while after blocks burn away, small clumps joined to neither ground nor building burn with them.
    /// </summary>
    internal static class FireLoose
    {
        private const int Beside = 3;       // columns this far round a burnt block are looked at
        private const int Above = 20;       // and this high over the lowest one

        private static readonly Dictionary<(int X, int Z), int> Columns = new Dictionary<(int, int), int>();   // lowest burnt y
        private static float first, last;

        /// <summary>A block here has burnt away.</summary>
        public static void Note(Vector3i pos)
        {
            if (Columns.Count == 0)
            {
                first = Time.time;
            }

            last = Time.time;
            for (var x = -Beside; x <= Beside; x++)
            {
                for (var z = -Beside; z <= Beside; z++)
                {
                    var key = (pos.x + x, pos.z + z);
                    Columns[key] = Columns.TryGetValue(key, out var low) ? Math.Min(low, pos.y) : pos.y;
                }
            }
        }

        public static void Clear()
        {
            Columns.Clear();
        }

        /// <summary>Once what burnt has had a moment to fall, or every so often while it goes on burning.</summary>
        public static void Tick()
        {
            var world = GameManager.Instance.World;
            if (Columns.Count == 0 || world == null || world.IsRemote() || (Time.time - last < 4f && Time.time - first < 10f))
            {
                return;
            }

            var columns = Columns.ToList();
            Columns.Clear();
            Sweep(world, columns.Select(c => (c.Key.X, c.Key.Z, c.Value)));
        }

        /// <summary>Test aid: clears what hangs in the air round this spot.</summary>
        public static int SweepNear(World world, Vector3i at, int reach)
        {
            var columns = new List<(int, int, int)>();
            for (var x = -reach; x <= reach; x++)
            {
                for (var z = -reach; z <= reach; z++)
                {
                    columns.Add((at.x + x, at.z + z, at.y - 8));
                }
            }

            return Sweep(world, columns);
        }

        private static int Sweep(World world, IEnumerable<(int X, int Z, int Low)> columns)
        {
            var standing = new HashSet<(int, int, int)>();
            var gone = new HashSet<Vector3i>();
            var changes = new List<BlockChangeInfo>();
            foreach (var (x, z, low) in columns)
            {
                if (world.GetChunkFromWorldPos(new Vector3i(x, low, z)) == null)
                {
                    continue;
                }

                for (var y = Math.Max(1, low - 1); y <= low + Above && y < 255; y++)
                {
                    // Only what has air under it can be the underside of something hanging.
                    if (!world.GetBlock(new Vector3i(x, y - 1, z)).isair)
                    {
                        continue;
                    }

                    var clump = LooseMath.Clump((x, y, z), c => At(world, c), standing);
                    if (clump == null)
                    {
                        continue;
                    }

                    var pieces = new List<Vector3i>();
                    var kept = false;
                    foreach (var cell in clump)
                    {
                        var pos = new Vector3i(cell.X, cell.Y, cell.Z);
                        var bv = world.GetBlock(pos);
                        if (bv.ischild)
                        {
                            pos = bv.Block.multiBlockPos.GetParentPos(pos, bv);
                            bv = world.GetBlock(pos);
                        }

                        kept |= BuildingFire.Protected(world, pos, bv);
                        pieces.Add(pos);
                    }

                    foreach (var pos in pieces)
                    {
                        if (!kept && gone.Add(pos))
                        {
                            BuildingFire.Empty(world, pos);
                            changes.Add(new BlockChangeInfo(pos, BlockValue.Air, true));
                        }
                    }

                    standing.UnionWith(clump);     // dealt with
                }
            }

            if (changes.Count > 0)
            {
                GameManager.Instance.SetBlocksRPC(changes);
                Tbm.Log.Out($"Fire: {changes.Count} pieces left hanging in the air have burnt away");
            }

            return changes.Count;
        }

        private static LooseMath.Cell At(World world, (int X, int Y, int Z) c)
        {
            var pos = new Vector3i(c.X, c.Y, c.Z);
            if (world.GetChunkFromWorldPos(pos) == null)
            {
                return LooseMath.Cell.Ground;     // cannot tell: leave it
            }

            var bv = world.GetBlock(pos);
            if (bv.isair)
            {
                return LooseMath.Cell.Empty;
            }

            var block = bv.Block;
            return block.shape.IsTerrain() || block.GetBlockName().StartsWith("tree", StringComparison.Ordinal) ? LooseMath.Cell.Ground : LooseMath.Cell.Solid;
        }
    }
}

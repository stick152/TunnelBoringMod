using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// What walls, floors, hills and the like take out of a fire's radiated heat on its way to something. Plants and whatever is itself
    /// burning are no shade.
    /// </summary>
    internal static class HeatShade
    {
        private struct Cell
        {
            public float Passes;
            public bool Part;           // only what the line actually hits of it counts
            public Bounds Box;
        }

        private const float Remember = 2f;
        private static readonly Dictionary<Vector3i, Cell> Seen = new Dictionary<Vector3i, Cell>();
        private static readonly string[] Open = { "fence", "bars", "rail", "frame", "ladder", "chainlink", "catwalk", "scaffold", "grate", "lattice" };
        private static float until;

        public static void Clear()
        {
            Seen.Clear();
            until = 0;
        }

        /// <summary>The share of radiated heat getting from one point to another. <c>own</c> are the target's cells, which do not shade it.</summary>
        public static double Through(World world, Vector3 from, Vector3 to, List<Vector3i> own = null)
        {
            if (Time.time > until || until - Time.time > Remember)
            {
                Seen.Clear();
                until = Time.time + Remember;
            }

            return HeatShadeMath.Through(from.x, from.y, from.z, to.x, to.y, to.z, (x, y, z) =>
            {
                var pos = new Vector3i(x, y, z);
                if (own != null && own.Contains(pos))
                {
                    return 1;
                }

                if (!Seen.TryGetValue(pos, out var cell))
                {
                    Seen[pos] = cell = Look(world, pos);
                }

                if (cell.Part && !HeatShadeMath.Crosses(from.x, from.y, from.z, to.x, to.y, to.z,
                        x + cell.Box.min.x, y + cell.Box.min.y, z + cell.Box.min.z, x + cell.Box.max.x, y + cell.Box.max.y, z + cell.Box.max.z))
                {
                    return 1;
                }

                return cell.Passes;
            });
        }

        /// <summary>What of a fire's radiation reaches a point. A tall fire is looked at from its foot, middle and top: a wall can hide the
        /// foot of a burning tree and not its crown.</summary>
        public static double From(World world, FireHarm.Source f, Vector3 to, List<Vector3i> own = null)
        {
            var low = f.From + 0.5f;
            var high = Math.Max(low, f.To - 0.5f);
            if (high - low <= 2)
            {
                return Through(world, f.Foot + Vector3.up * Mathf.Clamp(to.y - f.Foot.y, low, high), to, own);
            }

            return (Through(world, f.Foot + Vector3.up * low, to, own)
                + Through(world, f.Foot + Vector3.up * ((low + high) / 2), to, own)
                + Through(world, f.Foot + Vector3.up * high, to, own)) / 3;
        }

        private static Cell Look(World world, Vector3i pos)
        {
            var cell = new Cell { Passes = 1 };
            var bv = world.GetBlock(pos);
            if (bv.isair)
            {
                return cell;
            }

            var child = bv.ischild;
            if (child)
            {
                pos += bv.parent;
                bv = world.GetBlock(pos);
                if (bv.isair)
                {
                    return cell;
                }
            }

            var block = bv.Block;
            var name = block.GetBlockName();
            if (BuildingFire.IsAlight(pos))
            {
                return cell;
            }

            if (block.shape.IsTerrain())
            {
                cell.Passes = 0;
                return cell;
            }

            // Grass, plants and trees.
            if (!block.IsCollideMovement || FireMath.FuelOf(name) != FireMath.Fuel.None)
            {
                return cell;
            }

            if (world.GetTileEntity(pos) is TileEntityComposite composite && composite.GetFeature<TEFeatureDoor>() is TEFeatureDoor door)
            {
                cell.Passes = door.IsOpen() ? 1 : 0;
                return cell;
            }

            if (block is BlockPoweredDoor)
            {
                cell.Passes = BlockPoweredDoor.IsDoorOpen(bv.meta) ? 1 : 0;
                return cell;
            }

            if (name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("window", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                cell.Passes = (float)HeatShadeMath.Glass;
                return cell;
            }

            foreach (var word in Open)
            {
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    cell.Passes = (float)HeatShadeMath.OpenWork;
                    return cell;
                }
            }

            if (block.shape is BlockShapeModelEntity)
            {
                cell.Passes = (float)HeatShadeMath.Furniture;
                return cell;
            }

            cell.Passes = 0;
            if (!block.shape.IsSolidCube && !child && !block.isMultiBlock)
            {
                var boxes = block.shape.GetBounds(bv);
                if (boxes != null && boxes.Length > 0)
                {
                    cell.Part = true;
                    cell.Box = boxes[0];
                }
            }

            return cell;
        }
    }
}

using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The site prep at one mouth of a tunnel (RoundPortal): a level apron at the floor's height, paved as wide as the bore, fanning outward
    /// between 45 degree banks, and the wall on the cut face (lined tunnels only; an unlined one keeps the bare face). Adds to the targets of the dig step that reaches the mouth, so it is journaled and
    /// undone with the rest. As at the shaft digger's pad, only natural ground and growth is moved.
    /// </summary>
    internal static class PortalSite
    {
        private const int MaxFill = 8;

        // The construction fence on the wall: one panel per metre of height, and concertina wire over it.
        private static readonly string[] Panels = { "chainlinkFenceBottomRail", "chainlinkFenceMiddleRail", "chainlinkFenceTopRail" };
        private const string Wire = "barbedWireSpindle1m";
        private const int FenceTurn = 2; // quarter turns from "facing out" to how the panel prefabs are modelled

        /// <summary>
        /// face is the floor block of the bore's centre column in the mouth slice, out points away from the tunnel. Terrain targets are placed
        /// with full density. overRow is the first row over the open bore. cube is the lining, or air for an unlined tunnel. False when part of the site
        /// is not loaded.
        /// </summary>
        internal static bool Add(World world, Dictionary<Vector3i, BlockValue> targets, Vector3i face, Vector3i out_, int halfWidth, int overRow, BlockValue cube)
        {
            var across = new Vector3i(out_.z, 0, -out_.x);
            var floorY = face.y;
            var fill = Block.GetBlockValue("terrDirt");
            var reach = halfWidth + RoundPortal.Flare(RoundPortal.Apron) + RoundPortal.MaxBank;

            if (RoundPortal.FullFace && !cube.isair && !AddWall(world, targets, face, out_, halfWidth, overRow, reach, cube))
            {
                return false;
            }

            for (var d = 1; d <= RoundPortal.Apron; d++)
            {
                for (var x = -reach; x <= reach; x++)
                {
                    var column = face + across * x + out_ * d;
                    if (world.GetChunkFromWorldPos(column) == null)
                    {
                        return false;
                    }

                    var surface = Runway.SurfaceOf(world, column.x, column.z, out var top);
                    if (surface < 0)
                    {
                        continue;
                    }

                    var beyond = Math.Abs(x) - halfWidth - RoundPortal.Flare(d); // columns outside the level floor
                    if (beyond > RoundPortal.MaxBank)
                    {
                        continue;
                    }

                    var paved = Math.Abs(x) <= halfWidth;
                    var level = floorY + Math.Max(0, beyond);
                    if (beyond > 0 && surface <= level)
                    {
                        continue; // the bank is already below the slope
                    }

                    // Something built or planted in this column: leave it alone.
                    var last = Math.Max(Math.Max(top, surface), level) + 1;
                    var built = false;
                    for (var y = Math.Min(surface, level) + 1; y <= last && !built; y++)
                    {
                        built = !paved && !PadLevel.IsNatural(world.GetBlock(column.x, y, column.z));
                    }

                    if (built)
                    {
                        continue;
                    }

                    var ground = world.GetBlock(column.x, surface, column.z);
                    var skin = ground.Block.shape.IsTerrain() ? ground : fill;
                    for (var y = Math.Max(surface + 1, level - MaxFill); y < level; y++)
                    {
                        targets[new Vector3i(column.x, y, column.z)] = fill;
                    }

                    // a road's paving that already runs up to the mouth stays
                    var lies = world.GetBlock(column.x, level, column.z);
                    var road = !lies.isair && lies.Block.GetBlockName() == "terrAsphalt";
                    targets[new Vector3i(column.x, level, column.z)] = road ? lies : paved && !cube.isair ? cube : skin;
                    for (var y = level + 1; y <= last; y++)
                    {
                        var cell = new Vector3i(column.x, y, column.z);
                        var bv = world.GetBlock(cell);
                        if (!bv.isair && !bv.ischild && PadLevel.IsNatural(bv))
                        {
                            targets[cell] = BlockValue.Air;
                        }
                    }
                }
            }

            return true;
        }

        /// <summary>The wall on the cut face, level along the top (RoundPortal.Wall), and the fence on it.</summary>
        private static bool AddWall(World world, Dictionary<Vector3i, BlockValue> targets, Vector3i face, Vector3i out_, int halfWidth, int overRow, int reach, BlockValue cube)
        {
            var across = new Vector3i(out_.z, 0, -out_.x);
            var floorY = face.y;
            var rises = new Dictionary<int, int>();
            for (var x = -reach; x <= reach; x++)
            {
                var column = face + across * x;
                if (world.GetChunkFromWorldPos(column) == null)
                {
                    return false;
                }

                var surface = Runway.SurfaceOf(world, column.x, column.z, out _);
                rises[x] = surface < 0 ? -1 : surface - floorY;
            }

            int left, right, top;
            RoundPortal.Wall(x => rises.TryGetValue(x, out var rise) ? rise : -1, halfWidth, overRow, out left, out right, out top);
            Tbm.Log.Out($"Mouth wall at {face}: {left} left, {right} right, top {top} over the floor");

            for (var x = -left; x <= right; x++)
            {
                var column = face + across * x;

                // Over the mouth from the ring up; elsewhere from the floor, or from the ground where that is lower.
                var from = Math.Abs(x) <= halfWidth ? overRow : Math.Max(Math.Min(0, rises[x] + 1), -MaxFill);
                for (var r = from; r <= top; r++)
                {
                    var cell = new Vector3i(column.x, floorY + r, column.z);
                    if (PadLevel.IsNatural(world.GetBlock(cell)))
                    {
                        targets[cell] = cube;
                    }
                }

                AddFence(world, targets, new Vector3i(column.x, floorY + top + 1, column.z), out_);
            }

            return true;
        }

        /// <summary>The fence and its wire, standing on the wall from the cell given upward.</summary>
        private static void AddFence(World world, Dictionary<Vector3i, BlockValue> targets, Vector3i from, Vector3i out_)
        {
            var rotation = (byte)(((out_.z > 0 ? 0 : out_.x > 0 ? 1 : out_.z < 0 ? 2 : 3) + FenceTurn) % 4);
            for (var i = 0; i <= Panels.Length; i++)
            {
                var cell = new Vector3i(from.x, from.y + i, from.z);
                if (!PadLevel.IsNatural(world.GetBlock(cell)))
                {
                    return; // something built stands on the wall: stop under it
                }

                var piece = Block.GetBlockValue(i < Panels.Length ? Panels[i] : Wire);
                piece.rotation = rotation;
                targets[cell] = piece;
            }
        }
    }
}

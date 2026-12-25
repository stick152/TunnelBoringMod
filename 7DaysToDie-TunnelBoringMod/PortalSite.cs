using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The site prep at one mouth of a round bore (RoundPortal): a level apron at the floor's height, paved as wide as the bore, fanning outward
    /// between 45 degree banks, and the wall on the cut face. Adds to the targets of the dig step that reaches the mouth, so it is journaled and
    /// undone with the rest. As at the shaft digger's pad, only natural ground and growth is moved.
    /// </summary>
    internal static class PortalSite
    {
        private const int MaxFill = 8;

        /// <summary>
        /// face is the floor block of the bore's centre column in the mouth slice, out points away from the tunnel. Terrain targets are placed
        /// with full density. False when part of the site is not loaded.
        /// </summary>
        internal static bool Add(World world, Dictionary<Vector3i, BlockValue> targets, Vector3i face, Vector3i out_, int halfWidth, BlockValue cube)
        {
            var across = new Vector3i(out_.z, 0, -out_.x);
            var floorY = face.y;
            var fill = Block.GetBlockValue("terrDirt");
            var reach = halfWidth + RoundPortal.Flare(RoundPortal.Apron) + RoundPortal.MaxBank;

            for (var d = 0; d <= RoundPortal.Apron; d++)
            {
                if (d == 0 && !RoundPortal.FullFace)
                {
                    continue;
                }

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
                    if (d == 0)
                    {
                        // The face wall: outside the mouth, and over it, from the floor to the top of the ground.
                        var rise = Math.Min(surface - floorY, RoundPortal.MaxBank);
                        var inMouth = Math.Abs(x) <= halfWidth;
                        if (inMouth || rise >= beyond)
                        {
                            for (var r = inMouth ? RoundBore.Rows : 0; r <= rise; r++)
                            {
                                var cell = new Vector3i(column.x, floorY + r, column.z);
                                if (PadLevel.IsNatural(world.GetBlock(cell)))
                                {
                                    targets[cell] = cube;
                                }
                            }
                        }

                        continue;
                    }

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

                    targets[new Vector3i(column.x, level, column.z)] = paved ? cube : skin;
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
    }
}

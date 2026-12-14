using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>What a look at the ground round a point found: an existing shaft of ours (open, partly lined or finished).</summary>
    internal sealed class ShaftInfo
    {
        public int Cx, Cz;          // the shaft's centre cell
        public int Face = -1;       // the ladder wall (0 N, 1 E, 2 S, 3 W), -1 when no ladder was found
        public int LadderL;         // the ladder's column across that wall
        public int Surface;         // the ground layer at the shaft
        public int Bottom;          // the lowest layer of the open shaft
        public int Stakes;          // corner stakes standing (0 to 4)
        public int Layers, LinedLayers;
        public bool HasLid;
        public float Off;           // metres from the point looked from to the shaft's centre
        public int Depth { get { return Surface - Bottom + 1; } }
    }

    /// <summary>
    /// Finds a shaft that is already in the world, from the four corner stakes of an unfinished dig or, failing that, from its ladder. Read only: it builds and changes nothing.
    /// The stakes are the better mark (they stand on the ground, a ladder needs the hole to be open), so they win when both are found.
    /// </summary>
    internal static class ShaftScan
    {
        public const float SnapReach = 1.0f;   // a rig whose aim is this close to a shaft's centre snaps to it; farther, it does not
        public const float SearchReach = 6f;   // how far from the point we look for a shaft at all
        private static Vector2 lastAim;
        private static float lastAt = -10f;
        private static ShaftInfo last;
        private static bool lastValid;

        /// <summary>The nearest shaft to this point, or null. The result is kept for a second, so a panel can ask every frame.</summary>
        public static ShaftInfo Find(World world, Vector2 aim)
        {
            if (lastValid && Time.time - lastAt < 1f && (lastAim - aim).sqrMagnitude < 0.01f)
            {
                return last;
            }

            last = FindNow(world, aim);
            lastAim = aim;
            lastAt = Time.time;
            lastValid = true;
            return last;
        }

        public static ShaftInfo FindNow(World world, Vector2 aim)
        {
            var ax = Mathf.FloorToInt(aim.x);
            var az = Mathf.FloorToInt(aim.y);
            var y0 = world.GetHeight(ax, az);
            var r = Mathf.CeilToInt(SearchReach);

            // Stakes: every cone near the point is a possible corner; a centre with three or four cones on its corners is a shaft.
            var cones = new List<Vector2Int>();
            for (var x = ax - r; x <= ax + r; x++)
            {
                for (var z = az - r; z <= az + r; z++)
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(x, y0, z)) == null)
                    {
                        continue;
                    }

                    var g = BoringJobs.GroundTop(world, x, z);
                    for (var y = g; y <= g + 3; y++)
                    {
                        var bv = world.GetBlock(new Vector3i(x, y, z));
                        if (!bv.isair && bv.Block.GetBlockName() == BoringJobs.StakeBlock)
                        {
                            cones.Add(new Vector2Int(x, z));
                            break;
                        }
                    }
                }
            }

            ShaftInfo best = null;
            var seen = new HashSet<Vector2Int>();
            foreach (var c in cones)
            {
                foreach (var corner in new[] { new Vector2Int(-2, -2), new Vector2Int(2, -2), new Vector2Int(-2, 2), new Vector2Int(2, 2) })
                {
                    var centre = new Vector2Int(c.x - corner.x, c.y - corner.y);
                    if (!seen.Add(centre))
                    {
                        continue;
                    }

                    var stakes = 0;
                    foreach (var k in new[] { new Vector2Int(-2, -2), new Vector2Int(2, -2), new Vector2Int(-2, 2), new Vector2Int(2, 2) })
                    {
                        if (cones.Contains(new Vector2Int(centre.x + k.x, centre.y + k.y)))
                        {
                            stakes++;
                        }
                    }

                    if (stakes < 3)
                    {
                        continue;
                    }

                    var info = Measure(world, centre.x, centre.y, aim);
                    info.Stakes = stakes;
                    if (info.Off <= SearchReach && (best == null || info.Off < best.Off))
                    {
                        best = info;
                    }
                }
            }

            if (best != null)
            {
                return best;
            }

            // No stakes: an open column with a ladder up one side of it.
            for (var x = ax - 4; x <= ax + 4; x++)
            {
                for (var z = az - 4; z <= az + 4; z++)
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(x, y0, z)) == null)
                    {
                        continue;
                    }

                    var surface = BoringJobs.ShaftSurface(world, x, z, y0);
                    if (!Open(world, x, surface - 1, z) || !Open(world, x, surface - 2, z))
                    {
                        continue; // solid ground in the middle: not a shaft
                    }

                    var info = Measure(world, x, z, aim);
                    if (info.Face >= 0 && info.Off <= SearchReach && (best == null || info.Off < best.Off))
                    {
                        best = info;
                    }
                }
            }

            return best;
        }

        private static bool Open(World world, int x, int y, int z)
        {
            return world.GetBlock(new Vector3i(x, y, z)).isair;
        }

        private static bool IsLadder(BlockValue bv)
        {
            return !bv.isair && bv.Block.GetBlockName().StartsWith("ladder");
        }

        /// <summary>Read the shaft centred on this cell: where its ladder is, how deep it goes, how much of it is lined, and whether it has a lid.</summary>
        private static ShaftInfo Measure(World world, int cx, int cz, Vector2 aim)
        {
            var info = new ShaftInfo { Cx = cx, Cz = cz };
            var dx = cx + 0.5f - aim.x;
            var dz = cz + 0.5f - aim.y;
            info.Off = Mathf.Sqrt(dx * dx + dz * dz);
            var y0 = world.GetHeight(cx, cz);
            info.Surface = BoringJobs.ShaftSurface(world, cx, cz, y0);
            var centre = new Vector3i(cx, info.Surface, cz);

            // the ladder: any of the twelve cells on the middle row of a wall, a little below the ground
            for (var y = info.Surface - 1; y >= Math.Max(1, info.Surface - 4) && info.Face < 0; y--)
            {
                for (var f = 0; f < 4 && info.Face < 0; f++)
                {
                    for (var l = -1; l <= 1; l++)
                    {
                        if (IsLadder(world.GetBlock(BoringJobs.ShaftCell(centre, f, l, 1, y))))
                        {
                            info.Face = f;
                            info.LadderL = l;
                            break;
                        }
                    }
                }
            }

            // the depth: down while the middle or the ladder cell is open (a level's platform leaves the ladder cell open)
            var bottom = info.Surface;
            for (var y = info.Surface; y >= 1; y--)
            {
                var open = Open(world, cx, y, cz) || (info.Face >= 0 && IsLadder(world.GetBlock(BoringJobs.ShaftCell(centre, info.Face, info.LadderL, 1, y))));
                if (!open)
                {
                    break;
                }

                bottom = y;
            }

            info.Bottom = bottom;
            info.Layers = info.Surface - bottom + 1;

            // lining: a layer counts as lined when most of the 16 cells of its ring are lining blocks
            var face = Math.Max(info.Face, 0);
            for (var y = bottom; y <= info.Surface; y++)
            {
                var lined = 0;
                for (var l = -2; l <= 2; l++)
                {
                    for (var u = -2; u <= 2; u++)
                    {
                        if (Math.Abs(l) <= 1 && Math.Abs(u) <= 1)
                        {
                            continue;
                        }

                        if (BoringJobs.IsLiningBlock(world.GetBlock(BoringJobs.ShaftCell(centre, face, l, u, y))))
                        {
                            lined++;
                        }
                    }
                }

                if (lined >= 12)
                {
                    info.LinedLayers++;
                }
            }

            // the lid: a plate or the hatch over the interior, in the layers just over the ground
            for (var y = info.Surface; y <= info.Surface + 3 && !info.HasLid; y++)
            {
                for (var l = -1; l <= 1 && !info.HasLid; l++)
                {
                    for (var u = -1; u <= 1; u++)
                    {
                        var bv = world.GetBlock(BoringJobs.ShaftCell(centre, face, l, u, y));
                        if (!bv.isair)
                        {
                            var name = bv.Block.GetBlockName();
                            if (name == BoringJobs.PlateBlock || name == BoringJobs.HatchBlock)
                            {
                                info.HasLid = true;
                                break;
                            }
                        }
                    }
                }
            }

            return info;
        }

        /// <summary>One line for the panel and the log.</summary>
        public static string Text(ShaftInfo s)
        {
            if (s == null)
            {
                return "No shaft in reach.";
            }

            var lining = s.LinedLayers == 0 ? "unlined" : s.LinedLayers >= s.Layers ? "lined" : "lined " + s.LinedLayers + " of " + s.Layers + " layers";
            return "Shaft found " + s.Off.ToString("0.0") + " m from the aim: " + s.Depth + " m deep, " + lining + ", " + (s.HasLid ? "lid on" : "no lid")
                + (s.Stakes > 0 ? ", " + s.Stakes + " of 4 stakes" : ", marked by its ladder only") + ".";
        }
    }
}

using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// Slice W3 of the worksite plan: the level and surface stages of a runway section, the same cells the magic builder (<c>Runway.Build</c>) sets, but a few columns at a time and checked against the world.
    /// Level = cut and fill each strip column to the design height with dirt and clear everything above it; surface = the top two cells become asphalt. A column is "ok" for a stage when the world already holds
    /// what the stage would set, so progress is measured, not credited, and a column that was set wrong (or changed by someone) is picked up again by the next pass.
    /// </summary>
    internal static class WorksiteBuild
    {
        private const string Fill = "terrDirt";
        private const string Paving = "terrAsphalt";

        /// <summary>How many strip columns one unit of concrete mix paves (0: the surface stage is free).</summary>
        public static int ColumnsPerMix = 4;

        private static int asphaltType;
        private static int railType;

        private static bool IsRail(BlockValue b)
        {
            if (railType == 0)
            {
                railType = Block.GetBlockValue(RoadRails.BlockName).type;
            }

            return railType != 0 && b.type == railType;
        }

        private static bool IsTerrain(BlockValue b)
        {
            return !b.isair && b.Block.shape != null && b.Block.shape.IsTerrain();
        }

        private static int HereOf(Worksite ws, RunwayMath.Column c)
        {
            return (int)Math.Floor(ws.HeightOf(c) + 0.5f);
        }

        /// <summary>The tunnel built something here (a mouth wall, a lined floor): not the road's to change.</summary>
        private static bool Owned(World world, Worksite ws, RunwayMath.Column c)
        {
            return ws.Road && TieIns.TunnelStands(world, ws.Ties, c.X, c.Z);
        }

        /// <summary>An existing road column within a block of the design height: it is the road, left as it is (a new road that meets an old one keeps it).</summary>
        private static bool Kept(World world, Worksite ws, RunwayMath.Column c)
        {
            if (!ws.Road || !c.OnStrip || !RoadLayer.Ready || !RoadLayer.IsRoad(c.X, c.Z))
            {
                return false;
            }

            int top;
            var s = Runway.SurfaceOf(world, c.X, c.Z, out top);
            return s >= 0 && Math.Abs(ws.HeightOf(c) - Runway.NaturalHeight(world, c.X, c.Z, s)) <= 1.0f;
        }

        /// <summary>True when the column is loaded and already holds the levelled ground: terrain at and under the paving cell, air over it, nothing standing in the cut above.</summary>
        public static bool LevelOk(World world, Worksite ws, RunwayMath.Column c, out bool loaded)
        {
            loaded = world.GetChunkFromWorldPos(new Vector3i(c.X, 64, c.Z)) != null;
            if (!loaded)
            {
                return false;
            }

            if (Kept(world, ws, c) || Owned(world, ws, c))
            {
                return true;
            }

            var here = HereOf(ws, c);
            if (!IsTerrain(world.GetBlock(c.X, here, c.Z)) || !IsTerrain(world.GetBlock(c.X, here - 1, c.Z)))
            {
                return false;
            }

            if (!HeightOk(world, ws, c, here))
            {
                return false;
            }

            for (var y = here + 1; y <= here + RunwayMath.MaxCut + 2; y++)
            {
                var over = world.GetBlock(c.X, y, c.Z);
                if (!over.isair && !(y == here + 1 && ws.Road && IsRail(over)))
                {
                    return false;
                }
            }

            return true;
        }

        public static bool SurfaceOk(World world, Worksite ws, RunwayMath.Column c, out bool loaded)
        {
            loaded = world.GetChunkFromWorldPos(new Vector3i(c.X, 64, c.Z)) != null;
            if (!loaded)
            {
                return false;
            }

            if (asphaltType == 0)
            {
                asphaltType = Block.GetBlockValue(Paving).type;
            }

            if (Kept(world, ws, c) || Owned(world, ws, c))
            {
                return true;
            }

            var here = HereOf(ws, c);
            return world.GetBlock(c.X, here, c.Z).type == asphaltType && world.GetBlock(c.X, here - 1, c.Z).type == asphaltType && HeightOk(world, ws, c, here);
        }

        /// <summary>True when the column's densities put the surface at the paving's height. Terrain blocks in the right cells are not enough: untouched ground has them too, up to half a block high or low.</summary>
        private static bool HeightOk(World world, Worksite ws, RunwayMath.Column c, int here)
        {
            int cell;
            sbyte pave, air;
            RunwayMath.Densities(ws.HeightOf(c), out cell, out pave, out air);
            if (world.GetDensity(c.X, here - 1, c.Z) >= 0 || Math.Abs(world.GetDensity(c.X, here, c.Z) - pave) > 2)
            {
                return false;
            }

            // a guard rail in the cell over the paving keeps its own density
            return !world.GetBlock(c.X, here + 1, c.Z).isair || Math.Abs(world.GetDensity(c.X, here + 1, c.Z) - air) <= 2;
        }

        /// <summary>The first thing standing in a column over the ground that is not terrain, a tree or a plant: something somebody built or placed (a building, a pole, a crate, a workbench).</summary>
        private static bool Standing(World world, int x, int z, int surfaceCell, int top, out int at, out string name)
        {
            at = 0;
            name = null;
            for (var y = surfaceCell + 1; y <= top; y++)
            {
                var above = world.GetBlock(x, y, z);
                if (above.isair || above.Block == null || IsTerrain(above) || IsRail(above))
                {
                    continue;
                }

                var bn = above.Block.GetBlockName();
                var growing = !Camp.IsCampBlock(above.Block) && (above.Block is BlockModelTree || above.Block.IsPlant() || above.Block.IsTerrainDecoration || (bn != null && (bn.StartsWith("tree") || bn.StartsWith("planted"))));
                if (!growing)
                {
                    at = y;
                    name = bn;
                    return true;
                }
            }

            return false;
        }

        /// <summary>A natural boulder or a tree stump: the things the obstacles stage takes off the ground before the levelling (the names are the game's: rock and boulder blocks, treeStump).</summary>
        private static bool IsObstacle(BlockValue b)
        {
            if (b.isair || b.Block == null)
            {
                return false;
            }

            var n = b.Block.GetBlockName();
            return n != null && (n.StartsWith("treeStump") || n.StartsWith("resourceRock") || (n.StartsWith("rock") && n.Length <= 7) || (n.StartsWith("ore") && n.EndsWith("Boulder")));
        }

        private static int ObstacleAt(World world, int x, int z, out int surface)
        {
            int top;
            surface = Runway.SurfaceOf(world, x, z, out top);
            if (surface < 0)
            {
                return -1;
            }

            for (var y = surface + 1; y <= top; y++)
            {
                if (IsObstacle(world.GetBlock(x, y, z)))
                {
                    return y;
                }
            }

            return -1;
        }

        /// <summary>True when the column is loaded and no boulder or stump stands in it.</summary>
        public static bool ObstacleOk(World world, Worksite ws, RunwayMath.Column c, out bool loaded)
        {
            loaded = world.GetChunkFromWorldPos(new Vector3i(c.X, 64, c.Z)) != null;
            if (!loaded)
            {
                return false;
            }

            int surface;
            return Owned(world, ws, c) || ObstacleAt(world, c.X, c.Z, out surface) < 0;
        }

        /// <summary>Takes the boulders and stumps out of a column (nothing else). A problem text when the column is in a trader area or a land claim.</summary>
        private static string ObstacleCells(World world, PersistentPlayerData owner, RunwayMath.Column c, Dictionary<Vector3i, BlockChangeInfo> changes)
        {
            int surface;
            var at = ObstacleAt(world, c.X, c.Z, out surface);
            if (at < 0)
            {
                return null;
            }

            var probe = new Vector3i(c.X, at, c.Z);
            if (world.IsWithinTraderArea(probe) || (owner != null && !world.CanPlaceBlockAt(probe, owner)))
            {
                return "The strip is in a trader area or a land claim at " + c.X + ", " + c.Z + ".";
            }

            int top;
            Runway.SurfaceOf(world, c.X, c.Z, out top);
            for (var y = surface + 1; y <= top; y++)
            {
                var cell = new Vector3i(c.X, y, c.Z);
                if (IsObstacle(world.GetBlock(cell)))
                {
                    changes[cell] = new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir);
                }
            }

            return null;
        }

        private static long KeyOf(RunwayMath.Column c)
        {
            return ((long)c.X << 32) ^ (uint)c.Z;
        }

        /// <summary>The ground's height and the height it is graded to in a shoulder column. False when the column is left as it is (water, something built standing in it).</summary>
        private static bool ShoulderTarget(World world, Worksite ws, RunwayMath.Column c, int surface, int top, out float natural, out float target)
        {
            natural = target = 0f;
            int at;
            string name;
            if (world.IsWater(new Vector3i(c.X, surface + 1, c.Z)) || world.IsWater(new Vector3i(c.X, surface, c.Z)) || Standing(world, c.X, c.Z, surface, top, out at, out name))
            {
                return false;
            }

            natural = Runway.NaturalHeight(world, c.X, c.Z, surface);
            target = Graded(ws, c, natural);
            return true;
        }

        /// <summary>The height a shoulder column is graded to, from the ground's own.</summary>
        private static float Graded(Worksite ws, RunwayMath.Column c, float natural)
        {
            float target;
            if (TieIns.Target(ws.Ties, c.X, c.Z, natural, out target, out _))
            {
                return target;
            }

            return ws.Road
                ? (float)RoadFootprint.TargetHeight(ws.PaveAt(c.Edge), natural, ws.HalfWidth + c.Dist, ws.HalfWidth, RoadBuild.SideSlope)
                : RunwayMath.BatterSurface(natural, ws.PaveAt(c.Edge), c.Dist);
        }

        /// <summary>Whether the side slopes will raise or lower the ground here by more than <paramref name="by"/>, whatever stands on it now.</summary>
        internal static bool Regrades(World world, Worksite ws, int x, int z, float by)
        {
            if (ws.Tunnel || !ws.DesignReady)
            {
                return false;
            }

            if (ws.Slopes == null)
            {
                ws.Slopes = new System.Collections.Generic.Dictionary<long, RunwayMath.Column>();
                foreach (var s in ws.Sections)
                {
                    foreach (var col in s.ShoulderCols)
                    {
                        ws.Slopes[KeyOf(col)] = col;
                    }
                }
            }

            RunwayMath.Column c;
            int top;
            if (!ws.Slopes.TryGetValue(((long)x << 32) ^ (uint)z, out c))
            {
                return false;
            }

            var surface = Runway.SurfaceOf(world, x, z, out top);
            if (surface < 0)
            {
                return false;
            }

            var natural = Runway.NaturalHeight(world, x, z, surface);
            return Math.Abs(Graded(ws, c, natural) - natural) > by;
        }

        /// <summary>True when the shoulder column is graded already (or is left alone for good): the ground's height is the batter's height.</summary>
        public static bool ShoulderOk(World world, Worksite ws, RunwayMath.Column c, out bool loaded)
        {
            loaded = world.GetChunkFromWorldPos(new Vector3i(c.X, 64, c.Z)) != null;
            if (!loaded)
            {
                return false;
            }

            if (ws.Left.Contains(KeyOf(c)) || Owned(world, ws, c))
            {
                return true;
            }

            int top;
            var surface = Runway.SurfaceOf(world, c.X, c.Z, out top);
            float nat, target;
            if (surface < 0 || !ShoulderTarget(world, ws, c, surface, top, out nat, out target))
            {
                return true;
            }

            return Math.Abs(target - nat) < ShoulderTolerance;
        }

        /// <summary>Whether an edge column of the road wants a guard rail: the paving stands <see cref="RoadRails.MinDrop"/> blocks or more over the lowest ground beside it (not the road's own columns), measured now, after the shoulders were graded.</summary>
        private static bool RailWantedHere(World world, Worksite ws, RunwayMath.Column c, out int level)
        {
            level = HereOf(ws, c);
            var lowest = int.MaxValue;
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dz = -1; dz <= 1; dz++)
                {
                    if ((dx == 0 && dz == 0) || ws.StripKeys.Contains(((long)(c.X + dx) << 32) ^ (uint)(c.Z + dz)))
                    {
                        continue;
                    }

                    int top;
                    var s = Runway.SurfaceOf(world, c.X + dx, c.Z + dz, out top);
                    if (s >= 0)
                    {
                        lowest = Math.Min(lowest, s);
                    }
                }
            }

            return lowest != int.MaxValue && RoadRails.Needed(level, lowest);
        }

        /// <summary>
        /// A fence is continuous: a column gets a rail when its own drop wants one or a column within two metres along the same edge does, so a drop that dips just under the limit for a metre does not
        /// break the fence in two.
        /// </summary>
        private static bool RailWanted(World world, Worksite ws, RunwayMath.Column c, out int level)
        {
            level = HereOf(ws, c);
            RailRef r;
            if (!ws.RailIndex.TryGetValue(KeyOf(c), out r))
            {
                return RailWantedHere(world, ws, c, out level);
            }

            for (var j = Math.Max(0, r.K - 2); j <= Math.Min(r.List.Count - 1, r.K + 2); j++)
            {
                var o = r.List[j];
                int lv;
                if (Math.Sign(o.Across) == Math.Sign(c.Across) && Math.Abs((int)Math.Floor(o.Along) - (int)Math.Floor(c.Along)) <= 2 && RailWantedHere(world, ws, o, out lv))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when the edge column needs no rail, or has it.</summary>
        public static bool RailOk(World world, Worksite ws, RunwayMath.Column c, out bool loaded)
        {
            loaded = world.GetChunkFromWorldPos(new Vector3i(c.X, 64, c.Z)) != null;
            if (!loaded)
            {
                return false;
            }

            int level;
            return Owned(world, ws, c) || !RailWanted(world, ws, c, out level) || IsRail(world.GetBlock(c.X, level + 1, c.Z));
        }

        private static void RailCell(World world, Worksite ws, RunwayMath.Column c, Dictionary<Vector3i, BlockChangeInfo> changes)
        {
            int level;
            var rail = Block.GetBlockValue(RoadRails.BlockName);
            if (rail.isair || !RailWanted(world, ws, c, out level))
            {
                return;
            }

            // the rail lies along the edge it stands on: the direction from the edge column a metre before to the one a metre after (the road's own direction where the edge has no neighbours)
            double dx = 0, dz = 0;
            RailRef r;
            if (ws.RailIndex.TryGetValue(KeyOf(c), out r))
            {
                var a = r.K > 0 && Math.Sign(r.List[r.K - 1].Across) == Math.Sign(c.Across) ? r.List[r.K - 1] : c;
                var b = r.K + 1 < r.List.Count && Math.Sign(r.List[r.K + 1].Across) == Math.Sign(c.Across) ? r.List[r.K + 1] : c;
                dx = b.X - a.X;
                dz = b.Z - a.Z;
            }

            if (Math.Abs(dx) + Math.Abs(dz) < 0.5)
            {
                var st = ws.Stations;
                var i = Math.Max(0, Math.Min(st.Count - 2, (int)(c.Along / ws.RoadStep)));
                dx = st[i + 1].X - st[i].X;
                dz = st[i + 1].Z - st[i].Z;
            }

            rail.rotation = (byte)RoadRails.Rotation(dx, dz);
            var cell = new Vector3i(c.X, level + 1, c.Z);
            changes[cell] = new BlockChangeInfo(cell, rail, MarchingCubes.DensityAir);
        }

        private const float ShoulderTolerance = 0.03f;   // a height this close to the batter's is graded (the densities hold about 1/128 of a block)
        private const int ScanBudget = 500;              // columns one TakeBatch call may look at (the shoulder is thousands of columns a section)

        /// <summary>
        /// Up to <paramref name="n"/> columns of the section that the stage still has to do, from the section's cursor on. Reaching the end of the section starts another pass; a whole pass that finds nothing
        /// to do (and saw every column loaded) marks the stage done.
        /// </summary>
        public static List<RunwayMath.Column> TakeBatch(World world, Worksite ws, WorksiteSection sec, int st, int n)
        {
            var res = new List<RunwayMath.Column>();
            var cols = st == 4 ? sec.ObstCols : st == 3 ? sec.RailCols : st == 2 ? sec.ShoulderCols : sec.Cols;
            var guard = Math.Min(cols.Count * 2 + 2, ScanBudget);
            while (res.Count < n && guard-- > 0)
            {
                if (sec.Cur[st] >= cols.Count)
                {
                    if (sec.Found[st] == 0 && !sec.Unloaded[st])
                    {
                        if (st == 4)
                        {
                            sec.ObstaclesDone = true;
                        }
                        else if (st == 3)
                        {
                            sec.RailsDone = true;
                        }
                        else if (st == 2)
                        {
                            sec.ShoulderDone = true;
                        }
                        else if (st == 1)
                        {
                            sec.SurfaceDone = true;
                        }
                        else
                        {
                            sec.LevelDone = true;
                        }

                        break;
                    }

                    if (res.Count > 0)
                    {
                        break;   // hand out what was found; the next call starts the checking pass
                    }

                    sec.Cur[st] = 0;
                    sec.Found[st] = 0;
                    sec.Unloaded[st] = false;
                }

                var c = cols[sec.Cur[st]++];
                bool loaded;
                var ok = st == 4 ? ObstacleOk(world, ws, c, out loaded) : st == 3 ? RailOk(world, ws, c, out loaded) : st == 2 ? ShoulderOk(world, ws, c, out loaded) : st == 1 ? SurfaceOk(world, ws, c, out loaded) : LevelOk(world, ws, c, out loaded);
                if (!loaded)
                {
                    sec.Unloaded[st] = true;
                    continue;
                }

                if (!ok)
                {
                    res.Add(c);
                    sec.Found[st]++;
                }
            }

            return res;
        }

        /// <summary>The cells of one batch. Null with <paramref name="problem"/> set when a column is in a trader area or a land claim (nothing is built then).</summary>
        public static List<BlockChangeInfo> Cells(World world, EntityPlayer player, Worksite ws, List<RunwayMath.Column> cols, int stage, out string problem)
        {
            var surface = stage == 1;
            problem = null;
            var owner = player != null ? GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(player.entityId) : null;
            var dirt = Block.GetBlockValue(Fill);
            var asphalt = Block.GetBlockValue(Paving);
            if (dirt.isair || asphalt.isair)
            {
                problem = "The blocks " + Fill + " / " + Paving + " were not found in this game.";
                return null;
            }

            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            foreach (var c in cols)
            {
                if (stage == 4)
                {
                    problem = ObstacleCells(world, owner, c, changes);
                    if (problem != null)
                    {
                        return null;
                    }

                    continue;
                }

                if (stage == 3)
                {
                    RailCell(world, ws, c, changes);
                    continue;
                }

                if (stage == 2)
                {
                    ShoulderCells(world, owner, ws, c, dirt, changes);
                    continue;
                }

                if (Kept(world, ws, c))
                {
                    continue;
                }

                var here = HereOf(ws, c);
                var probe = new Vector3i(c.X, here, c.Z);
                if (world.IsWithinTraderArea(probe) || (owner != null && !world.CanPlaceBlockAt(probe, owner)))
                {
                    problem = "The strip is in a trader area or a land claim at " + c.X + ", " + c.Z + ".";
                    return null;
                }

                int paveCell;
                sbyte paveDensity, airDensity;
                RunwayMath.Densities(ws.HeightOf(c), out paveCell, out paveDensity, out airDensity);
                var block = surface ? asphalt : dirt;
                if (surface)
                {
                    changes[new Vector3i(c.X, here, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here, c.Z), block, paveDensity);
                    changes[new Vector3i(c.X, here - 1, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here - 1, c.Z), block, MarchingCubes.DensityTerrain);
                    if (world.GetBlock(c.X, here + 1, c.Z).isair)
                    {
                        changes[new Vector3i(c.X, here + 1, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here + 1, c.Z), BlockValue.Air, airDensity);
                    }

                    continue;
                }

                int top;
                var surfaceCell = Runway.SurfaceOf(world, c.X, c.Z, out top);
                if (surfaceCell < 0)
                {
                    continue;   // not loaded or no terrain: left for the next pass
                }

                if (ws.Road && (world.IsWater(new Vector3i(c.X, surfaceCell + 1, c.Z)) || world.IsWater(new Vector3i(c.X, surfaceCell, c.Z))))
                {
                    problem = "Water on the road at " + c.X + ", " + c.Z + ": plan the road round it.";
                    return null;
                }

                if (ws.Road && RunwayMath.TooDeep(surfaceCell, here) && !TieIns.Target(ws.Ties, c.X, c.Z, 0f, out _, out _)) // a back-cut at a tunnel face may be deeper
                {
                    problem = "The ground is too uneven at " + c.X + ", " + c.Z + ": it needs more than " + RunwayMath.MaxCut + " blocks of cutting or filling.";
                    return null;
                }

                // anything above the ground that is not terrain, a tree or a plant is something somebody put there (a building, a pole, a crate, a workbench): the drones leave it and the work stops
                int standAt;
                string standName;
                if (Standing(world, c.X, c.Z, surfaceCell, top, out standAt, out standName))
                {
                    problem = "Something stands on the strip at " + c.X + ", " + standAt + ", " + c.Z + " (" + standName + "). The drones do not clear what is built or placed (buildings, poles, signs, crates): move it or move the strip.";
                    return null;
                }

                int fillFrom, fillTo, clearFrom, clearTo;
                RunwayMath.Needs(surfaceCell, here, top, out fillFrom, out fillTo, out clearFrom, out clearTo);
                for (var y = surfaceCell; surfaceCell < here && y <= fillTo; y++)
                {
                    changes[new Vector3i(c.X, y, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, y, c.Z), dirt, MarchingCubes.DensityTerrain);
                }

                changes[new Vector3i(c.X, here, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here, c.Z), dirt, paveDensity);
                changes[new Vector3i(c.X, here - 1, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here - 1, c.Z), dirt, MarchingCubes.DensityTerrain);
                changes[new Vector3i(c.X, here + 1, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here + 1, c.Z), BlockValue.Air, airDensity);
                for (var y = clearFrom + 1; y <= clearTo; y++)
                {
                    var cell = new Vector3i(c.X, y, c.Z);
                    if (!world.GetBlock(cell).isair)
                    {
                        changes[cell] = new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir);
                    }
                }
            }

            return new List<BlockChangeInfo>(changes.Values);
        }

        /// <summary>
        /// One shoulder column graded to the batter: dirt filled up to the new top (the ground's own top block kept, so the bank looks like the land it joins), the top cell's density set to the fraction, and
        /// everything above it cleared (trees on a bank go with the ground they stood on). A column in a trader area or a land claim is left alone and remembered as done.
        /// </summary>
        private static void ShoulderCells(World world, PersistentPlayerData owner, Worksite ws, RunwayMath.Column c, BlockValue dirt, Dictionary<Vector3i, BlockChangeInfo> changes)
        {
            int top;
            var surface = Runway.SurfaceOf(world, c.X, c.Z, out top);
            float nat, target;
            if (surface < 0 || !ShoulderTarget(world, ws, c, surface, top, out nat, out target) || Math.Abs(target - nat) < ShoulderTolerance)
            {
                return;
            }

            var probe = new Vector3i(c.X, Math.Max(surface, (int)target) + 1, c.Z);
            if (world.IsWithinTraderArea(probe) || (owner != null && !world.CanPlaceBlockAt(probe, owner)))
            {
                ws.Left.Add(KeyOf(c));
                return;
            }

            int tcell;
            sbyte topDensity, overDensity;
            RunwayMath.Densities(target, out tcell, out topDensity, out overDensity);
            var topBlock = world.GetBlock(new Vector3i(c.X, surface, c.Z));
            for (var y = surface; y < tcell; y++)
            {
                var fc = new Vector3i(c.X, y, c.Z);
                changes[fc] = new BlockChangeInfo(fc, dirt, MarchingCubes.DensityTerrain);
            }

            var tc = new Vector3i(c.X, tcell, c.Z);
            var keep = world.GetBlock(tc);
            var topValue = tcell > surface ? (topBlock.isair ? dirt : topBlock) : (keep.isair ? dirt : keep);
            changes[tc] = new BlockChangeInfo(tc, topValue, topDensity);
            var over = new Vector3i(c.X, tcell + 1, c.Z);
            changes[over] = new BlockChangeInfo(over, BlockValue.Air, overDensity);
            for (var y = tcell + 2; y <= Math.Max(top, surface); y++)
            {
                var cell = new Vector3i(c.X, y, c.Z);
                if (!world.GetBlock(cell).isair)
                {
                    changes[cell] = new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir);
                }
            }
        }

        /// <summary>Records the cells in the worksite's undo journal (the strip's, so <c>tbm runway undo</c> works once the strip is registered) and sets them.</summary>
        public static void Apply(World world, Worksite ws, List<BlockChangeInfo> list, string label)
        {
            if (list == null || list.Count == 0)
            {
                return;
            }

            list.Sort((a, b) => a.blockValueRef.BlockPosition.y.CompareTo(b.blockValueRef.BlockPosition.y));
            UndoJournal.Record(world, (ws.Road ? RoadBuild.JournalBase : Runway.JournalBase) + ws.StripId, list);
            RoadBuild.Apply(list, label);
        }
    }
}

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

        private static bool IsTerrain(BlockValue b)
        {
            return !b.isair && b.Block.shape != null && b.Block.shape.IsTerrain();
        }

        private static int HereOf(Worksite ws, RunwayMath.Column c)
        {
            return RunwayMath.LevelAt(ws.DesignBase, ws.DesignSlope, c.Along);
        }

        /// <summary>True when the column is loaded and already holds the levelled ground: terrain at and under the paving cell, air over it, nothing standing in the cut above.</summary>
        public static bool LevelOk(World world, Worksite ws, RunwayMath.Column c, out bool loaded)
        {
            loaded = world.GetChunkFromWorldPos(new Vector3i(c.X, 64, c.Z)) != null;
            if (!loaded)
            {
                return false;
            }

            var here = HereOf(ws, c);
            if (!IsTerrain(world.GetBlock(c.X, here, c.Z)) || !IsTerrain(world.GetBlock(c.X, here - 1, c.Z)))
            {
                return false;
            }

            for (var y = here + 1; y <= here + RunwayMath.MaxCut + 2; y++)
            {
                if (!world.GetBlock(c.X, y, c.Z).isair)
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

            var here = HereOf(ws, c);
            return world.GetBlock(c.X, here, c.Z).type == asphaltType && world.GetBlock(c.X, here - 1, c.Z).type == asphaltType;
        }

        /// <summary>
        /// Up to <paramref name="n"/> columns of the section that the stage still has to do, from the section's cursor on. Reaching the end of the section starts another pass; a whole pass that finds nothing
        /// to do (and saw every column loaded) marks the stage done.
        /// </summary>
        public static List<RunwayMath.Column> TakeBatch(World world, Worksite ws, WorksiteSection sec, bool surface, int n)
        {
            var res = new List<RunwayMath.Column>();
            var st = surface ? 1 : 0;
            var guard = sec.Cols.Count * 2 + 2;
            while (res.Count < n && guard-- > 0)
            {
                if (sec.Cur[st] >= sec.Cols.Count)
                {
                    if (sec.Found[st] == 0 && !sec.Unloaded[st])
                    {
                        if (surface)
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

                var c = sec.Cols[sec.Cur[st]++];
                bool loaded;
                var ok = surface ? SurfaceOk(world, ws, c, out loaded) : LevelOk(world, ws, c, out loaded);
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
        public static List<BlockChangeInfo> Cells(World world, EntityPlayer player, Worksite ws, List<RunwayMath.Column> cols, bool surface, out string problem)
        {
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
                var here = HereOf(ws, c);
                var probe = new Vector3i(c.X, here, c.Z);
                if (world.IsWithinTraderArea(probe) || (owner != null && !world.CanPlaceBlockAt(probe, owner)))
                {
                    problem = "The strip is in a trader area or a land claim at " + c.X + ", " + c.Z + ".";
                    return null;
                }

                int paveCell;
                sbyte paveDensity, airDensity;
                RunwayMath.Densities(ws.DesignBase + ws.DesignSlope * c.Along, out paveCell, out paveDensity, out airDensity);
                var block = surface ? asphalt : dirt;
                if (surface)
                {
                    changes[new Vector3i(c.X, here, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here, c.Z), block, paveDensity);
                    changes[new Vector3i(c.X, here - 1, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here - 1, c.Z), block, MarchingCubes.DensityTerrain);
                    continue;
                }

                int top;
                var surfaceCell = Runway.SurfaceOf(world, c.X, c.Z, out top);
                if (surfaceCell < 0)
                {
                    continue;   // not loaded or no terrain: left for the next pass
                }

                // anything above the ground that is not terrain, a tree or a plant is something somebody put there (a building, a pole, a crate, a workbench): the drones leave it and the work stops
                for (var y = surfaceCell + 1; y <= top; y++)
                {
                    var above = world.GetBlock(c.X, y, c.Z);
                    if (above.isair || above.Block == null || IsTerrain(above))
                    {
                        continue;
                    }

                    var bn = above.Block.GetBlockName();
                    var growing = above.Block is BlockModelTree || above.Block.IsPlant() || above.Block.IsTerrainDecoration || (bn != null && (bn.StartsWith("tree") || bn.StartsWith("planted")));
                    if (!growing)
                    {
                        problem = "Something stands on the strip at " + c.X + ", " + y + ", " + c.Z + " (" + bn + "). The drones do not clear what is built or placed (buildings, poles, signs, crates): move it or move the strip.";
                        return null;
                    }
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

        /// <summary>Records the cells in the worksite's undo journal (the strip's, so <c>tbm runway undo</c> works once the strip is registered) and sets them.</summary>
        public static void Apply(World world, Worksite ws, List<BlockChangeInfo> list, string label)
        {
            if (list == null || list.Count == 0)
            {
                return;
            }

            list.Sort((a, b) => a.blockValueRef.BlockPosition.y.CompareTo(b.blockValueRef.BlockPosition.y));
            UndoJournal.Record(world, Runway.JournalBase + ws.StripId, list);
            RoadBuild.Apply(list, label);
        }
    }
}

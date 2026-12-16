using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Builds a road plan on the ground (Slice 4, build step c, first version): a short road whose columns are all loaded. The centreline is the plan's START, its vias and its END; the heights come
    /// from <see cref="RoadMath.SolveProfile"/> over the ground read along it; <see cref="RoadFootprint"/> gives each column its place on the paving or its side slope. Blocks are placed as the runway
    /// does (terrain densities for a smooth grade, dirt fill, asphalt paving), the whole change is journaled and can be undone. Not done: a long road in windows, claims as obstacles to plan round, crossings.
    /// </summary>
    internal static class RoadBuild
    {
        private const int JournalBase = 910000000;
        private const int Batch = 2000;
        private const double Spacing = 4;
        private const double SideSlope = 0.5;     // rise over run of the bank and the cut face
        private const double SideReach = 10;      // how far past the paving's edge the side slope may reach
        private const int MaxLength = 300;        // metres; a longer road needs the staged build
        private const string Fill = "terrDirt";
        private const string Paving = "terrAsphalt";

        private static readonly Dictionary<string, int> built = new Dictionary<string, int>(); // plan id -> journal number
        private static string loadedFrom;

        private static string PathFor()
        {
            return Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.roads.txt");
        }

        private static void Load()
        {
            var path = PathFor();
            if (loadedFrom == path)
            {
                return;
            }

            loadedFrom = path;
            built.Clear();
            if (!File.Exists(path))
            {
                return;
            }

            foreach (var line in File.ReadAllLines(path))
            {
                var f = line.Split('\t');
                int id;
                if (f.Length >= 2 && int.TryParse(f[0], out id))
                {
                    built[f[1]] = id;
                }
            }
        }

        private static void Save()
        {
            var lines = new List<string>();
            foreach (var kv in built)
            {
                lines.Add(kv.Value + "\t" + kv.Key);
            }

            File.WriteAllLines(PathFor(), lines.ToArray());
        }

        private static long Key(int x, int z)
        {
            return ((long)x << 32) ^ (uint)z;
        }

        public static string Build(Plan plan)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            if (world == null || player == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "Only the host builds, in a world.";
            }

            if (plan == null || plan.Kind != ChainLeg.Road || !plan.HasEnd)
            {
                return "That is not a road with both ends placed.";
            }

            Load();
            if (plan.Status == "built" || built.ContainsKey(plan.Id))
            {
                return plan.Name + " is built already.";
            }

            var line = new List<RoadPoint> { new RoadPoint(plan.Start.x, 0, plan.Start.z) };
            foreach (var v in plan.LegVias)
            {
                line.Add(new RoadPoint(v.x, 0, v.z));
            }

            line.Add(new RoadPoint(plan.End.x, 0, plan.End.z));
            double length = 0;
            for (var i = 1; i < line.Count; i++)
            {
                length += Math.Sqrt((line[i].X - line[i - 1].X) * (line[i].X - line[i - 1].X) + (line[i].Z - line[i - 1].Z) * (line[i].Z - line[i - 1].Z));
            }

            if (length > MaxLength)
            {
                return plan.Name + " is " + (int)length + " m long: a road is built " + MaxLength + " m at a time for now, and the staged build is not done yet.";
            }

            var halfWidth = (plan.Width > 0 ? plan.Width : 6f) / 2.0;

            // stations every 4 m along the centreline: the ground there, then the design heights
            var stations = new List<RoadPoint>();
            double walked = 0;
            for (var i = 1; i < line.Count; i++)
            {
                var a = line[i - 1];
                var b = line[i];
                var len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
                var n = Math.Max(1, (int)Math.Round(len / Spacing));
                for (var k = (i == 1 ? 0 : 1); k <= n; k++)
                {
                    stations.Add(new RoadPoint(a.X + (b.X - a.X) * k / n, 0, a.Z + (b.Z - a.Z) * k / n));
                }

                walked += len;
            }

            var ground = new double[stations.Count];
            for (var i = 0; i < stations.Count; i++)
            {
                int top;
                var x = (int)Math.Floor(stations[i].X);
                var z = (int)Math.Floor(stations[i].Z);
                var s = Runway.SurfaceOf(world, x, z, out top);
                if (s < 0)
                {
                    return "Part of the road is not loaded: stand nearer, or aim along loaded ground.";
                }

                ground[i] = Runway.NaturalHeight(world, x, z, s);
            }

            var design = RoadMath.SolveProfile(ground, walked / Math.Max(1, stations.Count - 1), RoadPlanner.MaxGrade, RoadPlanner.MaxChange, 1, 1.5);
            if (design == null)
            {
                return "No profile fits within the grade limit (" + (int)(RoadPlanner.MaxGrade * 100) + " %): the ends are too far apart in height.";
            }

            var stationStep = walked / Math.Max(1, stations.Count - 1);
            var cols = RoadFootprint.Columns(line, halfWidth + SideReach);
            var surfaces = new Dictionary<long, int>();
            var tops = new Dictionary<long, int>();
            var natural = new Dictionary<long, float>();
            var unloaded = 0;
            foreach (var c in cols)
            {
                int top;
                var s = Runway.SurfaceOf(world, c.X, c.Z, out top);
                if (s < 0)
                {
                    if (c.Offset <= halfWidth + 1)
                    {
                        unloaded++;
                    }

                    continue;
                }

                surfaces[Key(c.X, c.Z)] = s;
                tops[Key(c.X, c.Z)] = top;
                natural[Key(c.X, c.Z)] = Runway.NaturalHeight(world, c.X, c.Z, s);
            }

            if (unloaded > 0)
            {
                return "Part of the road (" + unloaded + " columns) is not loaded: stand nearer, or aim along loaded ground.";
            }

            var owner = GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(player.entityId);
            var dirt = Block.GetBlockValue(Fill);
            var asphalt = Block.GetBlockValue(Paving);
            if (dirt.isair || asphalt.isair)
            {
                return "The blocks " + Fill + " / " + Paving + " were not found in this game.";
            }

            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            int filled = 0, cut = 0, cleared = 0, protectedCols = 0, wet = 0, deep = 0, paved = 0;
            foreach (var c in cols)
            {
                var key = Key(c.X, c.Z);
                int surface;
                if (!surfaces.TryGetValue(key, out surface))
                {
                    continue;
                }

                var top = tops[key];
                var pos = Math.Max(0, Math.Min(design.Length - 1, c.Chainage / stationStep));
                var lo = (int)Math.Floor(pos);
                var hi = Math.Min(design.Length - 1, lo + 1);
                var dz = (float)(design[lo] + (design[hi] - design[lo]) * (pos - lo));
                var onRoad = c.Offset <= halfWidth;
                var probe = new Vector3i(c.X, onRoad ? (int)Math.Round(dz) : surface + 1, c.Z);
                if (world.IsWithinTraderArea(probe) || (owner != null && !world.CanPlaceBlockAt(probe, owner)))
                {
                    if (onRoad)
                    {
                        protectedCols++;
                    }

                    continue;
                }

                var wetHere = world.IsWater(new Vector3i(c.X, surface + 1, c.Z)) || world.IsWater(new Vector3i(c.X, surface, c.Z));
                if (onRoad && wetHere)
                {
                    wet++;
                    continue;
                }

                var target = (float)RoadFootprint.TargetHeight(dz, natural[key], c.Offset, halfWidth, SideSlope);
                if (onRoad && Math.Abs(dz - surface) > RunwayMath.MaxCut)
                {
                    deep++;
                    continue;
                }

                string standing;
                if (!onRoad && (wetHere || (top - surface >= 2 && DroneAvoid.TopKind(world, c.X, c.Z, out standing) == 'S')))
                {
                    continue; // water and structures beside the road are left as they are
                }

                int tcell;
                sbyte topDensity, overDensity;
                RunwayMath.Densities(target, out tcell, out topDensity, out overDensity);
                if (!onRoad && Mathf.Abs(target - natural[key]) < 0.03f)
                {
                    for (var y = surface + 1; y <= top; y++)
                    {
                        var cell = new Vector3i(c.X, y, c.Z);
                        var b = world.GetBlock(cell);
                        if (!b.isair && !(b.Block.shape != null && b.Block.shape.IsTerrain()))
                        {
                            changes[cell] = new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir);
                            cleared++;
                        }
                    }

                    continue;
                }

                var topBlock = world.GetBlock(new Vector3i(c.X, surface, c.Z));
                for (var y = surface; y < tcell - (onRoad ? 1 : 0); y++)
                {
                    var fc = new Vector3i(c.X, y, c.Z);
                    changes[fc] = new BlockChangeInfo(fc, dirt, MarchingCubes.DensityTerrain);
                    if (y > surface)
                    {
                        filled++;
                    }
                }

                var tc = new Vector3i(c.X, tcell, c.Z);
                BlockValue topValue;
                if (onRoad)
                {
                    topValue = asphalt;
                    var under = new Vector3i(c.X, tcell - 1, c.Z); // the mesh takes its texture from the cell below a low surface: paving too
                    changes[under] = new BlockChangeInfo(under, asphalt, MarchingCubes.DensityTerrain);
                    paved++;
                }
                else
                {
                    var keep = world.GetBlock(tc);
                    topValue = tcell > surface ? (topBlock.isair ? dirt : topBlock) : (keep.isair ? dirt : keep);
                }

                changes[tc] = new BlockChangeInfo(tc, topValue, topDensity);
                var over = new Vector3i(c.X, tcell + 1, c.Z);
                changes[over] = new BlockChangeInfo(over, BlockValue.Air, overDensity);
                for (var y = tcell + 2; y <= Math.Max(top, surface); y++)
                {
                    var cell = new Vector3i(c.X, y, c.Z);
                    if (!world.GetBlock(cell).isair)
                    {
                        changes[cell] = new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir);
                        if (y <= surface)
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

            if (protectedCols > 0)
            {
                return "Part of the road (" + protectedCols + " columns) is in a trader area or a land claim: nothing was changed.";
            }

            if (wet > 0)
            {
                return "Water on the road (" + wet + " columns): plan it round, nothing was changed.";
            }

            if (deep > 0)
            {
                return "The ground is too uneven here: " + deep + " columns need more than " + RunwayMath.MaxCut + " blocks of cutting or filling. Nothing was changed.";
            }

            var id = 1;
            foreach (var v in built.Values)
            {
                id = Math.Max(id, v + 1);
            }

            var list = new List<BlockChangeInfo>(changes.Values);
            UndoJournal.Record(world, JournalBase + id, list);
            for (var i = 0; i < list.Count; i += Batch)
            {
                GameManager.Instance.SetBlocksRPC(list.GetRange(i, Math.Min(Batch, list.Count - i)));
            }

            UndoJournal.SaveDirty();
            built[plan.Id] = id;
            Save();
            ProjectRecords.MarkPlanBuilt(plan);
            Tbm.Log.Out($"Road #{id} ({plan.Name}): {(int)length} m, {paved} paved columns, {filled} filled, {cut} cut, {cleared} cleared, {list.Count} changed");
            return plan.Name + " built: " + (int)length + " m, " + paved + " columns of paving, " + filled + " blocks filled, " + cut + " cut, " + cleared + " cleared. tbm plan roadundo " + plan.Id + " puts the ground back.";
        }

        public static string Undo(Plan plan)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || plan == null)
            {
                return "No world or no plan.";
            }

            Load();
            int id;
            if (!built.TryGetValue(plan.Id, out id))
            {
                return plan.Name + " has no built road to undo.";
            }

            var map = UndoJournal.Get(JournalBase + id);
            var cells = new List<KeyValuePair<Vector3i, UndoJournal.Entry>>(map);
            cells.Sort((x, y) => x.Key.y.CompareTo(y.Key.y)); // bottom up: the ground comes back first, then what stood on it
            int restored = 0, changedSince = 0, unloaded = 0;
            var batch = new List<BlockChangeInfo>();
            foreach (var kv in cells)
            {
                if (world.GetChunkFromWorldPos(kv.Key) == null)
                {
                    unloaded++;
                    continue;
                }

                if (world.GetBlock(kv.Key).rawData != kv.Value.PlacedRaw)
                {
                    changedSince++;
                    continue;
                }

                var bv = new BlockValue(kv.Value.OldRaw);
                bv.damage = kv.Value.OldDamage;
                batch.Add(new BlockChangeInfo(kv.Key, bv, kv.Value.OldDensity));
                restored++;
                if (batch.Count >= Batch)
                {
                    GameManager.Instance.SetBlocksRPC(batch);
                    batch = new List<BlockChangeInfo>();
                }
            }

            if (batch.Count > 0)
            {
                GameManager.Instance.SetBlocksRPC(batch);
            }

            built.Remove(plan.Id);
            Save();
            UndoJournal.Discard(JournalBase + id);
            ProjectRecords.ReopenPlan(plan);
            Tbm.Log.Out($"Road #{id} ({plan.Name}) undone: {restored} blocks restored, {changedSince} changed since, {unloaded} not loaded");
            return plan.Name + " undone: " + restored + " blocks put back" + (changedSince > 0 ? ", " + changedSince + " left as they are (changed since)" : "") + (unloaded > 0 ? ", " + unloaded + " not loaded (left as they are)" : "") + ".";
        }
    }
}

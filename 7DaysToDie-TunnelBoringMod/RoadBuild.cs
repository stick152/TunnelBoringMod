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
            list.Sort((p, q) => p.blockValueRef.BlockPosition.y.CompareTo(q.blockValueRef.BlockPosition.y)); // bottom up, as the undo does
            UndoJournal.Record(world, JournalBase + id, list);
            Apply(list, "build #" + id);
            UndoJournal.SaveDirty();
            built[plan.Id] = id;
            Save();
            ProjectRecords.MarkPlanBuilt(plan);
            Tbm.Log.Out($"Road #{id} ({plan.Name}): {(int)length} m, {paved} paved columns, {filled} filled, {cut} cut, {cleared} cleared, {list.Count} changed");
            return plan.Name + " built: " + (int)length + " m, " + paved + " columns of paving, " + filled + " blocks filled, " + cut + " cut, " + cleared + " cleared. tbm plan roadundo " + plan.Id + " puts the ground back.";
        }

        // The game turns some cells set in a big batch into something else a moment after the call (about one cell in sixty of a built road, all at the paving's level, came back as air or
        // destroyed stone; read straight back they were right; setting them again held). So the cells are kept and read back a little later, and the ones that differ are set again.
        private static List<BlockChangeInfo> watched;
        private static string watchedLabel;
        private static float watchNext;
        private static int watchPasses;
        private static int watchFixed;

        /// <summary>A test setting (tbm runway hold off): when false the stability check is left running while cells are set.</summary>
        internal static bool HoldEnabled = true;

        private static bool stabilityHeld;
        private static bool stabilityWas;

        private static void Hold()
        {
            if (!stabilityHeld && HoldEnabled)
            {
                stabilityWas = GameStats.GetBool(EnumGameStats.ChunkStabilityEnabled);
                stabilityHeld = true;
                GameStats.Set(EnumGameStats.ChunkStabilityEnabled, false);
            }
        }

        private static void Release(List<BlockChangeInfo> touched)
        {
            if (stabilityHeld)
            {
                // the stability check was held back while the cells were set; what it had queued for the road's chunks is dropped, because it would take the new paving cells for unsupported ones and drop them
                if (touched != null)
                {
                    var cluster = GameManager.Instance.World.ChunkCache;
                    var chunks = new HashSetLong();
                    foreach (var c in touched)
                    {
                        var p = c.blockValueRef.BlockPosition;
                        chunks.Add(WorldChunkCache.MakeChunkKey(World.toChunkXZ(p.x), World.toChunkXZ(p.z)));
                    }

                    if (cluster != null && cluster.stabilityCalcMainThread != null)
                    {
                        cluster.stabilityCalcMainThread.ClearChunkStabilityQueues(chunks);
                    }
                }

                stabilityHeld = false;
                GameStats.Set(EnumGameStats.ChunkStabilityEnabled, stabilityWas);
            }
        }

        // Cause of the paving breaking into rubble on a crest (seen 2026-12-16): the game's stability check (StabilityCalculator) queues every cell set and every neighbour of a cell that became air,
        // and a moment later takes some of the new paving cells for unsupported ones and drops them (falling-block entities; rubble 75 % of the time, else nothing). So the check is switched off
        // (ChunkStabilityEnabled) while the cells are set, what it had queued for the road's chunks is dropped when it is switched on again, and the cells are read back and set again if any differ.
        internal static void Apply(List<BlockChangeInfo> all, string label)
        {
            Hold();
            Send(all);
            Watch(all, label);
        }

        private static void Send(List<BlockChangeInfo> list)
        {
            for (var i = 0; i < list.Count; i += Batch)
            {
                GameManager.Instance.SetBlocksRPC(list.GetRange(i, Math.Min(Batch, list.Count - i)));
            }
        }

        private static void Watch(List<BlockChangeInfo> wanted, string label)
        {
            watched = wanted;
            watchedLabel = label;
            watchNext = Time.time + 2f;
            watchPasses = 4;
            watchFixed = 0;
        }

        public static void Tick()
        {
            if (watched == null || Time.time < watchNext)
            {
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                watched = null;
                Release(null);
                return;
            }

            var fix = new List<BlockChangeInfo>();
            foreach (var c in watched)
            {
                var p = c.blockValueRef.BlockPosition;
                if (world.GetChunkFromWorldPos(p) != null && world.GetBlock(p).rawData != c.blockValue.rawData)
                {
                    fix.Add(c);
                }
            }

            watchFixed += fix.Count;
            watchPasses--;
            if (fix.Count > 0)
            {
                for (var i = 0; i < fix.Count; i += Batch)
                {
                    GameManager.Instance.SetBlocksRPC(fix.GetRange(i, Math.Min(Batch, fix.Count - i)));
                }
            }

            if (fix.Count == 0 || watchPasses <= 0)
            {
                Tbm.Log.Out($"Road {watchedLabel}: {watchFixed} cells set again after the game changed them ({fix.Count} still differ on the last look)");
                Release(watched);
                watched = null;
                return;
            }

            watchNext = Time.time + 2f;
        }

        /// <summary>Counts the cells of a built road that no longer hold what the build placed (a diagnostic).</summary>
        public static string Check(Plan plan)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            Load();
            int id;
            if (world == null || plan == null || !built.TryGetValue(plan.Id, out id))
            {
                return "No built road.";
            }

            int same = 0, blockChanged = 0, densityChanged = 0;
            var map = UndoJournal.Get(JournalBase + id);
            Func<Vector3i, string> show = p =>
            {
                UndoJournal.Entry e;
                return map.TryGetValue(p, out e) ? (e.PlacedRaw == 0 ? "air" : "blk") + e.PlacedDensity + "(was " + e.OldDensity + ")" : "-";
            };
            foreach (var kv in map)
            {
                var b = world.GetBlock(kv.Key);
                if (b.rawData != kv.Value.PlacedRaw)
                {
                    blockChanged++;
                    if (blockChanged <= 6)
                    {
                        var k = kv.Key;
                        Tbm.Log.Out($"Road check mismatch at {k}: placed {(kv.Value.PlacedRaw == 0 ? "air" : "blk")}{kv.Value.PlacedDensity}, now raw {b.rawData:X} density {world.GetDensity(k.x, k.y, k.z)}; same level +x {show(new Vector3i(k.x + 1, k.y, k.z))} -x {show(new Vector3i(k.x - 1, k.y, k.z))} +z {show(new Vector3i(k.x, k.y, k.z + 1))} -z {show(new Vector3i(k.x, k.y, k.z - 1))}; above {show(k + Vector3i.up)} 2 above {show(k + Vector3i.up * 2)} below {show(k + Vector3i.down)}");
                    }

                }
                else if (world.GetDensity(kv.Key.x, kv.Key.y, kv.Key.z) != kv.Value.PlacedDensity)
                {
                    densityChanged++;
                }
                else
                {
                    same++;
                }
            }

            return "Road check: " + same + " as placed, " + blockChanged + " with another block, " + densityChanged + " with another density.";
        }

        /// <summary>Puts back the cells of a built road that hold another block than the build placed (a diagnostic).</summary>
        public static string Repair(Plan plan)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            Load();
            int id;
            if (world == null || plan == null || !built.TryGetValue(plan.Id, out id))
            {
                return "No built road.";
            }

            var fix = new List<BlockChangeInfo>();
            foreach (var kv in UndoJournal.Get(JournalBase + id))
            {
                if (world.GetBlock(kv.Key).rawData != kv.Value.PlacedRaw)
                {
                    var bv = new BlockValue(kv.Value.PlacedRaw);
                    fix.Add(new BlockChangeInfo(kv.Key, bv, kv.Value.PlacedDensity));
                }
            }

            if (fix.Count > 0)
            {
                GameManager.Instance.SetBlocksRPC(fix);
            }

            return "Road repair: " + fix.Count + " cells set again.";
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
            var restoredList = new List<BlockChangeInfo>();
            foreach (var kv in cells)
            {
                if (world.GetChunkFromWorldPos(kv.Key) == null)
                {
                    unloaded++;
                    continue;
                }

                if (world.GetBlock(kv.Key).rawData == kv.Value.OldRaw && world.GetBlock(kv.Key).rawData != kv.Value.PlacedRaw)
                {
                    restored++; // the game put it back itself (the rest of a tree comes with its trunk)
                    continue;
                }

                if (world.GetBlock(kv.Key).rawData != kv.Value.PlacedRaw)
                {
                    changedSince++;
                    if (changedSince <= 12)
                    {
                        var now = world.GetBlock(kv.Key);
                        var then = new BlockValue(kv.Value.PlacedRaw);
                        Tbm.Log.Out($"Road undo, changed since at {kv.Key}: placed {then.Block.GetBlockName()} (raw {kv.Value.PlacedRaw:X}), now {now.Block.GetBlockName()} (raw {now.rawData:X}), was raw {kv.Value.OldRaw:X}; density placed {kv.Value.PlacedDensity}, now {world.GetDensity(kv.Key.x, kv.Key.y, kv.Key.z)}, was {kv.Value.OldDensity}; cell below now {world.GetBlock(kv.Key + Vector3i.down).Block.GetBlockName()} density {world.GetDensity(kv.Key.x, kv.Key.y - 1, kv.Key.z)}");
                    }

                    continue;
                }

                var bv = new BlockValue(kv.Value.OldRaw);
                bv.damage = kv.Value.OldDamage;
                var info = new BlockChangeInfo(kv.Key, bv, kv.Value.OldDensity);
                restoredList.Add(info);
                restored++;
            }

            Apply(restoredList, "undo #" + id);
            built.Remove(plan.Id);
            Save();
            UndoJournal.Discard(JournalBase + id);
            ProjectRecords.ReopenPlan(plan);
            Tbm.Log.Out($"Road #{id} ({plan.Name}) undone: {restored} blocks restored, {changedSince} changed since, {unloaded} not loaded");
            return plan.Name + " undone: " + restored + " blocks put back" + (changedSince > 0 ? ", " + changedSince + " left as they are (changed since)" : "") + (unloaded > 0 ? ", " + unloaded + " not loaded (left as they are)" : "") + ".";
        }
    }
}

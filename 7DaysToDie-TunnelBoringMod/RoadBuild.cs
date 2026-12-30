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
        internal const int JournalBase = 910000000;
        private const int Batch = 2000;
        private const double Spacing = 4;
        internal const double SideSlope = 0.5;     // rise over run of the bank and the cut face
        internal const double SideReach = 10;      // how far past the paving's edge the side slope may reach
        private const double WindowLength = 250;   // metres built in one press: the ground of a window must be loaded
        private const double MinWindow = 12;        // a window shorter than this is not worth a press: go nearer instead
        private const double KeepWithin = 1.0;      // an existing road column whose surface is this close to the design height is left alone
        private const string Fill = "terrDirt";
        private const string Paving = "terrAsphalt";

        /// <summary>A road built in parts: its design heights (solved once over the whole road, so the parts join) and how far along it is built.</summary>
        private sealed class Stage
        {
            public string Sig;
            public double Step, Done, Total;
            public double[] Design;
        }

        private static readonly Dictionary<string, List<int>> built = new Dictionary<string, List<int>>(); // plan id -> journal numbers, one per part
        private static readonly Dictionary<string, Stage> stages = new Dictionary<string, Stage>();         // plan id -> a road not finished yet
        private static readonly Dictionary<int, double> partStart = new Dictionary<int, double>();      // journal number -> chainage where that part begins
        private static string loadedFrom;

        private static string PathFor()
        {
            return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.roads.txt");
        }

        private static string StagePath()
        {
            return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.roadstage.txt");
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
            stages.Clear();
            partStart.Clear();
            if (File.Exists(path))
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var f = line.Split('\t');
                    int id;
                    if (f.Length >= 2 && int.TryParse(f[0], out id))
                    {
                        List<int> ids;
                        if (!built.TryGetValue(f[1], out ids))
                        {
                            built[f[1]] = ids = new List<int>();
                        }

                        ids.Add(id);
                        double from;
                        if (f.Length >= 3 && double.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out from))
                        {
                            partStart[id] = from;
                        }
                    }
                }
            }

            if (File.Exists(StagePath()))
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                foreach (var line in File.ReadAllLines(StagePath()))
                {
                    var f = line.Split('\t');
                    double step, done, total;
                    if (f.Length >= 6 && double.TryParse(f[2], System.Globalization.NumberStyles.Float, inv, out step) && double.TryParse(f[3], System.Globalization.NumberStyles.Float, inv, out done) && double.TryParse(f[4], System.Globalization.NumberStyles.Float, inv, out total))
                    {
                        var parts = f[5].Split(',');
                        var design = new double[parts.Length];
                        var ok = true;
                        for (var i = 0; i < parts.Length && ok; i++)
                        {
                            ok = double.TryParse(parts[i], System.Globalization.NumberStyles.Float, inv, out design[i]);
                        }

                        if (ok)
                        {
                            stages[f[0]] = new Stage { Sig = f[1], Step = step, Done = done, Total = total, Design = design };
                        }
                    }
                }
            }
        }

        private static void Save()
        {
            var lines = new List<string>();
            foreach (var kv in built)
            {
                foreach (var id in kv.Value)
                {
                    double from;
                    lines.Add(id + "\t" + kv.Key + "\t" + (partStart.TryGetValue(id, out from) ? from : 0).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                }
            }

            File.WriteAllLines(PathFor(), lines.ToArray());
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var rows = new List<string>();
            foreach (var kv in stages)
            {
                var s = kv.Value;
                var parts = new string[s.Design.Length];
                for (var i = 0; i < parts.Length; i++)
                {
                    parts[i] = s.Design[i].ToString("R", inv);
                }

                rows.Add(kv.Key + "\t" + s.Sig + "\t" + s.Step.ToString("R", inv) + "\t" + s.Done.ToString("R", inv) + "\t" + s.Total.ToString("R", inv) + "\t" + string.Join(",", parts));
            }

            File.WriteAllLines(StagePath(), rows.ToArray());
        }

        /// <summary>True when part of this plan's road is built and the rest is not: the plan is not to be changed, and the next press builds the next part.</summary>
        public static bool Partial(Plan plan)
        {
            if (plan == null || GameManager.Instance == null || GameManager.Instance.World == null)
            {
                return false;
            }

            Load();
            return stages.ContainsKey(LegKey(plan)) && built.ContainsKey(LegKey(plan));
        }

        /// <summary>True when a road is recorded as built (or part built) under this plan id. A plan taken away leaves its road in the world and in this record, so a new plan must not be given the same id.</summary>
        public static bool IdInUse(string planId)
        {
            Load();
            foreach (var k in built.Keys)
            {
                if (k == planId || k.StartsWith(planId + "@"))
                {
                    return true;
                }
            }

            foreach (var k in stages.Keys)
            {
                if (k == planId || k.StartsWith(planId + "@"))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>How much of the road is built, for a button's hover text (null when none of it is).</summary>
        public static string ProgressText(Plan plan)
        {
            Stage st;
            if (!Partial(plan) || !stages.TryGetValue(LegKey(plan), out st))
            {
                return null;
            }

            return (int)st.Done + " of " + (int)st.Total + " m";
        }

        /// <summary>What a plan's built parts and progress are kept under: the plan's id for its first leg (as roads built before plans had several legs), the id and the leg's first node for the others.</summary>
        private static string LegKey(Plan plan)
        {
            var leg = plan.CurrentLegIndex;
            return leg <= 0 ? plan.Id : plan.Id + "@" + plan.NodeIdOf(true);
        }

        private static long Key(int x, int z)
        {
            return ((long)x << 32) ^ (uint)z;
        }

        /// <summary>Stations every 4 m along a centreline of points (the first point included), and its length.</summary>
        internal static List<RoadPoint> Stations(List<RoadPoint> line, out double walked)
        {
            var stations = new List<RoadPoint>();
            walked = 0;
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

            return stations;
        }

        /// <summary>The design heights of a road, one per station: the loaded ground where there is some, the survey (plus <paramref name="bias"/>) elsewhere, fitted within the grade limit and eased into an existing road at an end. Null on success, else why not.</summary>
        internal static string SolveDesign(World world, List<RoadPoint> line, List<RoadPoint> stations, double stationStep, double bias, out double[] solved)
        {
            solved = null;
            var ground = new double[stations.Count];
            for (var i = 0; i < stations.Count; i++)
            {
                int top, sg;
                var x = (int)Math.Floor(stations[i].X);
                var z = (int)Math.Floor(stations[i].Z);
                var s = Runway.SurfaceOf(world, x, z, out top);
                if (s >= 0)
                {
                    ground[i] = Runway.NaturalHeight(world, x, z, s);
                }
                else if (Survey.GroundAt(x, z, out sg))
                {
                    ground[i] = sg + bias;
                }
                else
                {
                    return "The ground round " + x + ", " + z + " is not known: survey it (or stand near it) first.";
                }
            }

            // an end that meets an existing road takes that road's height, eased in over RoadBlend.Length metres
            var meetsStart = RoadLayer.Load() && RoadLayer.IsRoad((int)Math.Floor(stations[0].X), (int)Math.Floor(stations[0].Z));
            var meetsEnd = RoadLayer.Ready && RoadLayer.IsRoad((int)Math.Floor(stations[stations.Count - 1].X), (int)Math.Floor(stations[stations.Count - 1].Z));
            var res = RoadMath.SolveProfile(ground, stationStep, RoadPlanner.MaxGrade, RoadPlanner.MaxChange, 1, 1.5);
            if (res == null && stations.Count > 80)
            {
                res = RoadMath.DesignProfile(ground, stationStep, RoadPlanner.MaxGrade); // too long to optimise: the heights are only held to the grade limit
            }

            if (res == null)
            {
                return "No profile fits within the grade limit (" + (int)(RoadPlanner.MaxGrade * 100) + " %): the ends are too far apart in height.";
            }

            if (meetsStart || meetsEnd)
            {
                RoadBlend.Ease(res, ground, stationStep, meetsStart, meetsEnd);
            }

            solved = res;
            return null;
        }

        /// <summary>A number a worksite has set aside for the road it is building (its undo journal is kept under it).</summary>
        internal static int Reserved;

        internal static int NextId()
        {
            Load();
            var id = Math.Max(1, Reserved + 1);
            foreach (var ids in built.Values)
            {
                foreach (var v in ids)
                {
                    id = Math.Max(id, v + 1);
                }
            }

            return id;
        }

        /// <summary>A road a worksite has finished: recorded as built under the journal number it set aside, so the plan reads as built and <c>tbm plan roadundo</c> takes it away.</summary>
        internal static void Register(Plan plan, int id)
        {
            Load();
            List<int> mine;
            if (!built.TryGetValue(LegKey(plan), out mine))
            {
                built[LegKey(plan)] = mine = new List<int>();
            }

            mine.Add(id);
            partStart[id] = 0;
            Save();
            ProjectRecords.MarkPlanBuilt(plan);
        }

        /// <summary>The design height at a chainage, between the two stations either side of it.</summary>
        /// <summary>The height the road is paved at: the design height put on the block grid (<see cref="RunwayMath.OnGrid"/>) by the grade round this point.</summary>
        internal static float PavingAt(double[] design, double step, double chainage)
        {
            const double half = RunwayMath.RampLength / 2;
            var grade = (HeightAt(design, step, chainage + half) - HeightAt(design, step, Math.Max(0, chainage - half))) / (half + Math.Min(half, chainage));
            return RunwayMath.OnGrid((float)HeightAt(design, step, chainage), (float)grade);
        }

        internal static double HeightAt(double[] design, double step, double chainage)
        {
            var pos = Math.Max(0, Math.Min(design.Length - 1, chainage / step));
            var lo = (int)Math.Floor(pos);
            var hi = Math.Min(design.Length - 1, lo + 1);
            return design[lo] + (design[hi] - design[lo]) * (pos - lo);
        }

        /// <summary>The road's columns with the tunnel mouths taken into account: nothing at or behind a face, and the pad in front of it (its level part paved).</summary>
        private static List<RoadColumn> WithPads(List<RoadColumn> cols, List<TieIn> ties, double halfWidth, double length)
        {
            if (ties.Count == 0)
            {
                return cols;
            }

            var all = new Dictionary<long, RoadColumn>();
            foreach (var c in cols)
            {
                if (!TieIns.Inside(ties, c.X, c.Z))
                {
                    all[Key(c.X, c.Z)] = c;
                }
            }

            foreach (var t in ties)
            {
                foreach (var at in t.Columns())
                {
                    float height;
                    bool paved;
                    if (t.Target(at.Key, at.Value, float.MaxValue / 2, out height, out paved))
                    {
                        var across = t.Across(at.Key, at.Value);
                        all[Key(at.Key, at.Value)] = new RoadColumn
                        {
                            X = at.Key, Z = at.Value, Chainage = t.AtEnd ? length - 0.001 : 0,
                            Offset = paved ? 0 : halfWidth + 0.5 + Math.Abs(across) - t.HalfWidth, Side = across < 0 ? -1 : 1
                        };
                    }
                }
            }

            return new List<RoadColumn>(all.Values);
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
            Survey.Follow(plan);
            if (plan.Status == "built" || (built.ContainsKey(LegKey(plan)) && !stages.ContainsKey(LegKey(plan))))
            {
                return plan.Name + " is built already.";
            }

            if (watched != null)
            {
                return "The game is still settling the last part: press again in a few seconds.";
            }

            var line = new List<RoadPoint> { new RoadPoint(plan.Start.x, 0, plan.Start.z) };
            foreach (var v in plan.LegVias)
            {
                line.Add(new RoadPoint(v.x, 0, v.z));
            }

            line.Add(new RoadPoint(plan.End.x, 0, plan.End.z));
            var halfWidth = (plan.Width > 0 ? plan.Width : 6f) / 2.0;
            var sigText = new System.Text.StringBuilder().Append(halfWidth);
            foreach (var pt in line)
            {
                sigText.Append(';').Append((int)pt.X).Append(',').Append((int)pt.Z);
            }

            var sig = sigText.ToString();
            Stage st;
            stages.TryGetValue(LegKey(plan), out st);
            if (st != null && st.Sig != sig)
            {
                return plan.Name + " was changed after part of it was built: undo that part first.";
            }

            double walked;
            var stations = Stations(line, out walked);
            var length = walked;
            var stationStep = walked / Math.Max(1, stations.Count - 1);
            if (st == null)
            {
                // the first press: the design heights for the whole road, from the loaded ground where there is some and the survey elsewhere
                double[] solved;
                var why = SolveDesign(world, line, stations, stationStep, RoadPlanner.SurveyBias(world, plan), out solved);
                if (why != null)
                {
                    return why;
                }

                st = new Stage { Sig = sig, Step = stationStep, Done = 0, Total = walked, Design = solved };
            }

            var design = st.Design;
            if (design.Length != stations.Count)
            {
                return plan.Name + " does not match its saved design: undo what is built, then build again.";
            }

            var ties = TieIns.For(world, plan, line, halfWidth);
            if (!TieIn.Pin(design, stationStep, ties, RoadPlanner.MaxGrade))
            {
                return plan.Name + ": the road is too short to get from the ground to the tunnel floor within the grade limit. Move the road's far end or the tunnel mouth.";
            }

            // the window: from where the last part ended, as far as the ground is loaded, at most WindowLength
            var c0 = st.Done;
            var cEnd = Math.Min(walked + 1, c0 + WindowLength);
            var limit = cEnd;
            var all = WithPads(RoadFootprint.Columns(line, halfWidth + SideReach), ties, halfWidth, walked);
            var surfaces = new Dictionary<long, int>();
            var tops = new Dictionary<long, int>();
            var natural = new Dictionary<long, float>();
            foreach (var c in all)
            {
                if (c.Chainage < c0 || c.Chainage >= cEnd)
                {
                    continue;
                }

                int top;
                var s = Runway.SurfaceOf(world, c.X, c.Z, out top);
                if (s < 0)
                {
                    if (c.Offset <= halfWidth + 1)
                    {
                        limit = Math.Min(limit, c.Chainage);
                    }

                    continue;
                }

                surfaces[Key(c.X, c.Z)] = s;
                tops[Key(c.X, c.Z)] = top;
                natural[Key(c.X, c.Z)] = Runway.NaturalHeight(world, c.X, c.Z, s);
            }

            if (limit < cEnd)
            {
                cEnd = Math.Floor(limit);
            }

            if (cEnd - c0 < MinWindow && cEnd <= walked)
            {
                var at = stations[Math.Min(stations.Count - 1, (int)(Math.Max(c0, limit) / stationStep))];
                return "The ground is not loaded round " + (int)at.X + ", " + (int)at.Z + ": stand there (or fly the drone there) and press again.";
            }

            var cols = new List<RoadColumn>();
            foreach (var c in all)
            {
                if (c.Chainage >= c0 && c.Chainage < cEnd)
                {
                    cols.Add(c);
                }
            }

            var owner = GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(player.entityId);
            var dirt = Block.GetBlockValue(Fill);
            var asphalt = Block.GetBlockValue(Paving);
            if (dirt.isair || asphalt.isair)
            {
                return "The blocks " + Fill + " / " + Paving + " were not found in this game.";
            }

            var haveRoads = RoadLayer.Load();
            var kept = 0;
            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            var finalTop = new Dictionary<long, int>();   // the paving or ground cell each column ends at, for the guard rails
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
                if (TieIns.TunnelStands(world, ties, c.X, c.Z))
                {
                    continue;
                }

                var dz = PavingAt(design, stationStep, c.Chainage);
                var onRoad = c.Offset <= halfWidth;
                float padHeight;
                bool padPaved;
                var onPad = TieIns.Target(ties, c.X, c.Z, natural[key], out padHeight, out padPaved);
                if (onPad && padPaved)
                {
                    dz = padHeight;
                }
                if (onRoad && haveRoads && RoadLayer.IsRoad(c.X, c.Z) && Math.Abs(dz - natural[key]) <= KeepWithin)
                {
                    kept++; // an existing road within a block of the design: it is the road, leave it (and what stands on it) as it is
                    finalTop[key] = (int)Math.Floor(natural[key] + 0.5f);
                    continue;
                }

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

                var target = onPad ? padHeight : (float)RoadFootprint.TargetHeight(dz, natural[key], c.Offset, halfWidth, SideSlope);
                if (onRoad && !onPad && Math.Abs(dz - surface) > RunwayMath.MaxCut)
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
                finalTop[key] = tcell;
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

            var rails = Rails ? PlaceRails(changes, cols, finalTop, surfaces, stations, stationStep, halfWidth) : 0;
            var id = Math.Max(1, Reserved + 1);
            foreach (var ids in built.Values)
            {
                foreach (var v in ids)
                {
                    id = Math.Max(id, v + 1);
                }
            }

            var list = new List<BlockChangeInfo>(changes.Values);
            list.Sort((p, q) => p.blockValueRef.BlockPosition.y.CompareTo(q.blockValueRef.BlockPosition.y)); // bottom up, as the undo does
            UndoJournal.Record(world, JournalBase + id, list);
            Apply(list, "build #" + id);
            UndoJournal.SaveDirty();
            List<int> mine;
            if (!built.TryGetValue(LegKey(plan), out mine))
            {
                built[LegKey(plan)] = mine = new List<int>();
            }

            mine.Add(id);
            partStart[id] = c0;
            var finished = cEnd > walked;
            if (finished)
            {
                stages.Remove(LegKey(plan));
            }
            else
            {
                st.Done = cEnd;
                stages[LegKey(plan)] = st;
            }

            Save();
            if (finished)
            {
                ProjectRecords.MarkPlanBuilt(plan);
            }

            Tbm.Log.Out($"Road #{id} ({plan.Name}): {(int)c0} to {(int)Math.Min(cEnd, walked)} of {(int)length} m, {paved} paved columns, {kept} existing road columns left alone, {rails} guard rails, {filled} filled, {cut} cut, {cleared} cleared, {list.Count} changed");
            var stats = paved + " columns of paving, " + filled + " blocks filled, " + cut + " cut, " + cleared + " cleared" + (kept > 0 ? ", " + kept + " existing road columns left as they were" : "") + (rails > 0 ? ", " + rails + " guard rails." : ".");
            if (finished)
            {
                return plan.Name + " built: " + (int)length + " m, " + stats + " tbm plan roadundo " + plan.Id + " puts the ground back.";
            }

            var next = stations[Math.Min(stations.Count - 1, (int)(cEnd / stationStep))];
            return plan.Name + ": " + (int)cEnd + " of " + (int)length + " m built (" + stats + ") Go on to " + (int)next.X + ", " + (int)next.Z + " and press BUILD ROAD again.";
        }

        /// <summary>A test setting (tbm runway rails off): guard rails are put along the paving where the ground beside it drops away.</summary>
        internal static bool Rails = true;

        // Guard rails: a one-metre rail on the paving's edge cell wherever the ground beside it is RoadRails.MinDrop or more blocks lower, laid along the road. They go into the same change list
        // as the paving, so the journal records them and the undo takes them away.
        private static int PlaceRails(Dictionary<Vector3i, BlockChangeInfo> changes, List<RoadColumn> cols, Dictionary<long, int> finalTop, Dictionary<long, int> surfaces,
            List<RoadPoint> stations, double stationStep, double halfWidth)
        {
            var rail = Block.GetBlockValue(RoadRails.BlockName);
            if (rail.isair)
            {
                return 0;
            }

            var offsets = new Dictionary<long, double>();
            foreach (var c in cols)
            {
                offsets[Key(c.X, c.Z)] = c.Offset;
            }

            var placed = 0;
            foreach (var c in cols)
            {
                int level;
                if (c.Offset > halfWidth || c.Offset <= halfWidth - 1 || !finalTop.TryGetValue(Key(c.X, c.Z), out level))
                {
                    continue;
                }

                var lowest = int.MaxValue;
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        double off;
                        var nk = Key(c.X + dx, c.Z + dz);
                        if ((dx == 0 && dz == 0) || !offsets.TryGetValue(nk, out off) || off <= halfWidth)
                        {
                            continue;
                        }

                        int h;
                        if (!finalTop.TryGetValue(nk, out h) && !surfaces.TryGetValue(nk, out h))
                        {
                            continue;
                        }

                        lowest = Math.Min(lowest, h);
                    }
                }

                if (lowest == int.MaxValue || !RoadRails.Needed(level, lowest))
                {
                    continue;
                }

                var i = Math.Max(0, Math.Min(stations.Count - 2, (int)(c.Chainage / stationStep)));
                var cell = new Vector3i(c.X, level + 1, c.Z);
                rail.rotation = (byte)RoadRails.Rotation(stations[i + 1].X - stations[i].X, stations[i + 1].Z - stations[i].Z);
                changes[cell] = new BlockChangeInfo(cell, rail, MarchingCubes.DensityAir);
                placed++;
            }

            return placed;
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
        internal static void Apply(List<BlockChangeInfo> all, string label, bool paving = true)
        {
            Hold();
            if (paving)
            {
                BreakTopSoil(all);
            }

            NoteMapChunks(all);

            Send(all);
            Watch(all, label);
        }

        // The grass look of the ground is not the block: the game draws a top-soil layer over every terrain column whose flag is not broken, from the column's original terrain height up, and
        // it breaks the flag only when a terrain block is set at or above the column's highest block (GameManager.SetBlocksRPC). Paving set while the plants over the old ground still stand
        // is below that height, so the flag stayed and grass showed through the asphalt (seen 2026-12-17). The flag is broken here for each column that gets terrain, before the cells are sent so the new mesh has it.
        private static void BreakTopSoil(List<BlockChangeInfo> list)
        {
            var world = GameManager.Instance.World;
            var seen = new HashSet<long>();
            foreach (var c in list)
            {
                if (c.blockValue.isair)
                {
                    continue;
                }

                var p = c.blockValueRef.BlockPosition;
                if (!seen.Add(Key(p.x, p.z)))
                {
                    continue;
                }

                var chunk = world.GetChunkFromWorldPos(p) as Chunk;
                if (chunk != null)
                {
                    chunk.SetTopSoilBroken(World.toBlockXZ(p.x), World.toBlockXZ(p.z));
                }
            }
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

        // The game refreshes the map's ground colours (the player's map database) for the 9 x 9 chunks round the player only when the player steps into another chunk, so a new road or runway
        // stayed out of the map (the terminal map reads that database) until the player had walked on. The chunks the cells were set in are put into it again for a few seconds, while the
        // game settles them, so the map shows the work as it is done (also for chunks beyond that ring, which the game's own map would not have shown yet).
        private static readonly Dictionary<long, float> mapChunks = new Dictionary<long, float>();
        private static float mapNext;

        private static void NoteMapChunks(List<BlockChangeInfo> list)
        {
            foreach (var c in list)
            {
                var p = c.blockValueRef.BlockPosition;
                mapChunks[WorldChunkCache.MakeChunkKey(World.toChunkXZ(p.x), World.toChunkXZ(p.z))] = Time.time + 15f;
            }
        }

        private static void RefreshMap()
        {
            if (mapChunks.Count == 0 || Time.time < mapNext)
            {
                return;
            }

            mapNext = Time.time + 1f;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            var db = me != null && me.ChunkObserver != null ? me.ChunkObserver.mapDatabase : null;
            if (db == null)
            {
                mapChunks.Clear();
                return;
            }

            var done = new List<long>();
            int chunks = 0, changed = 0;
            foreach (var kv in mapChunks)
            {
                var x = WorldChunkCache.extractX(kv.Key);
                var z = WorldChunkCache.extractZ(kv.Key);
                var chunk = world.GetChunkSync(x, z) as Chunk;
                if (chunk != null && !chunk.NeedsDecoration)
                {
                    var fresh = chunk.GetMapColors();
                    var old = db.Contains(kv.Key) ? db.GetMapColors(kv.Key) : null;
                    var diff = 0;
                    for (var i = 0; i < fresh.Length; i++)
                    {
                        if (old == null || old[i] != fresh[i])
                        {
                            diff++;
                        }
                    }

                    if (diff > 0)
                    {
                        db.Add(x, z, fresh);
                        chunks++;
                        changed += diff;
                    }
                }

                if (Time.time > kv.Value)
                {
                    done.Add(kv.Key);
                }
            }

            foreach (var k in done)
            {
                mapChunks.Remove(k);
            }

            if (chunks > 0)
            {
                Tbm.Log.Out($"Map colours refreshed: {chunks} chunk(s), {changed} colours changed");
            }
        }

        public static void Tick()
        {
            RefreshMap();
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
            List<int> ids;
            if (world == null || plan == null || !built.TryGetValue(LegKey(plan), out ids))
            {
                return "No built road.";
            }

            int same = 0, blockChanged = 0, densityChanged = 0;
            foreach (var id in ids)
            {
                var map = UndoJournal.Get(JournalBase + id);
                Func<Vector3i, string> show = p =>
                {
                    UndoJournal.Entry e;
                    return map.TryGetValue(p, out e) ? (e.PlacedRaw == 0 ? "air" : "blk") + e.PlacedDensity + "(was " + e.OldDensity + ")" : "-";
                };
                foreach (var kv in map)
                {
                    if (world.GetChunkFromWorldPos(kv.Key) == null)
                    {
                        continue; // not loaded: reads as air, which is not a change
                    }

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
            }

            return "Road check: " + same + " as placed, " + blockChanged + " with another block, " + densityChanged + " with another density.";
        }

        /// <summary>Puts back the cells of a built road that hold another block than the build placed (a diagnostic).</summary>
        public static string Repair(Plan plan)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            Load();
            List<int> ids;
            if (world == null || plan == null || !built.TryGetValue(LegKey(plan), out ids))
            {
                return "No built road.";
            }

            var fix = new List<BlockChangeInfo>();
            foreach (var id in ids)
            {
                foreach (var kv in UndoJournal.Get(JournalBase + id))
                {
                    if (world.GetChunkFromWorldPos(kv.Key) != null)
                    {
                        var bv = new BlockValue(kv.Value.PlacedRaw);
                        fix.Add(new BlockChangeInfo(kv.Key, bv, kv.Value.PlacedDensity));
                    }
                }
            }

            fix.Sort((p, q) => p.blockValueRef.BlockPosition.y.CompareTo(q.blockValueRef.BlockPosition.y));
            if (fix.Count > 0)
            {
                Apply(fix, "repair"); // every placed cell again, and the top soil broken, which a road built before that was done still lacks
            }

            return "Road repair: " + fix.Count + " cells set again (in the loaded ground).";
        }

        public static string Undo(Plan plan)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || plan == null)
            {
                return "No world or no plan.";
            }

            Load();
            List<int> ids;
            if (!built.TryGetValue(LegKey(plan), out ids))
            {
                return plan.Name + " has no built road to undo.";
            }

            if (watched != null)
            {
                return "The game is still settling the last part: press again in a few seconds.";
            }

            int restored = 0, changedSince = 0, partsDone = 0;
            string where = null;
            Stage open;
            stages.TryGetValue(LegKey(plan), out open);
            var restoredList = new List<BlockChangeInfo>();
            var pending = new Dictionary<Vector3i, uint>(); // what a later part's undo already sets, which an earlier part's undo must see as the cell's content
            var undone = new List<int>();
            for (var n = ids.Count - 1; n >= 0; n--)
            {
                var id = ids[n];
                var cells = new List<KeyValuePair<Vector3i, UndoJournal.Entry>>(UndoJournal.Get(JournalBase + id));
                var missing = cells.FindIndex(kv => world.GetChunkFromWorldPos(kv.Key) == null);
                if (missing >= 0)
                {
                    // this part's ground is not all loaded: it stays, and the next press takes it (an unfinished road is undone from its far end back, so no gap is left)
                    where = cells[missing].Key.x + ", " + cells[missing].Key.z;
                    if (open != null)
                    {
                        break;
                    }

                    continue;
                }

                undone.Add(id);
                cells.Sort((x, y) => x.Key.y.CompareTo(y.Key.y)); // bottom up: the ground comes back first, then what stood on it
                foreach (var kv in cells)
                {
                    uint nowRaw;
                    if (!pending.TryGetValue(kv.Key, out nowRaw))
                    {
                        nowRaw = world.GetBlock(kv.Key).rawData;
                    }

                    if (nowRaw == kv.Value.OldRaw && nowRaw != kv.Value.PlacedRaw)
                    {
                        restored++; // the game put it back itself (the rest of a tree comes with its trunk)
                        continue;
                    }

                    if (nowRaw != kv.Value.PlacedRaw)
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
                    restoredList.Add(new BlockChangeInfo(kv.Key, bv, kv.Value.OldDensity));
                    pending[kv.Key] = kv.Value.OldRaw;
                    restored++;
                }

                partsDone++;
            }

            if (undone.Count == 0)
            {
                return "The road's ground is not loaded round " + where + ": stand there (or fly the drone there) and press again.";
            }

            Apply(restoredList, "undo of " + undone.Count + " part(s)", false);
            double earliest = double.MaxValue;
            foreach (var id in undone)
            {
                ids.Remove(id);
                UndoJournal.Discard(JournalBase + id);
                double from;
                earliest = Math.Min(earliest, partStart.TryGetValue(id, out from) ? from : 0);
                partStart.Remove(id);
            }

            if (ids.Count > 0)
            {
                if (open != null)
                {
                    open.Done = earliest; // the road is built up to where the undone parts began
                }

                Save();
                Tbm.Log.Out($"Road ({plan.Name}) undone in part: {undone.Count} part(s), {restored} blocks restored, {ids.Count} part(s) left");
                return plan.Name + ": " + undone.Count + " part(s) undone, " + ids.Count + " left. Go to " + where + " (the ground there was not loaded) and press again.";
            }

            built.Remove(LegKey(plan));
            stages.Remove(LegKey(plan));
            Save();
            ProjectRecords.ReopenPlan(plan);
            Tbm.Log.Out($"Road ({plan.Name}) undone: {partsDone} part(s), {restored} blocks restored, {changedSince} changed since");
            return plan.Name + " undone: " + restored + " blocks put back" + (changedSince > 0 ? ", " + changedSince + " left as they are (changed since)" : "") + ".";
        }
    }
}

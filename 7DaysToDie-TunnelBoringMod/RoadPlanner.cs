using System;
using System.Collections.Generic;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>The game side of the surface route search (Slice 4): reads the ground heights from the loaded world or the survey, runs <see cref="RoadSearch"/> for the plan's current leg,
    /// stores the bends it found as the leg's vias (so the map draws the road), and says how steep, how bendy and how much cut and fill it came to.</summary>
    internal static class RoadPlanner
    {
        public const double MaxGrade = 0.12;
        public const double MinRadius = 30;
        public const double MaxChange = 0.03;   // the most the grade may change from one 4 m station to the next
        public const double ViaTolerance = 6;

        public const double DefaultBias = 1.0;

        /// <summary>The survey keeps the lowest height of each 8 x 8 cell, which sits below the true ground (about a block on the one plan measured); a road that runs from loaded chunks onto survey-only ground would
        /// see a step there. Measured here as the average of (world minus survey) over the loaded columns round the plan, and the default when too few pairs are found.</summary>
        internal static double SurveyBias(World world, Plan plan)
        {
            return SurveyBias(world, plan.Start.x, plan.Start.z, plan.End.x, plan.End.z);
        }

        internal static double SurveyBias(World world, int sx, int sz, int ex, int ez)
        {
            var x0 = Math.Min(sx, ex) - 64;
            var x1 = Math.Max(sx, ex) + 64;
            var z0 = Math.Min(sz, ez) - 64;
            var z1 = Math.Max(sz, ez) + 64;
            var stride = Math.Max(8, (int)Math.Ceiling(Math.Sqrt((double)(x1 - x0) * (z1 - z0) / 3000.0)));
            double sum = 0;
            var pairs = 0;
            for (var x = x0; x <= x1; x += stride)
            {
                for (var z = z0; z <= z1; z += stride)
                {
                    int h;
                    if (Survey.GroundAt(x, z, out h) && world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) != null)
                    {
                        sum += world.GetHeightAt(x + 0.5f, z + 0.5f) - h;
                        pairs++;
                    }
                }
            }

            return pairs >= 20 ? Math.Max(0, Math.Min(3, sum / pairs)) : DefaultBias;
        }

        /// <summary>Works a found path out into runs (road and tunnel), with the corners rounded and the pins kept, and prices it: the real cut and fill of each road run, the tunnel's bore.</summary>
        private static RoadAlt Evaluate(World world, Plan plan, string name, RoadResult found, RoadCostWeights searched, RoadCostWeights standard, double bias, List<RoadPoint> pins)
        {
            var width = plan.Width > 0 ? plan.Width : 6f;
            var alt = new RoadAlt { Name = name, Found = found, Searched = searched, Pins = pins };
            var from = 0;
            for (var i = 1; i <= found.SegmentTunnel.Count; i++)
            {
                var edge = i == found.SegmentTunnel.Count;
                if (!edge && found.SegmentTunnel[i] == found.SegmentTunnel[from])
                {
                    continue;
                }

                var run = new RoadRun { Tunnel = found.SegmentTunnel[from] };
                var raw = found.Path.GetRange(from, i + 1 - from);
                for (var k = 1; k < raw.Count; k++)
                {
                    run.Length += Math.Sqrt((raw[k].X - raw[k - 1].X) * (raw[k].X - raw[k - 1].X) + (raw[k].Z - raw[k - 1].Z) * (raw[k].Z - raw[k - 1].Z));
                }

                int tight;
                run.Shaped = Shape(raw, pins, run.Tunnel, from > 0, i < found.SegmentTunnel.Count, out tight);
                alt.Tight += tight;
                if (run.Tunnel)
                {
                    alt.TunnelLength += run.Length;
                    alt.Breakdown.Add(RoadCostBreakdown.OfTunnel(run.Length, standard));
                }
                else
                {
                    alt.RoadLength += run.Length;
                    double cut, fill;
                    CutFillAlong(world, run.Shaped, bias, width, out cut, out fill);
                    alt.Breakdown.Add(RoadCostBreakdown.OfRoad(run.Length, width, cut, fill));
                }

                alt.Runs.Add(run);
                foreach (var pt in run.Shaped)
                {
                    alt.Shown.Add(pt);
                }

                from = i;
            }

            alt.Length = alt.RoadLength + alt.TunnelLength;
            alt.Reused = found.ReusedLength;
            var reusedShare = alt.RoadLength > 0 ? Math.Min(1, alt.Reused / alt.RoadLength) : 0;
            var b = alt.Breakdown;
            var roadPrice = b.Cut * standard.CutPerBlock + b.Fill * standard.FillPerBlock + b.Paving * standard.PavingPerBlock;
            alt.Price = roadPrice * (1 - reusedShare * (1 - standard.ExistingRoadFactor)) + b.Tunnel * standard.TunnelPerBlock + b.Portals * standard.PortalCost;
            return alt;
        }

        /// <summary>Lays an alternative on the plan's leg: a plain road is the leg's vias; with tunnels the leg is cut into road and tunnel legs with a node at each portal. False when the leg is built.</summary>
        private static bool Apply(World world, Plan plan, int legIndex, RoadAlt alt)
        {
            var width = plan.Width > 0 ? plan.Width : 6f;
            if (!alt.Runs.Exists(r => r.Tunnel))
            {
                var vias = new List<ChainPoint>();
                var shaped = alt.Runs[0].Shaped;
                for (var k = 1; k < shaped.Count - 1; k++)
                {
                    vias.Add(MakeVia(world, shaped[k], alt.Pins));
                }

                return ProjectRecords.SetPlanVias(plan, legIndex, vias);
            }

            var parts = new List<PlanChain.LegSpec>();
            foreach (var run in alt.Runs)
            {
                var spec = new PlanChain.LegSpec { Mode = run.Tunnel ? ChainLeg.Tunnel : ChainLeg.Road, Width = run.Tunnel ? 0f : width };
                for (var k = 1; k < run.Shaped.Count - 1; k++)
                {
                    spec.Vias.Add(MakeVia(world, run.Shaped[k], alt.Pins));
                }

                var end = run.Shaped[run.Shaped.Count - 1];
                var ex = (int)Math.Round(end.X);
                var ez = (int)Math.Round(end.Z);
                spec.To = new ChainPoint(ex, Survey.GroundHeight(world, ex + 0.5f, ez + 0.5f), ez);
                parts.Add(spec);
            }

            return ProjectRecords.SplitLeg(plan, legIndex, parts);
        }

        private static ChainPoint MakeVia(World world, RoadPoint p, List<RoadPoint> pins)
        {
            var vx = (int)Math.Round(p.X);
            var vz = (int)Math.Round(p.Z);
            var via = new ChainPoint(vx, Survey.GroundHeight(world, vx + 0.5f, vz + 0.5f), vz);
            return IsPin(pins, p) ? via.AsPinned() : via;
        }

        /// <summary>What the player is told about an alternative: its make-up, its price, and the other routes there are to switch to.</summary>
        private static string Describe(Plan plan, int legIndex, int index)
        {
            var alt = RoadAlts.Alts[index];
            var std = RoadAlts.Standard;
            var sb = new StringBuilder();
            sb.Append(plan.Name).Append(": ").Append(alt.Name).Append(" route (").Append(index + 1).Append(" of ").Append(RoadAlts.Alts.Count).Append("): ");
            if (alt.TunnelLength > 0)
            {
                sb.Append((int)Math.Round(alt.RoadLength)).Append(" m of road and ").Append((int)Math.Round(alt.TunnelLength)).Append(" m of tunnel in ").Append(alt.Runs.Count).Append(" legs");
            }
            else
            {
                sb.Append("road of ").Append((int)Math.Round(alt.RoadLength)).Append(" m");
            }

            sb.Append("; ").Append(alt.Breakdown.Text(std)).Append(", priced ").Append((int)Math.Round(alt.Price)).Append(" with the existing roads");
            if (alt.Reused >= 10)
            {
                sb.Append(" (").Append((int)Math.Round(alt.Reused)).Append(" m of it on existing roads or trails)");
            }

            sb.Append(". Corners rounded to ").Append((int)MinRadius).Append(" m arcs").Append(alt.Tight > 0 ? "; " + alt.Tight + " had no room and are tighter" : "").Append('.');
            if (alt.TunnelLength > 0)
            {
                sb.Append(" Select a tunnel leg and press PLAN ROUTE to work out its routes.");
            }

            if (RoadAlts.Alts.Count > 1)
            {
                sb.Append(" All: ");
                for (var i = 0; i < RoadAlts.Alts.Count; i++)
                {
                    var a = RoadAlts.Alts[i];
                    sb.Append(i > 0 ? "; " : "").Append(a.Name).Append(' ').Append((int)Math.Round(a.Length)).Append(" m, price ").Append((int)Math.Round(a.Price));
                }

                sb.Append(". The arrows beside the route name switch between them, or click a line; then USE ROUTE.");
            }

            return sb.ToString();
        }

        /// <summary>Lays another of the routes worked out by the last PLAN ROUTE on this plan: the plan goes back to how it was before that, and the route is laid on it.</summary>
        public static string Select(Plan plan, int index)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || plan == null || !RoadAlts.For(plan) || index < 0 || index >= RoadAlts.Alts.Count)
            {
                return "No routes worked out for this plan: press PLAN ROUTE.";
            }

            if (RoadAlts.Sig(plan) != RoadAlts.AppliedSig)
            {
                RoadAlts.Clear();
                return "The plan was changed since the routes were worked out: press PLAN AGAIN.";
            }

            if (plan.Chain.Legs.Exists(l => l.Status != ChainLeg.Draft) || PlanActions.Started(plan))
            {
                return "Part of " + plan.Name + " is already chosen, being dug or built: undo it before laying another route.";
            }

            var fields = new List<string[]>();
            foreach (var line in RoadAlts.Snapshot)
            {
                fields.Add(line.Split('\t'));
            }

            var back = PlanChain.FromLines(fields);
            if (back == null)
            {
                return "The plan could not be put back to how it was: press PLAN AGAIN.";
            }

            plan.ReplaceChain(back);
            plan.CurrentLeg = RoadAlts.LegIndex;
            if (!Apply(world, plan, RoadAlts.LegIndex, RoadAlts.Alts[index]))
            {
                return "That leg is built.";
            }

            RoadAlts.Active = index;
            RoadAlts.AppliedSig = RoadAlts.Sig(plan);
            return "LAID. " + Describe(plan, RoadAlts.LegIndex, index);
        }

        /// <summary>The ways a road is searched for: what each weighs, as a change to the standard prices.</summary>
        private sealed class Objective
        {
            public string Name;
            public RoadCostWeights Weights;
            public bool Tunnels;
        }

        private static List<Objective> Objectives(RoadCostWeights std)
        {
            var list = new List<Objective>();
            list.Add(new Objective { Name = "Cheapest", Weights = std, Tunnels = true });

            var shortest = std.Copy();           // the least road: earthwork is free, steep ground hardly matters (the grade limit still holds), an existing road no cheaper, no tunnel
            shortest.CutPerBlock = shortest.FillPerBlock = 0;
            shortest.SteepnessPenalty = 0.2;
            shortest.ExistingRoadFactor = 1;
            list.Add(new Objective { Name = "Shortest", Weights = shortest, Tunnels = false });

            var direct = shortest.Copy();        // the least distance, tunnels allowed: a metre of tunnel counts as little more than a metre of road
            direct.TunnelPerBlock = 1.3 * direct.SurfacePerMetre / direct.TunnelArea;
            list.Add(new Objective { Name = "Direct", Weights = direct, Tunnels = true });

            var flattest = std.Copy();           // the least ground moved: cut and fill five times as dear, steep ground twice as bad
            flattest.CutPerBlock *= 5;
            flattest.FillPerBlock *= 5;
            flattest.SteepnessPenalty = 4;
            flattest.ExistingRoadFactor = 0.5;
            list.Add(new Objective { Name = "Flattest", Weights = flattest, Tunnels = true });

            var roads = std.Copy();              // along the generator's roads and trails as far as they go
            roads.ExistingRoadFactor = 0.03;
            list.Add(new Objective { Name = "Roads", Weights = roads, Tunnels = true });
            return list;
        }

        private const double Spacing = 4;

        /// <summary>The weights for a road of this width.</summary>
        internal static RoadCostWeights WeightsFor(double width)
        {
            return new RoadCostWeights { Width = width };
        }

        /// <summary>Cut and fill in blocks along a corner-to-corner line, from the ground sampled every 4 blocks and the design profile solved over it.</summary>
        private static void CutFillAlong(World world, List<RoadPoint> line, double bias, double width, out double cut, out double fill)
        {
            var ground = new List<double>();
            int loadedSamples = 0, surveySamples = 0, bothSamples = 0;
            double biasSum = 0;
            for (var i = 1; i < line.Count; i++)
            {
                var a = line[i - 1];
                var b = line[i];
                var len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
                var n = Math.Max(1, (int)Math.Round(len / Spacing));
                for (var k = (i == 1 ? 0 : 1); k <= n; k++)
                {
                    var t = k / (double)n;
                    var sx = (float)(a.X + (b.X - a.X) * t);
                    var sz = (float)(a.Z + (b.Z - a.Z) * t);
                    var bx = UnityEngine.Mathf.FloorToInt(sx);
                    var bz = UnityEngine.Mathf.FloorToInt(sz);
                    int sh;
                    var loaded = world.GetChunkFromWorldPos(new Vector3i(bx, 64, bz)) != null;
                    ground.Add(!loaded && Survey.GroundAt(bx, bz, out sh) ? sh + bias : Survey.GroundHeight(world, sx, sz));
                    if (world.GetChunkFromWorldPos(new Vector3i(bx, 64, bz)) != null)
                    {
                        loadedSamples++;
                        if (Survey.GroundAt(bx, bz, out sh))
                        {
                            bothSamples++;
                            biasSum += world.GetHeightAt(sx, sz) - sh;
                        }
                    }
                    else
                    {
                        surveySamples++;
                    }
                }
            }

            var g = ground.ToArray();
            double rough = 0;
            for (var i = 1; i < g.Length; i++)
            {
                rough += Math.Abs(g[i] - g[i - 1]);
            }

            Tbm.Log.Out("Road ground: " + g.Length + " samples, " + loadedSamples + " from loaded chunks, " + surveySamples + " from the survey; where both exist the world is " + (bothSamples > 0 ? (biasSum / bothSamples).ToString("0.00") : "n/a") + " blocks above the survey's lowest of 8 x 8 (" + bothSamples + " pairs on the road; " + bias.ToString("0.00") + " added to survey-only heights); mean step between samples " + (g.Length > 1 ? (rough / (g.Length - 1)).ToString("0.00") : "0") + " blocks.");
            var design = RoadMath.SolveProfile(g, Spacing, MaxGrade, MaxChange, 1, 1.5) ?? RoadMath.DesignProfile(g, Spacing, MaxGrade);
            RoadMath.CutFill(g, design, Spacing, width, out cut, out fill);
        }

        private static bool IsPin(List<RoadPoint> pins, RoadPoint p)
        {
            foreach (var pin in pins)
            {
                if (Math.Abs(pin.X - p.X) < 0.5 && Math.Abs(pin.Z - p.Z) < 0.5)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A path simplified and, for a road, its corners rounded, with the pins kept as points of it: each piece between two pins is shaped on its own.</summary>
        private static List<RoadPoint> Shape(List<RoadPoint> run, List<RoadPoint> pins, bool tunnel, bool mouthBefore, bool mouthAfter, out int tight)
        {
            tight = 0;
            var result = new List<RoadPoint>();
            var from = 0;
            for (var i = 1; i < run.Count; i++)
            {
                if (i < run.Count - 1 && !IsPin(pins, run[i]))
                {
                    continue;
                }

                var simple = RoadSearch.SimplifyToMouths(run.GetRange(from, i + 1 - from), ViaTolerance, mouthBefore && from == 0, mouthAfter && i == run.Count - 1);
                int t = 0;
                var shaped = tunnel ? simple : RoadSearch.Fillet(simple, MinRadius, 22.5, out t);
                tight += t;
                if (result.Count > 0)
                {
                    shaped.RemoveAt(0);
                }

                result.AddRange(shaped);
                from = i;
            }

            return result;
        }

        /// <summary>The search from START through each pin in turn to END (each stretch searched on its own); the pieces are joined. A stretch that fails fails the plan, and says between which points.</summary>
        private static RoadResult FindThrough(RoadQuery q, List<RoadPoint> pins)
        {
            if (pins.Count == 0)
            {
                return RoadSearch.Find(q);
            }

            var stops = new List<int[]> { new[] { q.StartX, q.StartZ } };
            foreach (var pin in pins)
            {
                stops.Add(new[] { (int)Math.Round(pin.X), (int)Math.Round(pin.Z) });
            }

            stops.Add(new[] { q.EndX, q.EndZ });
            var total = new RoadResult();
            for (var i = 1; i < stops.Count; i++)
            {
                var r = RoadSearch.Find(q.Between(stops[i - 1][0], stops[i - 1][1], stops[i][0], stops[i][1]));
                if (r.Failure != null)
                {
                    total.Failure = "Between " + (i == 1 ? "the START" : "pin " + (i - 1)) + " and " + (i == stops.Count - 1 ? "the END" : "pin " + i) + ": " + r.Failure;
                    return total;
                }

                total.Path.AddRange(i == 1 ? r.Path : r.Path.GetRange(1, r.Path.Count - 1));
                total.SegmentTunnel.AddRange(r.SegmentTunnel);
                total.Cost += r.Cost;
                total.Length += r.Length;
                total.ReusedLength += r.ReusedLength;
                total.Expanded += r.Expanded;
            }

            return total;
        }

        public static string Plan(Plan plan)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || plan == null || !plan.HasEnd)
            {
                return "The plan needs an END first.";
            }

            if (plan.Kind != ChainLeg.Road)
            {
                return plan.Name + " is not a road: set its mode first (tbm plan mode <plan> road).";
            }

            var legIndex = plan.CurrentLegIndex;
            Survey.Follow(plan);
            var bias = SurveyBias(world, plan);
            int bx0, bx1, bz0, bz1;
            Survey.Box(plan, out bx0, out bx1, out bz0, out bz1);
            var haveRoads = RoadLayer.Load();
            var q = new RoadQuery
            {
                OnRoad = haveRoads ? (Func<int, int, bool>)RoadLayer.IsRoad : null,
                HasWindow = true,
                WindowMinX = bx0,
                WindowMaxX = bx1,
                WindowMinZ = bz0,
                WindowMaxZ = bz1,
                StartX = plan.Start.x,
                StartZ = plan.Start.z,
                EndX = plan.End.x,
                EndZ = plan.End.z,
                MaxGrade = MaxGrade,
                MinRadius = MinRadius,
                AllowTunnels = true,
                Weights = WeightsFor(plan.Width > 0 ? plan.Width : 6),
                Ground = (x, z) =>
                {
                    int h;
                    if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) != null)
                    {
                        return world.GetHeightAt(x + 0.5f, z + 0.5f);
                    }

                    return Survey.GroundAt(x, z, out h) ? h + bias : double.NaN;
                },
                Extra = (x, z) =>
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) == null)
                    {
                        int sg;
                        return Survey.GroundAt(x, z, out sg) && Survey.SurfaceHazard(x, z, sg) ? double.PositiveInfinity : 0;
                    }

                    var top = (int)world.GetHeightAt(x + 0.5f, z + 0.5f);
                    if (Survey.SurfaceHazard(x, z, top))
                    {
                        return double.PositiveInfinity;
                    }

                    return world.IsWater(new Vector3i(x, top, z)) || world.IsWater(new Vector3i(x, top + 1, z)) ? double.PositiveInfinity : 0;
                },
            };

            var pins = new List<RoadPoint>();
            foreach (var v in plan.Chain.Legs[legIndex].Vias)
            {
                if (v.Pinned)
                {
                    pins.Add(new RoadPoint(v.X, v.Y, v.Z));
                }
            }

            var standard = q.Weights;
            var alts = new List<RoadAlt>();
            foreach (var objective in Objectives(standard))
            {
                var search = q.Copy();
                search.Weights = objective.Weights;
                search.AllowTunnels = objective.Tunnels;
                var found = FindThrough(search, pins);
                if (found.Failure != null)
                {
                    if (alts.Count == 0)
                    {
                        var strip = Survey.AreaOf(plan) as SurveyCorridor;
                        return found.Failure + (strip != null ? " Only the surveyed strip, " + (int)Math.Round(strip.HalfWidth) + " m either side of the line, is known: a wider survey (more side lanes) gives the road room to go round or through." : "");
                    }

                    continue;
                }

                var alt = Evaluate(world, plan, objective.Name, found, objective.Weights, standard, bias, pins);
                if (alts.Exists(a => Math.Abs(a.Length - alt.Length) < 3 && Math.Abs(a.Reused - alt.Reused) < 3 && Math.Abs(a.TunnelLength - alt.TunnelLength) < 3))
                {
                    continue;   // the same road as one already kept
                }

                alts.Add(alt);
            }

            var snapshot = plan.Chain.ToLines(plan.Id);
            RoadAlts.Clear();
            if (!Apply(world, plan, legIndex, alts[0]))
            {
                return "That leg is built.";
            }

            RoadAlts.PlanId = plan.Id;
            RoadAlts.LegIndex = legIndex;
            RoadAlts.Snapshot = snapshot;
            RoadAlts.Alts.AddRange(alts);
            RoadAlts.Active = 0;
            RoadAlts.Standard = standard;
            RoadAlts.AppliedSig = RoadAlts.Sig(plan);
            return Describe(plan, legIndex, 0);
        }
    }
}

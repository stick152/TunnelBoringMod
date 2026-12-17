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
            var x0 = Math.Min(plan.Start.x, plan.End.x) - 64;
            var x1 = Math.Max(plan.Start.x, plan.End.x) + 64;
            var z0 = Math.Min(plan.Start.z, plan.End.z) - 64;
            var z1 = Math.Max(plan.Start.z, plan.End.z) + 64;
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

        /// <summary>The search had to bore through the ground: the leg is cut into road legs and tunnel legs, with a node at each portal. The tunnel legs are then planned and dug as any tunnel (PLAN ROUTE on them).</summary>
        private static string PlanWithTunnels(World world, Plan plan, int legIndex, RoadResult found, RoadCostWeights weights, double bias)
        {
            var width = plan.Width > 0 ? plan.Width : 6f;
            var parts = new List<PlanChain.LegSpec>();
            var lengths = new List<double>();
            var modes = new List<bool>();
            var from = 0;
            double tunnelLength = 0, roadLength = 0;
            var breakdown = new RoadCostBreakdown();
            for (var i = 1; i <= found.SegmentTunnel.Count; i++)
            {
                var edge = i == found.SegmentTunnel.Count;
                if (!edge && found.SegmentTunnel[i] == found.SegmentTunnel[from])
                {
                    continue;
                }

                var isTunnel = found.SegmentTunnel[from];
                var run = found.Path.GetRange(from, i + 1 - from);
                double length = 0;
                for (var k = 1; k < run.Count; k++)
                {
                    length += Math.Sqrt((run[k].X - run[k - 1].X) * (run[k].X - run[k - 1].X) + (run[k].Z - run[k - 1].Z) * (run[k].Z - run[k - 1].Z));
                }

                var simple = RoadSearch.Simplify(run, ViaTolerance);
                int tight;
                var shaped = isTunnel ? simple : RoadSearch.Fillet(simple, MinRadius, 22.5, out tight);
                var spec = new PlanChain.LegSpec { Mode = isTunnel ? ChainLeg.Tunnel : ChainLeg.Road, Width = isTunnel ? 0f : width };
                for (var k = 1; k < shaped.Count - 1; k++)
                {
                    var vx = (int)Math.Round(shaped[k].X);
                    var vz = (int)Math.Round(shaped[k].Z);
                    spec.Vias.Add(new ChainPoint(vx, Survey.GroundHeight(world, vx + 0.5f, vz + 0.5f), vz));
                }

                var end = run[run.Count - 1];
                var ex = (int)Math.Round(end.X);
                var ez = (int)Math.Round(end.Z);
                spec.To = new ChainPoint(ex, Survey.GroundHeight(world, ex + 0.5f, ez + 0.5f), ez);
                parts.Add(spec);
                lengths.Add(length);
                modes.Add(isTunnel);
                if (isTunnel)
                {
                    tunnelLength += length;
                    breakdown.Add(RoadCostBreakdown.OfTunnel(length, weights));
                }
                else
                {
                    roadLength += length;
                    double cut, fill;
                    CutFillAlong(world, shaped, bias, width, out cut, out fill);
                    breakdown.Add(RoadCostBreakdown.OfRoad(length, width, cut, fill));
                }

                from = i;
            }

            if (!ProjectRecords.SplitLeg(plan, legIndex, parts))
            {
                return "That leg is built.";
            }

            var sb = new StringBuilder();
            sb.Append(plan.Name).Append(": ").Append((int)Math.Round(roadLength)).Append(" m of road and ").Append((int)Math.Round(tunnelLength)).Append(" m of tunnel in ").Append(parts.Count).Append(" legs: ");
            for (var i = 0; i < parts.Count; i++)
            {
                sb.Append(i > 0 ? ", " : "").Append("leg ").Append(legIndex + i + 1).Append(' ').Append(modes[i] ? "tunnel " : "road ").Append((int)Math.Round(lengths[i])).Append(" m");
            }

            sb.Append(". Whole plan ").Append(breakdown.Text(weights)).Append(". Select a tunnel leg and press PLAN ROUTE to work out its routes; the road legs are built with BUILD ROAD.");
            return sb.ToString();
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
            var q = new RoadQuery
            {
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

            var found = RoadSearch.Find(q);
            if (found.Failure != null)
            {
                return found.Failure;
            }

            if (found.SegmentTunnel.Contains(true))
            {
                return PlanWithTunnels(world, plan, legIndex, found, q.Weights, bias);
            }

            var simple = RoadSearch.Simplify(found.Path, ViaTolerance);
            int tight;
            var rounded = RoadSearch.Fillet(simple, MinRadius, 22.5, out tight);
            var vias = new List<Vector3i>();
            for (var i = 1; i < rounded.Count - 1; i++)
            {
                var vx = (int)Math.Round(rounded[i].X);
                var vz = (int)Math.Round(rounded[i].Z);
                vias.Add(new Vector3i(vx, Survey.GroundHeight(world, vx + 0.5f, vz + 0.5f), vz));
            }

            if (!ProjectRecords.SetPlanVias(plan, legIndex, vias))
            {
                return "That leg is built.";
            }

            var line = new List<RoadPoint> { new RoadPoint(plan.Start.x, 0, plan.Start.z) };
            foreach (var v in vias)
            {
                line.Add(new RoadPoint(v.x, 0, v.z));
            }

            line.Add(new RoadPoint(plan.End.x, 0, plan.End.z));
            var width = plan.Width > 0 ? plan.Width : 6;
            double cut, fill;
            CutFillAlong(world, line, bias, width, out cut, out fill);

            var sb = new StringBuilder();
            sb.Append(plan.Name).Append(": road of ").Append((int)Math.Round(found.Length)).Append(" m with ").Append(simple.Count - 2).Append(" bends (").Append(vias.Count).Append(" via points); cut ")
                .Append((int)Math.Round(cut)).Append(" and fill ").Append((int)Math.Round(fill)).Append(" blocks (grade limit ").Append((int)(MaxGrade * 100)).Append(" %).");
            var breakdown = RoadCostBreakdown.OfRoad(found.Length, width, cut, fill);
            sb.Append(' ').Append(char.ToUpper(breakdown.Text(q.Weights)[0])).Append(breakdown.Text(q.Weights).Substring(1)).Append('.');
            sb.Append(" Corners rounded to ").Append((int)MinRadius).Append(" m arcs");
            sb.Append(tight > 0 ? "; " + tight + (tight == 1 ? " corner had no room and is tighter." : " corners had no room and are tighter.") : ".");

            return sb.ToString();
        }
    }
}

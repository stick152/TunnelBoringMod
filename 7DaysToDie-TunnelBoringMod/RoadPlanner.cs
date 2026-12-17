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

            // cut and fill along the corner-to-corner line, a sample every 4 blocks
            var line = new List<RoadPoint> { new RoadPoint(plan.Start.x, 0, plan.Start.z) };
            foreach (var v in vias)
            {
                line.Add(new RoadPoint(v.x, 0, v.z));
            }

            line.Add(new RoadPoint(plan.End.x, 0, plan.End.z));
            var ground = new List<double>();
            int loadedSamples = 0, surveySamples = 0, bothSamples = 0;
            double biasSum = 0;
            const double Spacing = 4;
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
            double cut, fill;
            RoadMath.CutFill(g, design, Spacing, plan.Width > 0 ? plan.Width : 6, out cut, out fill);

            var sb = new StringBuilder();
            sb.Append(plan.Name).Append(": road of ").Append((int)Math.Round(found.Length)).Append(" m with ").Append(simple.Count - 2).Append(" bends (").Append(vias.Count).Append(" via points); cut ")
                .Append((int)Math.Round(cut)).Append(" and fill ").Append((int)Math.Round(fill)).Append(" blocks (grade limit ").Append((int)(MaxGrade * 100)).Append(" %).");
            sb.Append(" Corners rounded to ").Append((int)MinRadius).Append(" m arcs");
            sb.Append(tight > 0 ? "; " + tight + (tight == 1 ? " corner had no room and is tighter." : " corners had no room and are tighter.") : ".");

            return sb.ToString();
        }
    }
}

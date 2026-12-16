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
        public const double ViaTolerance = 6;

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
            var q = new RoadQuery
            {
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

                    return Survey.GroundAt(x, z, out h) ? h : double.NaN;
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
            var vias = new List<Vector3i>();
            for (var i = 1; i < simple.Count - 1; i++)
            {
                vias.Add(new Vector3i((int)Math.Round(simple[i].X), (int)Math.Round(simple[i].Y), (int)Math.Round(simple[i].Z)));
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
                    ground.Add(Survey.GroundHeight(world, (float)(a.X + (b.X - a.X) * t), (float)(a.Z + (b.Z - a.Z) * t)));
                }
            }

            var g = ground.ToArray();
            var design = RoadMath.DesignProfile(g, Spacing, MaxGrade);
            double cut, fill;
            RoadMath.CutFill(g, design, Spacing, plan.Width > 0 ? plan.Width : 6, out cut, out fill);
            var problems = RoadMath.Check(simple, MaxGrade * 1.6, MinRadius);

            var sb = new StringBuilder();
            sb.Append(plan.Name).Append(": road of ").Append((int)Math.Round(found.Length)).Append(" m with ").Append(vias.Count).Append(" bends; cut ")
                .Append((int)Math.Round(cut)).Append(" and fill ").Append((int)Math.Round(fill)).Append(" blocks (grade limit ").Append((int)(MaxGrade * 100)).Append(" %).");
            if (problems.Count > 0)
            {
                sb.Append(" Corners to round later: ").Append(problems.Count).Append(".");
            }

            return sb.ToString();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>Looks through the area a plan's survey covers (its box or corridor) for the best runway sites: <see cref="RidgeFinder"/> over the loaded ground, the survey's ground beyond it, and the survey's
    /// water and structure columns as no-go. A first cut: wind and approach lanes are not counted.</summary>
    internal static class RidgeScan
    {
        /// <summary>The sites the last search found, shown on the terminal map while their plan is selected.</summary>
        public static readonly List<RidgeSite> Sites = new List<RidgeSite>();
        public static string SitesPlanId = "";

        public static void Clear()
        {
            Sites.Clear();
            SitesPlanId = "";
        }

        public static string Run(Plan plan, double length, double width, double minDrop)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || plan == null)
            {
                return "No plan.";
            }

            Survey.Follow(plan);
            if (!Survey.Has)
            {
                return plan.Name + " has no survey yet: survey it first, then look for a site.";
            }

            int minX, maxX, minZ, maxZ;
            Survey.Box(plan, out minX, out maxX, out minZ, out maxZ);
            var bias = RoadPlanner.SurveyBias(world, plan);
            var q = new RidgeQuery
            {
                MinX = minX,
                MaxX = maxX,
                MinZ = minZ,
                MaxZ = maxZ,
                Length = length,
                Width = width,
                MinDrop = minDrop,
                Ground = (x, z) =>
                {
                    int bx = (int)Math.Floor(x), bz = (int)Math.Floor(z), h;
                    if (world.GetChunkFromWorldPos(new Vector3i(bx, 64, bz)) != null)
                    {
                        return world.GetHeightAt((float)x, (float)z);
                    }

                    return Survey.GroundAt(bx, bz, out h) ? h + bias : double.NaN;
                },
                Blocked = (x, z) =>
                {
                    int bx = (int)Math.Floor(x), bz = (int)Math.Floor(z), sg;
                    if (world.GetChunkFromWorldPos(new Vector3i(bx, 64, bz)) == null)
                    {
                        return Survey.GroundAt(bx, bz, out sg) && Survey.SurfaceHazard(bx, bz, sg);
                    }

                    var top = (int)world.GetHeightAt((float)x, (float)z);
                    return Survey.SurfaceHazard(bx, bz, top) || world.IsWater(new Vector3i(bx, top, bz)) || world.IsWater(new Vector3i(bx, top + 1, bz));
                },
            };

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var sites = RidgeFinder.Find(q);
            Sites.Clear();
            Sites.AddRange(sites);
            SitesPlanId = plan.Id;
            var sb = new StringBuilder();
            sb.Append("Runway sites in " + plan.Name + "'s survey area (" + (maxX - minX) + " x " + (maxZ - minZ) + " m, ground bias " + bias.ToString("0.0") + ", a " + length + " x " + width + " m strip, ridge at least "
                + q.MinDrop + " m above the ground 16 and 32 m to each side, grade up to " + (q.MaxGrade * 100) + " %), " + sw.ElapsedMilliseconds + " ms:");
            if (sites.Count == 0)
            {
                sb.Append(" none found.");
            }

            for (var i = 0; i < sites.Count; i++)
            {
                var s = sites[i];
                sb.Append("\n  " + (i + 1) + ". x " + s.X.ToString("0") + " z " + s.Z.ToString("0") + " heading " + s.Heading.ToString("0") + ", top " + s.Top.ToString("0.0") + ", paved at " + s.DesignY.ToString("0.0")
                    + " (grade " + (s.Grade * 100).ToString("0.0") + " %), ridge " + s.Drop.ToString("0.0") + " m, cut " + s.Cut.ToString("0") + " fill " + s.Fill.ToString("0") + " m3");
            }

            Tbm.Log.Out(sb.ToString().Replace("\n", " | "));
            return sb.ToString();
        }
    }
}

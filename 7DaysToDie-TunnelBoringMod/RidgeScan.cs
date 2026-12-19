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

        /// <summary>The longest strip a survey area holds, tried from here downwards (metres).</summary>
        public static readonly double[] AreaLengths = { 600, 520, 440, 380, 320, 260, 220, 180, 150, 120, 90, 60 };

        /// <summary>Looks for strips. For an area (<paramref name="lengths"/> given) it tries each length from the longest down and keeps the first that fits, the whole footprint inside the outline: the strip with its margin
        /// and, with <paramref name="lanes"/>, its approach and departure lanes at both ends.</summary>
        public static string Run(Plan plan, double length, double width, double minDrop, double[] lengths = null, bool lanes = false)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || plan == null)
            {
                return "No plan.";
            }

            Survey.Follow(plan);
            int minX, maxX, minZ, maxZ;
            Survey.Box(plan, out minX, out maxX, out minZ, out maxZ);
            var bias = RoadPlanner.SurveyBias(world, plan);
            var built = Runway.List(); // the strips already built are ground to keep off: a new strip over one would dig up its paving
            Func<double, double, bool> onBuilt = (x, z) =>
            {
                foreach (var rw in built)
                {
                    var h = rw.Heading * Math.PI / 180;
                    double ux = Math.Sin(h), uz = Math.Cos(h), rx = x - rw.X, rz = z - rw.Z;
                    var along = rx * ux + rz * uz;
                    var across = rx * uz - rz * ux;
                    if (along > -20 && along < rw.Length + 20 && Math.Abs(across) < rw.Width / 2 + 20)
                    {
                        return true;
                    }
                }

                return false;
            };
            var q = new RidgeQuery
            {
                MinX = minX,
                MaxX = maxX,
                MinZ = minZ,
                MaxZ = maxZ,
                Length = length,
                Width = width,
                MinDrop = minDrop,
                MaxGrade = RunwayMath.DefaultSlope,  // the runway tool's own default grade and its cut and fill limit, less 2 blocks for the 8 m survey cells and the bias
                MaxDepth = RunwayMath.MaxCut - 2,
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
                    if (onBuilt(x, z))
                    {
                        return true;
                    }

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
            List<RidgeSite> sites;
            if (lengths != null && plan.IsArea)
            {
                var corners = plan.Outline;
                var ax = new List<double>();
                var az = new List<double>();
                foreach (var c in corners)
                {
                    ax.Add(c.x);
                    az.Add(c.z);
                }

                sites = new List<RidgeSite>();
                foreach (var l in lengths)
                {
                    var tryLength = l;
                    q.Length = l;
                    q.Fits = (x, z, heading) => SiteMath.FootprintInside((px, pz) => SurveyPolygon.Inside(ax, az, px, pz), ax, az, x, z, heading, tryLength, width, lanes);
                    sites = RidgeFinder.Find(q);
                    if (sites.Count > 0)
                    {
                        length = l;
                        break;
                    }
                }
            }
            else
            {
                sites = RidgeFinder.FindFitting(q);
            }

            Sites.Clear();
            Sites.AddRange(sites);
            SitesPlanId = plan.Id;
            var sb = new StringBuilder();
            sb.Append((lengths != null ? "Longest strips in " : "Runway sites in ") + plan.Name + "'s " + (lanes ? "area with approach and departure lanes (" : "survey area (") + (maxX - minX) + " x " + (maxZ - minZ) + " m, ground bias " + bias.ToString("0.0") + ", a " + length + " x " + width + " m strip, ridge at least "
                + q.MinDrop + " m above the ground 16 and 32 m to each side, grade up to " + (q.MaxGrade * 100).ToString("0.#") + " %, no column more than " + q.MaxDepth + " blocks off the paving), " + sw.ElapsedMilliseconds + " ms:");
            if (sites.Count == 0)
            {
                sb.Append(" none found." + (Survey.Has ? "" : " There is no survey of it yet: only the loaded chunks were read, so survey it first."));
            }

            for (var i = 0; i < sites.Count; i++)
            {
                var s = sites[i];
                sb.Append("\n  " + (i + 1) + ". " + (s.Fraction < 1 ? Math.Round(s.Length) + " m (" + Math.Round(s.Fraction * 100) + " % of the length asked) " : "") + "x " + s.X.ToString("0") + " z " + s.Z.ToString("0") + " heading " + s.Heading.ToString("0") + ", top " + s.Top.ToString("0.0") + ", paved at " + s.DesignY.ToString("0.0")
                    + " (grade " + (s.Grade * 100).ToString("0.0") + " %), ridge " + s.Drop.ToString("0.0") + " m, cut " + s.Cut.ToString("0") + " fill " + s.Fill.ToString("0") + " m3");
            }

            Tbm.Log.Out(sb.ToString().Replace("\n", " | "));
            return sb.ToString();
        }
    }
}

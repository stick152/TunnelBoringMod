using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>A point on a road's centreline: east-west X, north-south Z, height Y (blocks).</summary>
    internal struct RoadPoint
    {
        public double X, Y, Z;

        public RoadPoint(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    /// <summary>
    /// The arithmetic a road leg needs before any search or build exists (Slice 4): the grade between points, the radius of a bend, a check of a centreline against a road's
    /// limits, a design profile that keeps to a grade limit, and the cut and fill it takes. Game-free, so it is unit-tested. The numbers are in blocks; a block is a metre.
    /// </summary>
    internal static class RoadMath
    {
        /// <summary>Rise over run between two points (always positive). A vertical pair with no run is infinitely steep.</summary>
        public static double Grade(RoadPoint a, RoadPoint b)
        {
            var run = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
            var rise = Math.Abs(b.Y - a.Y);
            return run < 1e-9 ? (rise < 1e-9 ? 0 : double.PositiveInfinity) : rise / run;
        }

        /// <summary>The radius of the circle through three points, seen from above (the tightest bend they make). Collinear points give infinity.</summary>
        public static double TurnRadius(RoadPoint a, RoadPoint b, RoadPoint c)
        {
            var ab = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
            var bc = Math.Sqrt((c.X - b.X) * (c.X - b.X) + (c.Z - b.Z) * (c.Z - b.Z));
            var ca = Math.Sqrt((a.X - c.X) * (a.X - c.X) + (a.Z - c.Z) * (a.Z - c.Z));
            var twiceArea = Math.Abs((b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z));
            return twiceArea < 1e-9 ? double.PositiveInfinity : ab * bc * ca / (2 * twiceArea);
        }

        public sealed class Problem
        {
            public int Index;      // the point the problem is at (for a grade, the later point of the pair)
            public string What;    // "grade" or "bend"
            public double Value, Limit;
        }

        /// <summary>The places a centreline breaks a road's limits: a grade above the maximum between two points, a bend tighter than the minimum radius at a point.</summary>
        public static List<Problem> Check(IList<RoadPoint> points, double maxGrade, double minRadius)
        {
            var problems = new List<Problem>();
            for (var i = 1; i < points.Count; i++)
            {
                var g = Grade(points[i - 1], points[i]);
                if (g > maxGrade + 1e-9)
                {
                    problems.Add(new Problem { Index = i, What = "grade", Value = g, Limit = maxGrade });
                }
            }

            for (var i = 1; i + 1 < points.Count; i++)
            {
                var r = TurnRadius(points[i - 1], points[i], points[i + 1]);
                if (r < minRadius - 1e-9)
                {
                    problems.Add(new Problem { Index = i, What = "bend", Value = r, Limit = minRadius });
                }
            }

            return problems;
        }

        /// <summary>
        /// A road's heights along the ground heights, spaced evenly: as near the ground as the grade limit allows, the two ends held at the ground. Passes forward and back clamp each
        /// height to within (grade x spacing) of its neighbour until nothing moves.
        /// </summary>
        public static double[] DesignProfile(double[] ground, double spacing, double maxGrade)
        {
            var n = ground.Length;
            var d = (double[])ground.Clone();
            if (n < 2)
            {
                return d;
            }

            var step = maxGrade * spacing;
            for (var pass = 0; pass < 200; pass++)
            {
                var moved = false;
                d[0] = ground[0];
                d[n - 1] = ground[n - 1];
                for (var i = 1; i < n; i++)
                {
                    var lo = d[i - 1] - step;
                    var hi = d[i - 1] + step;
                    var v = Math.Max(lo, Math.Min(hi, d[i]));
                    if (Math.Abs(v - d[i]) > 1e-9)
                    {
                        d[i] = v;
                        moved = true;
                    }
                }

                for (var i = n - 2; i >= 0; i--)
                {
                    var lo = d[i + 1] - step;
                    var hi = d[i + 1] + step;
                    var v = Math.Max(lo, Math.Min(hi, d[i]));
                    if (Math.Abs(v - d[i]) > 1e-9)
                    {
                        d[i] = v;
                        moved = true;
                    }
                }

                if (!moved)
                {
                    break;
                }
            }

            return d;
        }

        /// <summary>Cubic metres of ground to take away (design below the ground) and to bring (design above it), for a flat-topped road of this width, a station every spacing metres, before side slopes.</summary>
        public static void CutFill(double[] ground, double[] design, double spacing, double width, out double cut, out double fill)
        {
            cut = fill = 0;
            for (var i = 0; i < ground.Length; i++)
            {
                var diff = design[i] - ground[i];
                var volume = Math.Abs(diff) * spacing * width;
                if (diff < 0)
                {
                    cut += volume;
                }
                else
                {
                    fill += volume;
                }
            }
        }
    }
}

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

        /// <summary>
        /// The road's heights along evenly spaced stations that cost the least cut and fill while keeping to a maximum grade and a maximum change of grade from one station to the next (so
        /// the long profile has gentle vertical curves, not kinks). A dynamic programme over (height in 5 cm steps, grade in steps of 5 cm per station); the two ends are held at the ground.
        /// Returns null when no profile fits (the ends are too far apart in height for the grade limit, or the problem is too big): use <see cref="DesignProfile"/> then, which only clamps.
        /// </summary>
        public static double[] SolveProfile(double[] ground, double spacing, double maxGrade, double maxChange, double cutWeight, double fillWeight)
        {
            const double Q = 0.05;
            var n = ground.Length;
            if (n < 2 || spacing <= 0)
            {
                return null;
            }

            var kmax = (int)Math.Floor(maxGrade * spacing / Q + 1e-9);
            var dk = Math.Max(1, (int)Math.Floor(maxChange * spacing / Q + 1e-9));
            if (kmax < 1 || kmax > 60)
            {
                return null;
            }

            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var g in ground)
            {
                lo = Math.Min(lo, g);
                hi = Math.Max(hi, g);
            }

            var baseH = Math.Floor(lo - 3);
            var levels = (int)Math.Ceiling((hi + 3 - baseH) / Q) + 1;
            var kn = 2 * kmax + 1;
            if ((long)n * levels * kn > 20000000L)
            {
                return null;
            }

            var cost = new float[n * levels * kn];
            var prev = new sbyte[n * levels * kn];
            for (var i = 0; i < cost.Length; i++)
            {
                cost[i] = float.MaxValue;
            }

            var l0 = (int)Math.Round((ground[0] - baseH) / Q);
            for (var k = 0; k < kn; k++)
            {
                cost[(l0) * kn + k] = 0;
            }

            for (var i = 0; i < n - 1; i++)
            {
                for (var l = 0; l < levels; l++)
                {
                    var here = (i * levels + l) * kn;
                    for (var k = 0; k < kn; k++)
                    {
                        var c = cost[here + k];
                        if (c == float.MaxValue)
                        {
                            continue;
                        }

                        var grade = k - kmax;
                        for (var g2 = Math.Max(-kmax, grade - dk); g2 <= Math.Min(kmax, grade + dk); g2++)
                        {
                            var l2 = l + g2;
                            if (l2 < 0 || l2 >= levels)
                            {
                                continue;
                            }

                            var diff = baseH + l2 * Q - ground[i + 1];
                            var total = c + (float)(diff > 0 ? diff * fillWeight : -diff * cutWeight);
                            var slot = ((i + 1) * levels + l2) * kn + g2 + kmax;
                            if (total < cost[slot])
                            {
                                cost[slot] = total;
                                prev[slot] = (sbyte)k;
                            }
                        }
                    }
                }
            }

            var lend = (int)Math.Round((ground[n - 1] - baseH) / Q);
            var bestK = -1;
            var best = float.MaxValue;
            for (var k = 0; k < kn; k++)
            {
                var c = cost[((n - 1) * levels + lend) * kn + k];
                if (c < best)
                {
                    best = c;
                    bestK = k;
                }
            }

            if (bestK < 0)
            {
                return null;
            }

            var result = new double[n];
            var lv = lend;
            var kk = bestK;
            for (var i = n - 1; i >= 0; i--)
            {
                result[i] = baseH + lv * Q;
                if (i == 0)
                {
                    break;
                }

                var pk = prev[(i * levels + lv) * kn + kk];
                lv -= kk - kmax;
                kk = pk;
            }

            result[0] = ground[0];
            result[n - 1] = ground[n - 1];
            return result;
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

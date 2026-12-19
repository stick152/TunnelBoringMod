using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>What to look for: a straight strip (a runway site) inside a box.</summary>
    internal sealed class RidgeQuery
    {
        public double MinX, MaxX, MinZ, MaxZ; // the area to search; a strip's whole footprint stays inside it
        public double Length = 120;            // strip length, metres
        public double Width = 9;               // paved width
        public double Step = 16;               // grid of strip centres (on multiples of the step, so the same ground gives the same sites)
        public double HeadingStep = 15;        // degrees between tried headings (0 to 180, compass: 0 north = +z, 90 east = +x)
        public double MaxGrade = 0.03;         // steepest fitted slope along the strip
        public double MinDrop = 2;             // ridge test: the centre is at least this much higher than the ground 16 and 32 m to each side (0 = no ridge needed)
        public double SideSlope = 0.5;         // bank and cut face, rise over run
        public double Reach = 30;              // how far past the paving the earthwork is counted
        public double ClearOf = 0;             // strips keep this far from the strips already chosen (0 = half the length)
        public int Count = 8;                  // how many sites to return
        public int MaxDepth = 0;               // runway rules when above 0: the slope follows the land up to MaxGrade (clamped, not refused), and no column of the paving (the middle and both edges, every 8 m) may need more than this many blocks of cut or fill to reach it
        public double MinFraction = 0.55;      // FindFitting: the shortest strip tried, as a share of Length
        public Func<double, double, double> Ground; // height at a point (NaN where unknown)
        public Func<double, double, bool> Blocked;  // water or structure at a point (null = nothing blocks)
        public Func<double, double, double, bool> Fits; // (centre x, centre z, heading) a strip of this query's length may stand here (null = anywhere in the box): an area outline the whole footprint must stay inside
    }

    /// <summary>One candidate site, with the numbers it was ranked on.</summary>
    internal sealed class RidgeSite
    {
        public double X, Z;       // middle of the strip
        public double Heading;    // compass degrees, 0 to 180
        public double Length, Width;
        public double Top;        // ground height at the middle
        public double DesignY;    // paving height (the fitted line at the middle)
        public double Grade;      // fitted slope along the strip, signed (positive rises along the heading)
        public double Drop;       // how much higher the centre is than the sides (the ridge measure; negative in a valley)
        public double Cut, Fill;  // cubic metres, counted per 4 x 4 m cell
        public double Earthwork { get { return Cut + Fill; } }
        public double Fraction = 1;  // length as a share of the length asked for (1 = the full size)
    }

    /// <summary>
    /// Finds the best straight strips for a runway in a stretch of ground: slope along the strip within a limit, the crest running along it (a ridge, so the side banks are short), and the least earthwork to level it.
    /// Game-free so it is unit-tested. The ranking is plain earthwork (cut plus fill of the paving and its side slopes, from <see cref="RoadFootprint.TargetHeight"/>); the ridge test is a filter, not a weight, because
    /// any weight would be a guess. Not yet counted: wind and the updraft side of the ridge, clear approach lanes, and what the cut does to the strip (tree and structure clearing).
    /// </summary>
    internal static class RidgeFinder
    {
        private const double Cell = 4;
        private const double Along = 8; // the survey's own resolution

        /// <summary>Sites as close to the asked size as the ground allows: the full length first, then 85, 70 and 55 % of it (not below <see cref="RidgeQuery.MinFraction"/>), each shorter size only filling what the longer
        /// ones left (a strip must keep clear of those already chosen). The width stays as asked. Best first within each size; longer sizes come before shorter ones whatever their earthwork, because the size is what was asked for.</summary>
        public static List<RidgeSite> FindFitting(RidgeQuery q)
        {
            var all = new List<RidgeSite>();
            foreach (var fraction in new[] { 1.0, 0.85, 0.7, 0.55 })
            {
                if (fraction < q.MinFraction - 1e-9 || all.Count >= q.Count)
                {
                    continue;
                }

                var sub = new RidgeQuery
                {
                    MinX = q.MinX, MaxX = q.MaxX, MinZ = q.MinZ, MaxZ = q.MaxZ, Length = q.Length * fraction, Width = q.Width, Step = q.Step, HeadingStep = q.HeadingStep, MaxGrade = q.MaxGrade, MaxDepth = q.MaxDepth,
                    MinDrop = q.MinDrop, SideSlope = q.SideSlope, Reach = q.Reach, ClearOf = q.ClearOf, Count = q.Count * 4, Ground = q.Ground, Blocked = q.Blocked, Fits = q.Fits,
                };
                var apart = q.ClearOf > 0 ? q.ClearOf : sub.Length / 2;
                foreach (var s in Find(sub))
                {
                    if (all.Count >= q.Count)
                    {
                        break;
                    }

                    var clash = false;
                    foreach (var c in all)
                    {
                        if ((c.X - s.X) * (c.X - s.X) + (c.Z - s.Z) * (c.Z - s.Z) < apart * apart)
                        {
                            clash = true;
                            break;
                        }
                    }

                    if (!clash)
                    {
                        s.Fraction = fraction;
                        all.Add(s);
                    }
                }
            }

            return all;
        }

        public static List<RidgeSite> Find(RidgeQuery q)
        {
            var found = new List<RidgeSite>();
            var half = q.Length / 2;
            var halfW = q.Width / 2;
            var margin = halfW + q.Reach;
            for (var heading = 0.0; heading < 180; heading += q.HeadingStep)
            {
                var a = heading * Math.PI / 180;
                double dx = Math.Sin(a), dz = Math.Cos(a);
                double px = -dz, pz = dx;
                var reachX = Math.Abs(dx) * half + Math.Abs(px) * margin;
                var reachZ = Math.Abs(dz) * half + Math.Abs(pz) * margin;
                for (var x = Math.Ceiling((q.MinX + reachX) / q.Step) * q.Step; x <= q.MaxX - reachX; x += q.Step)
                {
                    for (var z = Math.Ceiling((q.MinZ + reachZ) / q.Step) * q.Step; z <= q.MaxZ - reachZ; z += q.Step)
                    {
                        if (q.Fits != null && !q.Fits(x, z, heading))
                        {
                            continue;
                        }

                        var site = Evaluate(q, x, z, heading, dx, dz, px, pz);
                        if (site != null)
                        {
                            found.Add(site);
                        }
                    }
                }
            }

            found.Sort((p, r) => p.Earthwork.CompareTo(r.Earthwork));
            var apart = q.ClearOf > 0 ? q.ClearOf : q.Length / 2;
            var chosen = new List<RidgeSite>();
            foreach (var s in found)
            {
                if (chosen.Count >= q.Count)
                {
                    break;
                }

                var clash = false;
                foreach (var c in chosen)
                {
                    if ((c.X - s.X) * (c.X - s.X) + (c.Z - s.Z) * (c.Z - s.Z) < apart * apart)
                    {
                        clash = true;
                        break;
                    }
                }

                if (!clash)
                {
                    chosen.Add(s);
                }
            }

            return chosen;
        }

        private static RidgeSite Evaluate(RidgeQuery q, double x, double z, double heading, double dx, double dz, double px, double pz)
        {
            var half = q.Length / 2;
            var halfW = q.Width / 2;
            var n = (int)Math.Round(q.Length / Along) + 1;
            var ts = new double[n];
            var hs = new double[n];
            for (var i = 0; i < n; i++)
            {
                var t = -half + i * q.Length / (n - 1);
                ts[i] = t;
                var sx = x + dx * t;
                var sz = z + dz * t;
                var h = q.Ground(sx, sz);
                if (double.IsNaN(h) || (q.Blocked != null && (q.Blocked(sx, sz) || q.Blocked(sx + px * halfW, sz + pz * halfW) || q.Blocked(sx - px * halfW, sz - pz * halfW))))
                {
                    return null;
                }

                hs[i] = h;
            }

            // least squares line h = a + b t along the strip (t is centred, so a is the height at the middle)
            double sumH = 0, sumTH = 0, sumTT = 0;
            for (var i = 0; i < n; i++)
            {
                sumH += hs[i];
                sumTH += ts[i] * hs[i];
                sumTT += ts[i] * ts[i];
            }

            var b = sumTH / sumTT;
            var design0 = sumH / n;
            if (q.MaxDepth > 0)
            {
                // the runway tool's own rule (RunwayMath.Profile and TooDeep): the whole paving, not only its middle line
                var alongs = new List<float>();
                var surfaces = new List<int>();
                for (var i = 0; i < n; i++)
                {
                    foreach (var off in new[] { -halfW, 0.0, halfW })
                    {
                        var h = q.Ground(x + dx * ts[i] + px * off, z + dz * ts[i] + pz * off);
                        if (double.IsNaN(h))
                        {
                            return null;
                        }

                        alongs.Add((float)ts[i]);
                        surfaces.Add((int)Math.Floor(h));
                    }
                }

                float baseLevel, slope;
                RunwayMath.Profile(alongs, surfaces, (float)q.MaxGrade, out baseLevel, out slope);
                for (var i = 0; i < surfaces.Count; i++)
                {
                    if (Math.Abs(RunwayMath.LevelAt(baseLevel, slope, alongs[i]) - surfaces[i]) > q.MaxDepth)
                    {
                        return null;
                    }
                }

                b = slope;
                design0 = baseLevel;
            }
            else if (Math.Abs(b) > q.MaxGrade)
            {
                return null;
            }

            var drop = double.MaxValue;
            foreach (var side in new[] { -1, 1 })
            {
                foreach (var off in new[] { 16.0, 32.0 })
                {
                    double sum = 0;
                    var cnt = 0;
                    for (var i = 0; i < n; i += 2)
                    {
                        var h = q.Ground(x + dx * ts[i] + px * off * side, z + dz * ts[i] + pz * off * side);
                        if (double.IsNaN(h))
                        {
                            return null;
                        }

                        sum += h;
                        cnt++;
                    }

                    drop = Math.Min(drop, design0 - sum / cnt); // the strip is symmetric about its middle, so a slope along it cancels in the mean
                }
            }

            if (drop < q.MinDrop)
            {
                return null;
            }

            double cut = 0, fill = 0;
            var margin = halfW + q.Reach;
            for (var t = -half + Cell / 2; t < half; t += Cell)
            {
                var design = design0 + b * t;
                for (var o = -margin + Cell / 2; o < margin; o += Cell)
                {
                    var g = q.Ground(x + dx * t + px * o, z + dz * t + pz * o);
                    if (double.IsNaN(g))
                    {
                        return null;
                    }

                    var target = RoadFootprint.TargetHeight(design, g, Math.Abs(o), halfW, q.SideSlope);
                    var d = (target - g) * Cell * Cell;
                    if (d > 0)
                    {
                        fill += d;
                    }
                    else
                    {
                        cut -= d;
                    }
                }
            }

            return new RidgeSite { X = x, Z = z, Heading = heading, Length = q.Length, Width = q.Width, Top = q.Ground(x, z), DesignY = design0, Grade = b, Drop = drop, Cut = cut, Fill = fill };
        }
    }
}

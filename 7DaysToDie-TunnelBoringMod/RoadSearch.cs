using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>What a road search is asked: from where to where, over what ground, within what limits. Game-free: the ground comes in as functions.</summary>
    internal sealed class RoadQuery
    {
        public int StartX, StartZ, EndX, EndZ;
        public int Step = 8;                 // lattice spacing in blocks
        public double MaxGrade = 0.12;       // rise over run a road may climb (the search allows 1.6 x this on the raw ground between lattice points: the build levels the bumps)
        public double MinRadius = 30;        // tightest bend, blocks
        public int MarginCells = 12;         // how far outside the box round START and END the search may wander
        public bool HasWindow;               // a wider area the search may use (the survey area): the lattice covers this too, so a road can go round a hill instead of over it
        public int WindowMinX, WindowMaxX, WindowMinZ, WindowMaxZ;
        internal RoadQuery Copy() { return (RoadQuery)MemberwiseClone(); }

        public Func<int, int, double> Ground;      // height of the ground at a column; NaN when not known
        public Func<int, int, double> Extra;       // extra cost per metre at a column (0 none, 1 doubles it); infinity forbids the column; may be null
        public double Clearance = 8;               // blocks kept clear round a forbidden column (the START and END cells are exempt)
        public Func<int, int, bool> OnRoad;        // true where a road or trail already runs (may be null): it costs the reuse factor of a new road, where its grade is within the limit
        public bool AllowTunnels;                  // the road may bore straight through a ridge when that costs less than going round
        public RoadCostWeights Weights = new RoadCostWeights();   // what each kind of work costs: the search minimises the total
        public int TunnelMinSteps = 4;             // the shortest tunnel, in lattice steps
        public int TunnelMaxSteps = 250;           // the longest tunnel, in lattice steps (the lattice is no wider, so in effect any length)
        public bool SquareMouths = true;           // a tunnel is entered and left heading north, south, east or west, with the road straight up to it (dropped only if no road is found that way)
        public double TunnelCover = 6;             // blocks of rock to keep over a tunnel (less near the portals, where it comes out of the slope)
        public double TunnelPortalSlope = 0.15;    // the least slope of the ground over a tunnel's mouth: the cover builds up at this rate from each portal, so a gentle slope has no tunnel in it
    }

    internal static class RoadQueryExtensions
    {
        /// <summary>The same query between other end points.</summary>
        public static RoadQuery Between(this RoadQuery q, int sx, int sz, int ex, int ez)
        {
            var c = q.Copy();
            c.StartX = sx;
            c.StartZ = sz;
            c.EndX = ex;
            c.EndZ = ez;
            return c;
        }
    }

    internal sealed class RoadResult
    {
        public List<RoadPoint> Path = new List<RoadPoint>();   // the lattice path, first point the START and last the END
        public string Failure;                                  // why not, or null
        public double Cost, Length;
        public double ReusedLength;                             // metres of the path that follow an existing road
        public double ClosestToEnd = double.MaxValue;           // when no road was found: how near to the END the search got, in blocks
        public int Expanded;
        public List<bool> SegmentTunnel = new List<bool>();     // for each segment of Path (point i to i + 1): true when it is a tunnel, not road
    }

    /// <summary>
    /// The surface route search for a road leg (Slice 4): least cost over a lattice of columns, eight headings, a turn of 45 degrees only after enough straight steps that the
    /// corner can be rounded to the minimum radius, a cost for length, for the hazard on the way and for steepness, and ground steeper than the limit forbidden. The tunnel search
    /// (RouteGrid) works the same way but also in depth, which a road does not have. Game-free, so it is unit-tested.
    /// </summary>
    internal static class RoadSearch
    {
        private static readonly int[] Dx = { 0, 1, 1, 1, 0, -1, -1, -1 };
        private static readonly int[] Dz = { -1, -1, 0, 1, 1, 1, 0, -1 };

        /// <summary>The directions a tunnel may run in, as lattice steps: every shortest whole-number direction reaching at most 3 cells either way, so the tunnel can follow a diagonal corridor closely.</summary>
        private static readonly int[][] TunnelDirs = MakeTunnelDirs();

        private static int[][] MakeTunnelDirs()
        {
            var list = new System.Collections.Generic.List<int[]>();
            for (var a = -3; a <= 3; a++)
            {
                for (var b = -3; b <= 3; b++)
                {
                    if ((a != 0 || b != 0) && Gcd(Math.Abs(a), Math.Abs(b)) == 1)
                    {
                        list.Add(new[] { a, b });
                    }
                }
            }

            return list.ToArray();
        }

        private static int Gcd(int a, int b)
        {
            return b == 0 ? a : Gcd(b, a % b);
        }

        /// <summary>Lattice steps that must be straight between two 45 degree turns so that each corner can be rounded to this radius: a corner of 45 degrees cuts off 0.414 x radius of each side.</summary>
        public static int TurnGap(double minRadius, int step)
        {
            return Math.Max(1, (int)Math.Ceiling(2 * 0.4142 * minRadius / step - 1e-9));
        }

        public static RoadResult Find(RoadQuery q)
        {
            var found = Search(q);
            if (found.Failure == null || !q.AllowTunnels || !q.SquareMouths)
            {
                return found;
            }

            var any = q.Copy();   // no way with square mouths: a ragged one beats no road
            any.SquareMouths = false;
            var other = Search(any);
            return other.Failure == null ? other : found;
        }

        private static RoadResult Search(RoadQuery q)
        {
            var result = new RoadResult();
            var step = Math.Max(2, q.Step);
            var spanX = Math.Abs(q.EndX - q.StartX);
            var spanZ = Math.Abs(q.EndZ - q.StartZ);
            if (spanX + spanZ < step)
            {
                result.Failure = "START and END are on the same spot.";
                return result;
            }

            // the area searched: the box round START and END plus the margin, and the survey window when one is given
            var loX = Math.Min(q.StartX, q.EndX);
            var hiX = Math.Max(q.StartX, q.EndX);
            var loZ = Math.Min(q.StartZ, q.EndZ);
            var hiZ = Math.Max(q.StartZ, q.EndZ);
            if (q.HasWindow)
            {
                loX = Math.Min(loX, q.WindowMinX);
                hiX = Math.Max(hiX, q.WindowMaxX);
                loZ = Math.Min(loZ, q.WindowMinZ);
                hiZ = Math.Max(hiZ, q.WindowMaxZ);
            }

            // at most about 250 x 250 lattice points: a wider area gets a wider lattice
            while (((hiX - loX) / step + 2 * q.MarginCells + 1) > 250 || ((hiZ - loZ) / step + 2 * q.MarginCells + 1) > 250)
            {
                step *= 2;
            }

            var gap = TurnGap(q.MinRadius, step);
            var minX = loX - q.MarginCells * step;
            var minZ = loZ - q.MarginCells * step;
            var nx = (hiX - minX) / step + q.MarginCells + 2;
            var nz = (hiZ - minZ) / step + q.MarginCells + 2;
            var sx = (int)Math.Round((q.StartX - minX) / (double)step);
            var sz = (int)Math.Round((q.StartZ - minZ) / (double)step);
            var gx = (int)Math.Round((q.EndX - minX) / (double)step);
            var gz = (int)Math.Round((q.EndZ - minZ) / (double)step);

            var heights = new double[nx * nz];
            var known = new bool[nx * nz];
            var extra = new double[nx * nz];
            var onRoad = new bool[q.OnRoad != null ? nx * nz : 0];
            var anyRoad = false;
            for (var iz = 0; iz < nz; iz++)
            {
                for (var ix = 0; ix < nx; ix++)
                {
                    var wx = minX + ix * step;
                    var wz = minZ + iz * step;
                    var h = q.Ground(wx, wz);
                    var k = iz * nx + ix;
                    known[k] = !double.IsNaN(h);
                    heights[k] = known[k] ? h : 0;
                    extra[k] = q.Extra == null ? 0 : q.Extra(wx, wz);
                    if (onRoad.Length > 0 && known[k] && q.OnRoad(wx, wz))
                    {
                        onRoad[k] = true;
                        anyRoad = true;
                    }
                }
            }

            // keep the road clear of what is forbidden: block every cell within the clearance of a blocked one, except at the two ends
            var reach = (int)Math.Ceiling(q.Clearance / step);
            if (reach > 0)
            {
                var grown = new bool[nx * nz];
                for (var iz = 0; iz < nz; iz++)
                {
                    for (var ix = 0; ix < nx; ix++)
                    {
                        if (!double.IsPositiveInfinity(extra[iz * nx + ix]))
                        {
                            continue;
                        }

                        for (var dz = -reach; dz <= reach; dz++)
                        {
                            for (var dx = -reach; dx <= reach; dx++)
                            {
                                var jx = ix + dx;
                                var jz = iz + dz;
                                if (jx >= 0 && jz >= 0 && jx < nx && jz < nz && dx * dx + dz * dz <= reach * reach + 1)
                                {
                                    grown[jz * nx + jx] = true;
                                }
                            }
                        }
                    }
                }

                for (var k = 0; k < grown.Length; k++)
                {
                    if (grown[k])
                    {
                        extra[k] = double.PositiveInfinity;
                    }
                }

                extra[sz * nx + sx] = 0;
                extra[gz * nx + gx] = 0;
            }

            if (!known[sz * nx + sx] || !known[gz * nx + gx])
            {
                result.Failure = "The ground at the START or the END is not known: survey it first.";
                return result;
            }

            var per = gap + 1;                      // 'since' runs 0..gap
            var states = nx * nz * 8 * per;
            var cost = new double[states];
            var parent = new int[states];
            var tunnelDone = new bool[q.AllowTunnels ? nx * nz * 8 : 0];   // by cell and, with square mouths, the heading it was tried from
            var jump = new short[q.AllowTunnels ? states : 0];     // the steps of the tunnel that reached a state (0: a surface step)
            for (var i = 0; i < states; i++)
            {
                cost[i] = double.MaxValue;
                parent[i] = -1;
            }

            var heap = new Heap();
            var w = q.Weights;
            var cheapest = (q.AllowTunnels ? Math.Min(w.SurfacePerMetre, w.TunnelPerMetre) : w.SurfacePerMetre) * (anyRoad ? Math.Min(1, w.ExistingRoadFactor) : 1);   // no edge costs less per metre, so the straight line at this rate never overestimates
            var unitCost = w.SurfacePerMetre;
            Func<int, int, double> heuristic = (ix, iz) => Math.Sqrt((double)(gx - ix) * (gx - ix) + (double)(gz - iz) * (gz - iz)) * step * cheapest;
            for (var h = 0; h < 8; h++)
            {
                var s = State(sx, sz, h, gap, nx, per);
                cost[s] = 0;
                heap.Push(heuristic(sx, sz), s);
            }

            var goal = -1;
            var expanded = 0;
            while (heap.Count > 0)
            {
                int cur;
                double f;
                heap.Pop(out f, out cur);
                var since = cur % per;
                var rest = cur / per;
                var head = rest % 8;
                rest /= 8;
                var cx = rest % nx;
                var cz = rest / nx;
                if (f - heuristic(cx, cz) > cost[cur] + 1e-6)
                {
                    continue; // a stale entry
                }

                if (cx == gx && cz == gz)
                {
                    goal = cur;
                    break;
                }

                expanded++;
                var toEnd = heuristic(cx, cz) / cheapest;
                if (toEnd < result.ClosestToEnd)
                {
                    result.ClosestToEnd = toEnd;
                }

                for (var turn = -1; turn <= 1; turn++)
                {
                    if (turn != 0 && since < gap)
                    {
                        continue;
                    }

                    var nh = (head + turn + 8) % 8;
                    var tx = cx + Dx[nh];
                    var tz = cz + Dz[nh];
                    if (tx < 0 || tz < 0 || tx >= nx || tz >= nz)
                    {
                        continue;
                    }

                    var ck = cz * nx + cx;
                    var tk = tz * nx + tx;
                    if (!known[tk] || double.IsPositiveInfinity(extra[tk]))
                    {
                        continue;
                    }

                    var len = step * (Dx[nh] != 0 && Dz[nh] != 0 ? 1.41421356 : 1.0);
                    var grade = Math.Abs(heights[tk] - heights[ck]) / len;
                    if (grade > q.MaxGrade * 1.6)
                    {
                        continue;
                    }

                    var ratio = grade / q.MaxGrade;
                    var px = -Dz[nh];
                    var pz = Dx[nh];
                    var ax = tx + px;
                    var az = tz + pz;
                    var bx = tx - px;
                    var bz = tz - pz;
                    double crossSlope = 0;
                    if (ax >= 0 && az >= 0 && ax < nx && az < nz && bx >= 0 && bz >= 0 && bx < nx && bz < nz && known[az * nx + ax] && known[bz * nx + bx])
                    {
                        crossSlope = (heights[az * nx + ax] - heights[bz * nx + bx]) / (2 * len);
                    }

                    // along an existing road within the grade limit the paving and earthwork are mostly done already
                    var reuse = anyRoad && onRoad[ck] && onRoad[tk] && grade <= q.MaxGrade ? Math.Min(1, w.ExistingRoadFactor) : 1;
                    var edge = unitCost * (len * (1 + (extra[ck] + extra[tk]) / 2) * reuse + len * w.SteepnessPenalty * ratio * ratio + (turn != 0 ? 0.5 * step : 0)) + w.EarthworkOfStep(len, crossSlope, heights[tk] - heights[ck]) * reuse;
                    var ns = State(tx, tz, nh, turn != 0 ? 0 : Math.Min(gap, since + 1), nx, per);
                    var total = cost[cur] + edge;
                    if (total < cost[ns])
                    {
                        cost[ns] = total;
                        parent[ns] = cur;
                        if (jump.Length > 0)
                        {
                            jump[ns] = 0;
                        }

                        heap.Push(total + heuristic(tx, tz), ns);
                    }
                }

                // a square mouth is entered heading along an axis, after a straight step (the START needs none)
                var tried = (cz * nx + cx) * 8 + (q.SquareMouths ? head : 0);
                var mouth = !q.SquareMouths || ((Dx[head] == 0 || Dz[head] == 0) && (parent[cur] < 0 || since >= Math.Min(1, gap)));
                if (q.AllowTunnels && mouth && !tunnelDone[tried])
                {
                    // a tunnel: straight on, in any of the directions of TunnelDirs that lean toward the goal, under ground that stays above the tunnel's floor (which may dip between the mouths, within the grade limit)
                    // by the cover asked for. Tried once from each cell, from the cheapest state to reach it.
                    tunnelDone[tried] = true;
                    var ck = cz * nx + cx;
                    double gdx = gx - cx, gdz = gz - cz;
                    var gl = Math.Sqrt(gdx * gdx + gdz * gdz);
                    // and straight at the END, at whatever angle that is: the fixed angles would miss it by tens of metres over a long bore and have to surface
                    int ax = gx - cx, az = gz - cz, gcd = Gcd(Math.Abs(ax), Math.Abs(az));
                    for (var d = gcd > 0 ? -1 : 0; d < TunnelDirs.Length; d++)
                    {
                        var dir = d < 0 ? new[] { ax / gcd, az / gcd } : TunnelDirs[d];
                        var vl = Math.Sqrt(dir[0] * dir[0] + dir[1] * dir[1]);
                        if (gl > 0 && (dir[0] * gdx + dir[1] * gdz) / (vl * gl) < 0.3)
                        {
                            continue;
                        }

                        if (q.SquareMouths && (Dx[head] * dir[0] + Dz[head] * dir[1]) / vl < 0.7)
                        {
                            continue;   // the bore turns at most 45 degrees from the heading it goes in on
                        }

                        var kmin = Math.Max(1, (int)Math.Ceiling(q.TunnelMinSteps / vl));
                        var kmax = (int)(q.TunnelMaxSteps / vl);
                        var per8 = Math.Max(Math.Abs(dir[0]), Math.Abs(dir[1]));
                        // the sample points along a direction are the same whatever the length, so what rules one out early rules out every longer tunnel too
                        var step1 = vl * step / per8;                      // metres between samples
                        int fx = cx + (int)Math.Round((double)dir[0] / per8), fz = cz + (int)Math.Round((double)dir[1] / per8);
                        if (fx < 0 || fz < 0 || fx >= nx || fz >= nz || !known[fz * nx + fx]
                            || heights[fz * nx + fx] - heights[ck] < Math.Min(q.TunnelCover, q.TunnelPortalSlope * step1) - q.MaxGrade * step1)
                        {
                            continue;   // no mouth this way: even the steepest floor down would not get cover at the first sample
                        }

                        var sunk = false;
                        for (var k = kmin; k <= kmax && !sunk; k++)
                        {
                            var tx = cx + dir[0] * k;
                            var tz = cz + dir[1] * k;
                            if (tx < 0 || tz < 0 || tx >= nx || tz >= nz)
                            {
                                break;
                            }

                            var tk = tz * nx + tx;
                            if (!known[tk] || double.IsPositiveInfinity(extra[tk]))
                            {
                                continue;
                            }

                            var n = k * per8;                              // samples along the tunnel, one per lattice cell of its longer side
                            var metres = k * vl * step;
                            var floorGrade = Math.Abs(heights[tk] - heights[ck]) / metres;
                            if (floorGrade > q.MaxGrade)
                            {
                                continue;
                            }

                            var mper = metres / n;
                            var covered = true;
                            for (var s = 1; s < n && covered; s++)
                            {
                                var mx = cx + (int)Math.Round((double)dir[0] * k * s / n);
                                var mz = cz + (int)Math.Round((double)dir[1] * k * s / n);
                                var mk = mz * nx + mx;
                                if (!known[mk])
                                {
                                    covered = false;
                                    break;
                                }

                                // the lowest floor that can still reach both mouths at the grade limit: a tunnel may run lower than the straight line to get under a dip
                                var floor = Math.Max(heights[ck] - q.MaxGrade * s * mper, heights[tk] - q.MaxGrade * (n - s) * mper);
                                var need = Math.Min(q.TunnelCover, q.TunnelPortalSlope * Math.Min(s, n - s) * mper);
                                covered = heights[mk] - floor >= need;
                                // ground below even the lowest floor a tunnel could have here: nothing longer gets past it
                                sunk = !covered && heights[mk] < heights[ck] - q.MaxGrade * s * mper;
                            }

                            if (!covered)
                            {
                                continue;
                            }

                            var best = 0;
                            double bestDot = -2;
                            for (var h = 0; h < 8; h++)
                            {
                                var dot = (Dx[h] * dir[0] + Dz[h] * dir[1]) / (Math.Sqrt(Dx[h] * Dx[h] + Dz[h] * Dz[h]) * vl);
                                if (dot > bestDot)
                                {
                                    bestDot = dot;
                                    best = h;
                                }
                            }

                            var total = cost[cur] + metres * w.TunnelPerMetre + 2 * w.PortalCost;
                            for (var h = 0; h < 8; h++)
                            {
                                // square mouths: out along either axis within 45 degrees of the bore, and straight on for the turn gap; else the nearest heading
                                var square = (Dx[h] == 0 || Dz[h] == 0) && (Dx[h] * dir[0] + Dz[h] * dir[1]) / vl >= 0.7;
                                if (q.SquareMouths ? !square : h != best)
                                {
                                    continue;
                                }

                                var ns = State(tx, tz, h, q.SquareMouths ? 0 : gap, nx, per);
                                if (total < cost[ns])
                                {
                                    cost[ns] = total;
                                    parent[ns] = cur;
                                    jump[ns] = 1;
                                    heap.Push(total + heuristic(tx, tz), ns);
                                }
                            }
                        }
                    }
                }
            }

            result.Expanded = expanded;
            if (goal < 0)
            {
                result.Failure = "No road fits between the START and END within the grade limit (" + Math.Round(q.MaxGrade * 100) + " %) over the ground that is known" + (q.AllowTunnels ? ", on the surface or through the hills" : "") + "; the search got within " + (int)Math.Round(result.ClosestToEnd) + " m of the END.";
                return result;
            }

            var cells = new List<int>();
            var arrivedByTunnel = new List<bool>();
            for (var s = goal; s >= 0; s = parent[s])
            {
                cells.Add(s / (per * 8));
                arrivedByTunnel.Add(jump.Length > 0 && jump[s] > 0);
            }

            cells.Reverse();
            arrivedByTunnel.Reverse();
            for (var i = 1; i < arrivedByTunnel.Count; i++)
            {
                result.SegmentTunnel.Add(arrivedByTunnel[i]);
            }

            foreach (var cell in cells)
            {
                var cx = cell % nx;
                var cz = cell / nx;
                result.Path.Add(new RoadPoint(minX + cx * step, heights[cell], minZ + cz * step));
            }

            // the ends are the real START and END, not the lattice points nearest them
            if (anyRoad)
            {
                for (var i = 1; i < cells.Count; i++)
                {
                    if (!result.SegmentTunnel[i - 1] && onRoad[cells[i - 1]] && onRoad[cells[i]] && Math.Abs(heights[cells[i]] - heights[cells[i - 1]]) / step <= q.MaxGrade * 1.42)
                    {
                        var dxm = (cells[i] % nx) - (cells[i - 1] % nx);
                        var dzm = (cells[i] / nx) - (cells[i - 1] / nx);
                        result.ReusedLength += step * Math.Sqrt(dxm * dxm + dzm * dzm);
                    }
                }
            }

            result.Path[0] = new RoadPoint(q.StartX, result.Path[0].Y, q.StartZ);
            result.Path[result.Path.Count - 1] = new RoadPoint(q.EndX, result.Path[result.Path.Count - 1].Y, q.EndZ);
            result.Cost = cost[goal];
            for (var i = 1; i < result.Path.Count; i++)
            {
                var a = result.Path[i - 1];
                var b = result.Path[i];
                result.Length += Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
            }

            return result;
        }

        /// <summary>
        /// Rounds each corner of a polyline into an arc of this radius (a corner that lacks room, with less than half of each neighbouring side to spare, gets the largest arc that fits and is
        /// counted in <paramref name="tight"/>). The ends are kept. Arc points are placed no further apart than <paramref name="stepDegrees"/> of turn, so a 45 degree corner gets three points.
        /// </summary>
        public static List<RoadPoint> Fillet(IList<RoadPoint> p, double radius, double stepDegrees, out int tight)
        {
            tight = 0;
            var result = new List<RoadPoint>();
            if (p.Count < 3)
            {
                result.AddRange(p);
                return result;
            }

            result.Add(p[0]);
            for (var i = 1; i < p.Count - 1; i++)
            {
                var a = p[i - 1];
                var b = p[i];
                var c = p[i + 1];
                double l1 = Dist(a, b), l2 = Dist(b, c);
                if (l1 < 1e-6 || l2 < 1e-6)
                {
                    continue;
                }

                double d1x = (a.X - b.X) / l1, d1z = (a.Z - b.Z) / l1, d2x = (c.X - b.X) / l2, d2z = (c.Z - b.Z) / l2;
                var cos = Math.Max(-1, Math.Min(1, d1x * d2x + d1z * d2z));
                var phi = Math.Acos(cos);            // the angle inside the corner
                var turn = Math.PI - phi;            // how far the road turns
                if (turn < 0.02)
                {
                    result.Add(b);                   // straight enough
                    continue;
                }

                var tan = Math.Tan(phi / 2);
                var t = radius / tan;
                var avail = Math.Min(i == 1 ? l1 : l1 / 2, i == p.Count - 2 ? l2 : l2 / 2);
                var r = radius;
                if (t > avail)
                {
                    t = avail;
                    r = t * tan;
                    if (r < radius * 0.98)
                    {
                        tight++;
                    }
                }

                var bx = d1x + d2x;
                var bz = d1z + d2z;
                var bl = Math.Sqrt(bx * bx + bz * bz);
                var dc = r / Math.Sin(phi / 2);
                var cx = b.X + bx / bl * dc;
                var cz = b.Z + bz / bl * dc;
                var t1x = b.X + d1x * t;
                var t1z = b.Z + d1z * t;
                var t2x = b.X + d2x * t;
                var t2z = b.Z + d2z * t;
                var a1 = Math.Atan2(t1z - cz, t1x - cx);
                var a2 = Math.Atan2(t2z - cz, t2x - cx);
                var delta = a2 - a1;
                while (delta > Math.PI) delta -= 2 * Math.PI;
                while (delta < -Math.PI) delta += 2 * Math.PI;
                var n = Math.Max(2, (int)Math.Ceiling(Math.Abs(delta) / (stepDegrees * Math.PI / 180)));
                for (var k = 0; k <= n; k++)
                {
                    var ang = a1 + delta * k / n;
                    result.Add(new RoadPoint(k == 0 ? t1x : k == n ? t2x : cx + r * Math.Cos(ang), b.Y, k == 0 ? t1z : k == n ? t2z : cz + r * Math.Sin(ang)));
                }
            }

            result.Add(p[p.Count - 1]);
            return result;
        }

        private static double Dist(RoadPoint a, RoadPoint b)
        {
            return Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
        }

        private static int State(int ix, int iz, int heading, int since, int nx, int per)
        {
            return ((iz * nx + ix) * 8 + heading) * per + since;
        }

        /// <summary>Douglas-Peucker: the fewest points of a path that stay within this many blocks of it, seen from above. The first and last are kept.</summary>
        public static List<RoadPoint> Simplify(IList<RoadPoint> path, double tolerance)
        {
            var keep = new bool[path.Count];
            if (path.Count > 0)
            {
                keep[0] = keep[path.Count - 1] = true;
                Reduce(path, 0, path.Count - 1, tolerance, keep);
            }

            var result = new List<RoadPoint>();
            for (var i = 0; i < path.Count; i++)
            {
                if (keep[i])
                {
                    result.Add(path[i]);
                }
            }

            return result;
        }

        /// <summary><see cref="Simplify"/>, keeping the straight run up to a tunnel mouth (up to two steps) as it is, so the road meets the mouth square.</summary>
        public static List<RoadPoint> SimplifyToMouths(IList<RoadPoint> path, double tolerance, bool mouthAtStart, bool mouthAtEnd)
        {
            var n = path.Count;
            var lo = mouthAtStart ? StraightSteps(path, 0, 1) : 0;
            var hi = n - 1 - (mouthAtEnd ? StraightSteps(path, n - 1, -1) : 0);
            if (hi <= lo)
            {
                lo = 0;
                hi = n - 1;
            }

            var all = new List<RoadPoint>(path);
            var result = Simplify(all.GetRange(lo, hi - lo + 1), tolerance);
            if (lo > 0)
            {
                result.Insert(0, path[0]);
            }

            if (hi < n - 1)
            {
                result.Add(path[n - 1]);
            }

            // a kept point that lies on a straight line takes room from the corner arcs and says nothing
            for (var i = result.Count - 2; i > 0; i--)
            {
                if (InLine(result[i - 1], result[i], result[i + 1]))
                {
                    result.RemoveAt(i);
                }
            }

            return result;
        }

        private static int StraightSteps(IList<RoadPoint> p, int from, int by)
        {
            var steps = Math.Min(1, p.Count - 1);
            if (p.Count > 2 && InLine(p[from], p[from + by], p[from + 2 * by]))
            {
                steps = 2;
            }

            return steps;
        }

        private static bool InLine(RoadPoint a, RoadPoint b, RoadPoint c)
        {
            return Math.Abs((b.X - a.X) * (c.Z - b.Z) - (b.Z - a.Z) * (c.X - b.X)) < 1e-6 && (b.X - a.X) * (c.X - b.X) + (b.Z - a.Z) * (c.Z - b.Z) > 0;
        }

        private static void Reduce(IList<RoadPoint> p, int from, int to, double tol, bool[] keep)
        {
            if (to <= from + 1)
            {
                return;
            }

            var far = -1;
            var best = tol;
            var ax = p[from].X;
            var az = p[from].Z;
            var bx = p[to].X;
            var bz = p[to].Z;
            var len = Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
            for (var i = from + 1; i < to; i++)
            {
                var d = len < 1e-9
                    ? Math.Sqrt((p[i].X - ax) * (p[i].X - ax) + (p[i].Z - az) * (p[i].Z - az))
                    : Math.Abs((bx - ax) * (az - p[i].Z) - (ax - p[i].X) * (bz - az)) / len;
                if (d > best)
                {
                    best = d;
                    far = i;
                }
            }

            if (far >= 0)
            {
                keep[far] = true;
                Reduce(p, from, far, tol, keep);
                Reduce(p, far, to, tol, keep);
            }
        }

        /// <summary>A binary min-heap of (priority, item): .NET Framework 4.8 has no PriorityQueue.</summary>
        private sealed class Heap
        {
            private readonly List<double> keys = new List<double>();
            private readonly List<int> items = new List<int>();

            public int Count { get { return keys.Count; } }

            public void Push(double key, int item)
            {
                keys.Add(key);
                items.Add(item);
                var i = keys.Count - 1;
                while (i > 0)
                {
                    var p = (i - 1) / 2;
                    if (keys[p] <= keys[i])
                    {
                        break;
                    }

                    Swap(i, p);
                    i = p;
                }
            }

            public void Pop(out double key, out int item)
            {
                key = keys[0];
                item = items[0];
                var last = keys.Count - 1;
                keys[0] = keys[last];
                items[0] = items[last];
                keys.RemoveAt(last);
                items.RemoveAt(last);
                var i = 0;
                while (true)
                {
                    var l = 2 * i + 1;
                    var r = l + 1;
                    var m = i;
                    if (l < keys.Count && keys[l] < keys[m])
                    {
                        m = l;
                    }

                    if (r < keys.Count && keys[r] < keys[m])
                    {
                        m = r;
                    }

                    if (m == i)
                    {
                        break;
                    }

                    Swap(i, m);
                    i = m;
                }
            }

            private void Swap(int a, int b)
            {
                var k = keys[a];
                keys[a] = keys[b];
                keys[b] = k;
                var t = items[a];
                items[a] = items[b];
                items[b] = t;
            }
        }
    }
}

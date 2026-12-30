using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The route search proper: a least-cost search over a lattice of 8 m, eight headings and 2 m depth levels, so a route can bend toward ore or away from a cave
    /// and rise and fall with the ground, not just run one flat level under the highest hill; it arrives at the END's own floor height. What a step costs: its length, a penalty for each turn and slope, and
    /// what the survey found in the way (less the ore it cuts, for the richest route). The rock over the roof has to be at least the cover wanted, except near the two
    /// ends where the route dives from and climbs to the surface. Only cardinal legs slope, and a slope never touches a turn (a turn is a macro move of two level
    /// steps), because the machine's slopes are whole runs and its turns are level. The result is a bore program built from the path, with the turns as fillets.
    /// </summary>
    public static class RouteGrid
    {
        public static double OreWeight = 0.6;   // metres of path a cut ore voxel is worth to the richest route
        private const int S = 8;                // lattice spacing in metres
        private const int Level = 2;            // depth step in metres: a cardinal step may climb or fall one (1:4)
        private const int Block = 4;            // hazards are costed in blocks of 4 x 4 columns
        private const double Diagonal = 11.313708;
        private const long MaxStates = 22000000;
        private const double MaxSeconds = 40;

        private static readonly int[] Dx = { 0, 1, 1, 1, 0, -1, -1, -1 }; // heading 0 is +z (north), then clockwise in eighths
        private static readonly int[] Dz = { 1, 1, 0, -1, -1, -1, 0, 1 };

        private sealed class Settings
        {
            public double Hazard, Turn, Slope, OreOn;
            public int Cover, Radius;
            public double Line;  // cost per metre of path for each metre it is off the plan's line (keeps the route on it)
            public int Band;     // how far off the line it may go at all (0: anywhere the survey reached)
        }

        private static Settings For(int mode)
        {
            switch (mode)
            {
                case 1: return new Settings { Hazard = 3.0, Turn = 60, Slope = 12, Cover = 6, Radius = 6, OreOn = 0, Line = 0.03, Band = 96 };       // safest
                case 3: return new Settings { Hazard = 1.0, Turn = 30, Slope = 3, Cover = 3, Radius = 4, OreOn = 1, Line = 0, Band = 0 };        // richest: free to wander to the ore anywhere the survey reached
                default: return new Settings { Hazard = 0.4, Turn = 40, Slope = 2, Cover = 3, Radius = 4, OreOn = 0, Line = 0.03, Band = 96 };       // fastest
            }
        }

        private static int Idx(int i, int j, int h, int n, int ni, int nj, int levels)
        {
            return (((i * nj) + j) * 8 + h) * levels + n;
        }

        /// <summary>The ground a lattice point stands on, or int.MinValue when it is not known: the lowest of four columns around it (the thin cover is what counts).</summary>
        private static int GroundAround(World world, int x, int z)
        {
            var low = int.MaxValue;
            for (var k = 0; k < 4; k++)
            {
                var px = x + ((k & 1) == 0 ? -4 : 4);
                var pz = z + ((k & 2) == 0 ? -4 : 4);
                int h;
                if (!Survey.GroundAt(px, pz, out h))
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(px, 64, pz)) == null)
                    {
                        return int.MinValue;
                    }

                    h = (int)world.GetHeightAt(px + 0.5f, pz + 0.5f);
                }

                low = Math.Min(low, h);
            }

            return low;
        }

        // ---- the cost of the ground in a block, from the survey ----

        private static readonly Dictionary<long, Vector2> BlockCache = new Dictionary<long, Vector2>();

        private static Vector2 BlockCost(int bx, int bz, int y, int height)
        {
            var key = ((long)(bx + 200000) << 40) | ((long)(bz + 200000) << 16) | (long)(y & 0xFFFF);
            Vector2 got;
            if (BlockCache.TryGetValue(key, out got))
            {
                return got;
            }

            float hazard = 0f, ore = 0f;
            for (var x = bx * Block; x < bx * Block + Block; x++)
            {
                for (var z = bz * Block; z < bz * Block + Block; z++)
                {
                    ColumnRuns runs;
                    if (!Survey.Hazards.TryGetValue(x, z, out runs))
                    {
                        continue;
                    }

                    foreach (var r in runs)
                    {
                        if (r.Y1 < y || r.Y0 >= y + height)
                        {
                            continue;
                        }

                        switch (r.Kind)
                        {
                            case HazardKind.Structure: hazard += 100f; break;
                            case HazardKind.Water: hazard += 10f; break;
                            case HazardKind.Void: hazard += 3f; break;
                            case HazardKind.Ore: ore += Math.Min(r.Y1, y + height - 1) - Math.Max(r.Y0, y) + 1; break;
                        }
                    }
                }
            }

            // a block holds 16 columns; the tunnel is three wide through four metres of it
            got = new Vector2(hazard * 0.75f, ore * 0.75f);
            BlockCache[key] = got;
            return got;
        }

        private sealed class Search
        {
            public Plan Plan;
            public Settings P;
            public int Height, I0, J0, Ni, Nj, N0, Levels, Y0, Gi, Gj;
            public int[] Ground;
            public double Weight;
            public float[] G;
            public int[] Parent;
            public bool[] Closed;
            public int EndX, EndY, EndZ, StartX, StartZ;
            public SurveyCorridor Line;  // the corridor along the plan line: how far off it a point is
            public ISurveyArea Area;     // the ground the route may use (the survey's)

            /// <summary>Metres off the plan's line (either side).</summary>
            public double Off(double x, double z)
            {
                double a, t;
                Line.ToLine(x + 0.5, z + 0.5, out a, out t);
                return Math.Abs(t);
            }

            public int X(int i) { return StartX + S * (i + I0); }
            public int Z(int j) { return StartZ + S * (j + J0); }
            public int Y(int n) { return Y0 + Level * (n + N0); }

            public int FloorMax(int i, int j)
            {
                var g = Ground[i * Nj + j];
                if (g == int.MinValue)
                {
                    return int.MinValue;
                }

                double x = X(i), z = Z(j);
                var dStart = Math.Sqrt((x - StartX) * (x - StartX) + (z - StartZ) * (z - StartZ));
                var dEnd = Math.Sqrt((x - EndX) * (x - EndX) + (z - EndZ) * (z - EndZ));
                var ramp = (int)(Math.Min(dStart, dEnd) / 5.0); // the roof meets the surface along 1:5, gentler than the 1:4 the machine can climb
                return g + 3 - Math.Min(Height + P.Cover + 3, ramp);
            }

            public bool Valid(int i, int j, int n)
            {
                if (i < 0 || j < 0 || i >= Ni || j >= Nj || n < 0 || n >= Levels)
                {
                    return false;
                }

                var fm = FloorMax(i, j);
                // at the END the route may stand at the portal's own floor, whatever the lowest column beside it is
                return fm != int.MinValue && (Y(n) <= fm || (i == Gi && j == Gj && Y(n) <= EndY + 1));
            }

            /// <summary>The cost of a step from lattice point (i, j) heading h to the next, rising rise levels.</summary>
            public double StepCost(int i, int j, int h, int n, int rise, bool scored)
            {
                var len = (h & 1) == 0 ? S : Diagonal;
                var cost = len + (rise != 0 ? P.Slope : 0);
                if (P.Line > 0)
                {
                    cost += P.Line * Off(X(i) + S * Dx[h] * 0.5, Z(j) + S * Dz[h] * 0.5) * len;
                }

                if (scored)
                {
                    double x0 = X(i), z0 = Z(j);
                    var y0 = Y(n);
                    double haz = 0, ore = 0;
                    foreach (var f in new[] { 0.25, 0.75 })
                    {
                        var px = x0 + S * Dx[h] * f;
                        var pz = z0 + S * Dz[h] * f;
                        var py = (int)Math.Floor(y0 + rise * Level * f);
                        var b = BlockCost((int)Math.Floor(px / Block), (int)Math.Floor(pz / Block), py, Height);
                        haz += b.x;
                        ore += b.y;
                    }

                    var scale = len / S;
                    cost += P.Hazard * haz * scale;
                    if (P.OreOn > 0)
                    {
                        cost = Math.Max(0.1 * len, cost - OreWeight * ore * scale);
                    }
                }

                return cost;
            }

            /// <summary>The cost of a level quarter turn of 8 m radius from heading h to h2 (two samples of what the survey found along the arc).</summary>
            public double ArcCost(int i, int j, int h, int h2, int n, bool scored)
            {
                var len = S * Math.PI / 2.0;
                var cost = len;
                if (P.Line > 0)
                {
                    cost += P.Line * Off(X(i) + S * Math.Sin(Math.PI / 4) * Dx[h] + S * (1 - Math.Cos(Math.PI / 4)) * Dx[h2], Z(j) + S * Math.Sin(Math.PI / 4) * Dz[h] + S * (1 - Math.Cos(Math.PI / 4)) * Dz[h2]) * len;
                }

                if (scored)
                {
                    double x0 = X(i), z0 = Z(j);
                    double haz = 0, ore = 0;
                    foreach (var a in new[] { Math.PI / 8, 3 * Math.PI / 8 })
                    {
                        var px = x0 + S * Math.Sin(a) * Dx[h] + S * (1 - Math.Cos(a)) * Dx[h2];
                        var pz = z0 + S * Math.Sin(a) * Dz[h] + S * (1 - Math.Cos(a)) * Dz[h2];
                        var b = BlockCost((int)Math.Floor(px / Block), (int)Math.Floor(pz / Block), Y(n), Height);
                        haz += b.x;
                        ore += b.y;
                    }

                    var scale = len / S;
                    cost += P.Hazard * haz * scale;
                    if (P.OreOn > 0)
                    {
                        cost = Math.Max(0.1 * len, cost - OreWeight * ore * scale);
                    }
                }

                return cost;
            }

            public double Heuristic(int i, int j)
            {
                var a = Math.Abs(i - Gi);
                var b = Math.Abs(j - Gj);
                var octile = S * (Math.Max(a, b) + (Math.Sqrt(2) - 1) * Math.Min(a, b));
                return Weight * octile;
            }
        }

        // a binary heap of (priority, state), with stale entries skipped when popped
        private sealed class Heap
        {
            private float[] pr = new float[1024];
            private int[] st = new int[1024];
            public int Count;

            public void Push(float priority, int state)
            {
                if (Count == pr.Length)
                {
                    Array.Resize(ref pr, Count * 2);
                    Array.Resize(ref st, Count * 2);
                }

                var k = Count++;
                while (k > 0)
                {
                    var up = (k - 1) / 2;
                    if (pr[up] <= priority)
                    {
                        break;
                    }

                    pr[k] = pr[up];
                    st[k] = st[up];
                    k = up;
                }

                pr[k] = priority;
                st[k] = state;
            }

            public int Pop()
            {
                var top = st[0];
                Count--;
                if (Count > 0)
                {
                    var p = pr[Count];
                    var s = st[Count];
                    var k = 0;
                    while (true)
                    {
                        var child = 2 * k + 1;
                        if (child >= Count)
                        {
                            break;
                        }

                        if (child + 1 < Count && pr[child + 1] < pr[child])
                        {
                            child++;
                        }

                        if (pr[child] >= p)
                        {
                            break;
                        }

                        pr[k] = pr[child];
                        st[k] = st[child];
                        k = child;
                    }

                    pr[k] = p;
                    st[k] = s;
                }

                return top;
            }
        }

        /// <summary>mode 0 fastest, 1 safest, 3 richest. Returns null (with the reason) when there is no ground data to search on or nothing fits; the shape search then has a go.</summary>
        public static RouteSearch.Result Find(Plan plan, int mode, int height, int yawIn, int yawOut, out string failure)
        {
            failure = null;
            var world = GameManager.Instance.World;
            if (world == null)
            {
                return null;
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var scored = Survey.Hazards.Count > 0 && Survey.HasFor(plan);
            var q = new Search { Plan = plan, P = For(mode), Height = Math.Max(2, height), StartX = plan.Start.x, StartZ = plan.Start.z, EndX = plan.End.x, EndY = plan.End.y, EndZ = plan.End.z };
            q.Weight = q.P.OreOn > 0 ? 0.1 : 1.0;
            BlockCache.Clear();

            // the lattice covers the corridor of the plan's line: the survey's, or (before a survey) a narrow one; the fastest and safest routes keep to a band of it
            q.Line = new SurveyCorridor(plan.Start.x + 0.5, plan.Start.z + 0.5, plan.End.x + 0.5, plan.End.z + 0.5, 112, 1);
            q.Area = scored ? Survey.AreaOf(plan) : q.Line;
            int minX, maxX, minZ, maxZ;
            Survey.Box(q.Area, out minX, out maxX, out minZ, out maxZ);

            q.I0 = (int)Math.Floor((minX - plan.Start.x) / (double)S);
            q.J0 = (int)Math.Floor((minZ - plan.Start.z) / (double)S);
            q.Ni = (int)Math.Floor((maxX - plan.Start.x) / (double)S) - q.I0 + 1;
            q.Nj = (int)Math.Floor((maxZ - plan.Start.z) / (double)S) - q.J0 + 1;
            q.Gi = (int)Math.Round((plan.End.x - plan.Start.x) / (double)S) - q.I0;
            q.Gj = (int)Math.Round((plan.End.z - plan.Start.z) / (double)S) - q.J0;
            var si = -q.I0;
            var sj = -q.J0;

            q.Ground = new int[q.Ni * q.Nj];
            var top = int.MinValue;
            for (var i = 0; i < q.Ni; i++)
            {
                for (var j = 0; j < q.Nj; j++)
                {
                    var g = int.MinValue; // off the corridor, or beyond the band the route may stray to, is out of bounds
                    if (q.Area.Contains(q.X(i) + 0.5, q.Z(j) + 0.5, 0) && (q.P.Band == 0 || q.Off(q.X(i), q.Z(j)) <= q.P.Band))
                    {
                        g = GroundAround(world, q.X(i), q.Z(j));
                    }

                    q.Ground[i * q.Nj + j] = g;
                    top = Math.Max(top, g);
                }
            }

            if (q.Ground[si * q.Nj + sj] == int.MinValue || q.Ground[q.Gi * q.Nj + q.Gj] == int.MinValue || top <= 8)
            {
                failure = "The ground between START and END is not surveyed or loaded.";
                return null;
            }

            q.Y0 = plan.Start.y;
            q.N0 = (int)Math.Ceiling((5 - q.Y0) / (double)Level);
            var nHi = (int)Math.Floor((top + 3 - q.Y0) / (double)Level);
            q.Levels = nHi - q.N0 + 1;
            if (q.Levels < 2 || (long)q.Ni * q.Nj * 8 * q.Levels > MaxStates)
            {
                failure = "The search area is too large for the route search.";
                return null;
            }

            var total = q.Ni * q.Nj * 8 * q.Levels;
            q.G = new float[total];
            q.Parent = new int[total];
            q.Closed = new bool[total];
            for (var k = 0; k < total; k++)
            {
                q.G[k] = float.MaxValue;
                q.Parent[k] = -1;
            }

            var heap = new Heap();
            var n0 = -q.N0; // level index of the START's own height
            for (var h = 0; h < 8; h++)
            {
                if (!q.Valid(si, sj, n0))
                {
                    break;
                }

                if (!Mouth(h, yawIn))
                {
                    continue;
                }

                var s = Idx(si, sj, h, n0, q.Ni, q.Nj, q.Levels);
                q.G[s] = 0f;
                heap.Push((float)q.Heuristic(si, sj), s);
            }

            if (heap.Count == 0)
            {
                failure = "The START is too low or too high for a tunnel here.";
                return null;
            }

            var found = -1;
            long pops = 0;
            while (heap.Count > 0)
            {
                var s = heap.Pop();
                if (q.Closed[s])
                {
                    continue;
                }

                q.Closed[s] = true;
                if ((++pops & 0xFFFF) == 0 && clock.Elapsed.TotalSeconds > MaxSeconds)
                {
                    failure = "The route search took too long.";
                    return null;
                }

                var n = s % q.Levels;
                var h = (s / q.Levels) % 8;
                var cell = s / q.Levels / 8;
                var j = cell % q.Nj;
                var i = cell / q.Nj;
                if (i == q.Gi && j == q.Gj && q.Ground[i * q.Nj + j] != int.MinValue && Math.Abs(q.Y(n) - q.EndY) <= 1 // arrive at the portal's floor (depths are 2 m apart)
                    && Mouth(h, yawOut) && (q.Parent[s] < 0 || (q.Parent[s] / q.Levels) % 8 == h)) // square to the axes, and straight into the mouth
                {
                    found = s;
                    break;
                }

                var g0 = q.G[s];
                // straight on, level, or (cardinal only) one level up or down
                for (var rise = -1; rise <= 1; rise++)
                {
                    if (rise != 0 && (h & 1) == 1)
                    {
                        continue;
                    }

                    int ni = i + Dx[h], nj = j + Dz[h], nn = n + rise;
                    if (!q.Valid(ni, nj, nn))
                    {
                        continue;
                    }

                    Relax(q, heap, s, g0 + (float)q.StepCost(i, j, h, n, rise, scored), Idx(ni, nj, h, nn, q.Ni, q.Nj, q.Levels), ni, nj);
                }

                // a quarter turn, as in the saved "90s": a 90 degree arc of 8 m radius from a cardinal heading, which takes the route exactly one diagonal cell on;
                // it can follow or lead a slope, since an arc of that radius needs no fillet
                if ((h & 1) == 0 && q.Parent[s] >= 0) // no curve in the START's mouth
                {
                    for (var t = -2; t <= 2; t += 4)
                    {
                        var h2 = (h + t + 8) & 7;
                        int mi = i + Dx[h], mj = j + Dz[h], ei = mi + Dx[h2], ej = mj + Dz[h2];
                        if (!q.Valid(mi, mj, n) || !q.Valid(ei, ej, n))
                        {
                            continue;
                        }

                        var c = g0 + (float)(q.ArcCost(i, j, h, h2, n, scored) + q.P.Turn);
                        Relax(q, heap, s, c, Idx(ei, ej, h2, n, q.Ni, q.Nj, q.Levels), ei, ej);
                    }
                }

                // a turn of 45 degrees: a level step on, then a level step on the new heading
                for (var t = -1; t <= 1; t += 2)
                {
                    var h2 = (h + t + 8) & 7;
                    int mi = i + Dx[h], mj = j + Dz[h], ei = mi + Dx[h2], ej = mj + Dz[h2];
                    if (!q.Valid(mi, mj, n) || !q.Valid(ei, ej, n))
                    {
                        continue;
                    }

                    var c = g0 + (float)(q.StepCost(i, j, h, n, 0, scored) + q.StepCost(mi, mj, h2, n, 0, scored) + q.P.Turn);
                    Relax(q, heap, s, c, Idx(ei, ej, h2, n, q.Ni, q.Nj, q.Levels), ei, ej);
                }
            }

            if (found < 0)
            {
                failure = "No route fits between START and END with the cover wanted.";
                return null;
            }

            Tbm.Log.Out($"Route search ({mode}): {pops} states in {clock.Elapsed.TotalSeconds:0.0} s, lattice {q.Ni} x {q.Nj} x {q.Levels} levels");
            return Build(q, found, plan);
        }

        /// <summary>A heading a tunnel mouth may take: an axis, and the one asked for when there is one.</summary>
        private static bool Mouth(int h, int yaw)
        {
            return (h & 1) == 0 && (yaw < 0 || h * 45 == yaw);
        }

        private static void Relax(Search q, Heap heap, int from, float cost, int to, int ti, int tj)
        {
            if (q.Closed[to] || cost >= q.G[to])
            {
                return;
            }

            q.G[to] = cost;
            q.Parent[to] = from;
            heap.Push(cost + (float)q.Heuristic(ti, tj), to);
        }

        private sealed class Piece
        {
            public bool IsTurn, TurnRight;
            public int Angle = 45;         // a turn: 45 (with a fillet) or 90 (an arc of 8 m that ends on the lattice)
            public int Heading, Rise;      // a step: its heading, and the levels it rises (-1, 0, 1)
        }

        /// <summary>The path as a bore program: legs merged into level runs and slopes, a 45 degree turn (with its fillet taken off the legs either side) between them.</summary>
        private static RouteSearch.Result Build(Search q, int goal, Plan plan)
        {
            var states = new List<int>();
            for (var s = goal; s >= 0; s = q.Parent[s])
            {
                states.Add(s);
            }

            states.Reverse();
            var pieces = new List<Piece>();
            var level = new Func<int, int>(s => s % q.Levels);
            var head = new Func<int, int>(s => (s / q.Levels) % 8);
            for (var k = 1; k < states.Count; k++)
            {
                int h0 = head(states[k - 1]), h1 = head(states[k]);
                int rise = level(states[k]) - level(states[k - 1]);
                if (h0 == h1)
                {
                    pieces.Add(new Piece { Heading = h0, Rise = rise });
                }
                else if (((h1 - h0 + 8) & 7) == 2 || ((h1 - h0 + 8) & 7) == 6)
                {
                    pieces.Add(new Piece { IsTurn = true, Angle = 90, TurnRight = ((h1 - h0 + 8) & 7) == 2 });
                }
                else
                {
                    pieces.Add(new Piece { Heading = h0 });
                    pieces.Add(new Piece { IsTurn = true, TurnRight = ((h1 - h0 + 8) & 7) == 1 });
                    pieces.Add(new Piece { Heading = h1 });
                }
            }

            if (pieces.Count == 0)
            {
                return null;
            }

            var startHeading = head(states[0]);
            var tangent = 0.41421356 * q.P.Radius;
            var program = new BoreProgram();
            program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = (GoDir)((int)GoDir.North + startHeading), Length = 1 });
            var length = 1.0;
            var credit = 1.0; // the one metre of the first Go is part of the first level run

            for (var a = 0; a < pieces.Count;)
            {
                if (pieces[a].IsTurn)
                {
                    var radius = pieces[a].Angle == 90 ? S : q.P.Radius;
                    program.Segments.Add(new Segment { Kind = SegmentKind.Turn, Left = !pieces[a].TurnRight, Angle = pieces[a].Angle, Radius = radius });
                    length += radius * Math.PI * pieces[a].Angle / 180.0;
                    a++;
                    continue;
                }

                // a run of steps with the same rise, on the same heading
                var b = a;
                var run = 0.0;
                while (b < pieces.Count && !pieces[b].IsTurn && pieces[b].Heading == pieces[a].Heading && pieces[b].Rise == pieces[a].Rise)
                {
                    run += (pieces[b].Heading & 1) == 0 ? S : Diagonal;
                    b++;
                }

                var afterTurn = a > 0 && pieces[a - 1].IsTurn && pieces[a - 1].Angle == 45; // only the 45s have a fillet to take off
                var beforeTurn = b < pieces.Count && pieces[b].IsTurn && pieces[b].Angle == 45;
                if (pieces[a].Rise == 0)
                {
                    var l = run - (afterTurn ? tangent : 0) - (beforeTurn ? tangent : 0) - credit;
                    credit = 0;
                    var whole = (int)Math.Round(l);
                    if (whole > 0)
                    {
                        // join a level run to the one before it
                        var prev = program.Segments[program.Segments.Count - 1];
                        if (prev.Kind == SegmentKind.Go && prev.Dir == GoDir.Forward)
                        {
                            prev.Length += whole;
                        }
                        else
                        {
                            program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.Forward, Length = whole });
                        }

                        length += whole;
                    }
                }
                else
                {
                    credit = 0;
                    var steps = (int)Math.Round(run / S);
                    var seg = new Segment { Kind = SegmentKind.Slope, Ascend = pieces[a].Rise > 0, Rise = 1, Run = 4, Length = steps * S, Breach = true }; // a slope that runs to a portal must not stop where the cover gets thin
                    program.Segments.Add(seg);
                    length += seg.Length;
                }

                a = b;
            }

            return new RouteSearch.Result { Program = program.ToString(), Length = (int)Math.Round(length) };
        }
    }
}

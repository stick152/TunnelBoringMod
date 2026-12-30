using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Proposes a program from a plan's START to its END: one steady grade between the two floors where the ground covers it; else dive from the START, run level under the highest ground
    /// with the rock cover wanted over the roof, and climb to the END. Headings are eighths of the compass, so a bearing that is not one of
    /// them is two legs joined by a 45 degree turn. Four proposals (<c>mode</c> in <see cref="Make"/>): fastest (steepest grades the machine may use,
    /// least cover), safest (gentlest grades that fit, most cover, a wider turn), level (one flat cut at the START's level, short routes only) and
    /// richest (the most ore in the cut, needs a deep survey). Where the plan has a survey, voids, water, structures and ore score each route.
    /// </summary>
    public static class RouteSearch
    {
        public sealed class Result
        {
            public string Name, Program, Failure;
            public bool Level;
            public int Length, MinCover, Miss, Score, Extra, Ore; // Score: what the survey finds in the way (0 is clear); Extra: metres deeper than the normal cover, to pass under it
            public string Summary;
        }

        private static readonly int[] DiveRuns = { 1, 2, 3, 4, 6, 8 };   // steepest first
        private static readonly int[] ClimbRuns = { 3, 4, 6, 8 };         // steepest first (no steeper than 1:3)

        /// <summary>A horizontal skeleton: legs along compass headings joined by 45 degree turns of one radius.</summary>
        private sealed class Shape
        {
            public int Mode;          // 0 one leg, 1 two legs, 2 three legs with the same cardinal at both ends, 3 three legs, cardinal ends at right angles
            public int[] Yaw;
            public bool[] Right;      // the turn after leg i is to the right
            public int Radius;
            public int[] Fixed;       // mode 1: both lengths; mode 2: the two cardinal legs together, then the diagonal; mode 0: the length
            public double Rx, Rz;     // mode 3: what the legs have to cover (displacement less the turns)
        }

        private static double Sin(int yaw) { return Math.Sin(yaw * Math.PI / 180.0); }
        private static double Cos(int yaw) { return Math.Cos(yaw * Math.PI / 180.0); }

        /// <summary>Displacement of a 45 degree turn of the given radius, entered on a heading.</summary>
        private static void Arc(int yaw, bool right, int radius, out double ax, out double az)
        {
            var fwd = radius * Math.Sin(Math.PI / 4.0);
            var lat = radius * (1 - Math.Cos(Math.PI / 4.0)) * (right ? 1.0 : -1.0);
            ax = Sin(yaw) * fwd + Sin(yaw + 90) * lat;
            az = Cos(yaw) * fwd + Cos(yaw + 90) * lat;
        }

        private static bool TurnsRight(int from, int to)
        {
            return ((to - from + 540) % 360) - 180 > 0;
        }

        private static int Norm(int yaw)
        {
            return ((yaw % 360) + 360) % 360;
        }

        /// <summary>
        /// The skeletons that join START to END, best tier first. Tunnels are entered and left on a cardinal heading, because rails, lining and the
        /// ends of a tunnel are square to the blocks: a bearing between cardinals runs cardinal, diagonal, cardinal. Two legs with a diagonal end
        /// are the last resort for a plan too short for that.
        /// </summary>
        private static List<List<Shape>> Shapes(int dx, int dz, bool safest)
        {
            var tiers = new List<List<Shape>> { new List<Shape>(), new List<Shape>(), new List<Shape>() };
            var radii = safest ? new[] { 12, 8, 6, 4, 3 } : new[] { 6, 4, 3 };
            var kz = dz > 0 ? 0 : 180;
            var kx = dx > 0 ? 90 : 270;
            if (dx == 0 || dz == 0)
            {
                tiers[0].Add(new Shape { Mode = 0, Yaw = new[] { dx == 0 ? kz : kx }, Right = new bool[0], Fixed = new[] { Math.Abs(dx) + Math.Abs(dz) } });
                return tiers;
            }

            var dg = dx > 0 ? (dz > 0 ? 45 : 135) : (dz > 0 ? 315 : 225);
            foreach (var r in radii)
            {
                if (Math.Abs(dx) == Math.Abs(dz))
                {
                    foreach (var pair in new[] { new[] { kz, kx }, new[] { kx, kz } })
                    {
                        var s = new Shape { Mode = 3, Yaw = new[] { pair[0], dg, pair[1] }, Right = new[] { TurnsRight(pair[0], dg), TurnsRight(dg, pair[1]) }, Radius = r };
                        double a1x, a1z, a2x, a2z;
                        Arc(s.Yaw[0], s.Right[0], r, out a1x, out a1z);
                        Arc(s.Yaw[1], s.Right[1], r, out a2x, out a2z);
                        s.Rx = dx - a1x - a2x;
                        s.Rz = dz - a1z - a2z;
                        tiers[1].Add(s);
                    }
                }
                else
                {
                    foreach (var k in new[] { kz, kx })
                    {
                        var s = new Shape { Mode = 2, Yaw = new[] { k, dg, k }, Right = new[] { TurnsRight(k, dg), TurnsRight(dg, k) }, Radius = r };
                        double a1x, a1z, a2x, a2z;
                        Arc(k, s.Right[0], r, out a1x, out a1z);
                        Arc(dg, s.Right[1], r, out a2x, out a2z);
                        var rx = dx - a1x - a2x;
                        var rz = dz - a1z - a2z;
                        // rx, rz = sum * K + diag * D
                        double kxv = Sin(k), kzv = Cos(k), dxv = Sin(dg), dzv = Cos(dg);
                        var det = kxv * dzv - kzv * dxv;
                        var sum = (rx * dzv - rz * dxv) / det;
                        var diag = (kxv * rz - kzv * rx) / det;
                        if (sum >= 2 && diag >= 3)
                        {
                            s.Fixed = new[] { (int)Math.Round(sum), (int)Math.Round(diag) };
                            tiers[1].Add(s);
                        }
                    }
                }

                // two legs, one diagonal: the last resort
                var bearing = Math.Atan2(dx, dz) * 180.0 / Math.PI;
                if (bearing < 0)
                {
                    bearing += 360.0;
                }

                var low = (int)Math.Floor(bearing / 45.0);
                foreach (var first in new[] { low, low + 1 })
                {
                    var second = first == low ? low + 1 : low;
                    int la, lb;
                    if (Legs(dx, dz, first * 45, second * 45, second > first, r, out la, out lb))
                    {
                        tiers[2].Add(new Shape { Mode = 1, Yaw = new[] { Norm(first * 45), Norm(second * 45) }, Right = new[] { second > first }, Radius = r, Fixed = new[] { la, lb } });
                    }
                }
            }

            return tiers;
        }

        /// <summary>The headings (0, 90, 180 or 270; -1 any) the roads before and after this leg run into and out of its mouths.</summary>
        private static void RoadHeadings(Plan plan, out int yawIn, out int yawOut)
        {
            yawIn = yawOut = -1;
            var i = plan.CurrentLegIndex;
            var legs = plan.Chain.Legs;
            if (i < 0)
            {
                return;
            }

            if (i > 0 && legs[i - 1].Mode == ChainLeg.Road)
            {
                var a = plan.Chain.Anchors(i - 1);
                yawIn = TunnelGrade.Axis(a[a.Count - 1].X - a[a.Count - 2].X, a[a.Count - 1].Z - a[a.Count - 2].Z);
            }

            if (i < legs.Count - 1 && legs[i + 1].Mode == ChainLeg.Road)
            {
                var a = plan.Chain.Anchors(i + 1);
                yawOut = TunnelGrade.Axis(a[1].X - a[0].X, a[1].Z - a[0].Z);
            }
        }

        /// <summary>The same skeletons, those in line with the roads first.</summary>
        private static List<List<Shape>> SquareFirst(List<List<Shape>> tiers, int yawIn, int yawOut)
        {
            if (yawIn < 0 && yawOut < 0)
            {
                return tiers;
            }

            var list = new List<List<Shape>>();
            for (var i = 0; i < tiers.Count - 1; i++)
            {
                list.Add(tiers[i].FindAll(s => (yawIn < 0 || s.Yaw[0] == yawIn) && (yawOut < 0 || s.Yaw[s.Yaw.Length - 1] == yawOut)));
            }

            list.AddRange(tiers);
            return list;
        }

        /// <summary>The lengths of the legs for a dive of ld metres in the first leg and a climb of lc in the last, or null if they do not fit.</summary>
        private static int[] Layout(Shape s, int ld, int lc)
        {
            switch (s.Mode)
            {
                case 0:
                    return 1 + ld + lc <= s.Fixed[0] ? new[] { s.Fixed[0] } : null;
                case 1:
                    return 1 + ld <= s.Fixed[0] && lc <= s.Fixed[1] ? new[] { s.Fixed[0], s.Fixed[1] } : null;
                case 2:
                    {
                        var sum = s.Fixed[0];
                        if (1 + ld + lc > sum)
                        {
                            return null;
                        }

                        var l1 = 1 + ld + (sum - 1 - ld - lc) / 2;
                        return new[] { l1, s.Fixed[1], sum - l1 };
                    }

                default:
                    {
                        double u1x = Sin(s.Yaw[0]), u1z = Cos(s.Yaw[0]), u3x = Sin(s.Yaw[2]), u3z = Cos(s.Yaw[2]), r2 = Math.Sqrt(0.5);
                        var along1 = s.Rx * u1x + s.Rz * u1z;
                        var along3 = s.Rx * u3x + s.Rz * u3z;
                        var diag = (int)Math.Floor(Math.Min(along1 - 1 - ld, along3 - lc) / r2);
                        if (diag < 3)
                        {
                            return null;
                        }

                        return new[] { Math.Max(1 + ld, (int)Math.Round(along1 - r2 * diag)), diag, Math.Max(lc, (int)Math.Round(along3 - r2 * diag)) };
                    }
            }
        }

        /// <summary>The ground height at each metre along the skeleton (arcs counted as straight stretches between the ends of their legs).</summary>
        private static int[] Sample(World world, Plan plan, Shape s, int[] lens)
        {
            var arc = s.Mode == 0 ? 0 : (int)Math.Round(s.Radius * Math.PI / 4.0);
            var total = arc * (lens.Length - 1);
            foreach (var l in lens)
            {
                total += l;
            }

            var ground = new int[total + 1];
            var at = 0;
            double x = plan.Start.x + 0.5, z = plan.Start.z + 0.5;
            for (var i = 0; i < lens.Length; i++)
            {
                for (var m = 0; m < lens[i] && at < total; m++, at++)
                {
                    ground[at] = Survey.GroundHeight(world, (float)(x + Sin(s.Yaw[i]) * m), (float)(z + Cos(s.Yaw[i]) * m));
                }

                x += Sin(s.Yaw[i]) * lens[i];
                z += Cos(s.Yaw[i]) * lens[i];
                if (i < lens.Length - 1)
                {
                    double ax, az;
                    Arc(s.Yaw[i], s.Right[i], s.Radius, out ax, out az);
                    for (var m = 0; m < arc && at < total; m++, at++)
                    {
                        ground[at] = Survey.GroundHeight(world, (float)(x + ax * (m / (double)arc)), (float)(z + az * (m / (double)arc)));
                    }

                    x += ax;
                    z += az;
                }
            }

            ground[total] = Survey.GroundHeight(world, (float)x, (float)z);
            return ground;
        }

        public const int LevelLimit = 400; // a level cut is only proposed for routes shorter than this (metres between START and END)
        private const int OreValue = 4; // what an ore voxel in the cut is worth against the survey score of what else is in the way (a void cell 3, water 10, a structure 100)

        /// <summary>mode 0 fastest, 1 safest, 2 level, 3 richest (the most ore in the cut, found by running each shape at many depths; needs a deep survey of the plan): a flat cut at the START's level, through whatever hill lies between (it ends where the ground ends).</summary>
        public static Result Make(Plan plan, int mode, int height)
        {
            var safest = mode == 1;
            var levelCut = mode == 2;
            var richest = mode == 3;
            var r = new Result { Name = richest ? "Richest" : levelCut ? "Level" : safest ? "Safest" : "Fastest", Level = levelCut };
            var world = GameManager.Instance.World;
            if (world == null || plan == null || !plan.HasEnd)
            {
                r.Failure = "The plan needs a START and an END.";
                return r;
            }

            var dx = plan.End.x - plan.Start.x;
            var dz = plan.End.z - plan.Start.z;
            if (Math.Abs(dx) + Math.Abs(dz) < 12)
            {
                r.Failure = "START and END are too close together for a tunnel.";
                return r;
            }

            if (levelCut && Math.Sqrt((double)dx * dx + (double)dz * dz) > LevelLimit)
            {
                r.Failure = "A level cut is only proposed for short routes (under " + LevelLimit + " m): over a long way the ground changes too much for one level.";
                return r;
            }

            var cover = safest ? 6 : 3;
            int yawIn, yawOut;
            RoadHeadings(plan, out yawIn, out yawOut);
            string why = null;
            // with a survey of this plan, each shape is also tried deeper (to pass under what the survey found), and the proposal is the one with least in its way
            var scored = Survey.Hazards.Count > 0 && Survey.HasFor(plan);
            if (richest && (!scored || Survey.Counts[(int)HazardKind.Ore] == 0))
            {
                r.Failure = "The richest route needs a deep survey of this plan that found ore.";
                return r;
            }

            // first choice for the fastest and safest: one steady grade from the START's floor to the END's, where the ground covers it all the way
            if (!levelCut && !richest)
            {
                foreach (var tier in SquareFirst(Shapes(dx, dz, safest), yawIn, yawOut))
                {
                    Result straight = null;
                    foreach (var shape in tier)
                    {
                        if (shape.Yaw[0] % 90 != 0 || shape.Yaw[shape.Yaw.Length - 1] % 90 != 0)
                        {
                            continue; // a diagonal mouth: the route search has a go at a square one first
                        }

                        var found = TryGraded(world, plan, shape, height, cover);
                        if (found == null)
                        {
                            continue;
                        }

                        if (scored && RoutePreview.SetProposal(plan.Start, found.Program, height))
                        {
                            found.Score = Survey.Score(RoutePreview.Cells, height);
                        }

                        if (found.Score == 0 && (straight == null || found.Length < straight.Length))
                        {
                            straight = found;
                        }
                    }

                    if (straight != null)
                    {
                        straight.Name = r.Name;
                        return straight;
                    }
                }
            }

            // the search proper: a path over the ground and the survey that can rise and fall and bend; the shapes below are what is left when there is none
            if (!levelCut)
            {
                string gridFailure;
                var grid = RouteGrid.Find(plan, mode, height, yawIn, yawOut, out gridFailure);
                if (grid == null && (yawIn >= 0 || yawOut >= 0))
                {
                    grid = RouteGrid.Find(plan, mode, height, -1, -1, out gridFailure); // not in line with the roads: any axis will do
                }
                if (grid != null)
                {
                    grid.Name = r.Name;
                    if (scored && RoutePreview.SetProposal(plan.Start, grid.Program, height))
                    {
                        grid.Score = Survey.Score(RoutePreview.Cells, height);
                        grid.Ore = richest ? Survey.OreIn(RoutePreview.Cells, height) : 0;
                    }

                    return grid;
                }

                why = gridFailure;
            }

            var extras = richest ? new[] { 0, 3, 6, 9, 12, 16, 20, 24 } : scored && !levelCut ? new[] { 0, 4, 8, 12, 16 } : new[] { 0 };
            foreach (var tier in SquareFirst(Shapes(dx, dz, safest), yawIn, yawOut))
            {
                Result best = null;
                foreach (var shape in tier)
                {
                    foreach (var extra in extras)
                    {
                        string failure;
                        var found = levelCut ? TryLevel(plan, shape, out failure) : TryShape(world, plan, shape, safest, height, cover + extra, out failure);
                        if (found == null)
                        {
                            why = why ?? failure;
                            break; // deeper needs more room still
                        }

                        found.Extra = extra;
                        if (scored && RoutePreview.SetProposal(plan.Start, found.Program, height))
                        {
                            found.Score = Survey.Score(RoutePreview.Cells, height);
                            found.Ore = richest ? Survey.OreIn(RoutePreview.Cells, height) : 0;
                        }

                        var worth = found.Ore * OreValue - found.Score; // richest: the most ore, less what else is in the way
                        var bestWorth = best != null ? best.Ore * OreValue - best.Score : 0;
                        if (richest ? (best == null || worth > bestWorth || (worth == bestWorth && found.Length < best.Length))
                            : (best == null || found.Score < best.Score || (found.Score == best.Score && found.Length < best.Length)))
                        {
                            best = found;
                        }

                        if (!richest && found.Score == 0)
                        {
                            break; // the shallowest clear one is the shortest
                        }
                    }
                }

                if (best != null)
                {
                    best.Name = r.Name;
                    best.Level = levelCut;
                    return best;
                }
            }

            r.Failure = why ?? "No route fits between START and END.";
            return r;
        }

        /// <summary>The skeleton with one steady grade from the START's floor to the END's on its cardinal legs, or null where it does not fit or the ground does not cover it.</summary>
        private static Result TryGraded(World world, Plan plan, Shape s, int height, int cover)
        {
            var lens = Layout(s, 0, 0);
            if (lens == null || plan.Start.y < 5 || plan.End.y < 5)
            {
                return null;
            }

            var cardinal = new bool[lens.Length];
            for (var i = 0; i < lens.Length; i++)
            {
                cardinal[i] = Norm(s.Yaw[i]) % 90 == 0;
            }

            var rise = plan.End.y - plan.Start.y;
            int[] steps;
            int run;
            if (!TunnelGrade.Share(lens, cardinal, rise, out steps, out run))
            {
                return null;
            }

            var ground = Sample(world, plan, s, lens);
            var floor = new int[ground.Length];
            var program = new BoreProgram();
            var arc = s.Mode == 0 ? 0 : (int)Math.Round(s.Radius * Math.PI / 4.0);
            var at = 0;
            var y = plan.Start.y;
            for (var i = 0; i < lens.Length; i++)
            {
                if (i > 0)
                {
                    program.Segments.Add(new Segment { Kind = SegmentKind.Turn, Left = !s.Right[i - 1], Angle = 45, Radius = s.Radius });
                    for (var m = 0; m < arc && at < floor.Length; m++)
                    {
                        floor[at++] = y;
                    }
                }

                var slope = steps[i] * run;
                var before = (lens[i] - slope) / 2;
                var after = lens[i] - slope - before;
                var dir = (GoDir)((int)GoDir.North + Norm(s.Yaw[0]) / 45);
                if (i == 0)
                {
                    // the first metre sets the heading
                    program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = dir, Length = slope > 0 ? Math.Max(1, before) : lens[0] });
                    if (slope > 0)
                    {
                        before = Math.Max(1, before);
                        after = lens[0] - slope - before;
                    }
                }
                else if (before > 0)
                {
                    program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.Forward, Length = slope > 0 ? before : lens[i] });
                }

                for (var m = 0; m < lens[i] && at < floor.Length; m++)
                {
                    var climbed = slope > 0 ? Math.Max(0, Math.Min(slope, m - before)) / run : 0;
                    floor[at++] = y + Math.Sign(rise) * climbed;
                }

                if (slope > 0)
                {
                    program.Segments.Add(Slope(rise > 0, run, slope));
                    if (after > 0)
                    {
                        program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.Forward, Length = after });
                    }

                    y += Math.Sign(rise) * steps[i];
                }
            }

            while (at < floor.Length)
            {
                floor[at++] = y;
            }

            if (!TunnelGrade.Covered(ground, floor, height, cover))
            {
                return null;
            }

            var result = new Result { Program = program.ToString(), Length = arc * (lens.Length - 1) };
            foreach (var l in lens)
            {
                result.Length += l;
            }

            return result;
        }

        /// <summary>A flat cut: the skeleton at the START's level, no dive and no climb.</summary>
        private static Result TryLevel(Plan plan, Shape s, out string failure)
        {
            failure = null;
            var lens = Layout(s, 0, 0);
            if (lens == null)
            {
                failure = "START and END are too close together for the turns.";
                return null;
            }

            if (plan.Start.y < 5)
            {
                failure = "The START is too low for a tunnel (bedrock).";
                return null;
            }

            var program = new BoreProgram();
            for (var i = 0; i < lens.Length; i++)
            {
                if (i > 0)
                {
                    program.Segments.Add(new Segment { Kind = SegmentKind.Turn, Left = !s.Right[i - 1], Angle = 45, Radius = s.Radius });
                }

                program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = i == 0 ? (GoDir)((int)GoDir.North + Norm(s.Yaw[0]) / 45) : GoDir.Forward, Length = lens[i] });
            }

            var result = new Result { Program = program.ToString(), Level = true };
            result.Length = s.Mode == 0 ? 0 : (int)Math.Round(s.Radius * Math.PI / 4.0) * (lens.Length - 1);
            foreach (var l in lens)
            {
                result.Length += l;
            }

            return result;
        }

        private static Result TryShape(World world, Plan plan, Shape s, bool safest, int height, int cover, out string failure)
        {
            failure = null;
            var lens = Layout(s, 0, 0);
            if (lens == null)
            {
                failure = "START and END are too close together for the turns.";
                return null;
            }

            int dive = 0, climb = 0, ld = 0, lc = 0;
            for (var pass = 0; pass < 3; pass++)
            {
                var ground = Sample(world, plan, s, lens);
                var end = ground.Length - 1;
                var lowest = int.MaxValue;
                for (var m = Math.Min(6, end); m <= end - Math.Min(6, end); m++)
                {
                    lowest = Math.Min(lowest, ground[m] - height - cover);
                }

                var y0 = plan.Start.y;
                var level = Math.Min(lowest, y0 - 1);
                if (level < 4)
                {
                    failure = "The ground is too low here for " + cover + " m of cover over a " + height + " m tunnel (it would reach bedrock).";
                    return null;
                }

                var riseDown = y0 - level;
                var riseUp = Math.Max(1, plan.End.y - level); // the climb ends at the portal's floor
                var diveOrder = new List<int>(DiveRuns);
                var climbOrder = new List<int>(ClimbRuns);
                if (safest)
                {
                    diveOrder.Reverse();
                    climbOrder.Reverse();
                }

                int[] fit = null;
                foreach (var d in diveOrder)
                {
                    foreach (var c in climbOrder)
                    {
                        fit = Layout(s, riseDown * d, riseUp * c);
                        if (fit != null)
                        {
                            dive = d;
                            climb = c;
                            ld = riseDown * d;
                            lc = riseUp * c;
                            break;
                        }
                    }

                    if (fit != null)
                    {
                        break;
                    }
                }

                if (fit == null)
                {
                    failure = "Not enough room between START and END to dive " + riseDown + " m and climb " + riseUp + " m with " + cover + " m of cover. Move them further apart.";
                    return null;
                }

                var same = fit.Length == lens.Length;
                for (var i = 0; same && i < fit.Length; i++)
                {
                    same = fit[i] == lens[i];
                }

                lens = fit;
                if (same)
                {
                    break;
                }
            }

            var program = new BoreProgram();
            program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = (GoDir)((int)GoDir.North + Norm(s.Yaw[0]) / 45), Length = 1 });
            program.Segments.Add(Slope(false, dive, ld));
            var last = lens.Length - 1;
            for (var i = 0; i <= last; i++)
            {
                if (i > 0)
                {
                    program.Segments.Add(new Segment { Kind = SegmentKind.Turn, Left = !s.Right[i - 1], Angle = 45, Radius = s.Radius });
                }

                var level = lens[i] - (i == 0 ? 1 + ld : 0) - (i == last ? lc : 0);
                if (level > 0)
                {
                    program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.Forward, Length = level });
                }
            }

            program.Segments.Add(Slope(true, climb, lc));
            var result = new Result { Program = program.ToString() };
            var arcs = s.Mode == 0 ? 0 : (int)Math.Round(s.Radius * Math.PI / 4.0) * last;
            result.Length = arcs;
            foreach (var l in lens)
            {
                result.Length += l;
            }

            return result;
        }

        private static Segment Slope(bool ascend, int run, int length)
        {
            return new Segment { Kind = SegmentKind.Slope, Ascend = ascend, Rise = 1, Run = run, Length = length, Breach = true };
        }

        /// <summary>Lengths of the two legs (metres along each heading) that, with a 45 degree turn of the given radius between them, cover the displacement.</summary>
        private static bool Legs(int dx, int dz, int yawA, int yawB, bool right, int radius, out int la, out int lb)
        {
            la = lb = 0;
            double ya = yawA * Math.PI / 180.0, yb = yawB * Math.PI / 180.0;
            var side = right ? 1.0 : -1.0;
            var fwd = radius * Math.Sin(Math.PI / 4.0);
            var lat = radius * (1 - Math.Cos(Math.PI / 4.0)) * side;
            var rx = dx - (Math.Sin(ya) * fwd + Math.Sin(ya + Math.PI / 2) * lat);
            var rz = dz - (Math.Cos(ya) * fwd + Math.Cos(ya + Math.PI / 2) * lat);
            double ax = Math.Sin(ya), az = Math.Cos(ya), bx = Math.Sin(yb), bz = Math.Cos(yb);
            var det = ax * bz - az * bx;
            if (Math.Abs(det) < 1e-6)
            {
                return false;
            }

            var a = (rx * bz - rz * bx) / det;
            var b = (ax * rz - az * rx) / det;
            if (a < 3 || b < 3)
            {
                return false;
            }

            la = (int)Math.Round(a);
            lb = (int)Math.Round(b);
            return true;
        }

        /// <summary>What the walked proposal is like: length, the least rock over the roof away from the ends, how far it ends from the END.</summary>
        public static void Describe(Result r, Plan plan, int height)
        {
            var world = GameManager.Instance.World;
            var cells = RoutePreview.Cells;
            if (cells.Count == 0)
            {
                r.Failure = "The program did not walk.";
                return;
            }

            var least = int.MaxValue;
            // the two slopes are open cuts where they meet the ground: the cover is measured between them
            var from = r.Level ? 0 : RoutePreview.Nodes.Count > 2 ? RoutePreview.Nodes[1].Index + 1 : 8; // after the 1 m heading segment and the dive
            var to = r.Level ? cells.Count : RoutePreview.Nodes.Count > 1 ? RoutePreview.Nodes[RoutePreview.Nodes.Count - 2].Index : cells.Count - 8;
            for (var i = from; i < to; i++)
            {
                var g = Survey.GroundHeight(world, cells[i].x + 0.5f, cells[i].z + 0.5f);
                least = Math.Min(least, g - cells[i].y - height);
            }

            var end = cells[cells.Count - 1];
            r.MinCover = least == int.MaxValue ? 0 : Math.Max(0, least);
            r.Miss = (int)Math.Round(Math.Sqrt((double)(end.x - plan.End.x) * (end.x - plan.End.x) + (double)(end.z - plan.End.z) * (end.z - plan.End.z)));
            r.Summary = r.Name + ": " + cells.Count + " m bored, least cover " + r.MinCover + " m, ends " + r.Miss + " m from the END."
                + (r.Ore > 0 ? " " + r.Ore + " ore blocks in the cut." : "")
                + (r.Extra > 0 ? " Runs " + r.Extra + " m deeper to pass under what the survey found." : "")
                + (Survey.Hazards.Count > 0 && Survey.HasFor(plan) && r.Score == 0 ? " Clear of everything surveyed." : "") + "  " + r.Program;
        }
    }
}

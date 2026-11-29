using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Proposes a program from a plan's START to its END using the heightmap alone: dive from the START, run level under the highest ground
    /// with the rock cover wanted over the roof, and climb to the END. Headings are eighths of the compass, so a bearing that is not one of
    /// them is two legs joined by a 45 degree turn. Two proposals: fastest (steepest grades the machine may use, least cover) and
    /// safest (gentlest grades that fit, most cover, a wider turn). Ore, water and caves need the voxels and are not looked at yet.
    /// </summary>
    public static class RouteSearch
    {
        public sealed class Result
        {
            public string Name, Program, Failure;
            public int Length, MinCover, Miss;
            public string Summary;
        }

        private static readonly int[] DiveRuns = { 1, 2, 3, 4, 6, 8 };   // steepest first
        private static readonly int[] ClimbRuns = { 3, 4, 6, 8 };         // steepest first (no steeper than 1:3)

        public static Result Make(Plan plan, bool safest, int height)
        {
            var r = new Result { Name = safest ? "Safest" : "Fastest" };
            var world = GameManager.Instance.World;
            if (world == null || plan == null || !plan.HasEnd)
            {
                r.Failure = "The plan needs a START and an END.";
                return r;
            }

            var cover = safest ? 6 : 3;
            var dx = plan.End.x - plan.Start.x;
            var dz = plan.End.z - plan.Start.z;
            if (Math.Abs(dx) + Math.Abs(dz) < 12)
            {
                r.Failure = "START and END are too close together for a tunnel.";
                return r;
            }

            // the horizontal skeleton: one heading, or two joined by a 45 degree turn
            int yawA = 0, yawB = 0, la = 0, lb = 0, radius = 0;
            bool right = false, twoLegs = false;
            var bearing = Math.Atan2(dx, dz) * 180.0 / Math.PI;
            if (bearing < 0)
            {
                bearing += 360.0;
            }

            var nearest = (int)Math.Round(bearing / 45.0) % 8;
            if (Math.Abs(bearing - Math.Round(bearing / 45.0) * 45.0) < 0.6 || dx == 0 || dz == 0 || Math.Abs(dx) == Math.Abs(dz))
            {
                yawA = nearest * 45;
                la = (int)Math.Round(Math.Sqrt((double)dx * dx + (double)dz * dz));
            }
            else
            {
                twoLegs = true;
                var low = (int)Math.Floor(bearing / 45.0);
                var best = int.MaxValue;
                foreach (var first in new[] { low, low + 1 })
                {
                    var second = first == low ? low + 1 : low;
                    var turnsRight = second > first;
                    foreach (var rad in safest ? new[] { 12, 8, 6, 4, 3 } : new[] { 6, 4, 3 })
                    {
                        int a, b;
                        if (!Legs(dx, dz, first * 45, second * 45, turnsRight, rad, out a, out b))
                        {
                            continue;
                        }

                        var total = a + b + (int)(rad * Math.PI / 4.0);
                        if (total < best)
                        {
                            best = total;
                            yawA = ((first % 8) + 8) % 8 * 45;
                            yawB = ((second % 8) + 8) % 8 * 45;
                            la = a;
                            lb = b;
                            radius = rad;
                            right = turnsRight;
                        }

                        break; // the widest turn that fits for this order
                    }
                }

                if (best == int.MaxValue)
                {
                    r.Failure = "No two-heading route fits between START and END (too close for the turn).";
                    return r;
                }
            }

            // the ground along the skeleton, a metre at a time
            var arc = twoLegs ? (int)Math.Round(radius * Math.PI / 4.0) : 0;
            var total2 = la + arc + lb;
            var ground = new int[total2 + 1];
            double px = plan.Start.x + 0.5, pz = plan.Start.z + 0.5;
            var ya = yawA * Math.PI / 180.0;
            var yb = yawB * Math.PI / 180.0;
            var side = right ? 1.0 : -1.0;
            var arcFwd = twoLegs ? radius * Math.Sin(Math.PI / 4.0) : 0;
            var arcLat = twoLegs ? radius * (1 - Math.Cos(Math.PI / 4.0)) * side : 0;
            var turnX = px + Math.Sin(ya) * la;
            var turnZ = pz + Math.Cos(ya) * la;
            var outX = turnX + Math.Sin(ya) * arcFwd + Math.Sin(ya + Math.PI / 2) * arcLat;
            var outZ = turnZ + Math.Cos(ya) * arcFwd + Math.Cos(ya + Math.PI / 2) * arcLat;
            for (var s = 0; s <= total2; s++)
            {
                double x, z;
                if (s <= la)
                {
                    x = px + Math.Sin(ya) * s;
                    z = pz + Math.Cos(ya) * s;
                }
                else if (s <= la + arc)
                {
                    var f = (s - la) / (double)Math.Max(1, arc);
                    x = turnX + (outX - turnX) * f;
                    z = turnZ + (outZ - turnZ) * f;
                }
                else
                {
                    x = outX + Math.Sin(yb) * (s - la - arc);
                    z = outZ + Math.Cos(yb) * (s - la - arc);
                }

                ground[s] = (int)world.GetHeightAt((float)x, (float)z);
            }

            // the level of the run: under the highest ground with the cover wanted over the roof
            var lowest = int.MaxValue;
            for (var s = Math.Min(6, total2); s <= total2 - Math.Min(6, total2); s++)
            {
                lowest = Math.Min(lowest, ground[s] - height - cover);
            }

            var y0 = plan.Start.y;
            var level = Math.Min(lowest, y0 - 1);
            if (level < 4)
            {
                r.Failure = "The ground is too low here for " + cover + " m of cover over a " + height + " m tunnel (it would reach bedrock).";
                return r;
            }

            var y1 = ground[total2];
            var riseDown = y0 - level;
            var riseUp = Math.Max(1, y1 + 1 - level); // the climb goes on until its floor is level with the ground: a breach
            var diveOrder = new List<int>(DiveRuns);
            var climbOrder = new List<int>(ClimbRuns);
            if (safest)
            {
                diveOrder.Reverse();
                climbOrder.Reverse();
            }

            int dive = 0, climb = 0, ld = 0, lc = 0;
            foreach (var d in diveOrder)
            {
                foreach (var c in climbOrder)
                {
                    var down = riseDown * d;
                    var up = riseUp * c;
                    var fits = twoLegs ? down + 1 <= la && up <= lb : down + 1 + up <= la;
                    if (fits)
                    {
                        dive = d;
                        climb = c;
                        ld = down;
                        lc = up;
                        goto found;
                    }
                }
            }

            r.Failure = "Not enough room between START and END to dive " + riseDown + " m and climb " + riseUp + " m with " + cover + " m of cover. Move them further apart.";
            return r;

        found:
            ;
            var program = new BoreProgram();
            var dirA = (GoDir)((int)GoDir.North + yawA / 45);
            program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = dirA, Length = 1 });
            program.Segments.Add(Slope(false, dive, ld));
            if (twoLegs)
            {
                if (la - 1 - ld > 0)
                {
                    program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.Forward, Length = la - 1 - ld });
                }

                program.Segments.Add(new Segment { Kind = SegmentKind.Turn, Left = !right, Angle = 45, Radius = radius });
                if (lb - lc > 0)
                {
                    program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.Forward, Length = lb - lc });
                }
            }
            else if (la - 1 - ld - lc > 0)
            {
                program.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.Forward, Length = la - 1 - ld - lc });
            }

            program.Segments.Add(Slope(true, climb, lc));
            r.Program = program.ToString();
            r.Length = total2;
            return r;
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
            var from = RoutePreview.Nodes.Count > 2 ? RoutePreview.Nodes[1].Index + 1 : 8; // after the 1 m heading segment and the dive
            var to = RoutePreview.Nodes.Count > 1 ? RoutePreview.Nodes[RoutePreview.Nodes.Count - 2].Index : cells.Count - 8;
            for (var i = from; i < to; i++)
            {
                var g = (int)world.GetHeightAt(cells[i].x + 0.5f, cells[i].z + 0.5f);
                least = Math.Min(least, g - cells[i].y - height);
            }

            var end = cells[cells.Count - 1];
            r.MinCover = least == int.MaxValue ? 0 : least;
            r.Miss = (int)Math.Round(Math.Sqrt((double)(end.x - plan.End.x) * (end.x - plan.End.x) + (double)(end.z - plan.End.z) * (end.z - plan.End.z)));
            r.Summary = r.Name + ": " + cells.Count + " m bored, least cover " + r.MinCover + " m, ends " + r.Miss + " m from the END.  " + r.Program;
        }
    }
}

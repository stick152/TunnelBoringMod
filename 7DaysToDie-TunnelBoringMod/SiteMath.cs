using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The zones of a runway site, with no game types: the runway box (strip plus the margin that is searched, levelled and felled), one box beside it on each side, and a fan past each end
    /// (the approach and departure lane). Each zone has its own outline and its own rule for what blocks it, so the map can say which one has the trouble.
    /// </summary>
    internal static class SiteMath
    {
        public enum Zone { None = 0, Strip = 1, Left = 2, Right = 3, FanStart = 4, FanEnd = 5 }

        public static readonly Zone[] All = { Zone.Strip, Zone.Left, Zone.Right, Zone.FanStart, Zone.FanEnd };

        public const float SideBand = 20f;        // the side boxes reach this far out from the paved edge (the margin is inside the runway box)
        public const float SideSlope = 1f / 7f;   // what may stand there rises this much per metre out (the transitional surface), above what is grass
        public const float MinStructure = 2f;     // a structure is something standing at least this far above the ground it is on (less is the ground)
        public const float ClusterGap = 4f;       // blocking columns this close are one thing

        public static string Name(Zone z)
        {
            switch (z)
            {
                case Zone.Strip: return "runway";
                case Zone.Left: return "left side";
                case Zone.Right: return "right side";
                case Zone.FanStart: return "start-end approach and departure";
                case Zone.FanEnd: return "far-end approach and departure";
                default: return "";
            }
        }

        public struct Frame
        {
            public float X0, Z0, Ux, Uz, Rx, Rz, Length, Width, Heading;
        }

        public static Frame MakeFrame(float x0, float z0, float x1, float z1, float width)
        {
            float heading, length;
            LayoutMath.Geometry(x0, z0, x1, z1, out heading, out length);
            var r = heading * Math.PI / 180.0;
            float ux = (float)Math.Sin(r), uz = (float)Math.Cos(r);
            return new Frame { X0 = x0, Z0 = z0, Ux = ux, Uz = uz, Rx = uz, Rz = -ux, Length = length, Width = width, Heading = heading };
        }

        public static float Along(Frame f, float x, float z)
        {
            return (x - f.X0) * f.Ux + (z - f.Z0) * f.Uz;
        }

        public static float Across(Frame f, float x, float z)
        {
            return (x - f.X0) * f.Rx + (z - f.Z0) * f.Rz;
        }

        /// <summary>Which zone a point is in (the zones do not overlap). <paramref name="outDist"/> is how far past the strip's end it is (fans), <paramref name="edgeDist"/> how far off the paved edge (the runway box and the sides).</summary>
        public static Zone Classify(Frame f, float x, float z, out float outDist, out float edgeDist)
        {
            float a = Along(f, x, z), c = Across(f, x, z);
            outDist = 0f;
            edgeDist = Math.Max(0f, Math.Abs(c) - f.Width / 2f);
            if (a >= -RunwayMath.Margin && a <= f.Length + RunwayMath.Margin)
            {
                var ac = Math.Abs(c);
                if (ac <= f.Width / 2f + RunwayMath.Margin)
                {
                    return Zone.Strip;
                }

                return ac <= f.Width / 2f + SideBand ? (c < 0f ? Zone.Left : Zone.Right) : Zone.None;
            }

            var start = a < 0f;
            outDist = start ? -a : a - f.Length;
            if (outDist > ObstacleMath.LaneLength || Math.Abs(c) > ObstacleMath.HalfWidth(f.Width, outDist))
            {
                return Zone.None;
            }

            return start ? Zone.FanStart : Zone.FanEnd;
        }

        /// <summary>The highest a structure may stand in the zone before it blocks the runway, above the ground it is on (for the fans, above the strip's level). A structure in the runway box always blocks.</summary>
        public static float Allowed(Frame f, Zone z, float outDist, float edgeDist)
        {
            switch (z)
            {
                case Zone.Strip:
                    return 0f;
                case Zone.Left:
                case Zone.Right:
                    return ObstacleMath.Ignore + Math.Max(0f, edgeDist - RunwayMath.Margin) * SideSlope;
                default:
                    char surface;
                    return Math.Max(ObstacleMath.Ignore, ObstacleMath.Ceiling(outDist, f.Length, out surface));
            }
        }

        /// <summary>The outline of a zone as world points (x, z), in order round it.</summary>
        public static List<float[]> Outline(Frame f, Zone z)
        {
            var pts = new List<float[]>();
            float m = RunwayMath.Margin, hw = f.Width / 2f;
            switch (z)
            {
                case Zone.Strip:
                    pts.Add(At(f, -m, -(hw + m)));
                    pts.Add(At(f, f.Length + m, -(hw + m)));
                    pts.Add(At(f, f.Length + m, hw + m));
                    pts.Add(At(f, -m, hw + m));
                    break;
                case Zone.Left:
                    pts.Add(At(f, -m, -(hw + SideBand)));
                    pts.Add(At(f, f.Length + m, -(hw + SideBand)));
                    pts.Add(At(f, f.Length + m, -(hw + m)));
                    pts.Add(At(f, -m, -(hw + m)));
                    break;
                case Zone.Right:
                    pts.Add(At(f, -m, hw + m));
                    pts.Add(At(f, f.Length + m, hw + m));
                    pts.Add(At(f, f.Length + m, hw + SideBand));
                    pts.Add(At(f, -m, hw + SideBand));
                    break;
                default:
                    var start = z == Zone.FanStart;
                    var outs = new List<float> { m };
                    var clampOut = (ObstacleMath.MaxHalfWidth - hw - ObstacleMath.SideMargin) / ObstacleMath.Spread; // where the lane stops widening
                    if (clampOut > m && clampOut < ObstacleMath.LaneLength)
                    {
                        outs.Add(clampOut);
                    }

                    outs.Add(ObstacleMath.LaneLength);
                    foreach (var side in new[] { -1f, 1f })
                    {
                        for (var i = side < 0 ? 0 : outs.Count - 1; side < 0 ? i < outs.Count : i >= 0; i += side < 0 ? 1 : -1)
                        {
                            var along = start ? -outs[i] : f.Length + outs[i];
                            pts.Add(At(f, along, side * ObstacleMath.HalfWidth(f.Width, outs[i])));
                        }
                    }

                    break;
            }

            return pts;
        }

        /// <summary>True when a strip's footprint stays inside an area: the paved strip with its margin and, with <paramref name="lanes"/>, the approach and departure lanes at both ends. The strip is centred on
        /// (cx, cz) along <paramref name="heading"/> (compass degrees). Every outline point and every 8 m along the outline edges must be inside, and no corner of the area may poke into the footprint.</summary>
        public static bool FootprintInside(Func<double, double, bool> inside, IList<double> areaX, IList<double> areaZ, double cx, double cz, double heading, double length, double width, bool lanes)
        {
            var r = heading * Math.PI / 180.0;
            float ux = (float)Math.Sin(r), uz = (float)Math.Cos(r);
            var half = (float)length / 2f;
            var f = MakeFrame((float)cx - ux * half, (float)cz - uz * half, (float)cx + ux * half, (float)cz + uz * half, (float)width);
            var zones = lanes ? new[] { Zone.Strip, Zone.FanStart, Zone.FanEnd } : new[] { Zone.Strip };
            foreach (var z in zones)
            {
                var pts = Outline(f, z);
                for (var i = 0; i < pts.Count; i++)
                {
                    var a = pts[i];
                    var b = pts[(i + 1) % pts.Count];
                    var span = (float)Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]));
                    var steps = Math.Max(1, (int)Math.Ceiling(span / 8f));
                    for (var s = 0; s < steps; s++)
                    {
                        var t = (float)s / steps;
                        if (!inside(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
                        {
                            return false;
                        }
                    }
                }

                // a notch of the area poking into the footprint (every edge of the footprint can still be inside)
                for (var k = 0; k < areaX.Count; k++)
                {
                    if (PointIn(pts, (float)areaX[k], (float)areaZ[k]))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool PointIn(List<float[]> poly, float x, float z)
        {
            var inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                if ((poly[i][1] > z) != (poly[j][1] > z) && x < (poly[j][0] - poly[i][0]) * (z - poly[i][1]) / (poly[j][1] - poly[i][1]) + poly[i][0])
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        private static float[] At(Frame f, float along, float across)
        {
            return new[] { f.X0 + f.Ux * along + f.Rx * across, f.Z0 + f.Uz * along + f.Rz * across };
        }

        public static long ChunkKey(float x, float z)
        {
            return LayoutMath.Key((int)Math.Floor(x / 16f), (int)Math.Floor(z / 16f));
        }

        /// <summary>The chunks (as keys) each zone touches, found by sampling the chunk every 4 blocks.</summary>
        public static Dictionary<Zone, HashSet<long>> ChunksOf(Frame f)
        {
            var result = new Dictionary<Zone, HashSet<long>>();
            foreach (var z in All)
            {
                result[z] = new HashSet<long>();
            }

            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var zone in All)
            {
                foreach (var p in Outline(f, zone))
                {
                    minX = Math.Min(minX, p[0]);
                    maxX = Math.Max(maxX, p[0]);
                    minZ = Math.Min(minZ, p[1]);
                    maxZ = Math.Max(maxZ, p[1]);
                }
            }

            for (var cx = (int)Math.Floor(minX / 16f); cx <= (int)Math.Floor(maxX / 16f); cx++)
            {
                for (var cz = (int)Math.Floor(minZ / 16f); cz <= (int)Math.Floor(maxZ / 16f); cz++)
                {
                    for (var i = 0; i < 4; i++)
                    {
                        for (var j = 0; j < 4; j++)
                        {
                            float o, e;
                            var zone = Classify(f, cx * 16 + i * 4 + 2, cz * 16 + j * 4 + 2, out o, out e);
                            if (zone != Zone.None)
                            {
                                result[zone].Add(LayoutMath.Key(cx, cz));
                            }
                        }
                    }
                }
            }

            return result;
        }

        public struct Hit
        {
            public float X, Z, Top, Stand;   // where, the world y of the top, and how far it stands above its ground
            public Zone Zone;
            public string Name;
            public bool Poi;                 // read from the map's list of points of interest, not from the blocks
        }

        public sealed class Blocker
        {
            public float X, Z, Top, Stand;
            public string Name;
            public bool Poi;
            public int Columns;
            public Zone Zone;                // the first zone it was found in (the nearest to the strip when it spans several)
            public HashSet<Zone> Zones = new HashSet<Zone>();
        }

        /// <summary>Joins the blocking columns that are within <see cref="ClusterGap"/> of each other into single things (a building is many columns), each placed at its highest point.</summary>
        public static List<Blocker> Cluster(IList<Hit> hits)
        {
            var parent = new int[hits.Count];
            for (var i = 0; i < parent.Length; i++)
            {
                parent[i] = i;
            }

            Func<int, int> find = null;
            find = i => parent[i] == i ? i : (parent[i] = find(parent[i]));
            var grid = new Dictionary<long, List<int>>();
            for (var i = 0; i < hits.Count; i++)
            {
                int gx = (int)Math.Floor(hits[i].X / ClusterGap), gz = (int)Math.Floor(hits[i].Z / ClusterGap);
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        List<int> near;
                        if (grid.TryGetValue(LayoutMath.Key(gx + dx, gz + dz), out near))
                        {
                            foreach (var j in near)
                            {
                                float ex = hits[i].X - hits[j].X, ez = hits[i].Z - hits[j].Z;
                                if (ex * ex + ez * ez <= ClusterGap * ClusterGap)
                                {
                                    parent[find(i)] = find(j);
                                }
                            }
                        }
                    }
                }

                List<int> cell;
                var key = LayoutMath.Key(gx, gz);
                if (!grid.TryGetValue(key, out cell))
                {
                    grid[key] = cell = new List<int>();
                }

                cell.Add(i);
            }

            var byRoot = new Dictionary<int, Blocker>();
            for (var i = 0; i < hits.Count; i++)
            {
                var root = find(i);
                Blocker b;
                if (!byRoot.TryGetValue(root, out b))
                {
                    byRoot[root] = b = new Blocker { X = hits[i].X, Z = hits[i].Z, Top = float.MinValue, Name = hits[i].Name, Poi = hits[i].Poi, Zone = hits[i].Zone };
                }

                b.Columns++;
                b.Zones.Add(hits[i].Zone);
                if (hits[i].Zone < b.Zone)
                {
                    b.Zone = hits[i].Zone;
                }

                if (hits[i].Top > b.Top)
                {
                    b.Top = hits[i].Top;
                    b.X = hits[i].X;
                    b.Z = hits[i].Z;
                    b.Stand = hits[i].Stand;
                    b.Name = hits[i].Name;
                    b.Poi = hits[i].Poi;
                }
            }

            var list = new List<Blocker>(byRoot.Values);
            list.Sort((p, q) => p.Zone != q.Zone ? p.Zone.CompareTo(q.Zone) : q.Top.CompareTo(p.Top));
            return list;
        }
    }
}

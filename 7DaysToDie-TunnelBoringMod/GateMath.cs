using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// Pass tests for survey gates, with no game types. A ground marker is a vertical cylinder you walk or drive into; a ring is a disc in the air with a facing, passed by a move
    /// between two ticks that crosses its plane inside the radius. Positions are the world's metres.
    /// </summary>
    internal static class GateMath
    {
        public const float GroundHeight = 3f;   // a ground marker counts the feet from this far above its base...
        public const float GroundBelow = 1.5f;  // ...to this far below it

        public struct Gate
        {
            public float X, Y, Z;     // the centre (a ground marker: the middle of its base)
            public float NX, NZ;      // facing of a ring, horizontal and unit length
            public float Radius;
            public bool Ring;
        }

        /// <summary>A ground marker is reached when the feet are inside its cylinder.</summary>
        public static bool InsideGround(Gate g, float px, float py, float pz)
        {
            var dx = px - g.X;
            var dz = pz - g.Z;
            var dy = py - g.Y;
            return dx * dx + dz * dz <= g.Radius * g.Radius && dy <= GroundHeight && dy >= -GroundBelow;
        }

        /// <summary>
        /// A ring is passed when the move a to b crosses its plane at a point inside the radius. offset is how far from the centre it went through (0 = dead centre), forward is true
        /// when it went the way the ring faces.
        /// </summary>
        public static bool CrossedRing(Gate g, float ax, float ay, float az, float bx, float by, float bz, out float offset, out bool forward)
        {
            offset = 0f;
            forward = true;
            var sa = (ax - g.X) * g.NX + (az - g.Z) * g.NZ;
            var sb = (bx - g.X) * g.NX + (bz - g.Z) * g.NZ;
            if (sa == sb || (sa > 0f && sb > 0f) || (sa < 0f && sb < 0f))
            {
                return false;
            }

            var t = sa / (sa - sb);
            var hx = ax + (bx - ax) * t - g.X;
            var hy = ay + (by - ay) * t - g.Y;
            var hz = az + (bz - az) * t - g.Z;
            offset = (float)Math.Sqrt(hx * hx + hy * hy + hz * hz);
            forward = sb > sa;
            return offset <= g.Radius;
        }

        /// <summary>The ring's facing for a compass heading in degrees (0 = +Z, 90 = +X).</summary>
        public static void Facing(float headingDeg, out float nx, out float nz)
        {
            var r = headingDeg * (float)Math.PI / 180f;
            nx = (float)Math.Sin(r);
            nz = (float)Math.Cos(r);
        }

        public struct Spot { public double Arc;  public float X, Z, NX, NZ; }

        /// <summary>
        /// Gate positions along a survey path: one every spacing metres of path (and one at its end), each facing the way the path runs there. The path may turn at a lane end:
        /// the facing is taken from the path a couple of metres either side, so a gate on a corner faces across the turn.
        /// </summary>
        /// <summary>How far apart survey stations stand along the lane so that neighbouring discs of the given radius overlap by the given fraction of a diameter (0 = touching at the lane, 0.25 = a quarter of the diameter read twice). Never under 4 m.</summary>
        public static float StationSpacing(float radius, float overlap)
        {
            overlap = overlap < 0f ? 0f : overlap > 0.9f ? 0.9f : overlap;
            var s = 2f * radius * (1f - overlap);
            return s < 4f ? 4f : s;
        }

        /// <summary>Where stations stand along the straight line from START to END: one at each end and the rest evenly between, no further apart than maxSpacing (so the overlap asked for is the least there is). A line of no length gives one spot.</summary>
        public static System.Collections.Generic.List<Spot> StationSpots(float sx, float sz, float ex, float ez, float maxSpacing)
        {
            var list = new System.Collections.Generic.List<Spot>();
            var dx = ex - sx;
            var dz = ez - sz;
            var length = (float)Math.Sqrt(dx * dx + dz * dz);
            var nx = length > 1e-6f ? dx / length : 0f;
            var nz = length > 1e-6f ? dz / length : 1f;
            var count = length <= 1e-6f ? 1 : (int)Math.Ceiling(length / Math.Max(1f, maxSpacing)) + 1;
            for (var i = 0; i < count; i++)
            {
                var t = count == 1 ? 0f : length * i / (count - 1);
                list.Add(new Spot { X = sx + nx * t, Z = sz + nz * t, NX = nx, NZ = nz });
            }

            return list;
        }

        /// <summary>
        /// Where to set stations (each reading <paramref name="reach"/> metres round) so that a disc of <paramref name="radius"/> metres round (cx, cz) is covered: the fewest stations,
        /// a centre one and/or a ring of them, that read at least <paramref name="needed"/> of the disc. One station when it reaches the whole disc.
        /// </summary>
        public static System.Collections.Generic.List<Spot> SiteSpots(float cx, float cz, float radius, float reach, double needed = 0.97)
        {
            var best = new System.Collections.Generic.List<Spot> { new Spot { X = cx, Z = cz, NX = 1f, NZ = 0f } };
            if (reach >= radius || reach <= 0.5f)
            {
                return best;
            }

            double bestCover = SiteCover(best, cx, cz, radius, reach);
            for (var n = 2; n <= 16 && bestCover < needed; n++)
            {
                for (var withCentre = 0; withCentre <= 1; withCentre++)
                {
                    var ring = n - withCentre;
                    if (ring < 2)
                    {
                        continue;
                    }

                    for (var step = 2; step <= 40; step++)
                    {
                        var d = radius * step / 40f;
                        var list = new System.Collections.Generic.List<Spot>();
                        if (withCentre == 1)
                        {
                            list.Add(new Spot { X = cx, Z = cz, NX = 1f, NZ = 0f });
                        }

                        for (var i = 0; i < ring; i++)
                        {
                            var a = 2.0 * Math.PI * i / ring;
                            list.Add(new Spot { X = cx + d * (float)Math.Cos(a), Z = cz + d * (float)Math.Sin(a), NX = 1f, NZ = 0f });
                        }

                        var cover = SiteCover(list, cx, cz, radius, reach);
                        if (cover > bestCover)
                        {
                            bestCover = cover;
                            best = list;
                        }
                    }
                }
            }

            return best;
        }

        /// <summary>
        /// Where to set stations (each reading <paramref name="reach"/> metres round) to cover a polygon: the centres of a square grid whose cells the reach covers whole (cell side 0.9 of the reach's
        /// inscribed square), the cells that touch the outline, in rows run one way and back. A polygon smaller than a cell gets one spot in the middle of its bounding box.
        /// </summary>
        public static System.Collections.Generic.List<Spot> AreaSpots(System.Collections.Generic.IList<double> px, System.Collections.Generic.IList<double> pz, float reach)
        {
            var list = new System.Collections.Generic.List<Spot>();
            double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
            for (var i = 0; i < px.Count; i++)
            {
                minX = Math.Min(minX, px[i]);
                maxX = Math.Max(maxX, px[i]);
                minZ = Math.Min(minZ, pz[i]);
                maxZ = Math.Max(maxZ, pz[i]);
            }

            var side = Math.Max(4.0, reach * Math.Sqrt(2.0) * 0.9);
            var cols = Math.Max(1, (int)Math.Ceiling((maxX - minX) / side));
            var rows = Math.Max(1, (int)Math.Ceiling((maxZ - minZ) / side));
            var sx = (maxX - minX) / cols;
            var sz = (maxZ - minZ) / rows;
            for (var r = 0; r < rows; r++)
            {
                for (var c0 = 0; c0 < cols; c0++)
                {
                    var c = r % 2 == 0 ? c0 : cols - 1 - c0;
                    var x = minX + (c + 0.5) * sx;
                    var z = minZ + (r + 0.5) * sz;
                    if (SurveyPolygon.Inside(px, pz, x, z) || SurveyPolygon.DistanceToEdge(px, pz, x, z) <= Math.Max(sx, sz) / 2)
                    {
                        list.Add(new Spot { X = (float)x, Z = (float)z, NX = 1f, NZ = 0f });
                    }
                }
            }

            if (list.Count == 0)
            {
                list.Add(new Spot { X = (float)((minX + maxX) / 2), Z = (float)((minZ + maxZ) / 2), NX = 1f, NZ = 0f });
            }

            return list;
        }

        /// <summary>The share of the disc (sampled on a grid) inside the reach of at least one spot.</summary>
        public static double SiteCover(System.Collections.Generic.IList<Spot> spots, float cx, float cz, float radius, float reach)
        {
            var total = 0;
            var covered = 0;
            var step = radius / 20f;
            for (var gx = -radius; gx <= radius; gx += step)
            {
                for (var gz = -radius; gz <= radius; gz += step)
                {
                    if (gx * gx + gz * gz > radius * radius)
                    {
                        continue;
                    }

                    total++;
                    foreach (var s in spots)
                    {
                        var dx = cx + gx - s.X;
                        var dz = cz + gz - s.Z;
                        if (dx * dx + dz * dz <= reach * reach)
                        {
                            covered++;
                            break;
                        }
                    }
                }
            }

            return total == 0 ? 1.0 : (double)covered / total;
        }

        public static System.Collections.Generic.List<Spot> Chain(ISurveyArea area, float spacing, double from = 0)
        {
            var list = new System.Collections.Generic.List<Spot>();
            var length = area.PathLength;
            if (spacing < 5f)
            {
                spacing = 5f;
            }

            from = Math.Max(0.0, Math.Min(length, from)); // a survey carried on: the chain begins where the flight picks up
            var count = (int)Math.Ceiling((length - from) / spacing);
            for (var i = 0; i <= count; i++)
            {
                var arc = Math.Min(length, from + i * (double)spacing);
                double x, z, bx, bz, fx, fz;
                area.PathPoint(arc, out x, out z);
                area.PathPoint(Math.Max(0.0, arc - 2.0), out bx, out bz);
                area.PathPoint(Math.Min(length, arc + 2.0), out fx, out fz);
                var dx = fx - bx;
                var dz = fz - bz;
                var m = Math.Sqrt(dx * dx + dz * dz);
                if (m < 1e-6)
                {
                    continue;
                }

                list.Add(new Spot { Arc = arc, X = (float)x, Z = (float)z, NX = (float)(dx / m), NZ = (float)(dz / m) });
            }

            return list;
        }
    }
}

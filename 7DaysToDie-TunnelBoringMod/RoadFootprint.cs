using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>A block column near a road's centreline: where it is, how far along the line its nearest point lies (chainage, blocks from the START) and how far across (offset, blocks, always positive; Side is -1 left, 1 right of the direction of travel).</summary>
    internal struct RoadColumn
    {
        public int X, Z;
        public double Chainage, Offset;
        public int Side;
    }

    /// <summary>
    /// The shape of a road on the ground, as pure arithmetic (Slice 4, build step a): which columns a bent centreline covers with its paving and side slopes, and what height each should
    /// be given the design height of the road at its chainage and the natural ground. Game-free, so it is unit-tested; the build will use it the way the runway uses RunwayMath.
    /// </summary>
    internal static class RoadFootprint
    {
        /// <summary>Every column whose centre is within <paramref name="reach"/> blocks of the polyline (x, z of the points; y ignored), each with its nearest chainage and offset.</summary>
        public static List<RoadColumn> Columns(IList<RoadPoint> line, double reach)
        {
            var best = new Dictionary<long, RoadColumn>();
            double before = 0;
            for (var i = 1; i < line.Count; i++)
            {
                var a = line[i - 1];
                var b = line[i];
                var dx = b.X - a.X;
                var dz = b.Z - a.Z;
                var len = Math.Sqrt(dx * dx + dz * dz);
                if (len < 1e-9)
                {
                    continue;
                }

                var x0 = (int)Math.Floor(Math.Min(a.X, b.X) - reach);
                var x1 = (int)Math.Ceiling(Math.Max(a.X, b.X) + reach);
                var z0 = (int)Math.Floor(Math.Min(a.Z, b.Z) - reach);
                var z1 = (int)Math.Ceiling(Math.Max(a.Z, b.Z) + reach);
                for (var x = x0; x <= x1; x++)
                {
                    for (var z = z0; z <= z1; z++)
                    {
                        var px = x + 0.5 - a.X;
                        var pz = z + 0.5 - a.Z;
                        var t = Math.Max(0, Math.Min(len, (px * dx + pz * dz) / len));
                        var ox = px - dx / len * t;
                        var oz = pz - dz / len * t;
                        var off = Math.Sqrt(ox * ox + oz * oz);
                        if (off > reach)
                        {
                            continue;
                        }

                        var key = ((long)x << 32) ^ (uint)z;
                        RoadColumn old;
                        if (best.TryGetValue(key, out old) && old.Offset <= off)
                        {
                            continue;
                        }

                        best[key] = new RoadColumn { X = x, Z = z, Chainage = before + t, Offset = off, Side = (dx * pz - dz * px) >= 0 ? 1 : -1 };
                    }
                }

                before += len;
            }

            var list = new List<RoadColumn>(best.Values);
            list.Sort((p, q) => p.Chainage != q.Chainage ? p.Chainage.CompareTo(q.Chainage) : p.Offset.CompareTo(q.Offset));
            return list;
        }

        /// <summary>The height a column should end at. On the paving (offset up to half the width) it is the design height. Beyond, it slopes from the design height back to the natural ground at
        /// <paramref name="slope"/> (rise over run: 0.5 is a 1:2 bank), a bank in fill and a cut face in a cut, and is the ground itself once the slope meets it.</summary>
        public static double TargetHeight(double design, double ground, double offset, double halfWidth, double slope)
        {
            if (offset <= halfWidth)
            {
                return design;
            }

            var drop = (offset - halfWidth) * slope;
            if (design > ground)
            {
                return Math.Max(ground, design - drop);
            }

            return Math.Min(ground, design + drop);
        }

        /// <summary>How far past the paving's edge the side slope reaches before it meets the ground: the most it can be is the height difference over the slope.</summary>
        public static double SlopeReach(double maxHeightDifference, double slope)
        {
            return slope <= 0 ? 0 : maxHeightDifference / slope;
        }
    }
}

using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>One lane: from its end on the near side (0) to its far end (1), as world points.</summary>
    public struct LaneLine
    {
        public double X0, Z0, X1, Z1;

        /// <summary>The distance from the point to the lane, and how far from the near end the closest spot on it is.</summary>
        public double Distance(double x, double z, out double from)
        {
            double dx = X1 - X0, dz = Z1 - Z0;
            var len2 = dx * dx + dz * dz;
            var t = len2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((x - X0) * dx + (z - Z0) * dz) / len2));
            from = t * Math.Sqrt(len2);
            double ex = X0 + t * dx - x, ez = Z0 + t * dz - z;
            return Math.Sqrt(ex * ex + ez * ez);
        }
    }

    /// <summary>An area that can be shared out lane by lane among several fliers.</summary>
    public interface ILanedArea
    {
        List<LaneLine> Lanes(int atLeast);
    }

    /// <summary>One flier's share of an area: neighbouring lanes, flown one way and back the other, beginning at the near end of the first. Pure arithmetic, no game types.</summary>
    public sealed class LanePath : ISurveyArea
    {
        private readonly List<LaneLine> lanes;
        private readonly double[] xs, zs, arcs; // the two ends of each lane in the order they are flown

        public LanePath(List<LaneLine> lanes)
        {
            this.lanes = lanes;
            var n = lanes.Count * 2;
            xs = new double[n];
            zs = new double[n];
            arcs = new double[n];
            for (var i = 0; i < lanes.Count; i++)
            {
                var l = lanes[i];
                var back = i % 2 == 1;
                xs[2 * i] = back ? l.X1 : l.X0;
                zs[2 * i] = back ? l.Z1 : l.Z0;
                xs[2 * i + 1] = back ? l.X0 : l.X1;
                zs[2 * i + 1] = back ? l.Z0 : l.Z1;
            }

            for (var i = 1; i < n; i++)
            {
                arcs[i] = arcs[i - 1] + Math.Sqrt((xs[i] - xs[i - 1]) * (xs[i] - xs[i - 1]) + (zs[i] - zs[i - 1]) * (zs[i] - zs[i - 1]));
            }
        }

        public double PathLength { get { return arcs[arcs.Length - 1]; } }

        public void PathPoint(double arc, out double x, out double z)
        {
            arc = Math.Max(0, Math.Min(arc, PathLength));
            var i = 1;
            while (i < arcs.Length - 1 && arcs[i] < arc)
            {
                i++;
            }

            var span = arcs[i] - arcs[i - 1];
            var t = span <= 1e-9 ? 0 : (arc - arcs[i - 1]) / span;
            x = xs[i - 1] + (xs[i] - xs[i - 1]) * t;
            z = zs[i - 1] + (zs[i] - zs[i - 1]) * t;
        }

        public double ArcOf(double x, double z)
        {
            var best = 0;
            double nearest = double.MaxValue, at = 0;
            for (var i = 0; i < lanes.Count; i++)
            {
                double from;
                var d = lanes[i].Distance(x, z, out from);
                if (d < nearest)
                {
                    nearest = d;
                    best = i;
                    at = from;
                }
            }

            var length = arcs[2 * best + 1] - arcs[2 * best];
            return arcs[2 * best] + (best % 2 == 0 ? at : length - at);
        }

        public bool Contains(double x, double z, double slack)
        {
            foreach (var l in lanes)
            {
                double from;
                if (l.Distance(x, z, out from) <= slack)
                {
                    return true;
                }
            }

            return false;
        }

        public void Corners(double[] cx, double[] cz)
        {
            double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
            for (var i = 0; i < xs.Length; i++)
            {
                minX = Math.Min(minX, xs[i]);
                maxX = Math.Max(maxX, xs[i]);
                minZ = Math.Min(minZ, zs[i]);
                maxZ = Math.Max(maxZ, zs[i]);
            }

            cx[0] = minX; cz[0] = minZ;
            cx[1] = maxX; cz[1] = minZ;
            cx[2] = maxX; cz[2] = maxZ;
            cx[3] = minX; cz[3] = maxZ;
        }
    }

    internal static class SurveyLanes
    {
        /// <summary>Lanes are not made narrower than this to give more fliers a lane each.</summary>
        public const int Narrowest = 32;

        /// <summary>The lane the point belongs to.</summary>
        public static int Nearest(List<LaneLine> lanes, double x, double z)
        {
            var best = 0;
            var nearest = double.MaxValue;
            for (var i = 0; i < lanes.Count; i++)
            {
                double from;
                var d = lanes[i].Distance(x, z, out from);
                if (d < nearest)
                {
                    nearest = d;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>Shares lanes among at most this many fliers, neighbours together and about as much work each: the first lane of each share, then the lane count. A share always holds work.</summary>
        public static List<int> Share(IList<int> work, int fliers)
        {
            var total = 0;
            var busy = 0;
            foreach (var w in work)
            {
                total += w;
                busy += w > 0 ? 1 : 0;
            }

            var shares = Math.Max(1, Math.Min(fliers, busy));
            var starts = new List<int> { 0 };
            var done = 0;
            var held = 0;
            var left = busy;
            for (var i = 0; i < work.Count && starts.Count < shares; i++)
            {
                done += work[i];
                held += work[i];
                left -= work[i] > 0 ? 1 : 0;
                var toCome = shares - starts.Count; // shares still to be begun
                var target = (double)total * starts.Count / shares;
                var next = i + 1 < work.Count ? work[i + 1] : 0;
                // cut here when this is as close to an even share as it gets, or when the rest are only just enough to go round
                if (held > 0 && left >= 1 && (done + next / 2.0 >= target || left <= toCome))
                {
                    starts.Add(i + 1);
                    held = 0;
                }
            }

            starts.Add(work.Count);
            return starts;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace TunnelBoringMod
{
    /// <summary>
    /// A bucket's outline, side on, told apart: the teeth, the mouth they stand at one end of, and the back (the floor, heel and rear).
    /// The outline is the convex hull of the model's points; the teeth are the point of it furthest from the pin. Game-free.
    /// </summary>
    internal static class BucketShape
    {
        internal enum Face { Teeth, Mouth, Back }

        internal struct Sample
        {
            public Point At, Out;   // on the outline, and a unit pointing away from the bucket
            public Face Face;
        }

        internal const double TipZone = 0.25;   // metres round the point of the teeth that are the teeth

        private static double Length(double z, double y) => Math.Sqrt(z * z + y * y);
        private static double Turn(Point o, Point a, Point b) => (a.Z - o.Z) * (b.Y - o.Y) - (a.Y - o.Y) * (b.Z - o.Z);

        /// <summary>The convex hull, anticlockwise with forward (Z) to the right.</summary>
        internal static List<Point> Hull(IEnumerable<Point> points)
        {
            var sorted = points.OrderBy(p => p.Z).ThenBy(p => p.Y).ToList();
            if (sorted.Count < 3) return sorted;
            var hull = new List<Point>();
            for (var pass = 0; pass < 2; pass++)
            {
                var start = hull.Count;
                foreach (var p in sorted)
                {
                    while (hull.Count >= start + 2 && Turn(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 1e-9) hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }

                hull.RemoveAt(hull.Count - 1);
                sorted.Reverse();
            }

            return hull;
        }

        /// <summary>Points along the outline every <paramref name="step"/> metres or closer, each with its face.</summary>
        internal static Sample[] Of(IEnumerable<Point> points, Point pin, double step)
        {
            var hull = Hull(points);
            var n = hull.Count;
            if (n < 3) return new Sample[0];
            var tip = Enumerable.Range(0, n).OrderByDescending(i => Length(hull[i].Z - pin.Z, hull[i].Y - pin.Y)).First();

            // the mouth runs from the teeth towards the pin, as far as the outline keeps coming nearer it; the rest is the back
            int Clear(int way)
            {
                var i = tip;
                for (var k = 0; k < n; k++)
                {
                    i = (i + way + n) % n;
                    if (Length(hull[i].Z - hull[tip].Z, hull[i].Y - hull[tip].Y) > TipZone) break;
                }

                return i;
            }

            double FromPin(int i) => Length(hull[i].Z - pin.Z, hull[i].Y - pin.Y);
            var toMouth = FromPin(Clear(1)) < FromPin(Clear(-1)) ? 1 : -1;
            var mouth = new bool[n];     // by the edge starting at this corner, going anticlockwise
            for (int i = tip, k = 0; k < n; k++)
            {
                var next = (i + toMouth + n) % n;
                if (FromPin(next) > FromPin(i)) break;
                mouth[toMouth > 0 ? i : next] = true;
                i = next;
            }

            // the teeth point away from what is behind them on both sides: one direction for all of them
            Point before = hull[Clear(-1)], after = hull[Clear(1)];
            double iz = hull[tip].Z - before.Z, iy = hull[tip].Y - before.Y, oz = hull[tip].Z - after.Z, oy = hull[tip].Y - after.Y;
            double il = Length(iz, iy), ol = Length(oz, oy);
            var pz = iz / il + oz / ol;
            var py = iy / il + oy / ol;
            var pl = Length(pz, py);
            var point = new Point(pz / pl, py / pl);

            var samples = new List<Sample>();
            for (var i = 0; i < n; i++)
            {
                Point a = hull[i], b = hull[(i + 1) % n];
                double dz = b.Z - a.Z, dy = b.Y - a.Y, long_ = Length(dz, dy);
                if (long_ < 1e-6) continue;
                var steps = (int)Math.Ceiling(long_ / step);
                for (var s = 0; s < steps; s++)
                {
                    var f = (s + 0.5) / steps;
                    var at = new Point(a.Z + dz * f, a.Y + dy * f);
                    var face = Length(at.Z - hull[tip].Z, at.Y - hull[tip].Y) <= TipZone ? Face.Teeth : mouth[i] ? Face.Mouth : Face.Back;
                    samples.Add(new Sample { At = at, Out = face == Face.Teeth ? point : new Point(dy / long_, -dz / long_), Face = face });
                }
            }

            samples.Add(new Sample { At = hull[tip], Out = point, Face = Face.Teeth });
            return samples.ToArray();
        }
    }
}

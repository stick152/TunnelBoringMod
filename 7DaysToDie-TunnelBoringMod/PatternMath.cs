using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>The training rings of a runway's circuit (see <see cref="CircuitMath"/>): take-off, climb straight out, crosswind, downwind, base, final and round again. No game types.</summary>
    internal static class PatternMath
    {
        public const float Spacing = 50f;
        public const float Lowest = 10f;    // no ring lower than this over the strip (its radius)
        private const float Far = 100f;     // further than this from every ring that points the way it flies: it is coming to join

        public struct Ring
        {
            public float X, Z, Alt;         // Alt is metres over the strip
            public float NX, NZ;            // the way it is flown through
            public CircuitMath.Leg Leg;
        }

        /// <summary>A line through the circuit's corners, measured along the ground.</summary>
        private sealed class Line : ISurveyArea
        {
            public readonly List<CircuitMath.Corner> Points = new List<CircuitMath.Corner>();
            public readonly List<double> Arcs = new List<double>();

            public void Add(CircuitMath.Corner c)
            {
                var n = Points.Count;
                Arcs.Add(n == 0 ? 0.0 : Arcs[n - 1] + Math.Sqrt((c.X - Points[n - 1].X) * (c.X - Points[n - 1].X) + (c.Z - Points[n - 1].Z) * (c.Z - Points[n - 1].Z)));
                Points.Add(c);
            }

            public double PathLength { get { return Arcs[Arcs.Count - 1]; } }

            public int Segment(double arc)
            {
                var i = 1;
                while (i < Arcs.Count - 1 && Arcs[i] < arc)
                {
                    i++;
                }

                return i;
            }

            private float Part(int i, double arc)
            {
                var span = Arcs[i] - Arcs[i - 1];
                return span <= 1e-9 ? 0f : (float)Math.Max(0.0, Math.Min(1.0, (arc - Arcs[i - 1]) / span));
            }

            public void PathPoint(double arc, out double x, out double z)
            {
                var i = Segment(arc);
                var t = Part(i, arc);
                x = Points[i - 1].X + (Points[i].X - Points[i - 1].X) * t;
                z = Points[i - 1].Z + (Points[i].Z - Points[i - 1].Z) * t;
            }

            public float Height(double arc)
            {
                var i = Segment(arc);
                return Points[i - 1].Alt + (Points[i].Alt - Points[i - 1].Alt) * Part(i, arc);
            }

            public double ArcOf(double x, double z) { return 0; }
            public bool Contains(double x, double z, double slack) { return false; }
            public void Corners(double[] xs, double[] zs) { }
        }

        /// <summary>The rings of the whole circuit in the order flown, from the climb-out to the end of final. The turns are rounded to what the gyrocopter can fly.</summary>
        public static List<Ring> Rings(CircuitMath.Frame f, float height)
        {
            var line = new Line();
            float x, z;
            f.At(CircuitMath.LiftoffRoll, 0f, out x, out z);
            line.Add(new CircuitMath.Corner { X = x, Z = z, Alt = 0f, Leg = CircuitMath.Leg.Departure });
            f.At(CircuitMath.LiftoffRoll + height / CircuitMath.ClimbGradient, 0f, out x, out z);
            var climbEnd = new CircuitMath.Corner { X = x, Z = z, Alt = height, Leg = CircuitMath.Leg.Departure };
            var rest = CircuitMath.GoAround(f, height, CircuitMath.LiftoffRoll, 0f); // turns past the far end of the strip, then downwind, base, final
            var along = (rest[0].X - f.OX) * f.DX + (rest[0].Z - f.OZ) * f.DZ;
            if (along > CircuitMath.LiftoffRoll + height / CircuitMath.ClimbGradient + 1f)
            {
                line.Add(climbEnd); // level before the turn
            }

            foreach (var c in rest)
            {
                line.Add(c);
            }

            var path = new RoundedPath(line);
            var rings = new List<Ring>();
            for (var arc = 0.0; arc <= line.PathLength; arc += Spacing)
            {
                var alt = line.Height(arc);
                if (alt < Lowest)
                {
                    continue;
                }

                double px, pz, bx, bz, fx, fz;
                path.PathPoint(arc, out px, out pz);
                path.PathPoint(arc - 2.0, out bx, out bz);
                path.PathPoint(arc + 2.0, out fx, out fz);
                var m = Math.Sqrt((fx - bx) * (fx - bx) + (fz - bz) * (fz - bz));
                if (m < 1e-6)
                {
                    continue;
                }

                rings.Add(new Ring { X = (float)px, Z = (float)pz, Alt = alt, NX = (float)((fx - bx) / m), NZ = (float)((fz - bz) / m), Leg = line.Points[line.Segment(arc) - 1].Leg });
            }

            return rings;
        }

        /// <summary>The ring to fly through next from here, heading (hx, hz): the one ahead of the nearest that points the same way; coming from elsewhere, the nearest on downwind.</summary>
        public static int Next(IList<Ring> rings, float x, float z, float hx, float hz)
        {
            var best = -1;
            var bestD = Far * Far;
            for (var i = 0; i < rings.Count; i++)
            {
                var r = rings[i];
                var d = (r.X - x) * (r.X - x) + (r.Z - z) * (r.Z - z);
                if (d < bestD && r.NX * hx + r.NZ * hz > 0.3f)
                {
                    bestD = d;
                    best = i;
                }
            }

            if (best >= 0)
            {
                var r = rings[best];
                return (x - r.X) * r.NX + (z - r.Z) * r.NZ > 0f ? (best + 1) % rings.Count : best;
            }

            bestD = float.MaxValue;
            for (var i = 0; i < rings.Count; i++)
            {
                var d = (rings[i].X - x) * (rings[i].X - x) + (rings[i].Z - z) * (rings[i].Z - z);
                if (rings[i].Leg == CircuitMath.Leg.Downwind && d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }

            return Math.Max(best, 0);
        }
    }
}

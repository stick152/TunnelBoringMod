using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// A machine with its bucket planted on the ground, for one physics step. Three things are solved together, each as far as it can
    /// give: the tracks hold the body up and grip by what weight is still on them; the bucket goes where the linkage puts it, within
    /// what each cylinder can turn its joint with and what the ground gives the bucket to hold by. Whatever is weakest is what moves.
    /// The game and the offline simulation both run this. Units are the caller's own, consistently (mass, length, time, force =
    /// mass x length / time squared); up is Y. Game-free.
    /// </summary>
    internal static class PlantMath
    {
        internal const double Lead = 0.15;     // metres a planted bucket may run ahead of the machine following it
        internal const double Sag = 0.2;       // metres it may be carried below its hold before the arm is forced back

        internal struct V
        {
            public double X, Y, Z;
            public V(double x, double y, double z) { X = x; Y = y; Z = z; }
            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
            public static V operator +(V a, V b) => new V(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static V operator -(V a, V b) => new V(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static V operator *(V a, double k) => new V(a.X * k, a.Y * k, a.Z * k);
            public static double Dot(V a, V b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            public static V Cross(V a, V b) => new V(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }

        /// <summary>The body: <see cref="Inverse"/> is its inverse inertia in world axes. Solving changes its velocities.</summary>
        internal struct Body
        {
            public double Mass;
            public double[,] Inverse;
            public V Velocity, Spin;
        }

        /// <summary>What the impulse at the bucket may not exceed: Dot(Of, impulse) is at most <see cref="Most"/>.</summary>
        internal struct Limit
        {
            public V Of;
            public double Most;
            public string Name;
        }

        /// <summary>A place a track stands, from the centre of mass, and the least upward speed it must be given.</summary>
        internal struct Foot
        {
            public V Arm;
            public double Rise;
        }

        internal struct Result
        {
            public V Impulse;          // on the body, at the bucket
            public V Friction;         // on the body, at its centre, from the tracks
            public double Twist;       // about the upright, from the tracks
            public double Support;     // what the tracks carried
            public string Stalled;     // the cylinder or ground that was at its limit, or null
            public bool Slid;          // the ground let the bucket go sideways: it holds from where it has got to
        }

        /// <summary>
        /// The hold trails a bucket that has moved off it, whatever let it go (the ground, a cylinder, the swing), short of the
        /// arm's lead: it goes on pulling with all there is, and the arm is never left too far from its hold to be moved. Takes and
        /// returns how far the hold is from the bucket along the ground.
        /// </summary>
        internal static void Trail(ref double x, ref double z)
        {
            var far = Math.Sqrt(x * x + z * z);
            if (far <= Lead * 0.8) return;
            x *= Lead * 0.8 / far;
            z *= Lead * 0.8 / far;
        }

        private const int Rounds = 60, Sweeps = 60;

        /// <summary>
        /// <paramref name="arm"/> runs from the centre of mass to the bucket, <paramref name="wanted"/> is the speed that keeps the
        /// bucket where it is planted (null: nothing planted), <paramref name="body"/> holds the velocities as they would be after this
        /// step untouched (gravity included). <paramref name="grip"/> is the tracks' friction on their load, 0 for none of ours.
        /// </summary>
        internal static Result Solve(ref Body body, V arm, V? wanted, IReadOnlyList<Limit> limits, IReadOnlyList<Foot> feet, double grip, double trackLength)
        {
            var result = new Result();
            var k = Response(body, arm);
            var back = Invert(k);
            var ways = new V[limits?.Count ?? 0];
            var size = new double[ways.Length];
            for (var i = 0; i < ways.Length; i++)
            {
                ways[i] = Times(back, limits[i].Of);
                size[i] = V.Dot(limits[i].Of, ways[i]);
            }

            var held = new double[ways.Length];
            var load = new double[feet.Count];
            for (var round = 0; round < Rounds; round++)
            {
                for (var i = 0; i < feet.Count; i++)
                {
                    var r = feet[i].Arm;
                    var answer = Response(body, r)[1, 1];
                    var rising = (body.Velocity + V.Cross(body.Spin, r)).Y;
                    var total = Math.Max(0, load[i] + (feet[i].Rise - rising) / answer);
                    Push(ref body, r, new V(0, total - load[i], 0));
                    load[i] = total;
                }

                if (wanted.HasValue)
                {
                    var moving = body.Velocity + V.Cross(body.Spin, arm);
                    var impulse = result.Impulse + Times(back, wanted.Value - moving);
                    // the nearest impulse, as the body answers to it, that every limit allows (Hildreth)
                    Array.Clear(held, 0, held.Length);
                    for (var sweep = 0; sweep < Sweeps; sweep++)
                    {
                        for (var i = 0; i < ways.Length; i++)
                        {
                            if (size[i] < 1e-12) continue;
                            var over = (V.Dot(limits[i].Of, impulse) - limits[i].Most) / size[i];
                            var next = Math.Max(0, held[i] + over);
                            impulse -= ways[i] * (next - held[i]);
                            held[i] = next;
                        }
                    }

                    Push(ref body, arm, impulse - result.Impulse);
                    result.Impulse = impulse;
                }

                var support = 0.0;
                foreach (var n in load) support += n;
                result.Support = support;
                if (grip <= 0) continue;
                var slide = result.Friction - new V(body.Velocity.X, 0, body.Velocity.Z) * body.Mass;
                var most = grip * support;
                if (slide.Length > most) slide *= most / slide.Length;
                body.Velocity += (slide - result.Friction) * (1 / body.Mass);
                result.Friction = slide;
                if (body.Inverse[1, 1] <= 0) continue;
                var turn = most * trackLength / 4;
                var twist = Math.Max(-turn, Math.Min(turn, result.Twist - body.Spin.Y / body.Inverse[1, 1]));
                body.Spin += Times(body.Inverse, new V(0, twist - result.Twist, 0));
                result.Twist = twist;
            }

            var worst = 0.0;
            for (var i = 0; i < ways.Length; i++)
            {
                if (limits[i].Name == "grip" && held[i] > 1e-9) result.Slid = true;
                if (held[i] > worst && limits[i].Name != null) (worst, result.Stalled) = (held[i], limits[i].Name);
            }

            return result;
        }

        /// <summary>
        /// The limits on the impulse at the bucket for a step: each joint's cylinders (in the arm's plane, <paramref name="forward"/>
        /// and <paramref name="up"/>), the swing across it, and the ground, which pushes up, never pulls down, and holds sideways by
        /// <paramref name="friction"/> of that and <paramref name="bite"/> besides. <paramref name="newtons"/> is the caller's force
        /// units to one kN.
        /// </summary>
        internal static List<Limit> Limits(Hydraulics.Joint[] joints, V forward, V up, double swing, double friction, double bite, double newtons, double step)
        {
            var list = new List<Limit>();
            var scale = newtons * step;
            for (var j = 0; j < joints.Length; j++)
            {
                var of = forward * joints[j].Forward + up * joints[j].Up;
                list.Add(new Limit { Of = of, Most = joints[j].Most * scale, Name = Hydraulics.Names[j] });
                list.Add(new Limit { Of = of * -1, Most = -joints[j].Least * scale, Name = Hydraulics.Names[j] });
            }

            var side = V.Cross(up, forward);
            list.Add(new Limit { Of = side, Most = swing * scale, Name = "swing" });
            list.Add(new Limit { Of = side * -1, Most = swing * scale, Name = "swing" });
            list.Add(new Limit { Of = new V(0, -1, 0), Most = 0 });
            for (var i = 0; i < 8; i++)
            {
                var a = i * Math.PI / 4;
                list.Add(new Limit { Of = new V(Math.Sin(a), -friction, Math.Cos(a)), Most = bite * scale, Name = "grip" });
            }

            return list;
        }

        private static void Push(ref Body body, V arm, V impulse)
        {
            body.Velocity += impulse * (1 / body.Mass);
            body.Spin += Times(body.Inverse, V.Cross(arm, impulse));
        }

        /// <summary>How a point answers an impulse on it: K = I/m + S inverse S', S the cross product with the arm.</summary>
        private static double[,] Response(Body body, V arm)
        {
            var s = new[,] { { 0, -arm.Z, arm.Y }, { arm.Z, 0, -arm.X }, { -arm.Y, arm.X, 0 } };
            var k = new double[3, 3];
            for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
            {
                k[i, j] = i == j ? 1 / body.Mass : 0;
                for (var a = 0; a < 3; a++)
                for (var b = 0; b < 3; b++) k[i, j] += s[i, a] * body.Inverse[a, b] * s[j, b];
            }

            return k;
        }

        private static V Times(double[,] m, V v) => new V(
            m[0, 0] * v.X + m[0, 1] * v.Y + m[0, 2] * v.Z,
            m[1, 0] * v.X + m[1, 1] * v.Y + m[1, 2] * v.Z,
            m[2, 0] * v.X + m[2, 1] * v.Y + m[2, 2] * v.Z);

        private static double[,] Invert(double[,] m)
        {
            var c = new double[3, 3];
            for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
                c[j, i] = m[(i + 1) % 3, (j + 1) % 3] * m[(i + 2) % 3, (j + 2) % 3] - m[(i + 1) % 3, (j + 2) % 3] * m[(i + 2) % 3, (j + 1) % 3];
            var whole = m[0, 0] * c[0, 0] + m[0, 1] * c[1, 0] + m[0, 2] * c[2, 0];
            for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++) c[i, j] /= whole;
            return c;
        }
    }
}

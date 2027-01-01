using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The vanilla digger tyres are modelled sagging: every point near the ground is pushed straight up and bulged out sideways, the rest is a
    /// true circle. This undoes it, column by column along the tyre's length. No game types (unit-tested).
    /// </summary>
    internal static class TyreShape
    {
        private const int Columns = 20;

        /// <summary>
        /// points: x (sideways), y (up), z (along) per vertex of the tyre, changed in place. Returns how much each vertex was stretched
        /// sideways and up (x, y per vertex), for turning its normal.
        /// </summary>
        internal static float[] Round(float[] points, float axleY, float axleZ, float radius)
        {
            var count = points.Length / 3;
            var stretch = new float[count * 2];
            float lo = float.MaxValue, hi = float.MinValue;
            for (var i = 0; i < count; i++)
            {
                stretch[i * 2] = stretch[i * 2 + 1] = 1f;
                if (points[i * 3 + 1] < axleY) continue;   // only the upper half shows the true width
                lo = Math.Min(lo, points[i * 3]);
                hi = Math.Max(hi, points[i * 3]);
            }

            var centre = (lo + hi) / 2f;
            var half = (hi - lo) / 2f;
            var hub = 0.45f * radius;

            // how deep and how wide the sagging tyre is, along its length
            var depth = new float[Columns + 1];
            var width = new float[Columns + 1];
            for (var k = 0; k <= Columns; k++)
            {
                var z = -radius + 2f * radius * k / Columns;
                for (var i = 0; i < count; i++)
                {
                    if (points[i * 3 + 1] >= axleY || Math.Abs(points[i * 3 + 2] - axleZ - z) > radius / Columns * 1.2f) continue;
                    depth[k] = Math.Max(depth[k], axleY - points[i * 3 + 1]);
                    width[k] = Math.Max(width[k], Math.Abs(points[i * 3] - centre));
                }
            }

            float At(float[] table, float z)
            {
                var f = Math.Min(Math.Max((z + radius) / (2f * radius) * Columns, 0f), Columns - 0.0001f);
                var k = (int)f;
                return table[k] + (table[k + 1] - table[k]) * (f - k);
            }

            for (var i = 0; i < count; i++)
            {
                var z = points[i * 3 + 2] - axleZ;
                var down = axleY - points[i * 3 + 1];
                var side = points[i * 3] - centre;
                var outer = down * down + z * z > hub * hub;
                var from = (float)Math.Sqrt(Math.Max(hub * hub - z * z, 0f));   // the hub's edge in this column: stays put
                var sagged = At(depth, z);
                if (down > from && sagged > from)
                {
                    var circle = (float)Math.Sqrt(Math.Max(radius * radius - z * z, 0f));
                    if (circle > sagged)
                    {
                        stretch[i * 2 + 1] = (circle - from) / (sagged - from);
                        points[i * 3 + 1] = axleY - (from + (down - from) * stretch[i * 2 + 1]);
                    }

                    var bulge = At(width, z);
                    if (bulge > half)
                    {
                        var weight = Math.Min((down - from) / (0.35f * (sagged - from)), 1f);
                        stretch[i * 2] = 1f - weight * (1f - half / bulge);
                        side *= stretch[i * 2];
                    }
                }

                if (outer) side = Math.Min(Math.Max(side, -half), half);
                points[i * 3] = centre + side;
            }

            return stretch;
        }

        /// <summary>A wheel rebuilt by <see cref="Lathe"/>: one entry per vertex it draws.</summary>
        internal sealed class Wheel
        {
            internal readonly List<int> From = new List<int>();         // the source vertex it is a copy of
            internal readonly List<float> Points = new List<float>();   // x, y, z per vertex
            internal readonly List<float> Uvs = new List<float>();      // u, v per vertex
            internal readonly List<float> Turns = new List<float>();    // degrees its normal turns about the axle, up toward forward
            internal readonly List<int> Triangles = new List<int>();
        }

        private const int Slices = 24;

        /// <summary>
        /// A flat tyre on a sound rim (the school bus), whose mesh is 24 equal slices about the axle. The flat can't be pulled straight (the
        /// rubber bulges and folds), so the rim is kept and the tyre is one sound slice copied all the way round. The tyre's texture runs
        /// round it once, u changing by the same amount every slice, so each copy's u is moved on by its place and the tread runs unbroken.
        /// points: x (sideways), y (up), z (along) per vertex; uv: u, v per vertex; corners: the wheel's triangles. The tyre is the triangles
        /// textured from the patch with u under <paramref name="maxU"/> and v over <paramref name="minV"/>, the rest rim and hub, which reach
        /// no farther than <paramref name="rim"/> from the axle when sound. <paramref name="from"/>: the angle (degrees, 0 the top, positive
        /// forward) of the sound slice's first edge.
        /// </summary>
        internal static Wheel Lathe(float[] points, float[] uv, IReadOnlyList<int> corners, float axleY, float axleZ, float rim, float maxU, float minV, float from)
        {
            const float step = 360f / Slices;
            float Out(int v) => (float)Math.Sqrt(Square(points[v * 3 + 1] - axleY) + Square(points[v * 3 + 2] - axleZ));
            float Angle(int v) => (float)(Math.Atan2(points[v * 3 + 2] - axleZ, points[v * 3 + 1] - axleY) * 180.0 / Math.PI);
            bool Textured(int v) => uv[v * 2] < maxU && uv[v * 2 + 1] > minV;
            int Edge(int v)
            {
                var turn = (Angle(v) - from) % 360f;
                if (turn < -180f) turn += 360f;
                else if (turn > 180f) turn -= 360f;
                return (int)Math.Round(turn / step);
            }

            // a kept point under the axle is no wider than the wheel is above it at that distance: the flat's bulge reaches inside the rim
            var above = new List<(float r, float x)>();
            var crown = -1;                  // the sound slice's outermost point: the middle of the tread
            foreach (var v in corners)
            {
                if (points[v * 3 + 1] >= axleY) above.Add((Out(v), points[v * 3]));
                if (Textured(v) && Edge(v) == 0 && (crown < 0 || Out(v) > Out(crown))) crown = v;
            }

            // the texture's length round the wheel, measured along the middle of the tread: its side walls stray onto other patches
            float uLow = float.MaxValue, uHigh = float.MinValue;
            foreach (var v in corners)
            {
                if (crown < 0 || !Textured(v) || Math.Abs(uv[v * 2 + 1] - uv[crown * 2 + 1]) > 0.006f) continue;
                uLow = Math.Min(uLow, uv[v * 2]);
                uHigh = Math.Max(uHigh, uv[v * 2]);
            }

            // the sound slice's points on the rim's outer ring, as the rim's own texture has them
            var ring = rim - 0.05f;
            var soundRing = new List<int>();
            foreach (var v in corners)
            {
                if (!Textured(v) && Out(v) > ring && Out(v) <= rim && Edge(v) == 0) soundRing.Add(v);
            }

            // a point of the rim or hub. The outer ring goes exactly where the slices expect it, or light shows between them; inside it,
            // a point under the axle is no wider than above it (the flat's bulge reaches this far)
            (float x, float y, float z, float turn) Kept(int v)
            {
                float x = points[v * 3], y = points[v * 3 + 1], z = points[v * 3 + 2];
                var r = Out(v);
                if (r > ring && soundRing.Count > 0)
                {
                    var like = soundRing[0];
                    foreach (var other in soundRing)
                    {
                        if (Math.Abs(points[other * 3] - x) < Math.Abs(points[like * 3] - x)) like = other;
                    }

                    var angle = from + step * Edge(v);
                    var radians = angle * Math.PI / 180.0;
                    return (points[like * 3], axleY + Out(like) * (float)Math.Cos(radians), axleZ + Out(like) * (float)Math.Sin(radians), 0f);
                }

                if (y >= axleY) return (x, y, z, 0f);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var (at, there) in above)
                {
                    if (Math.Abs(at - r) > 0.03f) continue;
                    lo = Math.Min(lo, there);
                    hi = Math.Max(hi, there);
                }

                return (lo <= hi ? Math.Min(Math.Max(x, lo), hi) : x, y, z, 0f);
            }

            var wheel = new Wheel();
            var made = new Dictionary<long, int>();
            int Add(int v, int slot, float x, float y, float z, float turn, float moved)
            {
                var key = (long)v * (Slices + 1) + slot;
                if (made.TryGetValue(key, out var at)) return at;
                made[key] = at = wheel.From.Count;
                wheel.From.Add(v);
                wheel.Points.Add(x);
                wheel.Points.Add(y);
                wheel.Points.Add(z);
                wheel.Uvs.Add(uv[v * 2] + moved);
                wheel.Uvs.Add(uv[v * 2 + 1]);
                wheel.Turns.Add(turn);
                return at;
            }

            var slice = new List<int>();
            var first = new List<int>();     // the vertices on the slice's first edge
            var edgeU = new float[2];        // the mean u along each of its edges
            var edgeCount = new int[2];
            for (var t = 0; t + 2 < corners.Count; t += 3)
            {
                int a = corners[t], b = corners[t + 1], c = corners[t + 2];
                if (!Textured(a) || !Textured(b) || !Textured(c))
                {
                    foreach (var v in new[] { a, b, c })
                    {
                        var (x, y, z, turn) = Kept(v);
                        wheel.Triangles.Add(Add(v, Slices, x, y, z, turn, 0f));
                    }

                    continue;
                }

                int ea = Edge(a), eb = Edge(b), ec = Edge(c);
                int low = Math.Min(ea, Math.Min(eb, ec)), high = Math.Max(ea, Math.Max(eb, ec));
                if (low != 0 || high != 1) continue;
                slice.AddRange(new[] { a, b, c });
                foreach (var v in new[] { a, b, c })
                {
                    var edge = Edge(v);
                    if (edge == 0) first.Add(v);
                    if (!Textured(v)) continue;
                    edgeU[edge] += uv[v * 2];
                    edgeCount[edge]++;
                }
            }

            // where the sound slice sits in the texture, counted in slices from its low end
            var period = uHigh - uLow;
            var across = period / Slices;
            var bottom = 0f;
            var way = 0;
            var home = 0;
            if (edgeCount[0] > 0 && edgeCount[1] > 0 && across > 0f)
            {
                float u0 = edgeU[0] / edgeCount[0], u1 = edgeU[1] / edgeCount[1];
                bottom = Math.Min(u0, u1);
                way = u1 < u0 ? -1 : 1;
                home = (int)Math.Round((bottom - uLow) / across);
            }

            for (var n = 0; n < Slices; n++)
            {
                var place = ((home + way * n) % Slices + Slices) % Slices;
                var moved = way == 0 ? 0f : uLow + across * place - bottom;
                foreach (var v in slice)
                {
                    var edge = Edge(v);
                    // the second edge takes the first's shape, so that the copies meet
                    var like = v;
                    if (edge == 1)
                    {
                        var best = float.MaxValue;
                        foreach (var other in first)
                        {
                            var off = Square(Out(other) - Out(v)) + Square(points[other * 3] - points[v * 3]);
                            if (off >= best) continue;
                            best = off;
                            like = other;
                        }
                    }

                    var slot = (n + edge) % Slices;
                    var angle = from + step * slot;
                    var radians = angle * Math.PI / 180.0;
                    var r = Out(like);
                    wheel.Triangles.Add(Add(v, slot, points[like * 3], axleY + r * (float)Math.Cos(radians), axleZ + r * (float)Math.Sin(radians),
                        angle - Angle(v), moved));
                }
            }

            return wheel;
        }

        private static float Square(float f) => f * f;
    }
}

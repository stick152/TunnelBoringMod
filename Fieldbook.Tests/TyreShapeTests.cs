using System;
using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;

public class TyreShapeTests
{
    [Fact]
    public void A_sagging_tyre_comes_out_round_and_the_top_is_left_alone()
    {
        const float radius = 0.7f, flat = 0.48f;
        var points = new List<float>();
        for (var degrees = 0; degrees < 360; degrees += 3)
        {
            var y = radius * (float)Math.Cos(degrees * Math.PI / 180);
            var z = radius * (float)Math.Sin(degrees * Math.PI / 180);
            var sagged = Math.Max(y, -flat);
            var half = y < 0 ? 0.27f + 0.07f * Math.Max(0f, 1f - z * z / 0.25f) : 0.27f;   // bulging gently under the axle, as the models do
            points.AddRange(new[] { -half, sagged, z, half, sagged, z });
        }

        var p = points.ToArray();
        TyreShape.Round(p, 0f, 0f, radius);

        for (var i = 0; i < p.Length; i += 3)
        {
            Assert.InRange(Math.Sqrt(p[i + 1] * p[i + 1] + p[i + 2] * p[i + 2]), radius - 0.04, radius + 0.01);
            Assert.InRange(Math.Abs(p[i]), 0.25f, 0.2701f);   // back to the true width
            if (points[i + 1] > 0) Assert.Equal(points[i + 1], p[i + 1]);
        }
    }

    [Fact]
    public void A_flat_tyre_is_rebuilt_from_one_slice_with_its_tread_unbroken()
    {
        // 24 slices about x: a hub ring and the rim's edge (the rim's own texture), the same edge again and the tread in the tyre's
        // texture, the tread at 0.6 squashed flat underneath and its u running round once
        const float rim = 0.42f, radius = 0.6f, flat = 0.45f, across = 0.012f;
        var points = new List<float>();
        var uv = new List<float>();
        var corners = new List<int>();
        for (var k = 0; k <= 24; k++)       // the 25th column is the texture's seam: the same place as the first
        {
            var radians = (-1f + 15f * k) * Math.PI / 180;
            float y = (float)Math.Cos(radians), z = (float)Math.Sin(radians);
            points.AddRange(new[] { 0.2f, 0.2f * y, 0.2f * z });
            uv.AddRange(new[] { 0.35f, 0.94f });
            points.AddRange(new[] { 0.2f, 0.4f * y, 0.4f * z });
            uv.AddRange(new[] { 0.36f, 0.97f });
            points.AddRange(new[] { 0.2f, 0.4f * y, 0.4f * z });
            uv.AddRange(new[] { 0.29f - across * k, 0.86f });
            points.AddRange(new[] { 0.2f, Math.Max(radius * y, -flat), radius * z });
            uv.AddRange(new[] { 0.29f - across * k, 0.9f });
            if (k == 24) break;
            int here = 4 * k, next = 4 * (k + 1);
            corners.AddRange(new[] { here, here + 1, next + 1 });               // the wheel's face
            corners.AddRange(new[] { here, next + 1, next });
            corners.AddRange(new[] { here + 2, here + 3, next + 3 });           // the tyre
            corners.AddRange(new[] { here + 2, next + 3, next + 2 });
        }

        var wheel = TyreShape.Lathe(points.ToArray(), uv.ToArray(), corners, 0f, 0f, rim, 0.295f, 0.85f, 44f);

        Assert.Equal(corners.Count, wheel.Triangles.Count);
        var edges = new Dictionary<(int, int), int>();
        var used = new HashSet<int>();
        for (var t = 0; t < wheel.Triangles.Count; t += 3)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            var place = new (int, int)[3];
            var tread = 0;
            for (var k = 0; k < 3; k++)
            {
                var i = wheel.Triangles[t + k];
                float y = wheel.Points[i * 3 + 1], z = wheel.Points[i * 3 + 2];
                var r = Math.Sqrt(y * y + z * z);
                place[k] = ((int)Math.Round(y * 500), (int)Math.Round(z * 500));
                var column = wheel.From[i] % 4;
                Assert.InRange(r, new[] { 0.2, 0.4, 0.4, radius }[column] - 0.001, new[] { 0.2, 0.4, 0.4, radius }[column] + 0.001);
                if (column != 3) continue;
                lo = Math.Min(lo, wheel.Uvs[i * 2]);
                hi = Math.Max(hi, wheel.Uvs[i * 2]);
                used.Add((int)Math.Round(wheel.Uvs[i * 2] / across));
                tread++;
            }

            if (tread == 2 && hi > lo) Assert.InRange(hi - lo, across - 0.001, across + 0.001);   // never stretched across the seam
        }

        Assert.Equal(25, used.Count);   // every slice of the texture is used once
    }
}

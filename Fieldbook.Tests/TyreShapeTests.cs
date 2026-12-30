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
}

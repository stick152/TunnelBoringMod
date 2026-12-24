using TunnelBoringMod;
using Xunit;

public class ForestMathTests
{
    [Fact]
    public void About_a_quarter_of_the_map_is_clearing()
    {
        var clear = 0;
        var total = 0;
        for (var x = -3000; x < 3000; x += 3)
        {
            for (var z = -3000; z < 3000; z += 3)
            {
                total++;
                clear += ForestMath.IsClearing(x, z) ? 1 : 0;
            }
        }

        Assert.InRange(clear / (double)total, 0.22, 0.28);
    }

    [Fact]
    public void A_seed_lands_inside_its_chunk_and_the_same_way_every_time()
    {
        for (var step = 1; step < 200; step++)
        {
            ForestMath.Attempt(-7, 12, step, 1, out var x, out var z, out var turn);
            ForestMath.Attempt(-7, 12, step, 1, out var x2, out var z2, out var turn2);
            Assert.InRange(x, 0, 15);
            Assert.InRange(z, 0, 15);
            Assert.InRange(turn, 0, 3);
            Assert.Equal((x, z, turn), (x2, z2, turn2));
        }
    }

    [Fact]
    public void A_self_sown_tree_grows_by_age_and_stops()
    {
        Assert.Equal(0, ForestMath.SizeAt(true, 0));
        Assert.Equal(1, ForestMath.SizeAt(true, 15));
        Assert.Equal(2, ForestMath.SizeAt(true, 30));
        Assert.Equal(ForestMath.LastSize(true), ForestMath.SizeAt(true, 1000));
        Assert.Equal(0, ForestMath.SizeAt(false, 29));
        Assert.Equal(1, ForestMath.SizeAt(false, 30));
        Assert.Equal(ForestMath.LastSize(false), ForestMath.SizeAt(false, 1000));
    }

    [Fact]
    public void Each_square_burns_every_one_to_two_years_and_mostly_small()
    {
        var fires = 0;
        var big = 0;
        for (var cell = 0; cell < 200; cell++)
        {
            var last = 0;
            for (var step = 1; step <= 1460; step++)
            {
                if (!ForestMath.FireAt(cell, -cell, step, out var fire))
                {
                    continue;
                }

                if (last > 0)
                {
                    Assert.InRange((step - last) * ForestMath.StepDays, 365, 730);
                }

                Assert.True(step > ForestMath.FireGraceSteps);
                Assert.True(fire.Radius * 1.3 <= ForestMath.FireReach);
                Assert.True(ForestMath.Burns(fire, fire.X, fire.Z));
                Assert.False(ForestMath.Burns(fire, fire.X + ForestMath.FireReach + 1, fire.Z));
                last = step;
                fires++;
                big += fire.Big ? 1 : 0;
            }
        }

        Assert.InRange(big / (double)fires, 0.18, 0.32);
    }

    [Fact]
    public void Dead_trunks_fall_within_200_days_and_most_within_120()
    {
        var early = 0;
        for (var i = 0; i < 5000; i++)
        {
            var days = ForestMath.FallSteps(i, i * 7, 3) * ForestMath.StepDays;
            Assert.InRange(days, 30, 200);
            early += days <= 120 ? 1 : 0;
        }

        Assert.InRange(early / 5000.0, 0.85, 0.95);
    }

    [Fact]
    public void The_forest_clock_runs_from_its_anchor_at_its_speed()
    {
        Assert.Equal(7, ForestMath.Days(100000, 100000, 7, 12), 6);
        Assert.Equal(19, ForestMath.Days(100000 + 24000, 100000, 7, 12), 6);
        Assert.Equal(7, ForestMath.Days(0, 100000, 7, 12), 6);
    }

    [Fact]
    public void Chunks_turn_over_at_their_own_point_within_a_step()
    {
        var turned = 0;
        for (var i = 0; i < 1000; i++)
        {
            var before = ForestMath.StepAt(100, i, i * 3);
            var half = ForestMath.StepAt(102.5, i, i * 3);
            Assert.InRange(before, 20, 20);
            Assert.InRange(half, 20, 21);
            Assert.Equal(before + 1, ForestMath.StepAt(105, i, i * 3));
            turned += half - before;
        }

        Assert.InRange(turned, 400, 600);
    }

    [Fact]
    public void Each_kind_keeps_its_own_ground()
    {
        var oakGround = 0;
        for (var x = 0; x < 200; x++)
        {
            for (var z = 0; z < 200; z++)
            {
                var ground = ForestMath.IsOakGround(x * 7, z * 7);
                oakGround += ground ? 1 : 0;
                Assert.True(ForestMath.Parent(x * 7, z * 7, 50, 9, out var oak));
                Assert.Equal(ground, oak);
            }
        }

        Assert.InRange(oakGround / 40000.0, 0.3, 0.5);
    }

    [Fact]
    public void The_only_kind_in_range_seeds_anywhere()
    {
        for (var i = 0; i < 200; i++)
        {
            Assert.True(ForestMath.Parent(i * 13, i * 29, 20, int.MaxValue, out var oak));
            Assert.True(oak);
            Assert.True(ForestMath.Parent(i * 13, i * 29, int.MaxValue, 20, out oak));
            Assert.False(oak);
            Assert.False(ForestMath.Parent(i * 13, i * 29, int.MaxValue, int.MaxValue, out oak));
            Assert.False(oak);
        }
    }
}

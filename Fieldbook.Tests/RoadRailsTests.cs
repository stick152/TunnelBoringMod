using TunnelBoringMod;
using Xunit;

public class RoadRailsTests
{
    [Fact]
    public void A_drop_of_three_or_more_wants_a_rail()
    {
        Assert.True(RoadRails.Needed(60, 57));
        Assert.True(RoadRails.Needed(60, 50));
        Assert.False(RoadRails.Needed(60, 58));
        Assert.False(RoadRails.Needed(60, 61));
    }

    [Fact]
    public void Heading_rounds_to_the_game_rotations()
    {
        RoadRails.ModelAlongZ = true;
        Assert.Equal(0, RoadRails.Rotation(0, 1));
        Assert.Equal(0, RoadRails.Rotation(0, -1));
        Assert.Equal(1, RoadRails.Rotation(1, 0));
        Assert.Equal(1, RoadRails.Rotation(-1, 0));
        Assert.Equal(24, RoadRails.Rotation(1, 1));
        Assert.Equal(24, RoadRails.Rotation(-1, -1));
        Assert.Equal(25, RoadRails.Rotation(1, -1));
        Assert.Equal(25, RoadRails.Rotation(-1, 1));
        Assert.Equal(0, RoadRails.Rotation(0.4, 1));   // 21.8 degrees is nearer 0 than 45
    }

    [Fact]
    public void The_other_model_axis_turns_it_a_quarter()
    {
        RoadRails.ModelAlongZ = false;
        Assert.Equal(1, RoadRails.Rotation(0, 1));
        Assert.Equal(0, RoadRails.Rotation(1, 0));
        RoadRails.ModelAlongZ = true;
    }
}

public class RoadBlendTests
{
    [Fact]
    public void The_end_takes_the_ground_height_and_the_middle_is_untouched()
    {
        var design = new double[20];
        var ground = new double[20];
        for (var i = 0; i < 20; i++) { design[i] = 50; ground[i] = 51; }
        RoadBlend.Ease(design, ground, 4, false, true);
        Assert.Equal(51, design[19], 6);
        Assert.Equal(50, design[0], 6);
        Assert.Equal(50, design[12], 6);   // 7 stations = 28 m from the end: outside the 24 m
        Assert.True(design[17] > 50 && design[17] < 51);
        Assert.True(design[18] > design[17]);
    }

    [Fact]
    public void Both_ends_can_be_eased()
    {
        var design = new double[20];
        var ground = new double[20];
        for (var i = 0; i < 20; i++) { design[i] = 50; ground[i] = 49; }
        RoadBlend.Ease(design, ground, 4, true, true);
        Assert.Equal(49, design[0], 6);
        Assert.Equal(49, design[19], 6);
    }
}

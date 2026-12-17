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

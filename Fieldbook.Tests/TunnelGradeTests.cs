using System.Linq;
using TunnelBoringMod;
using Xunit;

public class TunnelGradeTests
{
    [Fact]
    public void TheRiseIsSharedAtOneGentleGradeOverTheCardinalLegs()
    {
        int[] steps;
        int run;
        Assert.True(TunnelGrade.Share(new[] { 111, 200, 104 }, new[] { false, true, true }, 10, out steps, out run));
        Assert.Equal(10, steps.Sum());
        Assert.Equal(0, steps[0]);
        Assert.Equal(28, run);   // 196 + 100 usable metres over 10 blocks: 1:29 has room for 9 whole runs only
        Assert.True(steps[1] * run <= 196 && steps[2] * run <= 100);
    }

    [Fact]
    public void OnlyStepsNearAnAxisHaveOne()
    {
        Assert.Equal(0, TunnelGrade.Axis(1, 20));
        Assert.Equal(270, TunnelGrade.Axis(-16, 0));
        Assert.Equal(-1, TunnelGrade.Axis(8, 8));
        Assert.Equal(-1, TunnelGrade.Axis(3, 0));
    }

    [Fact]
    public void ALevelTunnelHasNoSteps()
    {
        int[] steps;
        int run;
        Assert.True(TunnelGrade.Share(new[] { 50 }, new[] { true }, 0, out steps, out run));
        Assert.Equal(0, steps.Sum());
    }

    [Fact]
    public void TooSteepARiseDoesNotFit()
    {
        int[] steps;
        int run;
        Assert.False(TunnelGrade.Share(new[] { 40 }, new[] { true }, -12, out steps, out run));
    }

    [Fact]
    public void ADipInTheGroundBelowTheFloorIsNotCovered()
    {
        var ground = Enumerable.Repeat(60, 101).ToArray();
        var floor = Enumerable.Repeat(40, 101).ToArray();
        ground[0] = ground[100] = 40;
        Assert.True(TunnelGrade.Covered(ground, floor, 3, 3));
        ground[50] = 42;
        Assert.False(TunnelGrade.Covered(ground, floor, 3, 3));
    }
}

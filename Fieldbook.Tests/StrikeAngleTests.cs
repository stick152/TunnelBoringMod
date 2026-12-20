using TunnelBoringMod;
using Xunit;

public class StrikeAngleTests
{
    [Fact]
    public void HeightOverDistanceGivesTheAngle()
    {
        Assert.Equal(45f, GyroMath.StrikeAngle(1f, 1f), 2);
        Assert.Equal(14.04f, GyroMath.StrikeAngle(0.5f, 2f), 2);
    }

    [Fact]
    public void NothingBehindIsNinety()
    {
        Assert.True(GyroMath.StrikeAngle(1f, 0f) > 89.9f);
    }
}

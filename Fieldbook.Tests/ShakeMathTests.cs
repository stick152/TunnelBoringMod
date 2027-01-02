using TunnelBoringMod;
using Xunit;
using Act = TunnelBoringMod.ShakeMath.Act;

public class ShakeMathTests
{
    [Fact]
    public void TheArmsJointsTakeTurnsAndComeRound()
    {
        var acts = new[] { Act.Swing, Act.Boom };
        Assert.True(ShakeMath.At(acts, Act.Swing, 1, out var into));
        Assert.Equal(1, into, 6);
        Assert.False(ShakeMath.At(acts, Act.Boom, 1, out _));
        Assert.True(ShakeMath.At(acts, Act.Boom, ShakeMath.Length(Act.Swing) + 2, out into));
        Assert.Equal(2, into, 6);
        Assert.True(ShakeMath.At(acts, Act.Swing, ShakeMath.Length(Act.Swing) + ShakeMath.Length(Act.Boom) + 3, out into));
        Assert.Equal(3, into, 6);
    }

    [Fact]
    public void TheBodyThePushesAndTheArmGoAtOnce()
    {
        var acts = new[] { Act.Suspension, Act.Lights, Act.Doors, Act.Hood, Act.Swing, Act.Boom };
        foreach (var act in new[] { Act.Suspension, Act.Lights, Act.Doors, Act.Hood, Act.Swing })
        {
            Assert.True(ShakeMath.At(acts, act, 3, out var into));
            Assert.Equal(3, into, 6);
        }

        Assert.False(ShakeMath.At(acts, Act.Tailgate, 3, out _));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2.5, -10)]
    [InlineData(7.5, 30)]
    [InlineData(10, 2)]
    public void AJointGoesBothWaysAndBack(double into, double expected) => Assert.Equal(expected, ShakeMath.Sweep(into, 10, 2, -10, 30), 6);

    [Theory]
    [InlineData(1, -1)]
    [InlineData(5, 1)]
    [InlineData(9, -1)]
    [InlineData(10, 0)]
    public void TheLeverStandsTheWayTheJointGoes(double into, int way) => Assert.Equal(way, ShakeMath.Lever(into, 10));

    [Fact]
    public void ADoorIsShutAtBothEndsOfItsAct()
    {
        Assert.False(ShakeMath.Open(0, 8));
        Assert.True(ShakeMath.Open(3, 8));
        Assert.False(ShakeMath.Open(5, 8));
    }
}

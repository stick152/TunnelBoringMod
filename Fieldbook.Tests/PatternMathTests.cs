using System;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class PatternMathTests
    {
        // a strip from (0,0) running north, 200 m, right-hand circuit 40 m up
        private static CircuitMath.Frame Frame { get { return CircuitMath.FrameFor(0f, 0f, 0f, 200f, true, 1); } }

        [Fact]
        public void TheRingsGoRoundTheCircuit()
        {
            var rings = PatternMath.Rings(Frame, 40f);
            Assert.True(rings.Count > 12);
            Assert.All(rings, r => Assert.InRange(r.Alt, PatternMath.Lowest, 40.01f));
            Assert.Contains(rings, r => r.Leg == CircuitMath.Leg.Downwind && Math.Abs(r.X - CircuitMath.Offset) < 1f && r.NZ < -0.99f);
            Assert.Contains(rings, r => r.Leg == CircuitMath.Leg.Final && Math.Abs(r.X) < 1f && r.NZ > 0.99f);
            Assert.True(rings[0].NZ > 0.99f); // climbing out up the strip's heading
        }

        [Fact]
        public void TheNextRingIsTheOneAhead()
        {
            var rings = PatternMath.Rings(Frame, 40f);
            var i = PatternMath.Next(rings, 0f, rings[1].Z + 5f, 0f, 1f);
            Assert.Equal(2, i);
        }

        [Fact]
        public void FromFarOffItIsSentToDownwind()
        {
            var rings = PatternMath.Rings(Frame, 40f);
            var i = PatternMath.Next(rings, 600f, 100f, -1f, 0f);
            Assert.Equal(CircuitMath.Leg.Downwind, rings[i].Leg);
        }
    }
}

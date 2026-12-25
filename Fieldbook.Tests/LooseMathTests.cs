using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class LooseMathTests
    {
        // Ground below y = 0; whatever is listed is solid; the rest is air.
        private static System.Func<(int X, int Y, int Z), LooseMath.Cell> World(params (int, int, int)[] solid)
        {
            var set = new HashSet<(int, int, int)>(solid);
            return c => c.Y < 0 ? LooseMath.Cell.Ground : set.Contains(c) ? LooseMath.Cell.Solid : LooseMath.Cell.Empty;
        }

        [Fact]
        public void ABathAndSinkInMidAirAreLoose()
        {
            var at = World((0, 5, 0), (1, 5, 0), (1, 6, 0));
            Assert.Equal(3, LooseMath.Clump((0, 5, 0), at, new HashSet<(int, int, int)>()).Count);
        }

        [Fact]
        public void WhatReachesTheGroundStands()
        {
            var at = World((0, 0, 0), (0, 1, 0), (0, 2, 0), (1, 2, 0));
            Assert.Null(LooseMath.Clump((1, 2, 0), at, new HashSet<(int, int, int)>()));
        }

        [Fact]
        public void SomethingLargeIsLeftToTheGame()
        {
            var floor = new List<(int, int, int)>();
            for (var x = 0; x < 10; x++)
            {
                for (var z = 0; z < 10; z++)
                {
                    floor.Add((x, 5, z));
                }
            }

            var standing = new HashSet<(int, int, int)>();
            var at = World(floor.ToArray());
            Assert.Null(LooseMath.Clump((0, 5, 0), at, standing));
            Assert.Null(LooseMath.Clump((9, 5, 9), at, standing));
        }
    }
}

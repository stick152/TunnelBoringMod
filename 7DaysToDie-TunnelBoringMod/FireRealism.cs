using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The player's choice of how much fire there is (game-free). Light keeps less burning and draws much less, for frame rate. Standard is
    /// the fire as play-tested. Realistic keeps Standard's limits and adds long burns for bigger trees and the odd exploding conifer.
    /// </summary>
    public static class FireRealism
    {
        public enum Level { Light, Standard, Realistic }

        public static Level Current = Level.Standard;       // saved with the player's settings

        private static bool Light => Current == Level.Light;

        public static bool Realistic => Current == Level.Realistic;

        // Most alight at once; no more catch until some burn out.
        public static int Trees => Light ? 120 : FireMath.MaxBurning;
        public static int Grass => Light ? 100 : FireMath.MaxGroundBurning;
        public static int Bushes => Light ? 60 : FireMath.MaxBrushBurning;
        public static int BuildingBlocks => Light ? 150 : BuildingFireMath.MaxBurning;

        // Most drawn at once, nearest first. Flames on trees and ground are most of what a fire costs to draw.
        public static int TreeFlames => Light ? 40 : 110;
        public static int GroundFlames => Light ? 20 : 60;
        public static int TreeSmoke => Light ? 8 : 24;
        public static int TreeLights => Light ? 4 : 8;
        public static int Smoulders => Light ? 6 : 16;
        public static int BuildingFlames => Light ? 25 : 60;

        /// <summary>The share of each tree's flame and smoke particles kept.</summary>
        public static float Detail => Light ? 0.45f : 1f;

        /// <summary>A tree this tall goes on burning in trunk and limbs after its crown; anything smaller burns up.</summary>
        public const int BurnsOnFrom = 8;

        /// <summary>The share of its peak it gives then (assumed).</summary>
        public const double ResidualShare = 0.2;

        /// <summary>Hours of the real world that trunk and limbs flame after the crown has gone: 45 minutes for a 20 m tree (assumed).</summary>
        public static double ResidualHours(double metres)
        {
            return metres < BurnsOnFrom ? 0 : 0.75 * Math.Min(2, metres / 20);
        }

        /// <summary>Whether a fire with this life has a long tail on its crown fire, and if so how long the crown part lasts.</summary>
        public static double CrownSeconds(double life, double crown)
        {
            return life > 1.6 * crown ? crown : life;
        }

        /// <summary>The share of peak at this age: the crown fire, then the trunk and limbs at a fraction of it.</summary>
        public static double TreeCurve(double age, double crown, double life, double grow)
        {
            var fire = HeatMath.Curve(age, crown, grow);
            return crown >= life ? fire : Math.Max(fire, ResidualShare * HeatMath.Curve(age, life, grow));
        }

        /// <summary>The share of big conifers that go off like a bomb on the realistic level (a choice for play; in life it is rare).</summary>
        public const double BlowChance = 0.07;

        /// <summary>Only a tall one.</summary>
        public const int BlowsFrom = 20;

        /// <summary>How far its embers rain down, blocks, in still air.</summary>
        public const double EmberReach = 16;

        /// <summary>The chance what stands this far off catches from them (a choice for play): most of what is close, fewer further out.</summary>
        public static double EmberChance(double distance)
        {
            return distance <= 6 ? 0.85 : distance <= EmberReach ? 0.85 - 0.65 * (distance - 6) / (EmberReach - 6) : 0;
        }
    }
}

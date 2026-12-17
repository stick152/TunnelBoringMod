using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// Guard rails along a built road, as pure arithmetic: where one is wanted (the ground beside the paving drops away) and which block rotation lays it along the road.
    /// Rotations are the game's own: 0..3 turn a block 0, 90, 180, 270 degrees about the vertical, 24..27 turn it 45, 135, 225, 315 (BlockShapeNew.rotationsToQuats, read from the decompiled game).
    /// Which way the rail model lies at rotation 0 is NOT verified: <see cref="ModelAlongZ"/> is the guess, one flag to flip after a look in the game.
    /// </summary>
    internal static class RoadRails
    {
        /// <summary>The game's one-metre straight rail (blocks.xml guardRailStraight).</summary>
        public const string BlockName = "guardRailStraight";

        /// <summary>A rail is wanted where the paving stands at least this many blocks over the ground beside it.</summary>
        public const int MinDrop = 3;

        /// <summary>True when the model's long side runs along the block's Z axis at rotation 0 (unverified guess).</summary>
        public static bool ModelAlongZ = true;

        /// <summary>True when the ground beside an edge column is low enough to want a rail: <paramref name="level"/> is the paving's cell, <paramref name="lowestBeside"/> the lowest surface cell next to it off the road.</summary>
        public static bool Needed(int level, int lowestBeside)
        {
            return level - lowestBeside >= MinDrop;
        }

        /// <summary>The block rotation that lays a rail along a road running (dx, dz): the heading rounded to 45 degrees (a rail has no front, so 180 degrees apart is the same).</summary>
        public static int Rotation(double dx, double dz)
        {
            if (Math.Abs(dx) < 1e-9 && Math.Abs(dz) < 1e-9)
            {
                return 0;
            }

            var deg = Math.Atan2(dx, dz) * 180.0 / Math.PI;
            if (!ModelAlongZ)
            {
                deg += 90;
            }

            deg = ((deg % 180) + 180) % 180;
            var step = (int)Math.Round(deg / 45.0) % 4;
            switch (step)
            {
                case 1: return 24;
                case 2: return 1;
                case 3: return 25;
                default: return 0;
            }
        }
    }
}

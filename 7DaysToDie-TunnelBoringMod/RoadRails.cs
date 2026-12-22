using System;
using System.Collections.Generic;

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
        // Worksite roads skip the rails stage for now: the rails came out stair-stepped and in unexpected places. Set true to bring the stage back (tbm worksite rails on|off). See Documentation/Worksites.md, "Guard rails: parked".
        public static bool WorksiteStage = false;
        public static int MinDrop = 3;   // a test setting: tbm worksite raildrop <blocks>

        /// <summary>True when the model's long side runs along the block's Z axis at rotation 0. Seen in the game 2026-12-21: with true the rails lay across the road, so the default is false (along X). Test switch: tbm worksite railaxis x|z.</summary>
        public static bool ModelAlongZ = false;

        /// <summary>
        /// The columns a fence can stand on: for each metre along the road and each side, the outermost paving column (largest across). Sorted by side, then along, so the neighbours of a column in the list are the
        /// next metres of the same edge. <paramref name="strip"/> is the paving's columns.
        /// </summary>
        public static List<RunwayMath.Column> EdgeColumns(IList<RunwayMath.Column> strip)
        {
            var best = new Dictionary<long, RunwayMath.Column>();
            foreach (var c in strip)
            {
                var side = c.Across < 0f ? 0L : 1L;
                var key = side * 10000000L + (long)Math.Floor(c.Along) + 1000000L;
                RunwayMath.Column old;
                if (!best.TryGetValue(key, out old) || Math.Abs(c.Across) > Math.Abs(old.Across))
                {
                    best[key] = c;
                }
            }

            var keys = new List<long>(best.Keys);
            keys.Sort();
            var list = new List<RunwayMath.Column>(keys.Count);
            foreach (var k in keys)
            {
                list.Add(best[k]);
            }

            return list;
        }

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

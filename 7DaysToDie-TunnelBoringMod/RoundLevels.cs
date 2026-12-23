using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The levels of a round shaft: square chambers in it, with the ladder changing walls at each one. Game-free (unit-tested).
    /// Walls are 0..3 (N, E, S, W). Levels are numbered from the top, and run <c>i</c> of the ladder is the one above level <c>i</c>.
    /// A level's chamber is 3 layers from its floor layer up, and its platform is the layer under that. In the chamber the ladder walls keep the
    /// round wall's place (a niche one block wide), so the ladder is the same all the way. The run from below comes up through the platform and one
    /// block past it, to step off; the run above starts on the platform.
    /// Two chambers with fewer than <see cref="MinRound"/> round layers between them are joined by square layers instead: a sliver of round between
    /// two boxes looks wrong.
    /// </summary>
    internal sealed class RoundLevels
    {
        public const int ChamberHeight = 3;
        public const int MinRound = 3;

        private readonly int[] floors; // the chambers' floor layers, highest first
        private readonly bool bottom;  // the last chamber is the foot of the shaft: nothing comes up into it
        private readonly int[] walls;  // the ladder's wall on each run: one more than there are levels

        /// <param name="topWall">The wall of the top run: the hatch's.</param>
        /// <param name="floorLayers">The chambers' floor layers, highest first.</param>
        /// <param name="exits">For each chamber, the walls with a doorway, one bit a wall.</param>
        public RoundLevels(int topWall, IList<int> floorLayers, IList<int> exits, bool endsInChamber)
        {
            floors = new int[floorLayers.Count];
            floorLayers.CopyTo(floors, 0);
            bottom = endsInChamber && floors.Length > 0;
            walls = Walls(topWall, exits);
        }

        /// <summary>The wall of the top run: the preferred one, unless the first level has a doorway there.</summary>
        public static int TopWall(int preferred, int exits)
        {
            foreach (var turn in new[] { 0, 1, 3, 2 })
            {
                var wall = (preferred + turn) & 3;
                if ((exits & (1 << wall)) == 0)
                {
                    return wall;
                }
            }

            return preferred & 3;
        }

        /// <summary>
        /// The ladder's wall on each run, top to bottom: opposite the run above where it can be, else beside it, and never a wall with a doorway at either
        /// end of the run. With no such wall it stays on the wall above.
        /// </summary>
        public static int[] Walls(int topWall, IList<int> exits)
        {
            var result = new int[exits.Count + 1];
            result[0] = topWall & 3;
            for (var i = 1; i < result.Length; i++)
            {
                var doors = exits[i - 1] | (i < exits.Count ? exits[i] : 0);
                var above = result[i - 1];
                result[i] = above;
                foreach (var turn in new[] { 2, 1, 3 })
                {
                    var wall = (above + turn) & 3;
                    if ((doors & (1 << wall)) == 0)
                    {
                        result[i] = wall;
                        break;
                    }
                }
            }

            return result;
        }

        /// <summary>The wall of the run that climbs up from this level's floor.</summary>
        public int Above(int level) => walls[level];

        /// <summary>The wall of the run that comes up through this level's platform, or -1 at the foot of the shaft.</summary>
        public int Below(int level) => bottom && level == floors.Length - 1 ? -1 : walls[level + 1];

        /// <summary>The level whose chamber takes in this layer, or -1.</summary>
        public int ChamberAt(int y)
        {
            for (var i = 0; i < floors.Length; i++)
            {
                if (y >= floors[i] && y < floors[i] + ChamberHeight)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The level whose platform is this layer, or -1.</summary>
        public int PlatformAt(int y)
        {
            for (var i = 0; i < floors.Length; i++)
            {
                if (y == floors[i] - 1)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Whether this layer is built square (a chamber, a platform, or a short stretch between two chambers) rather than round.</summary>
        public bool Square(int y) => ChamberAt(y) >= 0 || PlatformAt(y) >= 0 || ShortStretchAt(y) >= 0;

        /// <summary>The level above this layer, when it is in a stretch to the chamber below that is too short to be round; else -1.</summary>
        private int ShortStretchAt(int y)
        {
            for (var i = 0; i + 1 < floors.Length; i++)
            {
                var high = floors[i] - 2;                 // under this level's platform
                var low = floors[i + 1] + ChamberHeight;  // over the next chamber
                if (y >= low && y <= high && high - low + 1 < MinRound)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Whether there is a ladder on this wall at this layer.</summary>
        public bool Ladder(int wall, int y)
        {
            var chamber = ChamberAt(y);
            if (chamber >= 0)
            {
                return wall == Above(chamber) || y == floors[chamber] && wall == Below(chamber);
            }

            var platform = PlatformAt(y);
            if (platform >= 0)
            {
                return wall == Below(platform);
            }

            var run = 0;
            while (run < floors.Length && floors[run] > y)
            {
                run++;
            }

            return wall == walls[run];
        }

        /// <summary>Whether the middle cell of this wall of a square layer is left round: the niche the ladder runs in, or passes a climber's head through.</summary>
        public bool Niche(int wall, int y)
        {
            var chamber = ChamberAt(y);
            if (chamber >= 0)
            {
                return wall == Above(chamber) || wall == Below(chamber);
            }

            var level = PlatformAt(y);
            if (level < 0)
            {
                level = ShortStretchAt(y);
            }

            return level >= 0 && wall == Below(level);
        }
    }
}

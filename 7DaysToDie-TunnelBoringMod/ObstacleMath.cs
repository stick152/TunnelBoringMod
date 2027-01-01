using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The approach and departure lanes of an airstrip, without any game types: the surface that must stay clear of trees and buildings past each end of a strip, and the grouping of the
    /// columns that poke through it into single obstacles (a tree is many columns). Beyond an end the lane is both the way in (the glide path to the touch point, with a margin) and the way
    /// out for a take-off from the other end (the climb gradient from the lift-off point, with a margin): the lower of the two is the ceiling.
    /// </summary>
    internal static class ObstacleMath
    {
        public const float LaneLength = 250f;     // how far out from the end the lane is looked at
        public const float Clearance = 4f;        // kept between the aircraft's path and the top of anything
        public const float Ignore = 1.5f;         // below this above the strip's level it is grass and shrub, not an obstacle
        public const float SideMargin = 6f;       // the lane is this much wider than the strip on each side at its end
        public const float Spread = 0.1f;         // and widens by this much on each side per metre out
        public const float MaxHalfWidth = 35f;
        public const float JoinWithin = 5f;       // columns this close are one obstacle

        public struct Cell
        {
            public float X, Z;      // where
            public float Y;         // the world y of the top of it
            public float Out;       // metres out from the strip's end along its heading
            public float Across;    // metres to the right of the centre line looking out
            public float Height;    // the top of what stands there, above the strip's level
            public float Stand;     // and how much of that is the thing itself, above the ground it stands on (under 2 is the ground)
            public float Excess;    // above the ceiling
            public char Surface;    // 'A' the approach path is the lower surface there, 'D' the departure climb
            public char Kind;       // what the top is: 'T' a tree (can be felled), 'V' a plant (cleared too), 'S' a structure (a building, pole, sign or billboard: cannot), 'G' rising ground
            public string Name;     // the top block's name, for reports
        }

        public sealed class Obstacle
        {
            public float X, Z, Y, Out, Across, Height, Stand, Excess;
            public char Surface, Kind;
            public string Name;
            public int Columns;
        }

        /// <summary>The highest anything may stand, above the strip's level, this far out from an end of a strip of this length. Zero close in (nothing taller than grass).</summary>
        public static float Ceiling(float outDist, float stripLength, out char surface)
        {
            var d = Math.Max(outDist, 0f);
            var approach = GyroMath.GlideHeight(d + CircuitMath.TouchMargin) - Clearance;
            var departure = (stripLength - CircuitMath.LiftoffRoll + d) * CircuitMath.ClimbGradient - Clearance;
            surface = approach <= departure ? 'A' : 'D';
            return Math.Max(0f, Math.Min(approach, departure));
        }

        public const float SafeTree = 15f;        // a tree taller than this above the strip is in the circuit's margin (the lowest circuit is 30 m up, kept 15 m over trees): marked wherever it stands in the pattern area
        public const float MinTree = 5f;          // only things standing this tall (trees, buildings) move a touchdown point; lower ones are shrubs to clear or ignore
        public const float MaxDisplace = 30f;     // the touchdown point moves in no further than this: past it the trees are for felling, not for flying round
        public const float DisplaceStep = 5f;     // and in steps of this, so a rescan does not make it jitter

        /// <summary>How far in from the usual touchdown point (metres) the standard glide path has to be brought for it to clear every tall thing in the lane by <see cref="Clearance"/>: for each, the path's distance from the touchdown point at the height of its top plus the clearance, less how far out it stands. Zero when the lane is clear; rounded up to <see cref="DisplaceStep"/>.</summary>
        public static float Displacement(IEnumerable<Obstacle> obstacles)
        {
            var need = 0f;
            foreach (var o in obstacles)
            {
                if (o.Stand < MinTree)
                {
                    continue;
                }

                need = Math.Max(need, GyroMath.ReachDistance(o.Height + Clearance) - o.Out - CircuitMath.TouchMargin);
            }

            return Math.Min(MaxDisplace, (float)Math.Ceiling(need / DisplaceStep) * DisplaceStep);
        }

        /// <summary>Half the width of the lane this far out from the end.</summary>
        public static float HalfWidth(float stripWidth, float outDist)
        {
            return Math.Min(stripWidth / 2f + SideMargin + Spread * Math.Max(outDist, 0f), MaxHalfWidth);
        }

        public const float PatternBack = 190f, PatternBeyond = 190f, PatternSide = 150f;   // the area the circuit flies over: before the start, past the far end, to each side
        public const float TileAlong = 64f;       // the clearing pass takes the ground round a strip in tiles about this long

        /// <summary>
        /// Whether a tree standing here is one the obstruction markers would show: taller than <see cref="SafeTree"/> above the strip anywhere in the pattern area, or poking through either end's lane.
        /// <paramref name="along"/> and <paramref name="across"/> are from the strip's start along its centre line, <paramref name="height"/> is its top above the strip and <paramref name="stand"/> its own height.
        /// </summary>
        public static bool Obstructs(float along, float across, float height, float stand, float length, float stripWidth)
        {
            if (stand < MinTree)
            {
                return false;
            }

            if (along >= -PatternBack && along <= length + PatternBeyond && Math.Abs(across) <= PatternSide && height > SafeTree)
            {
                return true;
            }

            var d = along < 0f ? -along : along - length;
            if (d < 0f || d > LaneLength || Math.Abs(across) > HalfWidth(stripWidth, d))
            {
                return false;
            }

            char surface;
            return height > Math.Max(Ceiling(d, length, out surface), Ignore);
        }

        public struct Tile
        {
            public float Along0, Along1;   // from the strip's start
            public float Across;           // the tile's middle, right of the centre line
            public float Width;
        }

        /// <summary>The tiles that cover the pattern area and the ends of the lanes beyond it, in the order a swarm works them (start to far end, sweeping across and back).</summary>
        public static List<Tile> Tiles(float length)
        {
            var tiles = new List<Tile> { new Tile { Along0 = -LaneLength, Along1 = -PatternBack, Width = 2f * MaxHalfWidth } };
            var span = length + PatternBack + PatternBeyond;
            var rows = (int)Math.Ceiling(span / TileAlong);
            const int cols = 4;
            var wide = 2f * PatternSide / cols;
            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < cols; c++)
                {
                    var col = (r & 1) == 0 ? c : cols - 1 - c;
                    tiles.Add(new Tile { Along0 = -PatternBack + span * r / rows, Along1 = -PatternBack + span * (r + 1) / rows, Across = -PatternSide + wide * (col + 0.5f), Width = wide });
                }
            }

            tiles.Add(new Tile { Along0 = length + PatternBeyond, Along1 = length + LaneLength, Width = 2f * MaxHalfWidth });
            return tiles;
        }

        public const float PeakRadius = 3.5f;     // a tree top: the highest cell within this of itself

        /// <summary>Turns the cells that poke through the lane into obstacles, one for each top: a cell is a top when no taller cell is within <see cref="PeakRadius"/> (the others are the same tree's crown and count as its columns). Chaining neighbours into blobs, and keeping a blob's cell of greatest excess, marked the lower of two trees side by side: the ceiling rises further out, so the taller tree further out had the smaller excess (the 15:41 screenshot). Nearest the end first.</summary>
        public static List<Obstacle> Group(IList<Cell> cells)
        {
            var result = new List<Obstacle>();
            for (var i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                var top = true;
                var columns = 0;
                for (var j = 0; j < cells.Count && top; j++)
                {
                    var o = cells[j];
                    var dx = o.X - c.X;
                    var dz = o.Z - c.Z;
                    if (dx * dx + dz * dz > PeakRadius * PeakRadius)
                    {
                        continue;
                    }

                    columns++;
                    if (j != i && (o.Height > c.Height || (o.Height == c.Height && j < i)))
                    {
                        top = false;
                    }
                }

                if (top)
                {
                    result.Add(new Obstacle { X = c.X, Z = c.Z, Y = c.Y, Out = c.Out, Across = c.Across, Height = c.Height, Stand = c.Stand, Excess = c.Excess, Surface = c.Surface, Kind = c.Kind, Name = c.Name, Columns = columns });
                }
            }

            result.Sort((a, b) => a.Out.CompareTo(b.Out));
            return result;
        }
    }
}

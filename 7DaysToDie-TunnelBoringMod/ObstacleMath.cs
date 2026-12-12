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
            public float Out;       // metres out from the strip's end along its heading
            public float Across;    // metres to the right of the centre line looking out
            public float Height;    // the top of what stands there, above the strip's level
            public float Stand;     // and how much of that is the thing itself, above the ground it stands on (under 2 is the ground)
            public float Excess;    // above the ceiling
            public char Surface;    // 'A' the approach path is the lower surface there, 'D' the departure climb
        }

        public sealed class Obstacle
        {
            public float X, Z, Out, Across, Height, Stand, Excess;
            public char Surface;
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

        /// <summary>Groups the cells that are within <see cref="JoinWithin"/> of one another into obstacles, each at its worst (greatest excess) cell, nearest the end first.</summary>
        public static List<Obstacle> Group(IList<Cell> cells)
        {
            var result = new List<Obstacle>();
            var used = new bool[cells.Count];
            for (var i = 0; i < cells.Count; i++)
            {
                if (used[i])
                {
                    continue;
                }

                var members = new List<int> { i };
                used[i] = true;
                for (var m = 0; m < members.Count; m++)
                {
                    var a = cells[members[m]];
                    for (var j = 0; j < cells.Count; j++)
                    {
                        if (!used[j] && Math.Abs(cells[j].X - a.X) <= JoinWithin && Math.Abs(cells[j].Z - a.Z) <= JoinWithin)
                        {
                            used[j] = true;
                            members.Add(j);
                        }
                    }
                }

                var worst = cells[i];
                foreach (var k in members)
                {
                    if (cells[k].Excess > worst.Excess)
                    {
                        worst = cells[k];
                    }
                }

                result.Add(new Obstacle { X = worst.X, Z = worst.Z, Out = worst.Out, Across = worst.Across, Height = worst.Height, Stand = worst.Stand, Excess = worst.Excess, Surface = worst.Surface, Columns = members.Count });
            }

            result.Sort((a, b) => a.Out.CompareTo(b.Out));
            return result;
        }
    }
}

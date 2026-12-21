using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The geometry of a worksite with no game types (Documentation/Worksites.md): a strip's footprint cut along its length into sections of about the same length. A section is a slice of
    /// "along" (metres from the strip's start along its heading); across is the distance off the centre line.
    /// </summary>
    internal static class WorksiteMath
    {
        /// <summary>The length a section is cut to, give or take (the full width of the footprint is always one section wide).</summary>
        public const float SectionLength = 75f;

        public struct Slice
        {
            public int Index;
            public float Along0, Along1;

            public float Length { get { return Along1 - Along0; } }
            public float Middle { get { return (Along0 + Along1) / 2f; } }
        }

        /// <summary>
        /// Cuts along0..along1 into equal slices as near the target length as can be (at least one). 80 m with a target of 75 is one slice, 160 m is two of 80, 230 m is three of 76.7.
        /// </summary>
        public static List<Slice> Split(float along0, float along1, float target)
        {
            var list = new List<Slice>();
            var total = Math.Max(0f, along1 - along0);
            var count = Math.Max(1, (int)Math.Round(total / Math.Max(1f, target)));
            var each = total / count;
            for (var i = 0; i < count; i++)
            {
                list.Add(new Slice { Index = i, Along0 = along0 + each * i, Along1 = i == count - 1 ? along1 : along0 + each * (i + 1) });
            }

            return list;
        }

        /// <summary>The slice an along position is in (a boundary belongs to the later slice, the very end to the last), or -1.</summary>
        public static int SliceAt(IList<Slice> slices, float along)
        {
            for (var i = 0; i < slices.Count; i++)
            {
                if (along >= slices[i].Along0 && (along < slices[i].Along1 || i == slices.Count - 1 && along <= slices[i].Along1))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Whether a point (along, across) is inside a slice of a footprint this wide.</summary>
        public static bool Inside(Slice s, float halfWidth, float along, float across)
        {
            return along >= s.Along0 && along < s.Along1 && Math.Abs(across) <= halfWidth;
        }

        /// <summary>The stage state of a section's clearing from what was measured: done when it was read in full and nothing is left, else not done.</summary>
        public static bool ClearDone(int obstructions, bool readInFull)
        {
            return readInFull && obstructions == 0;
        }

        public enum Stage { Clear, Level, Surface, Shoulder, Done }

        /// <summary>
        /// The stage a section is at, in order: clear (trees), level (cut and fill to the design height, which needs the design to be known), surface (paving), shoulder (the ground beside the strip graded
        /// into the land), done. Each stage waits for the one before.
        /// </summary>
        public static Stage StageOf(bool clearDone, bool levelDone, bool surfaceDone, bool shoulderDone)
        {
            return !clearDone ? Stage.Clear : !levelDone ? Stage.Level : !surfaceDone ? Stage.Surface : !shoulderDone ? Stage.Shoulder : Stage.Done;
        }

        /// <summary>The surface mix a batch of paved columns uses: one unit per <paramref name="columnsPerUnit"/> columns, at least one unit for any columns (0 when it is free).</summary>
        public static int MixFor(int columns, int columnsPerUnit)
        {
            if (columns <= 0 || columnsPerUnit <= 0)
            {
                return 0;
            }

            return (columns + columnsPerUnit - 1) / columnsPerUnit;
        }

        /// <summary>How many columns a drone of this tier works each second.</summary>
        public static float ColumnsPerSecond(int tier, float baseRate, float perTier)
        {
            return Math.Max(0.5f, baseRate + perTier * (Math.Max(1, Math.Min(6, tier)) - 1));
        }
    }
}

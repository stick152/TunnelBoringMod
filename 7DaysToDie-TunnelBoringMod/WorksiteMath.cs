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

        /// <summary>A slice of one straight leg of a bent line: the leg, and the chainage (metres from the line's start) it covers.</summary>
        public struct LegSlice
        {
            public int Index, Leg;
            public float Chain0, Chain1;
            public float Length { get { return Chain1 - Chain0; } }
        }

        /// <summary>Cuts a bent line, given as its leg lengths, into slices of about <paramref name="target"/> metres that never run round a bend: each leg is split by itself.</summary>
        public static List<LegSlice> SplitLegs(IList<float> legLengths, float target)
        {
            var list = new List<LegSlice>();
            float start = 0f;
            for (var leg = 0; leg < legLengths.Count; leg++)
            {
                if (legLengths[leg] < 0.01f)
                {
                    continue;
                }

                foreach (var s in Split(start, start + legLengths[leg], target))
                {
                    list.Add(new LegSlice { Index = list.Count, Leg = leg, Chain0 = s.Along0, Chain1 = s.Along1 });
                }

                start += legLengths[leg];
            }

            return list;
        }

        /// <summary>The box cleared at a tunnel portal: how far it reaches in front of and behind the portal along the tunnel, and its width.</summary>
        public const float PortalReach = 12f, PortalWidth = 14f;

        /// <summary>The two ends of the middle line of a portal's box: centred on the portal (px, pz), lying along the way to the tunnel's next point (nx, nz).</summary>
        public static void PortalBox(float px, float pz, float nx, float nz, out float x0, out float z0, out float x1, out float z1)
        {
            var dx = nx - px;
            var dz = nz - pz;
            var len = (float)Math.Sqrt(dx * dx + dz * dz);
            var ux = len < 0.01f ? 0f : dx / len;
            var uz = len < 0.01f ? 1f : dz / len;
            x0 = px - ux * PortalReach;
            z0 = pz - uz * PortalReach;
            x1 = px + ux * PortalReach;
            z1 = pz + uz * PortalReach;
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

        public enum Stage { Clear, Obstacles, Level, Shoulder, Surface, Rails, Done }

        /// <summary>
        /// The stage a section is at, in order (the order of a real site, user 2026-12-22): clear (trees), obstacles (boulders and stumps), level (cut and fill to the design height, which needs the
        /// design to be known), shoulder (the ground beside the strip graded into the land), surface (paving, last), rails (a road's guard rails, parked), done. Each stage waits for the one before.
        /// </summary>
        public static Stage StageOf(bool clearDone, bool obstaclesDone, bool levelDone, bool shoulderDone, bool surfaceDone, bool railsDone = true)
        {
            return !clearDone ? Stage.Clear : !obstaclesDone ? Stage.Obstacles : !levelDone ? Stage.Level : !shoulderDone ? Stage.Shoulder : !surfaceDone ? Stage.Surface : !railsDone ? Stage.Rails : Stage.Done;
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

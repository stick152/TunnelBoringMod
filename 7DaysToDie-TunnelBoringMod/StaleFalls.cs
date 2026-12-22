using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// A block change that empties a cell (or the one under a block) puts that cell on the game's "fall" list, which StabilityCalculator
    /// works through a moment later without looking again: whatever is in the cell by then falls, however well supported. So a block
    /// placed there in the meantime collapses. Call this right after placing blocks to strike the supported ones off the list.
    /// </summary>
    internal static class StaleFalls
    {
        /// <returns>How many pending falls were cancelled.</returns>
        public static int Cancel(World world, IEnumerable<BlockChangeInfo> changes)
        {
            var calc = world.ChunkCache?.stabilityCalcMainThread;
            if (calc?.queueStabilityEmpty == null || calc.queueStabilityEmpty.Count == 0)
            {
                return 0;
            }

            var placed = new HashSet<Vector3i>();
            foreach (var c in changes)
            {
                if (!c.blockValue.isair)
                {
                    placed.Add(c.blockValueRef.BlockPosition);
                }
            }

            var kept = new Queue<Vector3i>();
            var cancelled = 0;
            foreach (var p in calc.queueStabilityEmpty)
            {
                if (placed.Contains(p) && world.GetStability(p) > 0)
                {
                    cancelled++;
                }
                else
                {
                    kept.Enqueue(p);
                }
            }

            calc.queueStabilityEmpty = kept;
            return cancelled;
        }
    }
}

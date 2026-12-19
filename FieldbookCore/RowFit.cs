using System;

namespace FieldbookCore
{
    /// <summary>
    /// How many rows a <see cref="RowList"/> shows for the room it has: the base rows it was designed with, plus one more for every <c>pitch</c> native units the window
    /// has grown by, up to a cap, and never more than there is to show (never fewer than the base). No game types, so it is unit-tested.
    /// </summary>
    public static class RowFit
    {
        /// <param name="baseRows">Rows at the window's normal size (the least it ever shows).</param>
        /// <param name="cap">The most the XML has row elements for, or the most that look right.</param>
        /// <param name="pitch">Native height of one row.</param>
        /// <param name="drop">Native height the window has gained (zero or less, with no bias: not enlarged).</param>
        /// <param name="bias">Extra height counted before dividing (a list whose pane has slack under it).</param>
        /// <param name="count">How many items there are (use <see cref="int.MaxValue"/> when the caller trims it itself).</param>
        public static int Rows(int baseRows, int cap, int pitch, int drop, int bias, int count)
        {
            if (drop + bias <= 0 || pitch <= 0)
            {
                return baseRows;
            }

            return Math.Max(baseRows, Math.Min(Math.Min(cap, baseRows + (drop + bias) / pitch), count));
        }
    }
}

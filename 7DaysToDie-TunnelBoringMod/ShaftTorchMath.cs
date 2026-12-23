using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>Where a shaft's torches go between the ones its chambers already have. Game-free, unit-tested.</summary>
    public static class ShaftTorchMath
    {
        public const int Clear = 3; // no torch closer than this above one that is already there

        /// <summary>
        /// Layers for a torch every <paramref name="every"/> metres in a shaft open from layer lo to layer top, counted down
        /// from the top and again from each torch already there (the anchors). Empty when every is 0 or less.
        /// </summary>
        public static List<int> Between(int lo, int top, IEnumerable<int> anchors, int every)
        {
            var found = new List<int>();
            if (every <= 0)
            {
                return found;
            }

            var from = new List<int> { top + 1 }; // the lid
            foreach (var a in anchors)
            {
                if (a >= lo && a <= top && !from.Contains(a))
                {
                    from.Add(a);
                }
            }

            from.Sort((a, b) => b.CompareTo(a));
            for (var i = 0; i < from.Count; i++)
            {
                for (var y = from[i] - every; y > lo; y -= every)
                {
                    if (i + 1 < from.Count && y - from[i + 1] < Clear)
                    {
                        break; // the next anchor lights this stretch
                    }

                    found.Add(y);
                }
            }

            return found;
        }
    }
}

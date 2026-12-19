using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>One line of a leg's survey checklist.</summary>
    internal sealed class SpecItem
    {
        public string Label;
        public bool Required;
        public double Have; // fraction of the corridor read deep enough, 0 to 1
        public bool Met { get { return Have >= 0.999; } }
    }

    /// <summary>
    /// What a leg needs surveyed before it is built, by its mode. Game-free, so it is unit-tested. Required items hold a leg back; optional ones only improve the plan.
    /// A grass strip for the gyrocopter needs only the basic reading (a walk or an early drone); a tunnel needs the basic reading too, and the deep one tells it about water and ore.
    /// </summary>
    internal static class SurveySpec
    {
        public static List<SpecItem> For(string mode, double basicRead, double deepRead, string purpose = "")
        {
            var items = new List<SpecItem>();
            if (mode == "site" || mode == "area")
            {
                var deepNeeded = SitePurposes.NeedsDeep(purpose);
                items.Add(new SpecItem { Label = "Water and ore under the site (deep)", Required = deepNeeded, Have = deepRead });
                items.Add(new SpecItem { Label = "Ground heights across it", Required = !deepNeeded, Have = basicRead });
            }
            else if (mode == ChainLeg.Runway)
            {
                items.Add(new SpecItem { Label = "Ground heights across the site", Required = true, Have = basicRead });
                items.Add(new SpecItem { Label = "Water and ore under it (deep)", Required = false, Have = deepRead });
            }
            else if (mode == ChainLeg.Road)
            {
                items.Add(new SpecItem { Label = "Ground heights along the line", Required = true, Have = basicRead });
                items.Add(new SpecItem { Label = "Water crossings (deep)", Required = false, Have = deepRead });
            }
            else
            {
                items.Add(new SpecItem { Label = "Voids and structures along the line", Required = true, Have = basicRead });
                items.Add(new SpecItem { Label = "Water and ore (deep)", Required = false, Have = deepRead });
            }

            return items;
        }

        /// <summary>Every required item is met.</summary>
        public static bool Ready(List<SpecItem> items)
        {
            return items.TrueForAll(i => !i.Required || i.Met);
        }

        /// <summary>A bar of this many cells, filled by the fraction (a started item shows at least one cell).</summary>
        public static string Bar(double fraction, int cells)
        {
            fraction = Math.Max(0, Math.Min(1, fraction));
            var filled = (int)Math.Floor(fraction * cells + 1e-9);
            if (filled == 0 && fraction > 0)
            {
                filled = 1;
            }

            return new string('#', filled) + new string('-', cells - filled);
        }
    }
}

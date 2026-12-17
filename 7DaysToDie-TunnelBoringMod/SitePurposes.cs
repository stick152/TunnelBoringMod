namespace TunnelBoringMod
{
    /// <summary>What a Site can be for. The purpose sets what its survey must hold: a well, a mine or a shaft head needs the deep reading (water and ore), a base or a trader's yard only the ground heights. Game-free, unit-tested.</summary>
    internal static class SitePurposes
    {
        public static readonly string[] All = { "well survey", "mine", "shaft head", "base", "trader", "airport" };

        /// <summary>The next purpose in the list after this one; after the last, none (empty); an empty or unknown one starts the list.</summary>
        public static string Next(string current)
        {
            var i = System.Array.IndexOf(All, Base(current));
            if (i < 0)
            {
                return All[0];
            }

            return i + 1 >= All.Length ? "" : All[i + 1];
        }

        /// <summary>The deep reading is required (water and ore under it). A base or a trader's yard needs only the ground.</summary>
        public static bool NeedsDeep(string purpose)
        {
            return Base(purpose) != "base" && Base(purpose) != "trader" && !IsAirport(purpose);
        }

        public const double DefaultStripLength = 120, DefaultStripWidth = 9;

        /// <summary>An airport site stores the strip size it wants in its purpose text, e.g. "airport 199x9" (so it is kept with the records without a new field).</summary>
        public static bool IsAirport(string purpose)
        {
            return Base(purpose) == "airport";
        }

        /// <summary>The purpose without a size: "airport 199x9" is "airport".</summary>
        public static string Base(string purpose)
        {
            var p = purpose ?? "";
            var space = p.IndexOf(' ');
            return space > 0 && p.StartsWith("airport") ? "airport" : p;
        }

        public static string WithSize(double length, double width)
        {
            return "airport " + System.Math.Round(length) + "x" + System.Math.Round(width);
        }

        /// <summary>The strip size an airport purpose asks for (the defaults when it has none).</summary>
        public static void Size(string purpose, out double length, out double width)
        {
            length = DefaultStripLength;
            width = DefaultStripWidth;
            var p = purpose ?? "";
            var space = p.IndexOf(' ');
            var x = p.IndexOf('x', space + 1);
            double l, w;
            if (space > 0 && x > space && double.TryParse(p.Substring(space + 1, x - space - 1), out l) && double.TryParse(p.Substring(x + 1), out w) && l >= 20 && l <= 600 && w >= 3 && w <= 40)
            {
                length = l;
                width = w;
            }
        }
    }
}

namespace TunnelBoringMod
{
    /// <summary>What a Site can be for. The purpose sets what its survey must hold: a well, a mine or a shaft head needs the deep reading (water and ore), a base or a trader's yard only the ground heights. Game-free, unit-tested.</summary>
    internal static class SitePurposes
    {
        public static readonly string[] All = { "well survey", "mine", "shaft head", "base", "trader" };

        /// <summary>The next purpose in the list after this one; after the last, none (empty); an empty or unknown one starts the list.</summary>
        public static string Next(string current)
        {
            var i = System.Array.IndexOf(All, current ?? "");
            if (i < 0)
            {
                return All[0];
            }

            return i + 1 >= All.Length ? "" : All[i + 1];
        }

        /// <summary>The deep reading is required (water and ore under it). A base or a trader's yard needs only the ground.</summary>
        public static bool NeedsDeep(string purpose)
        {
            return purpose != "base" && purpose != "trader";
        }
    }
}

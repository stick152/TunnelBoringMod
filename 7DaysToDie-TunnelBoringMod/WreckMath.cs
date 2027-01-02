using System;
using System.Linq;

namespace TunnelBoringMod
{
    /// <summary>What an excavator's or backhoe's bucket or claw can pull down, by the block's material. Concrete, stone and steel need a breaker.</summary>
    internal static class WreckMath
    {
        private static readonly string[] Light =
        {
            "Mbrick", "Mbrick_shapes", "Mglass", "Mmetal", "Mmetal_thin", "Mmetal_weak", "Mmetal_cloth", "Mmetal_shapes", "Mfurniture", "Mplastics",
            "Mcloth", "MclothStable", "MclothStable_shapes", "Mleather", "Mpaper", "Mtrash", "Mhay", "Morganic",
            "Mbridge_wood", "MbarbedFence", "MbarbedWire"
        };

        internal static bool BucketWrecks(string material) =>
            material != null && (material.StartsWith("Mwood", StringComparison.Ordinal) || Light.Contains(material));

        /// <summary>
        /// The push it takes to break through one block, kN. Estimates by kind, not measured: a tree by its health, building by material.
        /// What the bucket can't wreck is unyielding.
        /// </summary>
        internal static double Force(string material, int health, bool plant)
        {
            var m = material ?? "";
            if (plant) return health <= 100 ? 8 : health / 12.0;
            if (!BucketWrecks(m)) return double.PositiveInfinity;
            bool Is(string start) => m.StartsWith(start, StringComparison.Ordinal);
            if (Is("Mbrick")) return 80;
            if (Is("MwoodReinforced") || Is("MwoodMetal")) return 45;
            if (Is("Mwood_weak")) return 15;
            if (Is("Mwood") || Is("Mbridge_wood")) return 30;
            if (m == "Mmetal") return 45;
            if (Is("Mmetal") || Is("Mbarbed")) return 25;
            if (Is("Mfurniture") || Is("Mplastics")) return 10;
            return 3;
        }

        /// <summary>Seconds of pushing with <paramref name="has"/> kN to break what takes <paramref name="needs"/>; never, if that is more.</summary>
        internal static double Seconds(double needs, double has) =>
            needs >= has ? double.PositiveInfinity : 0.15 + 2.5 * (needs / has) * (needs / has);

        /// <summary>The energy that breaks it at a blow, kJ: its force through a quarter of a metre.</summary>
        internal static double Energy(double needs) => needs * 0.25;

        /// <summary>
        /// How fast a swing (rad/s, inertia in t.m2) is still turning after breaking something: 0 if it had not the energy to.
        /// </summary>
        internal static double Through(double rate, double inertia, double needs)
        {
            var left = rate * rate - 2 * Energy(needs) / inertia;
            return left > 0 ? Math.Sqrt(left) : 0;
        }

        /// <summary>The game's Trader Protection option guards trader areas and land claims alike: protected (its default), or fair game.</summary>
        internal static bool Spared(bool protection, bool inTraderArea, bool claimed) => protection && (inTraderArea || claimed);
    }
}

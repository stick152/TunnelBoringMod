using System;
using System.Linq;

namespace TunnelBoringMod
{
    /// <summary>The game-free rules of a fire in a building: which blocks burn, how they pass it on and what is left.</summary>
    public static class BuildingFireMath
    {
        public enum Fuel { None, Soft, Wood, Tough, Appliance, Burnt }

        public const int MaxBurning = 400;

        private static readonly string[] Soft = { "Mcloth", "MclothStable", "MclothStable_shapes", "Mpaper", "Mfurniture", "MCardboardLoot", "MCardboardLootStable", "Mleather", "Mhay", "MdroppedBackpack", "MleavesStable" };
        private static readonly string[] Wood = { "Mwood", "Mwood_regular", "Mwood_weak", "Mwood_shapes", "Mwood_weak_shapes", "Mwood_ladders", "MwoodMetal", "Mbridge_wood" };
        private static readonly string[] Tough = { "MwoodReinforced", "Mplastics", "MFuelBarrelPolymer" };
        private static readonly string[] Appliances = { "Fridge", "Stove", "Oven", "WashingMachine", "Washer", "Dryer", "Dishwasher", "Microwave" };

        /// <summary>What a block is to a fire, from its material and name. Trees and terrain are left to the forest fire. The game's burnt wood still burns; other burnt things do not.</summary>
        public static Fuel Of(string material, string name)
        {
            material = material ?? "";
            name = name ?? "";
            if (name.StartsWith("burntWood", StringComparison.Ordinal))
            {
                return Fuel.Burnt;
            }

            if (name.StartsWith("tree", StringComparison.Ordinal) || name.StartsWith("tbmSown", StringComparison.Ordinal) || name.StartsWith("terr", StringComparison.Ordinal)
                || name.StartsWith("emberPile", StringComparison.Ordinal) || name.IndexOf("burnt", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Fuel.None;
            }

            if (material == "MelectricParts" || (material.StartsWith("Mmetal", StringComparison.Ordinal) && Appliances.Any(a => name.IndexOf(a, StringComparison.Ordinal) >= 0)))
            {
                return Fuel.Appliance;
            }

            return Soft.Contains(material) ? Fuel.Soft : Wood.Contains(material) ? Fuel.Wood : Tough.Contains(material) ? Fuel.Tough : Fuel.None;
        }

        /// <summary>The chance one torch blow sets it alight. Reinforced wood, plastics and appliances never take from a torch.</summary>
        public static double TorchChance(Fuel fuel)
        {
            return fuel == Fuel.Soft ? 0.9 : fuel == Fuel.Burnt ? 0.5 : fuel == Fuel.Wood ? 0.2 : 0;
        }

        /// <summary>Real minutes one block of it burns (assumed); the game's clock shortens them.</summary>
        public static double BurnMinutes(Fuel fuel)
        {
            return fuel == Fuel.Soft ? 10 : fuel == Fuel.Wood ? 20 : fuel == Fuel.Tough ? 28 : fuel == Fuel.Burnt ? 12 : 0;     // charred: less left of it
        }

        /// <summary>The share that goes down (assumed).</summary>
        private const double Downward = 0.55;

        /// <summary>Burning pieces fall through open air onto the first thing below, this many blocks down at most, with this share
        /// (both assumed): how a roof sets the rooms under it alight.</summary>
        public const int DropReach = 6;
        public const double DropShare = 0.55;

        /// <summary>
        /// The share of flame contact's flux that reaches a block this far off (blocks east, up, north). Flames climb, so up is fastest and down slowest. Across a gap of
        /// air they still lick up to three blocks, or one sideways. Zero for anything further. Down, straight or slantwise, is
        /// slower than sideways but does happen, as burning pieces fall; a thin thing (fence, pole) passes it down as strongly
        /// as sideways. One burning block must be enough to light wood either way, or a sloped roof never catches.
        /// </summary>
        public static double Heat(int x, int y, int z, bool thin = false)
        {
            var side = Math.Abs(x) + Math.Abs(z);
            if (side == 0)
            {
                return y == 1 ? 1 : y == 2 ? 0.35 : y == 3 ? 0.2 : y == -1 ? thin ? 0.6 : Downward : 0;
            }

            if (y == 0)
            {
                return side == 1 ? 0.6 : side == 2 && (x == 0 || z == 0) ? 0.15 : 0;
            }

            return side != 1 ? 0 : y == 1 ? 0.8 : y == -1 ? thin ? 0.6 : Downward : 0;
        }

        /// <summary>
        /// The game's burnt model for a wooden building shape, or null for a shape it has none for. The pairs are the ones the game's own
        /// burnt blocks upgrade back to.
        /// </summary>
        public static string BurntVariant(string name, double roll)
        {
            if (name.EndsWith("Shapes:cube", StringComparison.Ordinal))
            {
                return "burntWoodBlock" + (1 + Math.Min(5, (int)(roll * 6)));
            }

            return name.EndsWith("Shapes:wedge60", StringComparison.Ordinal) ? "burntWoodWedge7" : null;
        }

        private static readonly string[] Thin = { "fence", "pole", "post", "rail", "ladder" };

        /// <summary>Fences, poles and rails: too little wood to be left standing once it has burnt.</summary>
        public static bool BurnsAway(string name)
        {
            return Thin.Any(t => name.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>Whether a burnt-out wall or floor stays, charred, from a number 0 to 1 of its own. Few do: an unfought house fire
        /// burns down to the slab (user, 2026-12-25).</summary>
        public static bool StaysStanding(double own)
        {
            return own < 0.1;
        }

        /// <summary>The chance a block that burns away leaves a pile of embers to fall (assumed): cloth leaves little.</summary>
        public static double EmberChance(Fuel fuel)
        {
            return fuel == Fuel.Soft ? 0.08 : fuel == Fuel.Wood || fuel == Fuel.Tough || fuel == Fuel.Burnt ? 0.2 : 0;
        }
    }
}

using System;
using System.Linq;

namespace TunnelBoringMod
{
    /// <summary>The game-free rules of a fire in a building: which blocks burn, how they pass it on and what is left.</summary>
    public static class BuildingFireMath
    {
        public enum Fuel { None, Soft, Wood, Tough, Appliance }

        public const int MaxBurning = 400;

        private static readonly string[] Soft = { "Mcloth", "MclothStable", "MclothStable_shapes", "Mpaper", "Mfurniture", "MCardboardLoot", "MCardboardLootStable", "Mleather", "Mhay", "MdroppedBackpack", "MleavesStable" };
        private static readonly string[] Wood = { "Mwood", "Mwood_regular", "Mwood_weak", "Mwood_shapes", "Mwood_weak_shapes", "Mwood_ladders", "MwoodMetal", "Mbridge_wood" };
        private static readonly string[] Tough = { "MwoodReinforced", "Mplastics", "MFuelBarrelPolymer" };
        private static readonly string[] Appliances = { "Fridge", "Stove", "Oven", "WashingMachine", "Washer", "Dryer", "Dishwasher", "Microwave" };

        /// <summary>What a block is to a fire, from its material and name. Trees and terrain are left to the forest fire; what is burnt stays burnt.</summary>
        public static Fuel Of(string material, string name)
        {
            material = material ?? "";
            name = name ?? "";
            if (name.StartsWith("tree", StringComparison.Ordinal) || name.StartsWith("tbmSown", StringComparison.Ordinal) || name.StartsWith("terr", StringComparison.Ordinal)
                || name.IndexOf("burnt", StringComparison.OrdinalIgnoreCase) >= 0)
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
            return fuel == Fuel.Soft ? 0.9 : fuel == Fuel.Wood ? 0.2 : 0;
        }

        /// <summary>The heat it takes to light, or for an appliance to be wrecked.</summary>
        public static double Needs(Fuel fuel)
        {
            switch (fuel)
            {
                case Fuel.Soft: return 3;
                case Fuel.Wood: return 8;
                case Fuel.Tough: return 18;
                case Fuel.Appliance: return 25;
                default: return double.MaxValue;
            }
        }

        public static double BurnSeconds(Fuel fuel)
        {
            return fuel == Fuel.Soft ? 25 : fuel == Fuel.Wood ? 50 : fuel == Fuel.Tough ? 70 : 0;
        }

        /// <summary>Seconds a block has to burn before it heats others.</summary>
        public static double SpreadDelay(Fuel fuel)
        {
            return fuel == Fuel.Soft ? 1.5 : fuel == Fuel.Wood ? 4 : 6;
        }

        /// <summary>
        /// The heat sent each second to a block this far off (blocks east, up, north). Flames climb, so up is fastest and down slowest. Across a gap of
        /// air they still lick up to three blocks, or one sideways. Zero for anything further.
        /// </summary>
        public static double Heat(int x, int y, int z)
        {
            var side = Math.Abs(x) + Math.Abs(z);
            if (side == 0)
            {
                return y == 1 ? 1 : y == 2 ? 0.35 : y == 3 ? 0.2 : y == -1 ? 0.15 : 0;
            }

            if (y == 0)
            {
                return side == 1 ? 0.5 : side == 2 && (x == 0 || z == 0) ? 0.15 : 0;
            }

            return side == 1 && y == 1 ? 0.2 : 0;
        }

        /// <summary>How far, in blocks, the heat of a burning building lights things outside it.</summary>
        public const int RadiantRange = 16;

        /// <summary>What one burning block counts for at this distance.</summary>
        public static double Radiance(double distance)
        {
            return distance > RadiantRange ? 0 : 1 / (1 + distance * distance / 16);
        }

        /// <summary>
        /// The chance each second that such radiated heat lights a plant or ordinary tree. A few burning blocks do nothing at any distance;
        /// a house well alight takes a tree close by in seconds.
        /// </summary>
        public static double RadiantChance(double power)
        {
            return Math.Max(0, Math.Min(0.5, (power - 3) * 0.02));
        }

        /// <summary>The same heat counted as burning conifers, for grown oaks and bare-trunk pines.</summary>
        public static int RadiantSources(double power)
        {
            return (int)(Math.Max(0, power) / 2);
        }

        /// <summary>Whether a burnt-out wall or floor stays, charred, from a number 0 to 1 of its own. The rest burns through.</summary>
        public static bool StaysStanding(double own)
        {
            return own < 0.55;
        }
    }
}

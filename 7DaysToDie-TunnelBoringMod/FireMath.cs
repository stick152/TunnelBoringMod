using System;

namespace TunnelBoringMod
{
    /// <summary>The game-free rules of a fire that jumps from plant to plant: what burns, how readily, how far, for how long and what is left.</summary>
    public static class FireMath
    {
        public enum Fuel { None, Brush, Conifer, DeadWood, Broadleaf, DryGrass, GreenGrass }

        /// <summary>Most trees alight at once; no more catch until some burn out.</summary>
        public const int MaxBurning = 160;

        /// <summary>Most grass and bushes alight at once, counted apart so a grass fire cannot crowd the trees out.</summary>
        public const int MaxGroundBurning = 250;

        /// <summary>Green grass this close to a conifer lies on fallen needles, which carry a creeping fire.</summary>
        public const int LitterReach = 3;

        /// <summary>How far a burning tree throws fire down into grass and bushes.</summary>
        public const double EmberReach = 5;

        /// <summary>What a tree or plant is to a fire, from its block name. Cactus, stumps and burnt trunks do not burn.</summary>
        public static Fuel FuelOf(string name)
        {
            if (string.IsNullOrEmpty(name) || !(Starts(name, "tree") || Starts(name, "tbmSown")) || Has(name, "Burnt") || Has(name, "Stump") || Has(name, "Cactus"))
            {
                return Fuel.None;
            }

            if (Has(name, "DeadPineLeaf") || Has(name, "BrownGrass"))
            {
                return Fuel.DryGrass;
            }

            if (Has(name, "Juniper") || Has(name, "Azalea"))
            {
                return Fuel.Brush;
            }

            if (Has(name, "Grass"))
            {
                return Fuel.GreenGrass;
            }

            if (Has(name, "Dead") || Has(name, "Dry"))
            {
                return Fuel.DeadWood;
            }

            if (Has(name, "Pine") || Has(name, "Fir") || Has(name, "EverGreen"))
            {
                return Fuel.Conifer;
            }

            return Has(name, "Oak") || Has(name, "Maple") || Has(name, "Birch") || Has(name, "Willow") ? Fuel.Broadleaf : Fuel.None;
        }

        /// <summary>Grass and bushes: fire that runs along the ground.</summary>
        public static bool IsGround(Fuel fuel)
        {
            return fuel == Fuel.Brush || fuel == Fuel.DryGrass || fuel == Fuel.GreenGrass;
        }

        /// <summary>The tall pines with no branches near the ground: hard for anything low to set alight.</summary>
        public static bool BareTrunk(string name)
        {
            return FuelOf(name) == Fuel.Conifer && Has(name ?? "", "MountainPine") && (Has(name, "27m") || Has(name, "41m") || Has(name, "48m"));
        }

        /// <summary>Grown oaks and the like with their branches high up, and bare-trunk pines: no single neighbour or grass fire lights these, only the heat of many.</summary>
        public static bool NeedsHeat(string name, int height)
        {
            return BareTrunk(name) || (FuelOf(name) == Fuel.Broadleaf && height > 15);
        }

        /// <summary>Young conifers, branched to the ground, are what builds that heat.</summary>
        public static bool GivesHeat(Fuel fuel, string name)
        {
            return fuel == Fuel.Conifer && !BareTrunk(name);
        }

        /// <summary>The chance each second that such a tree goes up, with this many burning conifers reaching it.</summary>
        public static double HeatChance(Fuel target, int sources)
        {
            var over = sources - (target == Fuel.Broadleaf ? 4 : 2);
            return over <= 0 ? 0 : Math.Min(0.2, 0.04 * over);
        }

        /// <summary>How tall the tree stands: the block stops at 20, the name of a pine says more.</summary>
        public static int Metres(string name, int height)
        {
            var text = name ?? "";
            if (!text.EndsWith("m", StringComparison.Ordinal))
            {
                return height;
            }

            var start = text.Length - 1;
            while (start > 0 && char.IsDigit(text[start - 1]))
            {
                start--;
            }

            return int.TryParse(text.Substring(start, text.Length - 1 - start), out var metres) && metres > 0 ? metres : height;
        }

        /// <summary>Snow-country trees are damp and catch less readily.</summary>
        public static double Damp(string name)
        {
            return Has(name ?? "", "Winter") ? 0.4 : 1;
        }

        /// <summary>The chance one torch blow sets it alight.</summary>
        public static double TorchChance(string name, int height)
        {
            double chance;
            switch (FuelOf(name))
            {
                case Fuel.Brush: chance = 1; break;
                case Fuel.DryGrass: chance = 0.9; break;
                case Fuel.GreenGrass: chance = 0.12; break;
                case Fuel.DeadWood: chance = 0.6; break;
                case Fuel.Conifer: chance = BareTrunk(name) ? 0.03 : height <= 4 ? 0.9 : height <= 12 ? 0.65 : 0.4; break;
                case Fuel.Broadleaf: chance = height <= 4 ? 0.4 : 0.03; break;
                default: return 0;
            }

            return chance * Damp(name);
        }

        /// <summary>How far, in blocks, a burning thing of this height throws fire.</summary>
        public static double Reach(Fuel fuel, int height)
        {
            switch (fuel)
            {
                case Fuel.DryGrass: return 2.5;
                case Fuel.GreenGrass: return 2;
                case Fuel.Brush: return 3.5;
                case Fuel.Conifer: return Math.Min(18, 9 + height / 3.0);
                default: return Math.Min(11, 5 + height / 5.0);
            }
        }

        /// <summary>Seconds a thing has to burn before it can set others alight.</summary>
        public static double SpreadDelay(Fuel fuel, int height)
        {
            if (fuel == Fuel.Conifer)
            {
                return height <= 12 ? 1.5 : 3;
            }

            return fuel == Fuel.DryGrass || fuel == Fuel.GreenGrass ? 1.5 : fuel == Fuel.Brush ? 3 : 6;
        }

        /// <summary>The chance each second that a neighbour <paramref name="distance"/> blocks away catches from one burning thing.</summary>
        public static double SpreadChance(Fuel source, Fuel target, string targetName, double distance, double reach)
        {
            if (distance > reach || reach <= 0 || BareTrunk(targetName))
            {
                return 0;
            }

            double chance;
            switch (target)
            {
                case Fuel.DryGrass: chance = 0.35; break;
                case Fuel.GreenGrass: chance = 0.006; break;
                case Fuel.Brush: chance = 0.2; break;
                case Fuel.DeadWood: chance = 0.15; break;
                case Fuel.Conifer: chance = source == Fuel.Conifer ? 0.3 : 0.16; break;
                // Young ones, branched low; the grown ones go by heat (NeedsHeat) and never get here.
                case Fuel.Broadleaf: chance = source == Fuel.Conifer ? 0.1 : 0.008; break;
                default: return 0;
            }

            // Conifers whose branches meet hand fire straight across.
            if (source == Fuel.Conifer && target == Fuel.Conifer && distance <= 5)
            {
                chance *= 2.5;
            }

            return Math.Min(1, chance * Damp(targetName)) * (1 - 0.7 * (distance / reach) * (distance / reach));
        }

        /// <summary>The chance each second that a conifer torching among others throws a burning ember far ahead, starting a new spot.</summary>
        public static double SpotChance(int burningRound)
        {
            return burningRound < 3 ? 0 : Math.Min(0.06, 0.01 * (burningRound - 2));
        }

        /// <summary>The same for green grass lying on conifer needles. Tuned to creep: each burning tuft lights about one more.</summary>
        public static double LitterChance(double distance, double reach)
        {
            return distance > reach || reach <= 0 ? 0 : 0.035 * (1 - 0.7 * (distance / reach) * (distance / reach));
        }

        /// <summary>Seconds from catching to burnt out.</summary>
        public static double BurnSeconds(Fuel fuel, int height)
        {
            switch (fuel)
            {
                case Fuel.DryGrass: return 6;
                case Fuel.GreenGrass: return 8;
                case Fuel.Brush: return 15;
                case Fuel.DeadWood: return 40 + height;
                case Fuel.Conifer: return 30 + height;
                case Fuel.Broadleaf: return 60 + height;
                default: return 0;
            }
        }

        /// <summary>The burnt tree left standing in place of this one, or null when the game has none its size.</summary>
        public static string BurntTree(string name, int height)
        {
            if (BareTrunk(name))
            {
                return Has(name, "27m") ? "treePineBurntMed" : "treePineBurntLrg";
            }

            switch (FuelOf(name))
            {
                case Fuel.Conifer: return height >= 15 ? "treePineBurntFullMed" : null;
                case Fuel.DeadWood: return height >= 15 ? Has(name, "Pine") ? "treePineBurntMed" : "treeBurntMaple04" : "treeBurntMaple01";
                case Fuel.Broadleaf: return height >= 15 ? "treeBurntMaple04" : height >= 5 ? "treeBurntMaple02" : null;
                default: return null;
            }
        }

        private static bool Starts(string name, string start)
        {
            return name.StartsWith(start, StringComparison.Ordinal);
        }

        private static bool Has(string name, string part)
        {
            return name.IndexOf(part, StringComparison.Ordinal) >= 0;
        }
    }
}

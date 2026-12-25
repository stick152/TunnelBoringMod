using System;

namespace TunnelBoringMod
{
    /// <summary>The game-free rules of a fire that jumps from plant to plant: what burns, how readily, how far, for how long and what is left.</summary>
    public static class FireMath
    {
        public enum Fuel { None, Brush, Conifer, DeadWood, Broadleaf, DryGrass, GreenGrass }

        /// <summary>Most trees alight at once; no more catch until some burn out.</summary>
        public const int MaxBurning = 300;

        /// <summary>Most grass and bushes alight at once, counted apart so a grass fire cannot crowd the trees out.</summary>
        public const int MaxGroundBurning = 250;

        /// <summary>Most bushes alight at once, apart from grass so a grass fire cannot hold them back.</summary>
        public const int MaxBrushBurning = 150;

        /// <summary>How far a grass fire, and a burning tree, reach to set tinder off.</summary>
        public const double TinderReach = 4, TinderFromTrees = 8;

        /// <summary>Junipers, azaleas and knee-high conifers: resin and fine needles, which anything burning close by sets off.</summary>
        public static bool IsTinder(string name, int height)
        {
            var fuel = FuelOf(name);
            return fuel == Fuel.Brush || (fuel == Fuel.Conifer && !BareTrunk(name) && height <= 5);
        }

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

        /// <summary>How far, trunk to trunk, a big burning tree sets others off.</summary>
        public const double CrownReach = 16;

        /// <summary>A tree of any kind tall enough that, once alight, it drives the fire: living, dead or oak.</summary>
        public static bool IsBig(Fuel fuel, string name, int height)
        {
            return (fuel == Fuel.Conifer || fuel == Fuel.DeadWood || fuel == Fuel.Broadleaf) && Metres(name, height) >= 15;
        }

        /// <summary>
        /// The chance each second that a big burning tree sets another off across <see cref="CrownReach"/>. Grass, bushes and young trees
        /// cannot do this; grown oaks still go by heat.
        /// </summary>
        public static double CrownChance(string source, int sourceHeight, string target, double distance)
        {
            if (!IsBig(FuelOf(source), source, sourceHeight) || distance > CrownReach)
            {
                return 0;
            }

            switch (FuelOf(target))
            {
                case Fuel.Conifer:
                case Fuel.DeadWood: return 0.5 * Damp(target);
                case Fuel.Broadleaf: return 0.25 * Damp(target);
                default: return 0;
            }
        }

        /// <summary>How much a burning thing adds to the heat that lights grown oaks: a big tree counts double a young conifer.</summary>
        public static int HeatWeight(Fuel fuel, string name, int height)
        {
            return IsBig(fuel, name, height) ? 2 : GivesHeat(fuel, name) ? 1 : 0;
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
            if (IsTinder(name, height))
            {
                return 1;
            }

            double chance;
            switch (FuelOf(name))
            {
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
                case Fuel.Brush: return 5;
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
            return burningRound < 2 ? 0 : Math.Min(0.12, 0.02 * (burningRound - 1));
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

        /// <summary>Heaps of burnt wood a tree sheds as it burns: more the bigger it is, none from a sapling.</summary>
        public static int PileCount(int height)
        {
            return height < 5 ? 0 : height < 15 ? 1 : height < 30 ? 3 : 5;
        }

        /// <summary>How many of them lie by now, this far through the burning (0 to 1): the first once it has had time to char, the last shortly before the end.</summary>
        public static int PilesBy(int height, double done)
        {
            var count = PileCount(height);
            return Math.Max(0, Math.Min(count, (int)Math.Floor((done - 0.3) / 0.6 * count + 1e-9)));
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

        /// <summary>The compass bearing the wind blows toward (0 north, 90 east). The game has a wind speed and no direction, so ours wanders.</summary>
        public static double WindBearing(double hours)
        {
            var bearing = 225 + 100 * Math.Sin(hours / 7) + 60 * Math.Sin(hours / 2.9 + 1);
            return ((bearing % 360) + 360) % 360;
        }

        /// <summary>The game's wind speed as 0 (calm) to 1 (as strong as it matters to a fire).</summary>
        public static double WindStrength(double speed)
        {
            return Math.Max(0, Math.Min(1, speed / 30));
        }

        /// <summary>How much faster heat arrives downwind, or slower upwind. <paramref name="cosine"/> is 1 straight downwind, -1 straight into it.</summary>
        public static double WindFactor(double strength, double cosine)
        {
            return Math.Exp(1.1 * strength * cosine);
        }

        /// <summary>Downwind, flames lean over and reach further: the factor on reach.</summary>
        public static double WindStretch(double strength, double cosine)
        {
            return 1 + 0.4 * strength * Math.Max(0, cosine);
        }

        /// <summary>
        /// Fire runs uphill: about twice as fast for every 10 degrees of slope, and slower downhill. Short gaps count as 6 blocks, so one
        /// step in bumpy ground does not read as a cliff.
        /// </summary>
        public static double SlopeFactor(double rise, double distance)
        {
            var degrees = Math.Atan2(rise, Math.Max(6, distance)) * 180 / Math.PI;
            return Math.Max(0.35, Math.Min(4, Math.Pow(2, degrees / 10)));
        }

        /// <summary>What rain leaves of the heating: nothing catches in a downpour.</summary>
        public static double RainFactor(double rain)
        {
            return Math.Max(0, Math.Min(1, 1 - 1.5 * rain));
        }

        /// <summary>The chance each second that rain puts a fire out. Grass goes out in a shower, a burning tree takes heavy rain.</summary>
        public static double DouseChance(bool low, double rain)
        {
            return low ? rain > 0.2 ? rain * 0.5 : 0 : rain > 0.5 ? (rain - 0.5) * 0.15 : 0;
        }

        /// <summary>
        /// The heat a plant has to take in before it lights, from a number 0 to 1 of its own. Trees vary a little about 1. Grass varies as
        /// chance does, so a single weak tuft still sometimes passes fire on, as the creeping fire was tuned to.
        /// </summary>
        public static double IgnitionHeat(bool low, double own)
        {
            return low ? -Math.Log(1 - Math.Min(0.999, own)) : 0.6 + 0.8 * own;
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

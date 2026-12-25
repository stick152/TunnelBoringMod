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

        /// <summary>How far a tree's branches reach from its trunk, in blocks (assumed, from the look of the models).</summary>
        public static double CrownRadius(string name, int height)
        {
            var spread = BareTrunk(name) ? 0.14 : FuelOf(name) == Fuel.Conifer ? 0.19 : 0.26;
            return Math.Max(0.9, Math.Min(7, Metres(name, height) * spread));
        }

        /// <summary>How high up its branches begin.</summary>
        public static double CrownBase(string name, int height)
        {
            return Metres(name, height) * (BareTrunk(name) ? 0.6 : FuelOf(name) == Fuel.Conifer ? 0.08 : 0.35);
        }

        /// <summary>
        /// Blocks of height between the flames of a burning crown and another tree's branches: 0 when they are level with each other. Flames
        /// stand a fifth above the tree (assumed). <paramref name="rise"/> is how much higher the second tree stands.
        /// </summary>
        public static double CrownGap(string from, int fromHeight, string to, int toHeight, double rise)
        {
            var under = CrownBase(to, toHeight) + rise - 1.2 * Metres(from, fromHeight);
            var over = CrownBase(from, fromHeight) - (Metres(to, toHeight) + rise);
            return Math.Max(0, Math.Max(under, over));
        }

        /// <summary>Whether a burning crown's flames are in another's branches: the two crowns meet along the ground and in height. Grass and
        /// bushes have no crown.</summary>
        public static bool CrownsTouch(string from, int fromHeight, string to, int toHeight, double flat, double rise, double stretch)
        {
            var a = FuelOf(from);
            var b = FuelOf(to);
            if (a == Fuel.None || IsGround(a) || b == Fuel.None || IsGround(b))
            {
                return false;
            }

            return flat <= (CrownRadius(from, fromHeight) + CrownRadius(to, toHeight)) * stretch && CrownGap(from, fromHeight, to, toHeight, rise) <= 0;
        }

        /// <summary>A tree of any kind tall enough that, once alight, it drives the fire: living, dead or oak.</summary>
        public static bool IsBig(Fuel fuel, string name, int height)
        {
            return (fuel == Fuel.Conifer || fuel == Fuel.DeadWood || fuel == Fuel.Broadleaf) && Metres(name, height) >= 15;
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

        /// <summary>Shovel blows it takes to put this out: one for a tuft of grass, a few for a bush or sapling. 0 for anything too big to
        /// beat out, which wants a break cut round it.</summary>
        public static int ShovelStrokes(string name, int height)
        {
            var fuel = FuelOf(name);
            if (fuel == Fuel.DryGrass || fuel == Fuel.GreenGrass)
            {
                return 1;
            }

            return fuel == Fuel.Brush || (fuel != Fuel.None && !BareTrunk(name) && height <= 4) ? 3 : 0;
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

        /// <summary>The chance each second that a conifer torching among others throws a burning ember far ahead, starting a new spot.</summary>
        public static double SpotChance(int burningRound)
        {
            return burningRound < 2 ? 0 : Math.Min(0.12, 0.02 * (burningRound - 1));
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

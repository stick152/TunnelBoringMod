using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the ground takes to cut and to push sideways, and what an excavator of about 22 t has to stand behind it. Real units (kN, metres).
    /// Soil values are typical textbook ones, not checked against a source table. Game-free.
    /// </summary>
    internal static class SoilForce
    {
        internal sealed class Soil
        {
            public string Name;
            public double Weight, Cohesion, Friction, Wall;   // kN/m3, kPa, degrees inside the soil, degrees against steel
            public double Track;                              // the grip of tracks standing on it, as a share of their load
            public double Tyre;                               // and of a rubber tyre (Caterpillar's traction table, via Nunnally)
        }

        internal static readonly Soil Sand = new Soil { Name = "loose sand", Weight = 16, Cohesion = 0, Friction = 32, Wall = 21, Track = 0.3, Tyre = 0.2 };
        internal static readonly Soil Topsoil = new Soil { Name = "topsoil", Weight = 17, Cohesion = 10, Friction = 28, Wall = 19, Track = 0.6, Tyre = 0.55 };
        internal static readonly Soil Gravel = new Soil { Name = "gravel", Weight = 20, Cohesion = 0, Friction = 40, Wall = 27, Track = 0.55, Tyre = 0.36 };
        internal static readonly Soil Snow = new Soil { Name = "snow", Weight = 4, Cohesion = 5, Friction = 25, Wall = 10, Track = 0.25, Tyre = 0.2 };
        internal static readonly Soil WeakRock = new Soil { Name = "soft rock", Weight = 22, Cohesion = 200, Friction = 35, Wall = 25, Track = 0.55, Tyre = 0.65 };
        internal static readonly Soil Rock = new Soil { Name = "rock or paving", Weight = 25, Cohesion = 8000, Friction = 40, Wall = 25, Track = 0.45, Tyre = 0.9 };

        internal const double Weight = 214.8;           // the machine's, kN
        internal const double BucketForce = 141;      // the most at the teeth
        internal const double SwingTorque = 82;       // kN.m
        internal const double TrackLength = 3.65;   // between the end rollers' centres
        internal const double BucketWide = 1.2, BucketSide = 1.4, Bite = 0.2;
        internal const double Shave = 0.05;           // what the teeth scrape off soft rock when they cannot take a full cut

        /// <summary>The soil a terrain block of this name is.</summary>
        internal static Soil Of(string block)
        {
            bool Has(string word) => block.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
            if (Has("SandStone") || Has("OreCoal") || Has("StoneCoal") || Has("Potassium") || Has("OreOil") || Has("StoneOil")) return WeakRock;
            if (Has("Stone") && !Has("Destroyed") || Has("Ore") && !Has("Forest") || Has("Asphalt") || Has("Concrete") || Has("Bedrock")) return Rock;
            if (Has("Sand")) return Sand;
            if (Has("Gravel") || Has("Destroyed")) return Gravel;
            if (Has("Snow")) return Snow;
            return Topsoil;
        }

        private static double Rad(double degrees) => degrees * Math.PI / 180;

        /// <summary>The friction of a bucket's flat steel sliding over that ground, as a share of the load on it.</summary>
        internal static double Sliding(Soil s) => Math.Tan(Rad(s.Wall));

        /// <summary>To draw a bucket's edge through: Reece and McKyes' earthmoving equation, at a 45 degree rake, over the worst wedge.</summary>
        internal static double Cut(Soil s, double depth, double width)
        {
            const double rake = 45;
            var least = double.MaxValue;
            for (var slope = 0.5; slope < 80; slope += 0.5)
            {
                var b = Rad(slope);
                var under = Math.Cos(Rad(rake + s.Wall)) + Math.Sin(Rad(rake + s.Wall)) / Math.Tan(b + Rad(s.Friction));
                if (under <= 0) continue;
                var weight = (1 / Math.Tan(Rad(rake)) + 1 / Math.Tan(b)) / (2 * under);
                var stick = (1 + 1 / Math.Tan(b) / Math.Tan(b + Rad(s.Friction))) / under;
                var force = (s.Weight * depth * depth * weight + s.Cohesion * depth * stick) * width;
                if (force > 0 && force < least) least = force;
            }

            return least;
        }

        /// <summary>To push a bucket's side, buried this deep, into the ground beside it: the passive earth pressure.</summary>
        internal static double Side(Soil s, double buried)
        {
            if (buried <= 0) return 0;
            var t = Math.Tan(Rad(45 + s.Friction / 2));
            return (0.5 * s.Weight * buried * buried * t * t + 2 * s.Cohesion * buried * t) * BucketSide;
        }

        /// <summary>
        /// The most the ground bears under a flat this wide and long, pressed this far into it: Terzaghi's equation for a strip, with
        /// Prandtl's and Reissner's factors and Vesic's for the weight.
        /// </summary>
        internal static double Bearing(Soil s, double depth, double width, double length)
        {
            if (width <= 0 || length <= 0) return 0;
            var f = Rad(s.Friction);
            var t = Math.Tan(Rad(45 + s.Friction / 2));
            var surcharge = Math.Exp(Math.PI * Math.Tan(f)) * t * t;
            var cohesion = s.Friction > 0 ? (surcharge - 1) / Math.Tan(f) : 5.14;
            var weight = 2 * (surcharge + 1) * Math.Tan(f);
            var pressure = s.Cohesion * cohesion + s.Weight * Math.Max(0, depth) * surcharge + 0.5 * s.Weight * Math.Min(width, length) * weight;
            return pressure * width * length;
        }

        internal static bool Cuts(Soil s, double force = BucketForce, double wide = BucketWide) => Cut(s, Bite, wide) <= force;

        /// <summary>What the swing puts into the bucket this far out from its axis.</summary>
        internal static double Swing(double reach) => SwingTorque / Math.Max(1, reach);

        /// <summary>
        /// The torque it takes to turn the tracks where they stand, with <paramref name="lifted"/> (0 to 1) of the machine's weight taken
        /// off them by the arm.
        /// </summary>
        internal static double Pivot(Soil under, double lifted) => under.Track * Weight * (1 - Math.Max(0, Math.Min(1, lifted))) * TrackLength / 4;
    }
}

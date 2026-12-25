using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// Heat as physics, shared by the forest fire, the building fire and what a fire does to anything alive. A burning thing gives off power in
    /// kW; what reaches a spot is a flux in kW/m2; each material needs more than its own critical flux, for a time that shortens the more it
    /// gets. One block is one metre.
    ///
    /// Measured figures and their sources (checked 2026-12-24):
    ///   Dry wood piloted ignition about 10-13 kW/m2 (University of Canterbury cone study; CCAI wood ignition paper).
    ///   Dry Douglas firs 4-6 m tall peak at 7-42 MW within 7-10 s (NIST fire calorimetry); radiative share about 0.23 (same series).
    ///   Partial structures peak about 15 MW (NIST TN 1600).
    ///   Time to pain or injury on bare skin: t = r / q^1.33 minutes, r = 1.33 pain, 4-12 second-degree burn, 16.7 third degree (SFPE, Purser);
    ///   no harm below 2.5 kW/m2 (ISO 13571).
    /// Everything else in here is assumed, chosen to sit among those, and is marked so.
    /// </summary>
    public static class HeatMath
    {
        /// <summary>The share of a fire's power that leaves it as radiation. NIST's firs about 0.23; 0.3 is the usual round figure.</summary>
        public const double Radiative = 0.3;

        /// <summary>The flux inside or touching flames (assumed, within the 50-150 kW/m2 reported for wood flames).</summary>
        public const double Contact = 60;

        /// <summary>No more than this from however many fires (assumed: about a fully involved room).</summary>
        public const double MostFlux = 120;

        /// <summary>Below this nothing here ever lights, so fires need not look further.</summary>
        public const double LeastIgniting = 8;

        /// <summary>Flux from a fire of this power at this distance from its middle, spread over a sphere.</summary>
        public static double Flux(double kw, double metres)
        {
            var r = Math.Max(1, metres);
            return Math.Min(MostFlux, Radiative * kw / (4 * Math.PI * r * r));
        }

        /// <summary>How far such a fire still sends this flux.</summary>
        public static double Range(double kw, double flux)
        {
            return Math.Sqrt(Radiative * kw / (4 * Math.PI * flux));
        }

        /// <summary>
        /// A material. Thin things (leaves, needles, cloth) light after taking in <see cref="Dose"/> kJ/m2 above what they shed:
        /// t = dose / (q - critical). Thick things (timber, trunks) have to be heated through the surface: t = (dose / (q - critical))^2.
        /// </summary>
        public struct Material
        {
            public double Critical, Dose;
            public bool Thick;
            public double Brush;    // seconds of a burning body's flames on it that light it; 0 means only as any other heat does

            public Material(double critical, double dose, bool thick = false, double brush = 0)
            {
                Critical = critical;
                Dose = dose;
                Thick = thick;
                Brush = brush;
            }
        }

        // Critical flux: dry wood measured (10-13); the rest assumed round it, higher for living and damp things. Doses: assumed.
        public static readonly Material DryGrass = new Material(10, 60, brush: 0.8);
        public static readonly Material GreenGrass = new Material(20, 600);   // living: hardly ever
        public static readonly Material Litter = new Material(12, 150, brush: 0.8);       // green grass lying on conifer needles
        public static readonly Material Juniper = new Material(8, 60, brush: 0.8);        // resin and fine needles
        public static readonly Material ConiferCrown = new Material(13, 150);
        public static readonly Material DeadWood = new Material(11, 150);
        public static readonly Material LeafyCrown = new Material(18, 250);   // young broadleaf, low enough to burn whole
        public static readonly Material Trunk = new Material(18, 300, true);  // bark: grown oaks and bare pines
        public static readonly Material Cloth = new Material(10, 200, brush: 1);
        public static readonly Material Timber = new Material(12, 100, true);
        public static readonly Material Reinforced = new Material(15, 150, true);
        public static readonly Material CharredWood = new Material(10, 60, true);  // dry and already scorched: takes sooner than sound timber

        // A parked car: tyres and plastics catch at about 10-20 kW/m2; the dose is assumed (some 12 s in flames, 75 s at 20 kW/m2).
        public static readonly Material Vehicle = new Material(12, 600);

        /// <summary>Seconds at this steady flux before it lights; never, at or below its critical flux.</summary>
        public static double SecondsToLight(Material m, double flux)
        {
            var over = flux - m.Critical;
            if (over <= 0)
            {
                return double.PositiveInfinity;
            }

            var t = m.Dose / over;
            return Math.Max(0.5, m.Thick ? t * t : t);
        }

        /// <summary>What a spell at this flux adds toward lighting, 1 being alight.</summary>
        public static double Progress(Material m, double flux, double seconds)
        {
            var t = SecondsToLight(m, flux);
            return double.IsPositiveInfinity(t) ? 0 : seconds / t;
        }

        /// <summary>
        /// The same for a burning body against it. Fine fuel and cloth light from a brush in passing, faster than the steady-flux figures
        /// give (assumed): a walking zombie is only on one spot for about a second.
        /// </summary>
        public static double BodyProgress(Material m, double flux, double seconds)
        {
            var steady = Progress(m, flux, seconds);
            return m.Brush > 0 ? Math.Max(steady, seconds / m.Brush * flux / Contact) : steady;
        }

        /// <summary>What is left of that progress after a spell with no heat: it cools (assumed, about 20 s).</summary>
        public static double Cooled(double progress, double seconds)
        {
            return progress * Math.Exp(-seconds / 20);
        }

        /// <summary>
        /// The flux a body on fire puts on something this far from it, along the ground to the middle of the block: flames on it, half that
        /// within arm's reach, nothing past it (assumed). A burning body keeps up only 20-60 kW (DeHaan), too little to radiate further.
        /// </summary>
        public static double BodyFlux(double metres)
        {
            return metres <= 0.9 ? Contact : metres <= 1.5 ? Contact / 2 : 0;
        }

        // Peak power, kW.

        /// <summary>A conifer torching: 500 h^2 gives 9 MW for a 4.2 m tree, as measured; no more than 100 MW (assumed, from crown fuel mass).</summary>
        public static double ConiferPeak(double metres)
        {
            return Math.Min(100000, 500 * metres * metres);
        }

        /// <summary>A dead tree (assumed: under half a conifer in full needle).</summary>
        public static double DeadPeak(double metres)
        {
            return Math.Min(120000, 200 * metres * metres);
        }

        /// <summary>A leafy broadleaf (assumed: damper and more open again).</summary>
        public static double BroadleafPeak(double metres)
        {
            return Math.Min(60000, 100 * metres * metres);
        }

        /// <summary>One block of grass, a bush, and one block of a building (all assumed; a hundred blocks of building make tens of MW, past NIST's 15 for a partial structure).</summary>
        public const double GrassPeak = 200, BushPeak = 2500, ClothBlock = 800, TimberBlock = 500, ReinforcedBlock = 600;

        /// <summary>The share of its peak a fire gives at this age: growing as the square of time, full until most of its life is gone, then dying.</summary>
        public static double Curve(double age, double life, double growSeconds)
        {
            if (age <= 0 || age >= life)
            {
                return 0;
            }

            var grow = Math.Min(1, age / growSeconds);
            var die = Math.Min(1, (life - age) / (life * 0.3));
            return grow * grow * die;
        }

        // Burning on after the flames. Long burning follows the game's clock; flaring and catching run in real seconds.

        /// <summary>Real seconds that so many hours of the real world take on the game's clock, with this many minutes to the game day.</summary>
        public static double OnGameClock(double hours, int dayMinutes)
        {
            return hours * 3600 * (dayMinutes <= 0 ? 60 : dayMinutes) / 1440;
        }

        /// <summary>Hours a burnt trunk smoulders: by its size, 4 h for a 20 m tree (assumed; no measured figure found).</summary>
        public static double SmoulderHours(double metres)
        {
            return metres < 8 ? 0 : 4 * Math.Min(2, metres / 20);
        }

        public const double SmoulderPower = 150;

        // Tanks, pumps and fuel tanks failing in a fire. Cozzani, Gubinelli and Salzano 2006 (J. Hazard. Mater. 129), read from later
        // papers that quote them, not the original: seconds to failure from the flux received and the vessel's volume, and the flux
        // below which it is not expected to fail.

        /// <summary>Pressurised vessels (LP gas). Quoted as 40-50 kW/m2.</summary>
        public const double PressurisedThreshold = 40;

        /// <summary>Unpressurised ones (drums, and here fuel pumps and vehicle tanks, which is assumed).</summary>
        public const double AtmosphericThreshold = 15;

        // How much fire against it, in kW, wraps the whole vessel (assumed: a big tank takes a pool of fire under it, a drum or a car far less).
        public const double EngulfsTank = 20000, EngulfsSmall = 2000;

        /// <summary>
        /// The flux on a vessel: what radiates onto it, plus flame contact for the share of it the flames against it can cover. A small fire
        /// touching one end heats a patch, and the contents carry that away.
        /// </summary>
        public static double VesselFlux(double radiant, double touchingKw, bool pressurised)
        {
            var covered = Math.Min(1, touchingKw / (pressurised ? EngulfsTank : EngulfsSmall));
            return Math.Min(MostFlux, radiant + Contact * covered);
        }

        /// <summary>Seconds of the real world at this steady flux before it goes; never, below the threshold.</summary>
        public static double SecondsToFail(double flux, double cubicMetres, bool pressurised)
        {
            if (flux < (pressurised ? PressurisedThreshold : AtmosphericThreshold))
            {
                return double.PositiveInfinity;
            }

            return Math.Exp(pressurised
                ? -0.947 * Math.Log(flux) + 8.835 * Math.Pow(cubicMetres, 0.032)
                : -1.128 * Math.Log(flux) - 2.667e-5 * cubicMetres + 9.877);
        }

        // Harm. Exposure runs in real seconds: the player reacts in real time.

        public const double Harmless = 2.5;

        /// <summary>Flux at which clothes and fur catch (assumed).</summary>
        public const double SetsAlight = 20;

        /// <summary>The share of full health this much flux takes in this time: all of it at the third-degree burn dose.</summary>
        public static double Harm(double flux, double seconds)
        {
            return flux <= Harmless ? 0 : seconds / 60 * Math.Pow(flux, 1.33) / 16.7;
        }

        /// <summary>Degrees Fahrenheit the air feels hotter, for the game's temperature survival (assumed: the game's degrees are not physics). About 15 a kW/m2 at
        /// first, levelling off toward 500: some 430 to 470 against a burning wall (user, 2026-12-25).</summary>
        public static double FeltHeat(double flux)
        {
            return 500 * (1 - Math.Exp(-Math.Max(0, flux) / 33));
        }
    }
}

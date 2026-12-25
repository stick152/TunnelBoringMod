using System;
using System.Linq;

namespace TunnelBoringMod
{
    /// <summary>The game-free rules of a parked vehicle on fire: what counts as one, how hard it burns, how it ends.</summary>
    public static class VehicleFireMath
    {
        public enum End { BurnsOut, TankFlares, Blows }

        private static readonly string[] Vehicles =
        {
            "cntCar0", "cntSedan", "cntFrontCrumpledSedan", "cntMinivan", "cntSUV", "cntPickupTruck", "cntSemiTruck", "cntPoliceCar", "cntBus",
            "cntAmbulance", "cntFireTruck", "cntServiceTruck", "cntBoxTruck", "cntArmyTruck", "cntFarmTruck", "tractor", "excavator", "backhoe", "forklift",
        };

        private static readonly string[] Big = { "cntSemiTruck", "cntBus", "cntFireTruck", "cntServiceTruck", "cntBoxTruck", "cntArmyTruck", "cntFarmTruck", "tractor", "excavator", "backhoe" };

        public static bool IsVehicle(string name)
        {
            return name != null && Vehicles.Any(v => name.StartsWith(v, StringComparison.Ordinal));
        }

        public static bool IsBig(string name)
        {
            return Big.Any(v => name.StartsWith(v, StringComparison.Ordinal));
        }

        /// <summary>Peak power. Single cars measured at 1.5-8 MW, mostly under 5 (Ingason's compilation); the big ones are assumed.</summary>
        public static double PeakKw(string name)
        {
            return IsBig(name) ? 12000 : 4000;
        }

        /// <summary>Hours of the real world it burns (assumed; car burns are reported at about 40-80 minutes to burnout).</summary>
        public static double BurnHours(string name)
        {
            return IsBig(name) ? 1.5 : 0.75;
        }

        /// <summary>How it ends, from a number 0 to 1. A choice for play, not a measured frequency: in life blasts are far rarer.</summary>
        public static End Ending(double roll)
        {
            return roll < 0.55 ? End.BurnsOut : roll < 0.85 ? End.TankFlares : End.Blows;
        }

        /// <summary>The game's block for what is left, or null where it has none and the vehicle stays standing.</summary>
        public static string Wreck(string name)
        {
            if (name.StartsWith("cntCar03", StringComparison.Ordinal))
            {
                var at = name.IndexOf("Damage", StringComparison.Ordinal);
                return at < 0 || at + 6 >= name.Length || name[at + 6] == '2' ? null : name.Substring(0, at + 6) + "2" + name.Substring(at + 7);
            }

            if (!new[] { "cntSedan", "cntFrontCrumpledSedan", "cntSUV", "cntMinivan", "cntPoliceCar" }.Any(v => name.StartsWith(v, StringComparison.Ordinal)))
            {
                return null;
            }

            return name.IndexOf("3Wide", StringComparison.Ordinal) >= 0 ? "burntSedan3Wide01" : "burntSedan01";
        }
    }
}

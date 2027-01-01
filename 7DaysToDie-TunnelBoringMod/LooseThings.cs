using System;
using System.Text.RegularExpressions;

namespace TunnelBoringMod
{
    /// <summary>
    /// What lies loose enough for a grapple to pick up, and what it weighs (kN: about a tenth of its kilograms). The game gives blocks no
    /// weight, so these are estimates by kind of the real things. Game-free.
    /// </summary>
    internal static class LooseThings
    {
        private static readonly (Regex Name, double Weight)[] Kinds =
        {
            (new Regex("Door|Helper|CarParts|Cardboard|Workbench|Forge|Chemistry"), 0),   // not things to lift
            (new Regex("^cntFireTruck"), 150),
            (new Regex("^(cntBus|busCity|cntSemiTruck)"), 110),
            (new Regex("^cnt(Ambulance|ArmyTruck|BoxTruck|ServiceTruck|FarmTruck)"), 45),
            (new Regex("^(abandonedPickupTruck|abandonedSUV|cntPickupTruck|cntSUV|cntMinivan)"), 20),
            (new Regex(@"^(cntSedan|cntCar\d|cntPoliceCar|burntSedan|cntFrontCrumpledSedan)"), 15),
            (new Regex("^crushedCars"), 14),
            (new Regex("^ore[A-Za-z]*Boulder$"), 30),
            (new Regex("^resourceRock"), 25),
            (new Regex("^couch(Ugly)?Large"), 1.5),
            (new Regex("^(couch|sectional)"), 0.8),
            (new Regex("^airConditioner"), 1.5),
            (new Regex("^airConditionVent|^cnt(Dishwasher|Washer|Dryer|Fridge|RetroFridge)"), 0.9),
        };

        /// <summary>The weight of a block of this name, or 0 if it is not a thing a grapple takes.</summary>
        internal static double Weight(string block)
        {
            foreach (var kind in Kinds)
            {
                if (kind.Name.IsMatch(block ?? "")) return kind.Weight;
            }

            return 0;
        }
    }
}

using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The survey station's battery arithmetic, apart from the game's types so it can be tested on its own (Fieldbook.Tests). The battery is the laptop's mod (modFbBattery): charge is kept the
    /// way the game keeps a car battery's, as what has been used (UseTimes, 0 = full), and the capacity follows the mod's quality on the same numbers as the laptop's BatteryMath (the
    /// vanilla car battery: 5000 at tier 1 to 10000 at tier 6; keep the two in step).
    /// </summary>
    public static class StationMath
    {
        public const float CapacityLow = 5000f, CapacityHigh = 10000f;

        /// <summary>Charge one read takes, in the same units as the capacity: 5% of a tier 1 battery (20 reads), 2.5% of a tier 6 (40 reads).</summary>
        public const float ReadCost = 250f;

        public const float SlowSeconds = 60f, FastSeconds = 20f;

        /// <summary>How long a read takes at the station's own quality (its tier): 60 s at tier 1 down to 20 s at tier 6, in even steps. The charge a read costs stays the same.</summary>
        public static float ReadSeconds(int quality)
        {
            var t = Math.Max(0f, Math.Min(1f, (Math.Max(1, quality) - 1) / 5f));
            return SlowSeconds + (FastSeconds - SlowSeconds) * t;
        }

        public static float Capacity(int quality)
        {
            var t = Math.Max(0f, Math.Min(1f, (Math.Max(1, quality) - 1) / 5f));
            return CapacityLow + (CapacityHigh - CapacityLow) * t;
        }

        /// <summary>0 to 1: how full the battery is.</summary>
        public static float Level(float used, float capacity)
        {
            return capacity <= 0f ? 0f : Math.Max(0f, Math.Min(1f, 1f - used / capacity));
        }

        /// <summary>Whether what is left covers a whole read.</summary>
        public static bool CanStart(float used, float capacity)
        {
            return capacity - used >= ReadCost;
        }

        /// <summary>The "used" amount after dt seconds of a read that takes readSeconds and costs ReadCost (never past the capacity).</summary>
        public static float Drain(float used, float capacity, float dt, float readSeconds)
        {
            return readSeconds <= 0f ? capacity : Math.Min(capacity, used + ReadCost * Math.Max(0f, dt) / readSeconds);
        }

        public static bool Flat(float used, float capacity)
        {
            return used >= capacity;
        }

        /// <summary>How many whole reads a battery of this quality gives from full.</summary>
        public static int Reads(int quality)
        {
            return (int)(Capacity(quality) / ReadCost);
        }
    }
}

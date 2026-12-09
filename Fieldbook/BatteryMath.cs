using System;

namespace Fieldbook
{
    /// <summary>
    /// The laptop battery's arithmetic, apart from the game's types so it can be tested on its own (Fieldbook.Tests). Charge is kept the way the game keeps a car battery's:
    /// "used" is what has been used (0 = full), and the capacity and run time follow the quality tier, on the vanilla car battery's numbers (5000 to 10000, 30 to 90 minutes).
    /// </summary>
    internal static class BatteryMath
    {
        public const float CapacityLow = 5000f, CapacityHigh = 10000f; // vanilla carBattery DegradationMax, tier 1 and tier 6
        public const float MinutesLow = 30f, MinutesHigh = 90f;        // vanilla carBattery BatteryDischargeTimeInMinutes, tier 1 and tier 6

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * Math.Max(0f, Math.Min(1f, t));
        }

        private static float Tier(int quality)
        {
            return (Math.Max(1, quality) - 1) / 5f;
        }

        public static float Capacity(int quality)
        {
            return Lerp(CapacityLow, CapacityHigh, Tier(quality));
        }

        /// <summary>Minutes a full battery of this quality runs the laptop.</summary>
        public static float Minutes(int quality)
        {
            return Lerp(MinutesLow, MinutesHigh, Tier(quality));
        }

        /// <summary>0 to 1: how full the battery is.</summary>
        public static float Level(float used, float capacity)
        {
            return capacity <= 0f ? 0f : Math.Max(0f, Math.Min(1f, 1f - used / capacity));
        }

        /// <summary>The "used" amount after the screen has been on for dt seconds (never past the capacity).</summary>
        public static float Drain(float used, float capacity, float minutes, float dt)
        {
            return Math.Min(capacity, used + dt / (minutes * 60f) * capacity);
        }

        /// <summary>
        /// Moves charge out of sources (what each still holds) into a battery that has used <paramref name="need"/>: takes from the first source until it is empty, then the
        /// next. Leaves in <paramref name="remaining"/> what is left in each, and returns how much moved (at most <paramref name="need"/>, at most what the sources held).
        /// </summary>
        public static float Draw(float need, float[] remaining)
        {
            var moved = 0f;
            for (var i = 0; i < remaining.Length && need > 0f; i++)
            {
                var take = Math.Min(need, Math.Max(0f, remaining[i]));
                remaining[i] -= take;
                need -= take;
                moved += take;
            }

            return moved;
        }
    }
}

using System;

namespace Fieldbook
{
    /// <summary>
    /// The laptop's radio link, as plain arithmetic (no game types, so it is unit-tested). Strength runs 0 (no link) to 1 (full). The link falls off
    /// linearly with distance out to the effective range, and the effective range itself shrinks with depth: rock eats the signal, so a tunnel is a
    /// poor place for a radio. Tier 0 is the weak radio built into every laptop; tiers 1 to 6 are the radio module's quality, which raises both the
    /// range and how much rock the signal gets through. Starting numbers; the tuning comes after play-tests.
    /// </summary>
    internal static class SignalMath
    {
        public const int MaxTier = 6;
        public const float BuiltInRange = 1000f; // metres at the surface, tier 0
        public const float BaseRange = 2000f;    // tier 1
        public const float TopRange = 40000f;    // tier 6 (FPV gear reaches past 40 km)
        public const float BuiltInRock = 40f;    // metres of rock over which the range falls to 1/e of itself, tier 0
        public const float BaseRock = 50f;       // tier 1
        public const float TopRock = 152f;       // tier 6
        public const int Bars = 4;

        private static float Between(float low, float high, int tier)
        {
            var t = Math.Min(Math.Max(tier, 1), MaxTier) - 1;
            return low * (float)Math.Pow(high / low, t / (double)(MaxTier - 1)); // geometric, the same factor from tier to tier
        }

        /// <summary>Surface range in metres. Tier 0 is the built-in radio; tiers are clamped to 0 to 6.</summary>
        public static float Range(int tier)
        {
            return tier <= 0 ? BuiltInRange : Between(BaseRange, TopRange, tier);
        }

        /// <summary>Metres of rock over which the range falls to 1/e of itself.</summary>
        public static float RockScale(int tier)
        {
            return tier <= 0 ? BuiltInRock : Between(BaseRock, TopRock, tier);
        }

        /// <summary>Range left after the signal passes through this much rock (metres below the surface; negative or zero = open air).</summary>
        public static float EffectiveRange(int tier, float depth)
        {
            return Range(tier) * (float)Math.Exp(-Math.Max(depth, 0f) / RockScale(tier));
        }

        /// <summary>
        /// Link strength 0..1. Rock is counted at both ends: the laptop's depth and the device's depth add up.
        /// </summary>
        public static float Strength(float distance, float laptopDepth, float deviceDepth, int tier)
        {
            var range = EffectiveRange(tier, Math.Max(laptopDepth, 0f) + Math.Max(deviceDepth, 0f));
            var s = 1f - Math.Max(distance, 0f) / range;
            return s < 0f ? 0f : s > 1f ? 1f : s;
        }

        /// <summary>
        /// Link strength to a device that carries its own radio module: both ends count, so the weaker radio sets the range and the rock it gets through.
        /// deviceTier -1: the device has no radio of its own (the laptop's alone, as before); 0: it needs a module and has none (no link); 1 to 6: its module's tier.
        /// </summary>
        public static float DeviceStrength(float distance, float laptopDepth, float deviceDepth, int laptopTier, int deviceTier)
        {
            if (deviceTier < 0)
            {
                return Strength(distance, laptopDepth, deviceDepth, laptopTier);
            }

            return deviceTier == 0 ? 0f : Strength(distance, laptopDepth, deviceDepth, Math.Min(Math.Max(laptopTier, 0), deviceTier));
        }

        /// <summary>Signal bars 0..4; any link at all shows at least one bar, so 0 bars always means no link.</summary>
        public static int BarCount(float strength)
        {
            return strength <= 0f ? 0 : Math.Max(1, (int)Math.Ceiling(strength * Bars));
        }
    }
}

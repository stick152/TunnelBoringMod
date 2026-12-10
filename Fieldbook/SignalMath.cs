using System;

namespace Fieldbook
{
    /// <summary>
    /// The laptop's radio link, as plain arithmetic (no game types, so it is unit-tested). Strength runs 0 (no link) to 1 (full). The link falls off
    /// linearly with distance out to the effective range, and the effective range itself shrinks with depth: rock eats the signal, so a tunnel is a
    /// poor place for a radio. Starting numbers; the tuning comes after play-tests.
    /// </summary>
    internal static class SignalMath
    {
        public const float BaseRange = 2000f;  // metres at the surface with a tier 1 radio
        public const float TopRange = 40000f;  // metres at the surface with a tier 6 radio (FPV gear reaches past 40 km)
        public const int MaxTier = 6;
        public const float DepthScale = 40f;   // metres of depth over which the range falls to 1/e of itself
        public const int Bars = 4;

        public static float Range(int tier)
        {
            // geometric between the two ends, so each tier reaches the same factor further than the one below (about 1.82)
            var t = Math.Min(Math.Max(tier, 1), MaxTier) - 1;
            return BaseRange * (float)Math.Pow(TopRange / BaseRange, t / (double)(MaxTier - 1));
        }

        /// <summary>Range left after the signal passes through this much rock (metres below the surface; negative or zero = open air).</summary>
        public static float EffectiveRange(int tier, float depth)
        {
            return Range(tier) * (float)Math.Exp(-Math.Max(depth, 0f) / DepthScale);
        }

        /// <summary>
        /// Link strength 0..1. Rock is counted at both ends: the laptop's depth and the device's depth add up.
        /// </summary>
        public static float Strength(float distance, float laptopDepth, float deviceDepth, int tier = 1)
        {
            var range = EffectiveRange(tier, Math.Max(laptopDepth, 0f) + Math.Max(deviceDepth, 0f));
            var s = 1f - Math.Max(distance, 0f) / range;
            return s < 0f ? 0f : s > 1f ? 1f : s;
        }

        /// <summary>Signal bars 0..4; any link at all shows at least one bar, so 0 bars always means no link.</summary>
        public static int BarCount(float strength)
        {
            return strength <= 0f ? 0 : Math.Max(1, (int)Math.Ceiling(strength * Bars));
        }
    }
}

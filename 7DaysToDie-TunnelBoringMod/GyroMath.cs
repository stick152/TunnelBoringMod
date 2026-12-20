using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The arithmetic of the gyrocopter's take-off and landing, with no game types so it is unit-tested. Starting numbers from the first take-off log (about 3 s and 30 m of run to
    /// lift off, climbing 2.4 m/s at 6.8 degrees of pitch at 17.7 m/s) and the vehicle XML (the rotor spins at full rpm from 9 m/s); the landing ones are untried guesses to tune.
    /// </summary>
    /// <summary>Running totals of a power-off glide test: the mean ground speed and sink over the steady part, and the glide ratio (metres on for every metre down).</summary>
    internal sealed class GlideStats
    {
        public float Seconds, SpeedSum, SinkSum;

        public void Reset()
        {
            Seconds = SpeedSum = SinkSum = 0f;
        }

        public void Add(float dt, float groundSpeed, float sink)
        {
            if (dt <= 0f)
            {
                return;
            }

            Seconds += dt;
            SpeedSum += groundSpeed * dt;
            SinkSum += sink * dt;
        }

        public float MeanSpeed { get { return Seconds > 0f ? SpeedSum / Seconds : 0f; } }

        public float MeanSink { get { return Seconds > 0f ? SinkSum / Seconds : 0f; } }

        /// <summary>Distance along over height lost; 0 when it has not sunk.</summary>
        public float Ratio { get { return SinkSum > 0.01f ? SpeedSum / SinkSum : 0f; } }
    }

    internal static class GyroMath
    {
        public const float GlideSlope = 0.12f;   // metres of height per metre of distance on the final approach (about 7 degrees)
        public const float SteepSlope = 0.3f;    // the let-down before the final approach (about 17 degrees, about 2.7 m/s at the slow speed)
        public const float FinalReach = 100f;    // the final approach is the last this many metres
        public const float MaxSink = 3f;         // the fastest the autopilot lets it sink on purpose, metres a second
        public const float StripLength = 70f;    // the clear, flat run wanted for touchdown and roll-out
        public const float MinApproach = 50f;    // the nearest the touchdown point may be: room to settle on the glide path
        public const float MaxSearch = 300f;     // how far ahead a strip is looked for (the loaded ground ends sooner)
        public const float Margin = 4f;          // clearance over trees and buildings on the way in
        public const float RunwayLook = 250f;    // how far ahead a take-off run is checked
        public const float SearchHeight = 15f;   // the height it lets down to while it looks for a strip
        public const float LowFuel = 0.1f;       // a tenth of the tank: start looking for a place to land

        /// <summary>Height of the approach path above the touchdown point, this far (metres along the heading) from it: a gentle final glide, steeper before that; nothing below the ground.</summary>
        public static float GlideHeight(float distance)
        {
            var d = Math.Max(distance, 0f);
            return d <= FinalReach ? d * GlideSlope : FinalReach * GlideSlope + (d - FinalReach) * SteepSlope;
        }

        public const float LoiterSeconds = 120f;  // fuel kept for looking for a place to land (two searches of up to 60 s) at the slow speed
        public const float SlowSpeed = 9f;        // the slow (non-turbo) speed cap, m/s
        public const float LandingMetres = 300f;  // the let-down and landing run itself
        public const float DetourFactor = 1.2f;   // turns, headwinds in the path, waiting for chunks: the flown distance is more than the straight one

        /// <summary>The distance the fuel must also cover after the trip itself: the loiter while it looks for a strip, and the landing.</summary>
        public static float ReserveMetres { get { return LoiterSeconds * SlowSpeed + LandingMetres; } }

        /// <summary>Fuel units to fly this far at the slow speed (with the detour allowance), then loiter and land.</summary>
        public static float FuelNeeded(float metres, float unitsPerMetre)
        {
            return (Math.Max(metres, 0f) * DetourFactor + ReserveMetres) * Math.Max(unitsPerMetre, 0f);
        }

        /// <summary>One step of the smoothed ground level the cruise holds its height over: it eases toward the wanted level (a lag of <paramref name="tau"/> seconds), rising no faster than <paramref name="rise"/> and falling no faster than <paramref name="fall"/> metres a second, so a step in the heights ahead (a tree, a cliff, a chunk loading in) becomes a ramp instead of a jolt in the climb command.</summary>
        public static float EaseLevel(float current, float wanted, float dt, float tau = 1.2f, float rise = 4f, float fall = 1.5f)
        {
            var step = (wanted - current) * (1f - (float)Math.Exp(-Math.Max(dt, 0f) / Math.Max(tau, 0.01f)));
            return current + Math.Max(-fall * dt, Math.Min(rise * dt, step));
        }

        /// <summary>How fast the approach path itself descends at this speed, this far from the touchdown point (metres a second, positive): what a follower must sink at just to hold the path.</summary>
        public static float GlideSink(float distance, float speed)
        {
            if (distance <= 0f)
            {
                return 0f;
            }

            // the sink eases from the steep rate to the shallow one over the EaseReach metres before the knee: the climb rate follows the pitch about 3 s late, so a step at the knee
            // left it still sinking 3.3 m/s at 19 m up and 2 m under the path for the last 70 m (13:10 log). The path's height is unchanged; it just starts flattening early
            var slope = distance <= FinalReach ? GlideSlope : distance >= FinalReach + EaseReach ? SteepSlope : GlideSlope + (SteepSlope - GlideSlope) * (distance - FinalReach) / EaseReach;
            return slope * Math.Max(speed, 0f);
        }

        public const float EaseReach = 35f;      // the sink demand eases from the steep let-down to the final glide over this many metres before the final approach

        /// <summary>The nose angle (degrees) for a wanted climb rate (negative = sink) at the slow speed. Measured in the circuit flight of 2026-12-12 10:11: level it sinks about 1.2 m/s, and each degree of nose is worth about 0.4 m/s (3 degrees: -0.7, -7 degrees: -4.3 m/s). The old law (asin of climb / speed, which has no sink at level) asked for -14 degrees to sink 2.5 m/s and got 4.3. A correction on the measured climb is added.</summary>
        public static float PitchFor(float climbWanted, float climb)
        {
            return (climbWanted + 1.2f) / 0.4f + (climbWanted - climb) * 2f; // 2 degrees per m/s of error (it was 1: in the 12:05 landing it sank at 2.6 m/s with 0.8 wanted and flared too late, 5 m under the glide path)
        }

        /// <summary>The least nose-up (degrees) the landing holds this low. 3 degrees is level flight at the slow speed (see <see cref="PitchFor"/>), so a flat 3 under 4 m held it level and it floated on: the 17:19 log was 2.5-3.4 m up from 37 m before the mark to 28 m past it, touching down long and rolling off the 70 m strip. The floor now fades from 3 degrees at 4 m to nothing at the 1.5 m touchdown height, so the path's own sink takes over.</summary>
        public static float FlareFloor(float height)
        {
            return 3f * Math.Max(0f, Math.Min(1f, (height - 1.5f) / 2.5f));
        }

        /// <summary>The nose-up angle (degrees) at which a point <paramref name="heightAbove"/> metres above the main wheels' ground contact and <paramref name="behind"/> metres behind it reaches the ground, the aircraft turning about that contact: tan = height / distance.</summary>
        public static float StrikeAngle(float heightAbove, float behind)
        {
            return (float)(Math.Atan2(Math.Max(heightAbove, 0f), Math.Max(behind, 0.0001f)) * 180.0 / Math.PI);
        }

        /// <summary>The nearest touchdown point (metres ahead) that this height can reach on the approach path.</summary>
        public static float ReachDistance(float height)
        {
            var top = FinalReach * GlideSlope;
            return height <= top ? Math.Max(height, 0f) / GlideSlope : FinalReach + (height - top) / SteepSlope;
        }

        /// <summary>The fastest it may sink (metres a second, positive) at this height above the ground: the let-down rate while high, easing to a gentle touch-down.</summary>
        public static float SinkLimit(float height)
        {
            return Math.Min(MaxSink, 0.4f + 0.15f * Math.Max(height, 0f));
        }

        /// <summary>The shortest time to let down from this height, sinking at <see cref="SinkLimit"/> all the way (seconds).</summary>
        public static float GroundTime(float height)
        {
            height = Math.Max(height, 0f);
            var kneeHeight = (MaxSink - 0.4f) / 0.15f;            // above this the limit is the flat maximum
            var low = Math.Min(height, kneeHeight);
            var time = (float)Math.Log((0.4f + 0.15f * low) / 0.4f) / 0.15f; // the integral of 1 / (0.4 + 0.15 h) from the ground up
            return time + Math.Max(height - kneeHeight, 0f) / MaxSink;
        }

        /// <summary>Whether it can still get down within the strip left: from this height, at this speed, it needs <see cref="GroundTime"/> times the speed of run, and keeps 10 m in hand.</summary>
        public static bool CanStillLand(float height, float speed, float runLeft)
        {
            return GroundTime(height) * Math.Max(speed, 8f) <= runLeft - 10f;
        }

        /// <summary>How far an engine-out glide reaches from this height at this glide ratio (metres on for every metre down), with a margin kept back.</summary>
        public static float EngineOutRange(float height, float ratio)
        {
            return Math.Max(height, 0f) * Math.Max(ratio, 1f) * 0.8f;
        }

        /// <summary>The penalty of one spot to land on: bigger is worse. Unloaded or water is nearly as bad as it gets; something standing there (tree, building) is bad; a slope is a little; distance is a small tie-break.</summary>
        public static float SitePenalty(int unloaded, int water, int obstacles, float spread, float distance)
        {
            return unloaded * 12f + water * 40f + obstacles * 25f + spread * 4f + distance * 0.03f;
        }

        /// <summary>How high above the take-off point something this far ahead may be and still be cleared: nothing much for the ground run, then a 15 % climb gradient (the flown climb is 4 m/s at best; the first version asked 20 % and flew into a pine, 8 % turned every pine beyond a 100 m strip into "not enough room").</summary>
        public static float TakeoffAllowance(float distance)
        {
            return distance < 30f ? 2f : 2f + 0.15f * (distance - 30f);
        }
    }
}

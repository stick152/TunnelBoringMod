namespace TunnelBoringMod
{
    /// <summary>
    /// A full-size conventional school bus's weight, engine, brakes and steering, from published figures (sources in
    /// Documentation/Vehicle-Models.md). Game-free, so the unit tests can drive it.
    /// </summary>
    public static class BusStability
    {
        public const float Mass = 7500f;              // kg, empty: Blue Bird Vision 15,100-18,400 lb
        public const float CentreUp = 1.25f;          // m over the ground; no school bus figure found, a motorcoach's is 1.22
        public const float Spring = 187500f, Damper = 21900f;   // per wheel: the springs that carried 2,400 kg, times the weight
        public const float WheelMass = 200f;          // kg, each end of an axle: tyre, rim and hub, doubled at the back
        public const float SteerAngle = 40f;          // degrees: 11.9 m turning radius on this model's 7.64 m wheelbase
        public const float SteerRate = 50f;           // degrees a second at a standstill
        public const float Cruise = 20.1f;            // m/s, 45 mph, the most without Shift
        public const float Top = 29.06f;              // m/s, 65 mph governed
        public const float Reverse = 4.5f;            // m/s, worked out from the gear ratios
        public const float Service = 4.5f;            // m/s2 braking; the law asks at least 4.2 from 60 mph
        public const float Power = 145000f;           // W at the wheels, about 240 hp less the drive line's losses
        public const float MostForce = 35000f;        // N at the back wheels in the lowest gear

        private const float G = 9.81f;

        // speed (m/s) and what a driver gets on the level: fitted to timed buses pulling away from stop signs (up to 19.6 m/s)
        private static readonly float[] Speeds = { 0f, 4f, 7f, 9.5f, 12f, 15f, 17f, 19f, 29f };
        private static readonly float[] Pulls = { 1.5f, 1.4f, 0.9f, 0.55f, 0.42f, 0.4f, 0.36f, 0.22f, 0.15f };

        /// <summary>m/s2 on level ground at <paramref name="speed"/> m/s with the pedal down.</summary>
        public static float Acceleration(float speed)
        {
            if (speed <= Speeds[0]) return Pulls[0];
            for (var i = 1; i < Speeds.Length; i++)
            {
                if (speed < Speeds[i]) return Pulls[i - 1] + (Pulls[i] - Pulls[i - 1]) * (speed - Speeds[i - 1]) / (Speeds[i] - Speeds[i - 1]);
            }

            return Pulls[Pulls.Length - 1];
        }

        /// <summary>
        /// The push at the back wheels, N: the level-road acceleration plus the weight's pull along a slope
        /// (<paramref name="climb"/> is the sine of it, uphill positive), within what the gears and the engine can give.
        /// A nose-down pitch takes nothing off: it is read from the body, which also dips into every pothole, and on a
        /// real downhill a bus with the pedal held gains speed faster.
        /// </summary>
        public static float Push(float speed, float climb)
        {
            var wanted = Mass * (Acceleration(speed) + G * (climb > 0f ? climb : 0f));
            var most = Power / (speed > 1f ? speed : 1f);
            if (most > MostForce) most = MostForce;
            return wanted < 0f ? 0f : wanted > most ? most : wanted;
        }

        /// <summary>The drag of rolling and air with the foot off, N (an estimate).</summary>
        public static float Coasting(float speed) => Mass * (0.15f + 0.0003f * speed * speed);
    }
}

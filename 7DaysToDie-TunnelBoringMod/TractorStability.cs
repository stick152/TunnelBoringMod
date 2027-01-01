namespace TunnelBoringMod
{
    /// <summary>
    /// The figures of the farm tractor's weight and pull (game-free, unit-tested). From farm-safety sources: a two-wheel-drive tractor carries
    /// about 30% of its weight in front, its centre of gravity is about 25 cm above the rear axle, and it goes over backwards in about
    /// three quarters of a second to the point of no return.
    /// </summary>
    internal static class TractorStability
    {
        public const float Mass = 2400f;            // kg, as the truck it drives as
        public const float FrontShare = 0.3f;       // of the weight, on the front wheels
        public const float AboveAxle = 0.25f;       // m, centre of gravity over the rear axle
        public const float Grip = 1f, SpinGrip = 0.8f;   // tyre on firm ground, holding and spinning
        public const float RearTorque = 7000f;      // Nm at each back wheel in a low gear: more than the tyres can use
        public const float Governor = 0.8f;         // m/s short of the set speed at which the engine is flat out
        public const float Clutch = 0.8f;           // s to take up the whole torque

        private const float G = 9.81f;

        /// <summary>The pull backward, N, at <paramref name="hitch"/> m above the ground, that just lifts the front wheels.</summary>
        public static float LiftingPull(float hitch, float wheelbase) => Mass * G * FrontShare * wheelbase / hitch;

        /// <summary>The most the back tyres can pull with all the weight on them, N.</summary>
        public static float Traction(float grip) => Mass * G * grip;

        /// <summary>The engine's torque at a back wheel, as a share of the most (0..1): full while held short of the set speed.</summary>
        public static float Load(float setSpeed, float wheelSpeed)
        {
            var share = (setSpeed - wheelSpeed) / Governor;
            return share < 0f ? 0f : share > 1f ? 1f : share;
        }

        /// <summary>
        /// Seconds from level to the point of no return (the weight over the rear tyres' footprint) under a steady level pull at
        /// <paramref name="hitch"/> m, the hitch straight behind the rear axle's footprint; negative if the front never lifts.
        /// <paramref name="pitchInertia"/> is about the centre of gravity, kg m2.
        /// </summary>
        public static float TimeToNoReturn(float pull, float hitch, float wheelbase, float axle, float pitchInertia)
        {
            var ahead = FrontShare * wheelbase;
            var up = axle + AboveAxle;
            var inertia = pitchInertia + Mass * (ahead * ahead + up * up);
            var noReturn = System.Math.Atan2(ahead, up);
            double angle = 0, speed = 0;
            const double dt = 0.002;
            for (var t = 0.0; t < 10.0; t += dt)
            {
                var weight = Mass * G * (ahead * System.Math.Cos(angle) - up * System.Math.Sin(angle));
                var turning = pull * hitch * System.Math.Cos(angle) - weight;
                if (turning <= 0 && angle <= 0) return -1f;
                speed += turning / inertia * dt;
                angle += speed * dt;
                if (angle >= noReturn) return (float)t;
            }

            return -1f;
        }
    }
}

namespace TunnelBoringMod
{
    /// <summary>
    /// One solid axle under a body that is held still, pushed up at its two tyres: how it heaves and tilts on its leaf springs and
    /// shocks. Forces are what is added to those that hold it at rest, so with none it settles back where it was. Game-free.
    /// </summary>
    internal sealed class AxleShake
    {
        internal const float Spring = 15000f, Damper = 2000f;     // the 4x4's own, each side: N/m and N s/m
        internal const float SpringAt = 0.51f, ShockAt = 0.86f;   // from the middle, where the model draws them
        internal const float TyreAt = 1.197f;
        internal const float Mass = 240f;                         // axle and two wheels (45 kg each in the game): our estimate
        internal const float Inertia = 187f;                      // about the middle, from the same figures
        internal const float Travel = 0.3f, Stop = 200000f;       // a tyre's most, each way, and the bump stop past it

        internal float Rise, Tilt;          // of the axle's middle, m up; radians, positive the right end up
        private float rising, tilting;

        internal float Left => Rise - Tilt * TyreAt;
        internal float Right => Rise + Tilt * TyreAt;

        /// <summary><paramref name="left"/> and <paramref name="right"/>: the extra push up under each tyre, N.</summary>
        internal void Step(float dt, float left, float right)
        {
            const float slice = 0.002f;
            for (var t = dt < 0.1f ? dt : 0.1f; t > 0f; t -= slice)
            {
                var h = t < slice ? t : slice;
                var l = left - Past(Left);
                var r = right - Past(Right);
                var lift = (l + r - 2f * Spring * Rise - 2f * Damper * rising) / Mass;
                var twist = ((r - l) * TyreAt - 2f * Spring * SpringAt * SpringAt * Tilt - 2f * Damper * ShockAt * ShockAt * tilting) / Inertia;
                rising += lift * h;
                tilting += twist * h;
                Rise += rising * h;
                Tilt += tilting * h;
            }
        }

        private static float Past(float y) => y > Travel ? Stop * (y - Travel) : y < -Travel ? Stop * (y + Travel) : 0f;
    }
}

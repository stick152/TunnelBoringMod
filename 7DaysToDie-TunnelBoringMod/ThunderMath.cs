using System;

namespace TunnelBoringMod
{
    /// <summary>A close thunderclap, made from noise at full scale, and how long it takes to arrive. No game types here.</summary>
    public static class ThunderMath
    {
        public const int Rate = 44100;
        public const double Seconds = 3.5;

        public static float Delay(float metres)
        {
            return metres / 343f;
        }

        /// <summary>A tearing crack for the first third of a second, then a rumble dying away.</summary>
        public static float[] Crack(int seed)
        {
            var random = new Random(seed);
            var samples = new float[(int)(Rate * Seconds)];
            double low = 0, lower = 0, swell = 1;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = (double)i / Rate;
                var noise = random.NextDouble() * 2 - 1;

                // Several strokes on top of one another, the first at once.
                var crack = 0.0;
                foreach (var (at, size) in new[] { (0.0, 1.0), (0.045, 0.8), (0.11, 0.9), (0.2, 0.5) })
                {
                    if (t >= at)
                    {
                        crack += size * Math.Exp(-(t - at) / 0.06);
                    }
                }

                low += (noise - low) * 0.03;
                lower += (low - lower) * 0.03;
                if (i % (Rate / 12) == 0)
                {
                    swell = 0.5 + random.NextDouble();
                }

                var rumble = lower * 14 * swell * Math.Exp(-t / 0.9) * Math.Min(1, t / 0.02);
                var end = Math.Min(1, (Seconds - t) / 0.3);
                samples[i] = (float)(Math.Tanh(noise * crack * 3 + rumble) * end);
            }

            return samples;
        }
    }
}

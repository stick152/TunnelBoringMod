using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The shaker's timetable, the same for every vehicle on it, so that vehicles side by side do the same thing at the same moment. Things
    /// happen together: the pushes under the wheels, everything on the body (lights, doors, hood and so on, all at once) and the plow each
    /// come round on their own, and an arm's joints move one at a time, so each lever can be told apart. A vehicle does what it has and sits
    /// through the rest. Game-free, so it can be tested.
    /// </summary>
    internal static class ShakeMath
    {
        internal enum Act { Suspension, Lights, Doors, StopSigns, Hood, Tailgate, Windows, Wipers, Plow, Swing, Boom, Stick, Bucket, Extras }

        internal enum Track { Wheels, Body, Plow, Arm }

        internal const double BodyEvery = 14;    // seconds: the body's things all open, shut and start again
        internal const double PlowEvery = 3.5;   // seconds from one pose of the plow to the next
        internal static readonly string[] PlowPoses = { "down", "up", "carry", "v", "left", "right", "straight" };

        internal static Track TrackOf(Act act) =>
            act == Act.Suspension ? Track.Wheels : act == Act.Plow ? Track.Plow : act >= Act.Swing ? Track.Arm : Track.Body;

        internal static double Length(Act act)
        {
            switch (TrackOf(act))
            {
                case Track.Wheels: return 35;
                case Track.Plow: return PlowEvery * PlowPoses.Length;
                case Track.Arm: return 10;
                default: return BodyEvery;
            }
        }

        internal static string Name(Act act)
        {
            switch (act)
            {
                case Act.StopSigns: return "stop signs";
                case Act.Tailgate: return "tailgate and cover";
                case Act.Windows: return "windows and hatches";
                case Act.Swing: return "swing";
                case Act.Boom: return "boom, loader arms, forks up and down";
                case Act.Stick: return "stick, loader bucket";
                case Act.Bucket: return "bucket, mast tilt";
                case Act.Extras: return "claw, tines, stabilisers";
                default: return act.ToString().ToLowerInvariant();
            }
        }

        /// <summary>
        /// Whether this act is going on, this long after starting, and how far into it. Each track goes round its own acts; the body's all
        /// go at once.
        /// </summary>
        internal static bool At(IReadOnlyList<Act> acts, Act act, double time, out double into)
        {
            into = 0;
            var track = TrackOf(act);
            var round = 0.0;
            var before = 0.0;
            var there = false;
            foreach (var one in acts)
            {
                if (TrackOf(one) != track) continue;
                if (one == act)
                {
                    there = true;
                    before = round;
                }

                round += Length(one);
            }

            if (!there) return false;
            if (track == Track.Body)
            {
                into = time % Length(act);
                return true;
            }

            var left = time % round - before;
            if (left < 0 || left >= Length(act)) return false;
            into = left;
            return true;
        }

        /// <summary>A door or the like: open shortly after the act starts, shut again with time left to be seen shutting.</summary>
        internal static bool Open(double into, double length) => into >= 0.5 && into < length - 3;

        /// <summary>On, off, on, off.</summary>
        internal static bool Blink(double into) => (int)(into / 1.5) % 2 == 0;

        /// <summary>The school bus's stop: 0 shut, 1 the amber warning, 2 door open with the stop arm out.</summary>
        internal static int StopAt(double into) => into < 5 ? 1 : into < 11 ? 2 : 0;

        /// <summary>A joint taken from where it was down to its one end, up to its other, and back, over the act.</summary>
        internal static double Sweep(double into, double length, double rest, double low, double high)
        {
            var share = Math.Max(0, Math.Min(1, into / length));
            if (share < 0.25) return Between(rest, low, share / 0.25);
            if (share < 0.75) return Between(low, high, (share - 0.25) / 0.5);
            return Between(high, rest, (share - 0.75) / 0.25);
        }

        /// <summary>Which way the lever for a <see cref="Sweep"/> stands: toward the low end -1, the high end 1.</summary>
        internal static int Lever(double into, double length)
        {
            var share = into / length;
            return share <= 0.02 || share >= 0.98 ? 0 : share >= 0.25 && share < 0.75 ? 1 : -1;
        }

        private static double Between(double a, double b, double share) => a + (b - a) * share * share * (3 - 2 * share);
    }
}

using System;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace TunnelBoringMod
{
    /// <summary>
    /// The backhoe's rear arm as the hydraulics and the ground see it: side on in its own plane, how far behind the vehicle's middle
    /// (Z) and how high (Y), so that it reaches toward positive Z as the excavator's does. The joints' own figures stay
    /// <see cref="RearLinkage"/>'s. Game-free.
    /// </summary>
    internal static class RearArm
    {
        // the model's pins against the real machine's: these make the most at the teeth the Deere 310L's 31.1 kN (crowd) and 48.2 kN (bucket)
        internal const double StickFit = 0.83, BucketFit = 1.148;

        /// <summary>
        /// The model has no boom cylinder, so its leverage cannot be measured: taken as the same all through the boom's travel, the
        /// published stroke over the angle the boom turns, metres a radian.
        /// </summary>
        internal static readonly double BoomLever = 0.821 / ((RearLinkage.BoomLow - RearLinkage.BoomHigh) * Math.PI / 180);

        /// <summary>The point of the teeth, as modelled (forward, up).</summary>
        internal static readonly Point Teeth = new Point(-2.77, 0.66);

        private const double Nudge = 0.2, Slide = 0.004;

        /// <summary>A point of one of the parts, given as modelled (forward, up), where that part now is, before the swing.</summary>
        internal static Point Carried(RearLinkage.Place place, Point modelled)
        {
            var turned = LoaderLinkage.Turn(modelled, place.Pin, place.Turn);
            return new Point(turned.Z + place.At.Z - place.Pin.Z, turned.Y + place.At.Y - place.Pin.Y);
        }

        private static Point Behind(Point p) => new Point(-p.Z, p.Y);

        /// <summary>
        /// The arm for the hydraulics, with <paramref name="rest"/> (a point of the bucket as modelled) for its tip.
        /// </summary>
        internal static bool TryArm(double boom, double stick, double length, Point rest, out Hydraulics.Arm arm)
        {
            arm = default;
            var mid = Math.Max(RearLinkage.BucketShort + Slide, Math.Min(RearLinkage.BucketLong - Slide, length));
            if (!RearLinkage.TryPose(boom, stick, length, out var pose)) return false;
            // raising is the boom's figure going down
            if (!RearLinkage.TryPose(boom, stick - Nudge, mid + Slide, out var on) || !RearLinkage.TryPose(boom, stick + Nudge, mid - Slide, out var back)) return false;
            var degrees = 2 * Nudge * Math.PI / 180;
            var turned = -(on.Bucket.Turn - on.Stick.Turn - (back.Bucket.Turn - back.Stick.Turn)) * Math.PI / 180;
            arm.Lever = new[]
            {
                BoomLever,
                (on.StickLength - back.StickLength) / degrees,
                Math.Abs(turned) < 1e-6 ? 0 : 2 * Slide / turned,
            };
            arm.Pins = new[] { Behind(pose.Boom.At), Behind(pose.Stick.At), Behind(pose.Bucket.At) };
            arm.Tip = Behind(Carried(pose.Bucket, rest));
            return true;
        }
    }
}

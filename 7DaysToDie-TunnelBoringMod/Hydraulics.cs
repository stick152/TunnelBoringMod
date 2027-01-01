using System;
using Point = TunnelBoringMod.LoaderLinkage.Point;
using G = TunnelBoringMod.ExcavatorLinkage;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the excavator's cylinders can do where they are. A cylinder pushes with its relief pressure on the piston (the whole bore
    /// going out, the bore less the rod coming in), and each joint turns with that times how far the cylinder's length changes per
    /// radian, which takes in the bucket's rocker and coupler. Bores and pressures are a Cat 320's; rod sizes are assumed, at about
    /// seven tenths of the bore. Game-free.
    /// </summary>
    internal static class Hydraulics
    {
        internal const int Boom = 0, Stick = 1, Bucket = 2;
        internal static readonly string[] Names = { "boom", "stick", "bucket" };

        internal const double Relief = 35000, Holding = 38000;            // kPa: driving a cylinder, and held against a load
        private static readonly double[] Bore = { 0.120, 0.140, 0.120 }, Rod = { 0.085, 0.100, 0.085 };
        private static readonly int[] Cylinders = { 2, 1, 1 };

        // the boom, stick and bucket's own weights, kN, each taken at the middle of its length; assumed, for a 22 t machine
        private static readonly double[] Own = { 18, 10, 9 };

        /// <summary>The turning the weight beyond a joint puts on it, kN.m: positive raises.</summary>
        private static double Hanging(Arm arm, int joint)
        {
            var turn = 0.0;
            for (var part = joint; part < 3; part++)
            {
                var end = part == Bucket ? arm.Tip : arm.Pins[part + 1];
                turn -= Own[part] * ((arm.Pins[part].Z + end.Z) / 2 - arm.Pins[joint].Z);
            }

            return turn;
        }

        /// <summary>A cylinder's force, kN.</summary>
        internal static double Force(int joint, bool extending, double pressure)
        {
            var area = Math.PI / 4 * (Bore[joint] * Bore[joint] - (extending ? 0 : Rod[joint] * Rod[joint]));
            return area * pressure * Cylinders[joint];
        }

        /// <summary>The joints where they stand: each one's pin, metres its cylinder lengthens per radian raised, and the teeth.</summary>
        internal struct Arm
        {
            public Point[] Pins;
            public double[] Lever;
            public Point Tip;
        }

        private const double Nudge = 0.2, Slide = 0.004;

        internal static bool TryArm(G.Pins g, double boom, double stick, double length, Point restTip, out Arm arm)
        {
            arm = default;
            var mid = Math.Max(G.TiltShort + Slide, Math.Min(G.TiltLong - Slide, length));
            if (!G.TryPose(g, boom, stick, length, out var pose)) return false;
            if (!G.TryPose(g, boom + Nudge, stick + Nudge, mid + Slide, out var on) || !G.TryPose(g, boom - Nudge, stick - Nudge, mid - Slide, out var back)) return false;
            var turned = (on.Bucket.Turn - on.Stick.Turn - (back.Bucket.Turn - back.Stick.Turn)) * Math.PI / 180;
            var degrees = 2 * Nudge * Math.PI / 180;
            arm.Lever = new[]
            {
                (on.BoomCylinder.Length - back.BoomCylinder.Length) / degrees,
                (on.StickCylinder.Length - back.StickCylinder.Length) / degrees,
                Math.Abs(turned) < 1e-6 ? 0 : 2 * Slide / turned,
            };
            arm.Pins = new[] { g.Boom, pose.Boom.Apply(g.Stick), pose.Stick.Apply(g.Bucket) };
            arm.Tip = pose.Bucket.Apply(restTip);
            return true;
        }

        internal struct Push
        {
            public double Has;          // the most at the teeth that way, kN
            public int Limit;           // the joint that gives first
            public double[] Each;       // the most each joint allows
            public double[] About;      // each joint's turning arm about that way: positive raises
        }

        /// <summary>
        /// The most the teeth can put into the ground in the direction <paramref name="way"/> (a unit, forward and up), with the
        /// <paramref name="driven"/> joints at relief and the others holding.
        /// </summary>
        internal static Push At(Arm arm, Point way, bool[] driven)
        {
            var push = new Push { Has = double.MaxValue, Limit = -1, Each = new double[3], About = new double[3] };
            for (var j = 0; j < 3; j++)
            {
                var about = (arm.Tip.Z - arm.Pins[j].Z) * way.Y - (arm.Tip.Y - arm.Pins[j].Y) * way.Z;
                push.About[j] = about;
                push.Each[j] = double.MaxValue;
                if (Math.Abs(about) < 0.05) continue;       // the load goes straight through the pin
                var extending = about * arm.Lever[j] > 0;
                var torque = Math.Abs(arm.Lever[j]) * Force(j, extending, driven[j] ? Relief : Holding);
                // the arm's own weight helps it down and has to be raised going up
                push.Each[j] = Math.Max(0, torque + Math.Sign(about) * Hanging(arm, j)) / Math.Abs(about);
                if (push.Each[j] >= push.Has) continue;
                push.Has = push.Each[j];
                push.Limit = j;
            }

            return push;
        }

        /// <summary>
        /// The most the machine can stand behind that push before it moves itself: pushing down lifts its front (about the back of the
        /// tracks), lifting tips it forward (about their front), and along the ground its grip gives. <paramref name="reach"/> is the
        /// teeth's distance from the middle, <paramref name="edge"/> the tracks' from the middle that way.
        /// </summary>
        internal static double Stands(Point way, double reach, double edge, double grip)
        {
            var most = double.MaxValue;
            if (way.Y < -0.01) most = SoilForce.Weight * edge / (reach + edge) / -way.Y;
            if (way.Y > 0.01 && reach > edge) most = SoilForce.Weight * edge / (reach - edge) / way.Y;
            if (Math.Abs(way.Z) > 0.01) most = Math.Min(most, grip * SoilForce.Weight / Math.Abs(way.Z));
            return most;
        }
    }
}

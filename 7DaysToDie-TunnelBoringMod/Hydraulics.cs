using System;
using Point = TunnelBoringMod.LoaderLinkage.Point;
using G = TunnelBoringMod.ExcavatorLinkage;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the excavator's cylinders can do where they are. A cylinder pushes with its relief pressure on the piston (the whole bore
    /// going out, the bore less the rod coming in), and each joint turns with that times how far the cylinder's length changes per
    /// radian, which takes in the bucket's rocker and coupler. Bores, strokes, pressures, pump flow and weights are the Cat 320's
    /// published ones (technical specifications AEXQ3757-02); rod sizes are not published and are assumed, at about seven tenths of
    /// the bore. Game-free.
    /// </summary>
    internal static class Hydraulics
    {
        internal const int Boom = 0, Stick = 1, Bucket = 2;
        internal static readonly string[] Names = { "boom", "stick", "bucket" };

        internal const double Relief = 35000, Holding = 38000;            // kPa: driving a cylinder, and held against a load
        private static readonly double[] Bore = { 0.120, 0.140, 0.120 }, Rod = { 0.085, 0.100, 0.085 };
        private static readonly int[] Cylinders = { 2, 1, 1 };

        // the model's pins give the stick and bucket cylinders less leverage than the real linkage has: these bring the force at the
        // teeth to the Cat 320's published 107 kN (stick) and 141 kN (bucket), ISO. None is published for the boom
        private static readonly double[] Linkage = { 1, 1.19, 1.15 };

        // the reach boom, R2.9 stick and HD bucket's own weights, kN, each taken at the middle of its length
        private static readonly double[] Own = { 16.8, 10.6, 9.4 };   // published: 1710, 1080 and 960 kg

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

        private static readonly double[] Stroke = { 1.260, 1.504, 1.104 };
        // L/min: the boom and stick take both pumps, the bucket one
        private const double Pumps = 429, Pump = 214.5;
        private static readonly double[] Takes = { Pumps, Pumps, Pump };

        private static double Area(int joint, bool extending) =>
            Math.PI / 4 * (Bore[joint] * Bore[joint] - (extending ? 0 : Rod[joint] * Rod[joint])) * Cylinders[joint];

        /// <summary>Seconds for a cylinder's whole stroke with its lever hard over and nothing else working.</summary>
        internal static double Seconds(int joint, bool extending) => Stroke[joint] * Area(joint, extending) / (Takes[joint] / 60000);

        /// <summary>
        /// How fast the levers move the joints, each -1 to 1 the way its figure grows: the boom and stick in degrees a second, the
        /// bucket cylinder in metres. Each goes through its travel in the time the real cylinder takes, and levers worked together
        /// share the two pumps.
        /// </summary>
        internal static (double boom, double stick, double tilt) Speeds(double boom, double stick, double tilt)
        {
            var asked = Takes[Boom] * Math.Abs(boom) + Takes[Stick] * Math.Abs(stick) + Takes[Bucket] * Math.Abs(tilt);
            var share = asked > Pumps ? Pumps / asked : 1;
            return (boom * share * (G.BoomHigh - G.BoomLow) / Seconds(Boom, boom > 0),
                // the stick reaches out as its cylinder draws in
                stick * share * (G.StickOut - G.StickIn) / Seconds(Stick, stick < 0),
                tilt * share * (G.TiltLong - G.TiltShort) / Seconds(Bucket, tilt > 0));
        }

        /// <summary>A cylinder's force, kN.</summary>
        internal static double Force(int joint, bool extending, double pressure)
        {
            var area = Math.PI / 4 * (Bore[joint] * Bore[joint] - (extending ? 0 : Rod[joint] * Rod[joint]));
            return area * pressure * Cylinders[joint] * Linkage[joint];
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

        /// <summary>
        /// What one joint allows of a force on the machine at the teeth (the ground's push back, kN; forward and up in the arm's
        /// plane): Forward x that + Up x that lies from <see cref="Least"/> to <see cref="Most"/>.
        /// </summary>
        internal struct Joint
        {
            public double Forward, Up, Least, Most;
        }

        /// <summary>The same figures as <see cref="At"/>, joint by joint, for a force in any direction.</summary>
        internal static Joint[] Joints(Arm arm, bool[] driven)
        {
            var joints = new Joint[3];
            for (var j = 0; j < 3; j++)
            {
                var own = Hanging(arm, j);
                double Torque(bool extending) => Math.Abs(arm.Lever[j]) * Force(j, extending, driven[j] ? Relief : Holding);
                joints[j] = new Joint
                {
                    Forward = arm.Tip.Y - arm.Pins[j].Y,
                    Up = -(arm.Tip.Z - arm.Pins[j].Z),
                    // never past nothing: a joint its own weight overcomes still lets the machine stand
                    Most = Math.Max(0, Torque(arm.Lever[j] > 0) + own),
                    Least = -Math.Max(0, Torque(arm.Lever[j] < 0) - own),
                };
            }

            return joints;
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

using System;
using Point = TunnelBoringMod.LoaderLinkage.Point;
using G = TunnelBoringMod.ExcavatorLinkage;

namespace TunnelBoringMod
{
    /// <summary>
    /// What a machine's cylinders can do where they are. A cylinder pushes with its relief pressure on the piston (the whole bore
    /// going out, the bore less the rod coming in), and each joint turns with that times how far the cylinder's length changes per
    /// radian, which takes in the bucket's rocker and coupler. One instance for each machine, from its maker's published figures.
    /// Game-free.
    /// </summary>
    internal sealed class Hydraulics
    {
        internal const int Boom = 0, Stick = 1, Bucket = 2;
        internal static readonly string[] Names = { "boom", "stick", "bucket" };

        internal double Relief, Holding;                 // kPa: driving a cylinder, and held against a load
        internal double[] Bore, Rod, Stroke, Takes;      // by joint; Takes is the L/min a cylinder can take
        internal int[] Cylinders;
        internal double[] Linkage;                       // brings the model's leverage to the real machine's force at the teeth
        internal double[] Own;                           // each part's weight, kN, taken at the middle of its length
        internal double Pumps;                           // L/min in all
        internal double[] Travel;                        // how far each joint's figure goes, end to end
        internal int[] Extends;                          // the way its figure grows as its cylinder lengthens

        internal double Weight, BucketForce, SwingTorque, BucketWide;   // kN, kN, kN.m, m

        /// <summary>
        /// Cat 320 (technical specifications AEXQ3757-02): bores, strokes, pressures, pump flow and weights are published; rod sizes
        /// are not and are assumed, at about seven tenths of the bore.
        /// </summary>
        internal static readonly Hydraulics Excavator = new Hydraulics
        {
            Relief = 35000, Holding = 38000,
            Bore = new[] { 0.120, 0.140, 0.120 }, Rod = new[] { 0.085, 0.100, 0.085 }, Stroke = new[] { 1.260, 1.504, 1.104 },
            Cylinders = new[] { 2, 1, 1 },
            // the model's pins give the stick and bucket cylinders less leverage than the real linkage has: these bring the force at
            // the teeth to the published 107 kN (stick) and 141 kN (bucket), ISO. None is published for the boom
            Linkage = new[] { 1, 1.19, 1.15 },
            Own = new[] { 16.8, 10.6, 9.4 },             // published: 1710, 1080 and 960 kg
            Pumps = 429, Takes = new[] { 429.0, 429.0, 214.5 },   // the boom and stick take both pumps, the bucket one
            Travel = new[] { G.BoomHigh - G.BoomLow, G.StickOut - G.StickIn, G.TiltLong - G.TiltShort },
            Extends = new[] { 1, -1, 1 },                // the stick reaches out as its cylinder draws in
            Weight = SoilForce.Weight, BucketForce = SoilForce.BucketForce, SwingTorque = SoilForce.SwingTorque, BucketWide = SoilForce.BucketWide,
        };

        /// <summary>
        /// John Deere 310L (Deere's specification sheet, standard dipperstick): bores, rods, strokes, the one 106 L/min pump, 24 993 kPa
        /// relief, 48.2 kN bucket and 31.1 kN crowd force and 6545 kg are published. The parts' own weights are assumed, and no separate
        /// holding pressure is given. Swing torque is worked out from the two swing cylinders (80 mm bore, 45 rod, 310 stroke) over
        /// their 180 degrees: 211 kN x 0.31 m / pi.
        /// </summary>
        internal static readonly Hydraulics Backhoe = new Hydraulics
        {
            Relief = 24993, Holding = 24993,
            Bore = new[] { 0.110, 0.110, 0.080 }, Rod = new[] { 0.056, 0.063, 0.050 }, Stroke = new[] { 0.821, 0.553, 0.892 },
            Cylinders = new[] { 1, 1, 1 },
            Linkage = new[] { 1, RearArm.StickFit, RearArm.BucketFit },
            Own = new[] { 2.5, 1.5, 1.3 },
            Pumps = 106, Takes = new[] { 106.0, 106.0, 106.0 },
            Travel = new[] { RearLinkage.BoomLow - RearLinkage.BoomHigh, RearLinkage.StickIn - RearLinkage.StickOut, RearLinkage.BucketLong - RearLinkage.BucketShort },
            Extends = new[] { -1, 1, 1 },                // the boom's figure grows lowering, which draws its cylinder in
            Weight = 64.2, BucketForce = 48.2, SwingTorque = 20.9, BucketWide = 0.7,
        };

        /// <summary>The Deere 310L's front loader: only what its bucket cuts with. The width is the model's bucket's.</summary>
        internal static readonly Hydraulics Loader = new Hydraulics { Weight = 64.2, BucketForce = LoaderLinkage.Breakout, BucketWide = 2.2 };

        /// <summary>The turning the weight beyond a joint puts on it, kN.m: positive raises.</summary>
        private double Hanging(Arm arm, int joint)
        {
            var turn = 0.0;
            for (var part = joint; part < 3; part++)
            {
                var end = part == Bucket ? arm.Tip : arm.Pins[part + 1];
                turn -= Own[part] * ((arm.Pins[part].Z + end.Z) / 2 - arm.Pins[joint].Z);
            }

            return turn;
        }

        private double Area(int joint, bool extending) =>
            Math.PI / 4 * (Bore[joint] * Bore[joint] - (extending ? 0 : Rod[joint] * Rod[joint])) * Cylinders[joint];

        /// <summary>Seconds for a cylinder's whole stroke with its lever hard over and nothing else working.</summary>
        internal double Seconds(int joint, bool extending) => Stroke[joint] * Area(joint, extending) / (Takes[joint] / 60000);

        /// <summary>
        /// How fast the levers move the joints, each -1 to 1 the way its figure grows, in that figure's units a second. Each goes
        /// through its travel in the time the real cylinder takes, and levers worked together share the pumps.
        /// </summary>
        internal (double boom, double stick, double tilt) Speeds(double boom, double stick, double tilt)
        {
            var asked = Takes[Boom] * Math.Abs(boom) + Takes[Stick] * Math.Abs(stick) + Takes[Bucket] * Math.Abs(tilt);
            var share = asked > Pumps ? Pumps / asked : 1;
            double Rate(int joint, double lever) => lever * share * Travel[joint] / Seconds(joint, lever * Extends[joint] > 0);
            return (Rate(Boom, boom), Rate(Stick, stick), Rate(Bucket, tilt));
        }

        /// <summary>A cylinder's force, kN.</summary>
        internal double Force(int joint, bool extending, double pressure) => Area(joint, extending) * pressure * Linkage[joint];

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
        internal Joint[] Joints(Arm arm, bool[] driven)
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
        internal Push At(Arm arm, Point way, bool[] driven)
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
        internal double Stands(Point way, double reach, double edge, double grip)
        {
            var most = double.MaxValue;
            if (way.Y < -0.01) most = Weight * edge / (reach + edge) / -way.Y;
            if (way.Y > 0.01 && reach > edge) most = Weight * edge / (reach - edge) / way.Y;
            if (Math.Abs(way.Z) > 0.01) most = Math.Min(most, grip * Weight / Math.Abs(way.Z));
            return most;
        }
    }
}

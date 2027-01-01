using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The backhoe's front loader as its model builds it, side on (forward, up), in metres: two arms on a pivot, lifted by their own cylinders,
    /// and a four-bar linkage (rocker and coupler) through which the bucket cylinders tip the bucket. Game-free.
    /// </summary>
    internal static class LoaderLinkage
    {
        internal struct Point
        {
            public double Z, Y;
            public Point(double z, double y) { Z = z; Y = y; }
            public override string ToString() => $"({Z:0.000}, {Y:0.000})";
        }

        // the pins, measured from the model's pieces at rest
        internal static readonly Point ArmPivot = new Point(0.37, 1.455);
        internal static readonly Point BucketPin = new Point(2.575, 0.42);
        internal static readonly Point LiftBase = new Point(0.36, 0.92);     // on the chassis
        internal static readonly Point LiftRod = new Point(1.50, 0.915);     // on the arm
        internal static readonly Point TiltBase = new Point(1.03, 1.64);     // on the tower
        internal static readonly Point TiltRod = new Point(2.108, 1.20);     // where rocker and coupler meet
        internal static readonly Point RockerPin = new Point(2.275, 0.61);   // on the arm
        internal static readonly Point CouplerPin = new Point(2.585, 0.80);  // on the bucket

        internal const double LiftLow = -15, LiftHigh = 45;           // degrees of the arms from the modelled pose
        internal const double TiltShort = 0.90, TiltLong = 1.52;     // the bucket cylinder, pin to pin
        internal const double CurlMost = 55, DumpMost = -50;         // degrees of the bucket, curled back positive
        // degrees and metres a second at full lever: the Deere 310L's cylinders (two 80 mm arms, one 90 mm bucket) on its 106 L/min
        // pump take 4.5 s to lift and 2.7 s to curl, through the model's travel
        internal const double LiftSpeed = (LiftHigh - LiftLow) / 4.5, TiltSpeed = (TiltLong - TiltShort) / 2.7;

        internal const double Breakout = 41.6;   // kN at the bucket: the Deere 310L's loader, published

        /// <summary>
        /// The most the front bucket's lip can put into the ground, kN: the loader's breakout curling or lifting, the tyres' grip
        /// driving it in, and about half the machine's weight pressing it down.
        /// </summary>
        internal static double Has(bool breaking, bool lowering, bool driving, double tyre, double weight) =>
            Math.Max(breaking ? Breakout : 0, Math.Max(driving ? tyre * weight : 0, lowering ? 0.5 * weight : 0));

        /// <summary>
        /// How low the front bucket may cut: to the level the back wheels stand on, and a bite below it only with the lip tipped
        /// down. Else a machine rolling into its own cut would take its bucket, and the cut, ever deeper.
        /// </summary>
        internal static double CutFloor(double grade, double bucketTurn) => bucketTurn < -5 ? grade - 0.2 : grade;

        internal static double TiltRest => Distance(TiltBase, TiltRod);

        /// <summary>Where everything is: angles in degrees from the modelled pose, anticlockwise with forward to the right (the arms rising).</summary>
        internal struct Pose
        {
            public double Arm, Bucket, Rocker, Coupler, Lifter, Tilter, LiftLength, TiltLength;
            public Point Bucketed, Rocked, Joint;   // the bucket pin, the rocker pin and the rod's end
        }

        internal static bool TryPose(double lift, double tilt, out Pose pose)
        {
            pose = default;
            var bucket = Turn(BucketPin, ArmPivot, lift);
            var rocker = Turn(RockerPin, ArmPivot, lift);
            var rod = Turn(LiftRod, ArmPivot, lift);
            if (!Meet(rocker, Distance(RockerPin, TiltRod), TiltBase, tilt, Side(RockerPin, TiltBase, TiltRod), out var joint)) return false;
            if (!Meet(joint, Distance(TiltRod, CouplerPin), bucket, Distance(BucketPin, CouplerPin), Side(TiltRod, BucketPin, CouplerPin), out var ear)) return false;

            pose.Arm = lift;
            pose.Bucket = Change(BucketPin, CouplerPin, bucket, ear);
            pose.Rocker = Change(RockerPin, TiltRod, rocker, joint);
            pose.Coupler = Change(TiltRod, CouplerPin, joint, ear);
            pose.Lifter = Change(LiftBase, LiftRod, LiftBase, rod);
            pose.Tilter = Change(TiltBase, TiltRod, TiltBase, joint);
            pose.LiftLength = Distance(LiftBase, rod);
            pose.TiltLength = tilt;
            pose.Bucketed = bucket;
            pose.Rocked = rocker;
            pose.Joint = joint;
            return pose.Bucket <= CurlMost && pose.Bucket >= DumpMost;
        }

        /// <summary>
        /// Moves the loader, staying within what the cylinders and linkage allow. Lifting with the bucket cylinder held tips the bucket by the
        /// linkage; where that would run into a stop, the cylinder gives way toward its modelled length.
        /// </summary>
        internal static void Move(ref double lift, ref double tilt, double liftBy, double tiltBy)
        {
            if (tiltBy != 0)
            {
                var to = Math.Max(TiltShort, Math.Min(TiltLong, tilt + tiltBy));
                if (TryPose(lift, to, out _)) tilt = to;
            }

            if (liftBy == 0) return;
            var up = Math.Max(LiftLow, Math.Min(LiftHigh, lift + liftBy));
            var held = tilt;
            while (!TryPose(up, held, out _))
            {
                if (Math.Abs(held - TiltRest) < 0.005) return;
                held += held < TiltRest ? 0.005 : -0.005;
            }

            lift = up;
            tilt = held;
        }

        /// <summary>
        /// A point of a cylinder, <paramref name="along"/> it from its base pin, when its pins go from <paramref name="modelled"/> apart to
        /// <paramref name="length"/>: the rod's end goes with its pin, and the barrel only shortens when the rod has nowhere left to go.
        /// </summary>
        internal static double Slide(double along, double modelled, double length)
        {
            if (along >= modelled - 0.05) return along + length - modelled;
            return along * Math.Min(1, (length - 0.07) / (modelled - 0.07));
        }

        internal enum Part { None, Arm, Bucket, LiftCylinder, TiltCylinder, Rocker, Coupler }

        /// <summary>Which part of the loader a separate piece of the model belongs to, by its bounds (right, up, forward).</summary>
        internal static Part Of(float xlo, float ylo, float zlo, float xhi, float yhi, float zhi)
        {
            // the machine is the same both sides: how near to and far from the middle the piece reaches
            var near = xlo <= 0f && xhi >= 0f ? 0f : Math.Min(Math.Abs(xlo), Math.Abs(xhi));
            var far = Math.Max(Math.Abs(xlo), Math.Abs(xhi));
            bool In(float n, float f, float y0, float y1, float z0, float z1) => near >= n && far <= f && ylo >= y0 && yhi <= y1 && zlo >= z0 && zhi <= z1;

            if (zlo >= 2.57f || In(0.41f, 0.59f, 0.3f, 0.88f, 2.47f, 2.65f)) return Part.Bucket;          // shell, sides, teeth; the pin ears
            if (In(0.43f, 0.57f, 1.17f, 1.69f, 0.98f, 2.12f)) return Part.TiltCylinder;
            if (In(0.43f, 0.56f, 0.85f, 0.98f, 0.32f, 1.52f)) return Part.LiftCylinder;
            if (In(0.44f, 0.56f, 0.75f, 1.25f, 2.06f, 2.62f)) return Part.Coupler;                        // and the pin at the rod's end
            if (In(0.42f, 0.59f, 0.58f, 1.23f, 2.06f, 2.32f)) return Part.Rocker;
            if (In(0.44f, 0.57f, 0.35f, 1.54f, 0.30f, 2.64f) && zlo <= 0.40f && zhi >= 2.50f) return Part.Arm;
            if (In(0f, 0.47f, 0.64f, 0.98f, 1.82f, 2.21f)) return Part.Arm;                               // the cross tube
            if (In(0.42f, 0.58f, 0.86f, 1.12f, 1.45f, 1.77f)) return Part.Arm;                            // the lift cylinders' brackets
            if (In(0.54f, 0.62f, 0.65f, 1.31f, 1.33f, 2.17f)) return Part.Arm;                            // small fittings on the arms
            return Part.None;
        }

        internal static double Distance(Point a, Point b) => Math.Sqrt((a.Z - b.Z) * (a.Z - b.Z) + (a.Y - b.Y) * (a.Y - b.Y));

        internal static Point Turn(Point p, Point about, double degrees)
        {
            var a = degrees * Math.PI / 180;
            double z = p.Z - about.Z, y = p.Y - about.Y;
            return new Point(about.Z + z * Math.Cos(a) - y * Math.Sin(a), about.Y + z * Math.Sin(a) + y * Math.Cos(a));
        }

        internal static bool Side(Point a, Point b, Point p) => (b.Z - a.Z) * (p.Y - a.Y) - (b.Y - a.Y) * (p.Z - a.Z) > 0;

        /// <summary>How far the line from a to b has turned since it ran from a0 to b0.</summary>
        internal static double Change(Point a0, Point b0, Point a, Point b)
        {
            var d = (Math.Atan2(b.Y - a.Y, b.Z - a.Z) - Math.Atan2(b0.Y - a0.Y, b0.Z - a0.Z)) * 180 / Math.PI;
            return d - 360 * Math.Floor((d + 180) / 360);
        }

        /// <summary>Where two links meet, on the same side of the line between their other ends as they were modelled.</summary>
        internal static bool Meet(Point a, double fromA, Point b, double fromB, bool side, out Point p)
        {
            p = default;
            var apart = Distance(a, b);
            if (apart > fromA + fromB || apart < Math.Abs(fromA - fromB) || apart == 0) return false;
            var x = (fromA * fromA - fromB * fromB + apart * apart) / (2 * apart);
            var h = Math.Sqrt(Math.Max(0, fromA * fromA - x * x));
            double uz = (b.Z - a.Z) / apart, uy = (b.Y - a.Y) / apart;
            foreach (var s in new[] { 1, -1 })
            {
                p = new Point(a.Z + x * uz - s * h * uy, a.Y + x * uy + s * h * uz);
                if (Side(a, b, p) == side) return true;
            }

            return false;
        }
    }
}

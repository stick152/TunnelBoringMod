using System;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace TunnelBoringMod
{
    /// <summary>
    /// The backhoe's rear arm as its model builds it, side on (forward, up), in metres; the arm hangs behind, so forward is negative here.
    /// The boom pivots on the swing post, the stick on the boom (with its cylinder), and the bucket is tipped by a cylinder on the stick
    /// through a rocker and coupler. Game-free.
    /// </summary>
    internal static class RearLinkage
    {
        // the pins, measured from the model's pieces, standing on its tyres
        internal static readonly Point BoomPivot = new Point(-2.22, 1.13);        // on the swing post
        internal static readonly Point StickPivot = new Point(-2.498, 2.996);     // at the boom's top
        internal static readonly Point StickBase = new Point(-1.905, 1.815);      // the stick cylinder, on the boom
        internal static readonly Point StickRod = new Point(-2.43, 3.38);         // and on the stick's heel
        internal static readonly Point BucketBase = new Point(-2.742, 2.842);     // the bucket cylinder, on the stick
        internal static readonly Point Joint = new Point(-3.28, 1.78);            // its rod, the rocker and the coupler
        internal static readonly Point RockerPin = new Point(-2.965, 1.705);      // on the stick
        internal static readonly Point BucketPin = new Point(-3.03, 1.52);        // at the stick's foot
        internal static readonly Point CouplerPin = new Point(-3.295, 1.43);      // on the bucket

        /// <summary>Where the swing post's upright pin stands, forward of the vehicle's origin.</summary>
        internal const double PostAt = -1.963;

        internal const double SwingMost = 75;                          // degrees either way
        internal const double BoomHigh = -5, BoomLow = 70;             // degrees from the modelled pose, lowering positive
        internal const double StickOut = -105, StickIn = 15;           // degrees at the boom's top, reaching out negative; at -105 the rod is all the way in
        internal const double BucketShort = 0.89, BucketLong = 1.40;   // the bucket cylinder, pin to pin; longer curls
        internal const double StickBarrel = 0.96, BucketBarrel = 0.97;  // where each barrel ends, from its base pin

        // The stabilisers stand stowed at the rear corners, set at 45 degrees: a leg pivoting at its foot in a fixed channel, and at its top
        // the foot pad. They swing out and down. "Out" is along that diagonal, "across" square to it.
        internal const double LegPivotOut = 1.71, LegPivotUp = 0.77, LegAcross = -0.575;
        internal const double LegLength = 0.93;                        // from the pivot to the pad's pin
        internal const double PadSole = 0.115;                         // from the pad's pin to the face that meets the ground

        /// <summary>Degrees the leg swings from stowed to put the pad on flat ground (height 0).</summary>
        internal static readonly double LegDown = Math.Acos((PadSole - LegPivotUp) / LegLength) * 180 / Math.PI;

        /// <summary>The furthest a leg goes: past flat ground, to lift the back of the machine.</summary>
        internal static readonly double LegMost = LegDown + 15;

        /// <summary>A point (right, up, forward) of the stabiliser on the side <paramref name="side"/> (1 right, -1 left).</summary>
        internal static void LegPoint(int side, double up, out double x, out double y, out double z)
        {
            var r = Math.Sqrt(0.5);
            x = side * (LegPivotOut + LegAcross) * r;
            y = up;
            z = (LegAcross - LegPivotOut) * r;
        }

        /// <summary>How far the pad has turned from upright (to flat, sole down, at 90) with the leg swung <paramref name="leg"/> degrees.</summary>
        internal static double PadTurn(double leg) => Math.Min(90, 90 * leg / LegDown);
        // the arm's speeds are Hydraulics.Backhoe.Speeds. A swing of 180 degrees takes 3 to 5 s (a Deere 310's test times); the
        // stabilisers' are the 310L's cylinders (80 mm bore, 50 rod, 500 stroke) on its 106 L/min pump, each alone
        internal const double SwingSpeed = 45, LegDownSeconds = 1.42, LegUpSeconds = 0.87;

        internal static double BucketRest => LoaderLinkage.Distance(BucketBase, Joint);

        /// <summary>A part's reference pin (modelled place, where it is now) and how far it has turned, anticlockwise with forward to the right.</summary>
        internal struct Place
        {
            public Point Pin, At;
            public double Turn;
        }

        internal struct Pose
        {
            public Place Boom, StickCylinder, Stick, BucketCylinder, Rocker, Coupler, Bucket;
            public double StickLength, BucketLength;
        }

        /// <summary><paramref name="boom"/> and <paramref name="stick"/> in degrees from the model, <paramref name="length"/> of the bucket cylinder.</summary>
        internal static bool TryPose(double boom, double stick, double length, out Pose pose)
        {
            pose = default;
            // the bucket's linkage rides on the stick: work it out there, as modelled
            var d = LoaderLinkage.Distance;
            if (!LoaderLinkage.Meet(RockerPin, d(RockerPin, Joint), BucketBase, length, LoaderLinkage.Side(RockerPin, BucketBase, Joint), out var joint)) return false;
            if (!LoaderLinkage.Meet(joint, d(Joint, CouplerPin), BucketPin, d(BucketPin, CouplerPin), LoaderLinkage.Side(Joint, BucketPin, CouplerPin), out var ear)) return false;

            Point OnBoom(Point p) => LoaderLinkage.Turn(p, BoomPivot, boom);
            Point OnStick(Point p) => OnBoom(LoaderLinkage.Turn(p, StickPivot, stick));
            var rod = LoaderLinkage.Turn(StickRod, StickPivot, stick);
            var all = boom + stick;

            pose.Boom = new Place { Pin = BoomPivot, At = BoomPivot, Turn = boom };
            pose.StickCylinder = new Place { Pin = StickBase, At = OnBoom(StickBase), Turn = boom + LoaderLinkage.Change(StickBase, StickRod, StickBase, rod) };
            pose.Stick = new Place { Pin = StickPivot, At = OnBoom(StickPivot), Turn = all };
            pose.BucketCylinder = new Place { Pin = BucketBase, At = OnStick(BucketBase), Turn = all + LoaderLinkage.Change(BucketBase, Joint, BucketBase, joint) };
            pose.Rocker = new Place { Pin = RockerPin, At = OnStick(RockerPin), Turn = all + LoaderLinkage.Change(RockerPin, Joint, RockerPin, joint) };
            pose.Coupler = new Place { Pin = Joint, At = OnStick(joint), Turn = all + LoaderLinkage.Change(Joint, CouplerPin, joint, ear) };
            pose.Bucket = new Place { Pin = BucketPin, At = OnStick(BucketPin), Turn = all + LoaderLinkage.Change(BucketPin, CouplerPin, BucketPin, ear) };
            pose.StickLength = d(StickBase, rod);
            pose.BucketLength = length;
            return true;
        }

        /// <summary>
        /// A point of one of these cylinders, <paramref name="along"/> it from its base pin: the rod's far end goes with its pin, sliding
        /// out of (and into) the barrel. The barrel keeps its length, shortening only when the rod's end would end up inside it.
        /// </summary>
        internal static double Slide(double along, double modelled, double length, double barrel, double tail = 0.08)
        {
            return along >= modelled - tail ? along + length - modelled : along * Math.Min(1, (length - 0.08) / barrel);
        }

        internal enum Part { None, Post, Boom, StickCylinder, Stick, BucketCylinder, Rocker, Coupler, Bucket, LeftLeg, RightLeg, LeftPad, RightPad }

        /// <summary>Which part of the rear end a separate piece of the model belongs to, by its bounds (right, up, forward) as it stands.</summary>
        internal static Part Of(float xlo, float ylo, float zlo, float xhi, float yhi, float zhi)
        {
            if (zhi > -1.38f) return Part.None;
            var near = xlo <= 0f && xhi >= 0f ? 0f : Math.Min(Math.Abs(xlo), Math.Abs(xhi));
            var far = Math.Max(Math.Abs(xlo), Math.Abs(xhi));
            var tall = yhi - ylo;
            bool In(float f, float y0, float y1, float z0, float z1) => far <= f && ylo >= y0 && yhi <= y1 && zlo >= z0 && zhi <= z1;

            // the stabilisers' legs and pads; the channels the legs stand in (lower, reaching further in) stay
            if (near >= 0.66f && far <= 0.93f && ylo < 0.75f && yhi > 1.9f && yhi <= 1.96f && zlo >= -1.77f) return xlo < 0f ? Part.LeftLeg : Part.RightLeg;
            if (near >= 0.68f && far <= 1.06f && ylo >= 1.4f && yhi <= 1.96f && zlo >= -1.86f && zhi <= -1.47f) return xlo < 0f ? Part.LeftPad : Part.RightPad;
            if (In(0.36f, 0.6f, 1.62f, -3.47f, -2.7f)) return Part.Bucket;                                    // shell, teeth, the pin ears
            if (near >= 0.1f && In(0.16f, 1.6f, 1.9f, -3.36f, -2.9f)) return Part.Rocker;
            if (In(0.1f, 1.37f, 1.87f, -3.36f, -3.2f)) return Part.Coupler;                                   // and the pin at the rod's end
            if (tall > 0.5f && In(0.08f, 1.8f, 3.0f, -3.3f, -2.7f)) return Part.BucketCylinder;              // and its pipe
            if (tall > 1.5f && In(0.16f, 1.45f, 3.5f, -3.13f, -2.35f)) return Part.Stick;
            if (In(0.06f, 3.3f, 3.45f, -2.49f, -2.37f) || In(0.12f, 3.05f, 3.42f, -2.82f, -2.6f) || In(0.06f, 2.77f, 2.89f, -2.8f, -2.7f)) return Part.Stick;   // its pins and cap
            if (tall > 0.5f && In(0.07f, 1.65f, 3.37f, -2.47f, -1.87f)) return Part.StickCylinder;           // and its pipe
            if (tall > 1.8f && In(0.17f, 0.9f, 3.1f, -2.61f, -1.87f)) return Part.Boom;
            if (near >= 0.13f && In(0.17f, 2.78f, 3.2f, -2.6f, -2.4f)) return Part.Boom;                     // the stick pivot's plates
            if (In(0.05f, 1.77f, 1.87f, -1.95f, -1.86f)) return Part.Boom;                                    // the stick cylinder's foot
            if (In(0.18f, 0.93f, 1.62f, -2.36f, -1.85f)) return Part.Post;
            return Part.None;
        }
    }
}

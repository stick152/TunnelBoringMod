using System;
using System.Collections.Generic;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace TunnelBoringMod
{
    /// <summary>
    /// The two excavator models (bucket and claw), side on: forward (Z) and height (Y) in metres as the model is built (on the vehicle it
    /// stands <see cref="Up"/> higher). The boom pivots on the house, the stick on the boom, and the bucket (or the claw's head) is tipped by
    /// a cylinder on the stick through a rocker and coupler. The claw's head also turns, and carries two jaws. Game-free.
    /// </summary>
    internal static class ExcavatorLinkage
    {
        internal const double Up = 0.5;              // how far the model is raised on the vehicle
        internal const double SlewAt = 0.055;        // the slew ring's axis, forward of the vehicle's origin
        internal const double SpinAt = 8.48;         // the claw's rotator axis, forward

        internal const double BoomLow = -65, BoomHigh = 25;          // degrees from the modelled pose, raising positive
        internal const double StickIn = -45, StickOut = 55;          // degrees at the boom's top, reaching out positive
        internal const double TiltShort = 1.80, TiltLong = 2.75;     // the bucket cylinder, pin to pin; longer curls
        internal const double JawOpen = 20, JawShut = -22;           // degrees each jaw swings from the modelled pose
        internal const double SpinSpeed = 45, JawSpeed = 25;
        // published for the Cat 320: 11.25 rpm, 5.7 km/h and a 2380 mm track gauge. The cylinders' speeds are Hydraulics.Speeds
        internal const double SwingSpeed = 11.25 * 6, TravelSpeed = 5.7 / 3.6, Gauge = 2.38;

        /// <summary>One machine's pins.</summary>
        internal sealed class Pins
        {
            public bool Claw;
            public Point Boom, BoomBase, BoomRod, Stick, StickBase, StickRod, TiltBase, Joint, Rocker, Bucket, Coupler;
            // the claw's jaws: the one further out and the one nearer, each with its cylinder from the head
            public Point OuterJaw = new Point(8.665, 4.145), InnerJaw = new Point(8.34, 4.145);
            public Point OuterBase = new Point(8.58, 4.31), OuterRod = new Point(9.18, 3.815);
            public Point InnerBase = new Point(8.40, 4.31), InnerRod = new Point(7.715, 3.755);
        }

        // measured from the models' pieces at rest
        internal static readonly Pins Digger = new Pins
        {
            Boom = new Point(1.50, 2.43), BoomBase = new Point(2.30, 1.70), BoomRod = new Point(3.865, 5.325),
            Stick = new Point(6.85, 6.65), StickBase = new Point(4.00, 6.10), StickRod = new Point(6.795, 7.405),
            TiltBase = new Point(7.45, 6.55), Joint = new Point(8.20, 4.55), Rocker = new Point(7.65, 4.17),
            Bucket = new Point(7.78, 3.83), Coupler = new Point(8.25, 3.87),
        };

        // the same boom about 5 degrees higher, a longer stick and a grapple's head
        internal static readonly Pins Claw = new Pins
        {
            Claw = true,
            Boom = new Point(1.50, 2.43), BoomBase = new Point(2.30, 1.70), BoomRod = new Point(3.60, 5.52),
            Stick = new Point(6.45, 7.10), StickBase = new Point(3.67, 6.31), StickRod = new Point(6.115, 7.715),
            TiltBase = new Point(6.98, 7.02), Joint = new Point(8.355, 5.425), Rocker = new Point(8.02, 4.92),
            Bucket = new Point(8.17, 4.67), Coupler = new Point(8.87, 4.845),
        };

        // the bucket or claw bearing on the ground; forces per kilogram of the machine
        internal const double BearStiff = 30, BearDamp = 4.4, BearMost = 12;        // up: per metre sunk, per metre a second, the most
        internal const double GripStiff = 30, GripDamp = 5, GripFriction = 1.2, GripLeast = 2.5, GripSlip = 0.6;   // along the ground
        internal const double StallDepth = 0.45;                                  // the arm can push no further into the ground than this

        /// <summary>The push up, newtons, on a <paramref name="mass"/> whose arm is <paramref name="depth"/> metres into the ground.</summary>
        internal static double BearUp(double mass, double depth, double rising) =>
            depth <= 0 ? 0 : mass * Math.Max(0, Math.Min(BearMost, BearStiff * depth - BearDamp * rising));

        /// <summary>
        /// The most the planted arm holds or pulls along the ground, newtons, with <paramref name="up"/> bearing on it: more the harder
        /// it is pressed.
        /// </summary>
        internal static double GripMost(double mass, double up) => GripFriction * Math.Max(up, GripLeast * mass);

        /// <summary>A movement in the side plane: turned anticlockwise (forward to the right) about the origin, then shifted.</summary>
        internal struct Frame
        {
            public double Turn;
            public Point Shift;

            public Point Apply(Point p)
            {
                var t = LoaderLinkage.Turn(p, default, Turn);
                return new Point(t.Z + Shift.Z, t.Y + Shift.Y);
            }

            public static Frame About(Point pivot, double degrees)
            {
                var moved = LoaderLinkage.Turn(pivot, default, degrees);
                return new Frame { Turn = degrees, Shift = new Point(pivot.Z - moved.Z, pivot.Y - moved.Y) };
            }

            /// <summary>This movement after <paramref name="first"/>.</summary>
            public Frame After(Frame first) => new Frame { Turn = Turn + first.Turn, Shift = Apply(first.Shift) };
        }

        /// <summary>A cylinder: how its barrel and rod move, and its length, pin to pin, against the modelled one.</summary>
        internal struct Cylinder
        {
            public Frame Frame;
            public double Modelled, Length;
        }

        /// <summary>A cylinder from a pin that rides <paramref name="carried"/>, its rod's pin turned <paramref name="rodNow"/> in the same space.</summary>
        private static Cylinder Reach(Frame carried, Point basePin, Point rod, Point rodNow)
        {
            return new Cylinder
            {
                Frame = carried.After(Frame.About(basePin, LoaderLinkage.Change(basePin, rod, basePin, rodNow))),
                Modelled = LoaderLinkage.Distance(basePin, rod),
                Length = LoaderLinkage.Distance(basePin, rodNow),
            };
        }

        internal struct Pose
        {
            public Frame Boom, Stick, Rocker, Coupler, Bucket;
            public Cylinder BoomCylinder, StickCylinder, TiltCylinder;
        }

        /// <summary><paramref name="boom"/> and <paramref name="stick"/> in degrees from the model, <paramref name="length"/> of the bucket cylinder.</summary>
        internal static bool TryPose(Pins g, double boom, double stick, double length, out Pose pose)
        {
            pose = default;
            var d = (Func<Point, Point, double>)LoaderLinkage.Distance;
            // the bucket's linkage rides on the stick: work it out there, as modelled
            if (!LoaderLinkage.Meet(g.Rocker, d(g.Rocker, g.Joint), g.TiltBase, length, LoaderLinkage.Side(g.Rocker, g.TiltBase, g.Joint), out var joint)) return false;
            if (!LoaderLinkage.Meet(joint, d(g.Joint, g.Coupler), g.Bucket, d(g.Bucket, g.Coupler), LoaderLinkage.Side(g.Joint, g.Bucket, g.Coupler), out var ear)) return false;

            pose.Boom = Frame.About(g.Boom, boom);
            pose.Stick = pose.Boom.After(Frame.About(g.Stick, stick));
            pose.Rocker = pose.Stick.After(Frame.About(g.Rocker, LoaderLinkage.Change(g.Rocker, g.Joint, g.Rocker, joint)));
            var slid = new Frame { Shift = new Point(joint.Z - g.Joint.Z, joint.Y - g.Joint.Y) };
            pose.Coupler = pose.Stick.After(slid.After(Frame.About(g.Joint, LoaderLinkage.Change(g.Joint, g.Coupler, joint, ear))));
            pose.Bucket = pose.Stick.After(Frame.About(g.Bucket, LoaderLinkage.Change(g.Bucket, g.Coupler, g.Bucket, ear)));
            pose.BoomCylinder = Reach(default, g.BoomBase, g.BoomRod, LoaderLinkage.Turn(g.BoomRod, g.Boom, boom));
            pose.StickCylinder = Reach(pose.Boom, g.StickBase, g.StickRod, LoaderLinkage.Turn(g.StickRod, g.Stick, stick));
            pose.TiltCylinder = Reach(pose.Stick, g.TiltBase, g.Joint, joint);
            return true;
        }

        /// <summary>A jaw swung <paramref name="open"/> degrees (within the head, before it turns and tips), and its cylinder.</summary>
        internal static void Jaw(Pins g, bool outer, double open, out Frame jaw, out Cylinder cylinder)
        {
            var pivot = outer ? g.OuterJaw : g.InnerJaw;
            var basePin = outer ? g.OuterBase : g.InnerBase;
            var rod = outer ? g.OuterRod : g.InnerRod;
            // opening moves the outer jaw's tip further out and the inner one's back in
            var turn = outer ? open : -open;
            jaw = Frame.About(pivot, turn);
            cylinder = Reach(default, basePin, rod, LoaderLinkage.Turn(rod, pivot, turn));
        }

        /// <summary>
        /// Where a point of the hydraulic hoses goes, as a share of the boom's and the stick's movements: still at the foot, with the boom
        /// along it, and with the stick past its pivot, blending between.
        /// </summary>
        internal static Point Hose(Pins g, Pose pose, Point p)
        {
            var length = LoaderLinkage.Distance(g.Boom, g.Stick);
            var along = ((p.Z - g.Boom.Z) * (g.Stick.Z - g.Boom.Z) + (p.Y - g.Boom.Y) * (g.Stick.Y - g.Boom.Y)) / length;
            var onBoom = Smooth((along - 0.2) / 1.2);
            var onStick = Smooth((along - (length - 0.5)) / 1.0);
            var boom = pose.Boom.Apply(p);
            var stick = pose.Stick.Apply(p);
            var z = p.Z + (boom.Z - p.Z) * onBoom;
            var y = p.Y + (boom.Y - p.Y) * onBoom;
            return new Point(z + (stick.Z - z) * onStick, y + (stick.Y - y) * onStick);
        }

        private static double Smooth(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        internal enum Part
        {
            None, LeftShoe, RightShoe, House, Hose, BoomCylinder, Boom, StickCylinder, Stick, TiltCylinder, Rocker, Coupler, Bucket,
            Head, OuterJaw, InnerJaw, OuterCylinder, InnerCylinder,
        }

        /// <summary>
        /// Which part a separate piece of the model belongs to, by its bounds (right, height as modelled, forward) and triangle count. None
        /// is the undercarriage, which stays.
        /// </summary>
        internal static Part Of(bool claw, double r0, double y0, double f0, double r1, double y1, double f1, int triangles)
        {
            var near = r0 <= 0 && r1 >= 0 ? 0 : Math.Min(Math.Abs(r0), Math.Abs(r1));
            var far = Math.Max(Math.Abs(r0), Math.Abs(r1));
            var tall = y1 - y0;
            bool In(double a, double b, double lo, double hi) => f0 >= a && f1 <= b && y0 >= lo && y1 <= hi;

            if (near >= 1.35 && far <= 2.5 && r1 - r0 > 0.9 && f1 - f0 < 0.65 && tall < 0.5) return r0 < 0 ? Part.LeftShoe : Part.RightShoe;
            if (y0 < 1.2) return Part.None;                        // under the slew ring
            if (far > 0.7 || f1 < 0.5) return Part.House;          // the arm is all in the middle, ahead

            if (tall > 3 && f0 < 1.0) return Part.Hose;
            if (tall > 2.5 && near >= 0.25 && In(1.9, 4.2, 1.2, 6)) return Part.BoomCylinder;
            if (tall > 2.5 && f0 >= 1.0 && f0 <= 2.0) return Part.Boom;

            if (!claw)
            {
                if (In(3.0, 4.4, 5.0, 6.4)) return Part.Boom;                               // the stick cylinder's bracket, the boom cylinders' pins
                if (tall > 1 && far <= 0.12 && In(3.5, 6.9, 5.9, 8)) return Part.StickCylinder;
                if (tall > 3 && In(6.4, 8.0, 3, 7.7) || In(6.5, 7.5, 6.5, 7.7)) return Part.Stick;
                if (tall > 1.5 && In(7.2, 8.2, 4.4, 7)) return Part.TiltCylinder;
                if (near >= 0.2 && In(7.5, 8.35, 4.1, 4.7)) return Part.Rocker;
                if (far <= 0.2 && In(8.0, 8.35, 3.8, 4.7)) return Part.Coupler;
                if (f0 >= 7.5 && y1 <= 4.05) return Part.Bucket;
                return Part.House;
            }

            if (In(2.9, 4.2, 5.2, 6.6)) return Part.Boom;
            if (tall > 1 && far <= 0.12 && In(3.2, 6.3, 6.0, 8)) return Part.StickCylinder;
            if (tall > 3 && In(5.9, 8.45, 3, 8) || In(5.95, 7.0, 7.0, 8)) return Part.Stick;
            if (tall > 1.3 && In(6.8, 8.45, 5.3, 7.2)) return Part.TiltCylinder;
            if (near >= 0.2 && In(7.9, 8.65, 4.8, 5.6)) return Part.Rocker;
            if (far <= 0.22 && In(8.2, 9.0, 4.72, 5.55)) return Part.Coupler;
            if (triangles <= 30 && In(8.5, 9.2, 3.7, 4.36)) return Part.OuterCylinder;
            if (triangles <= 30 && In(7.8, 8.45, 3.7, 4.36)) return Part.InnerCylinder;
            if (y1 <= 4.25 && y0 < 3.9 && f0 >= 8.4) return Part.OuterJaw;
            if (y1 <= 4.25 && y0 < 3.9 && f1 <= 8.5 && f0 >= 6.5) return Part.InnerJaw;
            if (In(7.8, 9.05, 3.9, 4.36)) return Part.Head;
            if (In(7.9, 9.1, 4.25, 5.0)) return Part.Bucket;                               // the ring and the head's ears: they tip
            return Part.House;
        }
    }

    /// <summary>
    /// A track's shoes going round: the path is the closed line through their modelled centres, side on. Game-free.
    /// </summary>
    internal sealed class TrackLoop
    {
        private readonly Point[] points;
        private readonly double[] at, heading;     // distance round to each point, and the path's direction there (degrees)
        private readonly int[] place;              // where each shoe, as given, stands in the ring
        private readonly double round;

        internal TrackLoop(IList<Point> centres)
        {
            var n = centres.Count;
            double z = 0, y = 0;
            foreach (var c in centres)
            {
                z += c.Z / n;
                y += c.Y / n;
            }

            // the loop is convex: its shoes are in order by their bearing from its middle, anticlockwise
            var order = new int[n];
            var bearing = new double[n];
            for (var i = 0; i < n; i++)
            {
                order[i] = i;
                bearing[i] = Math.Atan2(centres[i].Y - y, centres[i].Z - z);
            }

            Array.Sort(bearing, order);
            points = new Point[n];
            place = new int[n];
            for (var i = 0; i < n; i++)
            {
                points[i] = centres[order[i]];
                place[order[i]] = i;
            }

            at = new double[n];
            heading = new double[n];
            for (var i = 0; i < n; i++)
            {
                var from = points[(i + n - 1) % n];
                var to = points[(i + 1) % n];
                heading[i] = Math.Atan2(to.Y - from.Y, to.Z - from.Z) * 180 / Math.PI;
                if (i > 0) at[i] = at[i - 1] + LoaderLinkage.Distance(points[i - 1], points[i]);
            }

            round = at[n - 1] + LoaderLinkage.Distance(points[n - 1], points[0]);
        }

        internal double Round => round;

        /// <summary>The movement of shoe <paramref name="shoe"/> once the track has driven <paramref name="forward"/> metres.</summary>
        internal ExcavatorLinkage.Frame Move(int shoe, double forward)
        {
            var i = place[shoe];
            // driving forward, the bottom run goes back: clockwise, against the ring's order
            var to = at[i] - forward;
            to -= round * Math.Floor(to / round);

            var n = points.Length;
            var next = 1;
            while (next < n && at[next] <= to) next++;
            var a = next - 1;
            var b = next % n;
            var span = (next < n ? at[next] : round) - at[a];
            var share = span > 0 ? (to - at[a]) / span : 0;
            var point = new Point(points[a].Z + (points[b].Z - points[a].Z) * share, points[a].Y + (points[b].Y - points[a].Y) * share);

            var turning = heading[b] - heading[a];
            turning -= 360 * Math.Floor((turning + 180) / 360);
            var turn = heading[a] + turning * share - heading[i];
            turn -= 360 * Math.Floor((turn + 180) / 360);
            var frame = ExcavatorLinkage.Frame.About(points[i], turn);
            frame.Shift = new Point(frame.Shift.Z + point.Z - points[i].Z, frame.Shift.Y + point.Y - points[i].Y);
            return frame;
        }
    }
}

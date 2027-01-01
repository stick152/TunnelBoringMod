using System;
using System.Collections.Generic;
using TunnelBoringMod;
using Point = TunnelBoringMod.LoaderLinkage.Point;
using V = TunnelBoringMod.PlantMath.V;

namespace Fieldbook.Tests
{
    /// <summary>
    /// The backhoe's rear arm seen from the side on flat ground: a 6.5 t body on its wheels, or on its pads, the arm moved by its
    /// levers, the bucket planted where it meets the ground. The forces are the game's own code (PlantMath, Hydraulics, RearArm); the
    /// arm's rules are as DiggerRear applies them. Z is toward the arm's end. Units: tonnes, metres, seconds, kN.
    /// </summary>
    internal sealed class BackhoeSim
    {
        private const double Step = 0.02, Gravity = 9.81, Height = 1.0;
        private const double FrontWheels = -1.6, RearWheels = 1.3, Pads = 1.7, FrontBucket = -2.8;

        private static Hydraulics Machine => Hydraulics.Backhoe;

        private readonly SoilForce.Soil soil;
        private readonly bool stabilised;     // pads and front bucket down, holding
        public double Boom, Stick, Tilt;
        public double Z, Y = Height, Nose;    // the centre of mass, and the pitch: positive raises the arm's end
        private V velocity, spin;
        private readonly double? front;       // resting on the front bucket, holding by this share of its load
        private double frontAnchor;
        private (double z, double y)? anchor;

        public double Lowest;
        public double MostOver;               // the most any joint was asked beyond its cylinders, kN.m
        public bool Planted => anchor.HasValue;

        public BackhoeSim(double boom, double stick, double tilt, SoilForce.Soil soil, bool stabilised = false, double? front = null)
        {
            (Boom, Stick, Tilt, this.soil, this.stabilised, this.front) = (boom, stick, tilt, soil, stabilised, front);
        }

        /// <summary>A stance with the teeth on the ground about <paramref name="reach"/> metres behind the middle, or throws.</summary>
        public static (double boom, double stick) Stance(double reach, double tilt)
        {
            var best = (boom: 0.0, stick: 0.0);
            var error = double.MaxValue;
            for (var boom = RearLinkage.BoomHigh; boom <= RearLinkage.BoomLow; boom += 0.5)
            for (var stick = RearLinkage.StickOut; stick <= RearLinkage.StickIn; stick += 0.5)
            {
                if (!RearArm.TryArm(boom, stick, tilt, RearArm.Teeth, out var arm)) continue;
                var e = Math.Abs(arm.Tip.Y - 0.02) * 5 + Math.Abs(arm.Tip.Z - reach);
                if (e < error) (error, best) = (e, (boom, stick));
            }

            if (error > 0.6) throw new InvalidOperationException($"no stance at {reach} m: off by {error:F2}");
            return best;
        }

        private Hydraulics.Arm Arm()
        {
            if (!RearArm.TryArm(Boom, Stick, Tilt, RearArm.Teeth, out var arm)) throw new InvalidOperationException("no such pose");
            return arm;
        }

        public double Reach() => Arm().Tip.Z;

        private (double z, double y) Turned(double z, double y)
        {
            var (c, s) = (Math.Cos(Nose), Math.Sin(Nose));
            y -= Height;
            return (z * c - y * s, z * s + y * c);
        }

        private (double z, double y) Bucket()
        {
            var tip = Arm().Tip;
            var r = Turned(tip.Z, tip.Y);
            return (Z + r.z, Y + r.y);
        }

        private double Off()
        {
            if (anchor == null) return 0;
            var at = Bucket();
            var dz = at.z - anchor.Value.z;
            var dy = Math.Min(0, at.y - anchor.Value.y);
            return Math.Sqrt(dz * dz + dy * dy);
        }

        /// <summary>One step with the levers so: +1 lowers the boom, runs the stick out, curls the bucket.</summary>
        public void Run(int boomDown, int stickOut, int curl)
        {
            var held = (Boom, Stick, Tilt);
            var high = Arm().Tip.Y;
            var strayed = Off();
            var rates = Machine.Speeds(boomDown, -stickOut, curl);
            var boom = Math.Max(RearLinkage.BoomHigh, Math.Min(RearLinkage.BoomLow, Boom + rates.boom * Step));
            var stick = Math.Max(RearLinkage.StickOut, Math.Min(RearLinkage.StickIn, Stick + rates.stick * Step));
            var tilt = Math.Max(RearLinkage.BucketShort, Math.Min(RearLinkage.BucketLong, Tilt + rates.tilt * Step));
            if (RearLinkage.TryPose(boom, stick, tilt, out _)) (Boom, Stick, Tilt) = (boom, stick, tilt);
            var lifting = boomDown < 0 || Arm().Tip.Y > high + 0.0001;
            bool TooFar() => Off() > PlantMath.Lead && Off() > strayed + 0.0001;
            if (anchor != null && !lifting && TooFar())
            {
                var to = (Boom, Stick, Tilt);
                var fits = false;
                for (var part = 0.5; part > 0.1 && !fits; part /= 2)
                {
                    (Boom, Stick, Tilt) = (held.Boom + (to.Boom - held.Boom) * part, held.Stick + (to.Stick - held.Stick) * part, held.Tilt + (to.Tilt - held.Tilt) * part);
                    fits = !TooFar();
                }

                if (!fits) (Boom, Stick, Tilt) = held;
            }

            // what the machine cannot hold up folds the arm
            for (var n = 0; n < 12 && anchor != null && anchor.Value.y - Bucket().y > PlantMath.Sag; n++)
            {
                var was = anchor.Value.y - Bucket().y;
                var before = Boom;
                Boom = Math.Max(RearLinkage.BoomHigh, Boom - 0.5);
                if (Boom != before && anchor.Value.y - Bucket().y < was) continue;
                Boom = before;
                break;
            }

            var at = Bucket();
            if (anchor != null && at.y > anchor.Value.y + 0.1) anchor = null;
            if (anchor == null && at.y < -0.02) anchor = (at.z, Math.Max(at.y, -0.05));
            Lowest = Math.Min(Lowest, at.y);

            var mass = Machine.Weight / Gravity;
            var body = new PlantMath.Body
            {
                Mass = mass,
                Inverse = new double[,] { { 1 / 14.0, 0, 0 }, { 0, 1 / 16.0, 0 }, { 0, 0, 1 / 7.0 } },   // a 4 by 2 m body, roughly
                Velocity = velocity + new V(0, -Gravity * Step, 0),
                Spin = spin,
            };
            var feet = new List<PlantMath.Foot>();
            foreach (var end in stabilised ? new[] { FrontBucket, Pads } : new[] { front.HasValue ? FrontBucket : FrontWheels, RearWheels })
            foreach (var side in new[] { -1.2, 1.2 })
            {
                var r = Turned(end, 0);
                var height = Y + r.y;
                if (height < 0.02) feet.Add(new PlantMath.Foot { Arm = new V(side, r.y, r.z), Rise = height < 0 ? -height * 5 : -height / Step });
            }

            if (front is double grip)
            {
                // half the machine's weight on the bucket: sprung to where it took hold, as hard as its friction allows
                var most = grip * Machine.Weight / 2;
                if (Math.Abs(frontAnchor - Z) > ExcavatorLinkage.GripSlip) frontAnchor = Z + Math.Sign(frontAnchor - Z) * ExcavatorLinkage.GripSlip;
                var pull = ((frontAnchor - Z) * ExcavatorLinkage.GripStiff - velocity.Z * ExcavatorLinkage.GripDamp) * mass;
                body.Velocity += new V(0, 0, Math.Max(-most, Math.Min(most, pull)) * Step / mass);
            }

            V arm = default;
            V? wanted = null;
            List<PlantMath.Limit> limits = null;
            var joints = Machine.Joints(Arm(), new[] { boomDown != 0, stickOut != 0, curl != 0 });
            var forward = new V(0, Math.Sin(Nose), Math.Cos(Nose));
            var up = new V(0, Math.Cos(Nose), -Math.Sin(Nose));
            var hooked = soil.Cohesion >= 1000;
            if (anchor != null)
            {
                arm = new V(0, at.y - Y, at.z - Z);
                var away = new V(0, anchor.Value.y - at.y, anchor.Value.z - at.z) * 8;
                if (away.Length > 2) away *= 2 / away.Length;
                wanted = away;
                var friction = Math.Tan((soil.Wall + (hooked ? 45 : 0)) * Math.PI / 180);
                limits = PlantMath.Limits(joints, forward, up, Machine.SwingTorque / Math.Max(1, Math.Abs(Reach() + RearLinkage.PostAt)), friction, 0, 1, Step);
            }

            // on pads and front bucket their own hold (GroundContact's); on tyres it rolls
            var result = PlantMath.Solve(ref body, arm, wanted, limits, feet, stabilised ? ExcavatorLinkage.GripFriction : 0, 2.9);
            if (anchor != null)
            {
                var (x, z) = (0.0, anchor.Value.z - at.z);
                PlantMath.Trail(ref x, ref z);
                anchor = (at.z + z, anchor.Value.y);
                var force = result.Impulse * (1 / Step);
                foreach (var joint in joints)
                {
                    var asked = joint.Forward * V.Dot(force, forward) + joint.Up * V.Dot(force, up);
                    MostOver = Math.Max(MostOver, Math.Max(asked - joint.Most, joint.Least - asked));
                }
            }

            velocity = body.Velocity;
            spin = body.Spin;
            Z += velocity.Z * Step;
            Y += velocity.Y * Step;
            Nose -= spin.X * Step;
        }

        public void Run(double seconds, int boomDown, int stickOut, int curl)
        {
            for (var t = 0.0; t < seconds; t += Step) Run(boomDown, stickOut, curl);
        }

        /// <summary>The stick worked while the boom is fed down in pulses, as an operator does to keep the teeth on the ground.</summary>
        public void Feathered(double seconds, int stickOut)
        {
            for (var t = 0.0; t < seconds; t += Step) Run(Planted && Nose > 0.05 ? 0 : 1, stickOut, 0);
        }

        public double NoseDegrees => Nose * 180 / Math.PI;
    }
}

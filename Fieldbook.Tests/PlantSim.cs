using System;
using System.Collections.Generic;
using TunnelBoringMod;
using Point = TunnelBoringMod.LoaderLinkage.Point;
using G = TunnelBoringMod.ExcavatorLinkage;
using V = TunnelBoringMod.PlantMath.V;

namespace Fieldbook.Tests
{
    /// <summary>
    /// The excavator seen from the side on flat ground: a 22 t body on two ends of its tracks, the arm moved by its levers, the bucket
    /// planted where it meets the ground. The forces are the game's own code (PlantMath, Hydraulics); the arm's rules are as
    /// DiggerExcavator applies them. Units: tonnes, metres, seconds, kN.
    /// </summary>
    internal sealed class PlantSim
    {
        internal static readonly Point Teeth = new Point(8.0, 2.2), Heel = new Point(8.87, 2.9);
        private const double Step = 0.02, Gravity = 9.81, Weight = SoilForce.Weight, Height = 1.1;
        private const double RearEnd = -2.57, FrontEnd = 3.02;

        private readonly double facing;        // 1: the arm over the front; -1: swung over the back
        private readonly Point contact;
        private readonly bool hooked;
        private readonly double wall, grip;
        public double Boom, Stick, Tilt;
        public double Z, Y = Height, Nose;     // the centre of mass, and the nose's pitch (radians, up positive)
        private V velocity, spin;
        private (double z, double y)? anchor;

        public double Lowest;                  // the deepest the bucket has been
        public double MostOver;                // the most any joint was asked beyond its cylinders, kN.m
        public string Stalled;
        public bool Planted => anchor.HasValue;

        public PlantSim(double boom, double stick, double tilt, Point contact, SoilForce.Soil soil, bool hooked, double facing = 1)
        {
            (Boom, Stick, Tilt, this.contact, this.facing) = (boom, stick, tilt, contact, facing);
            this.hooked = hooked;
            wall = soil.Wall;
            grip = soil.Track;
        }

        /// <summary>A stance with <paramref name="contact"/> on the ground about <paramref name="reach"/> metres out, or throws.</summary>
        public static (double boom, double stick, double tilt) Stance(Point contact, double reach, double tilt)
        {
            var best = (boom: 0.0, stick: 0.0, tilt);
            var error = double.MaxValue;
            for (var boom = G.BoomLow; boom <= G.BoomHigh; boom += 0.5)
            for (var stick = G.StickIn; stick <= G.StickOut; stick += 0.5)
            {
                if (!Hydraulics.TryArm(G.Digger, boom, stick, tilt, contact, out var arm)) continue;
                var e = Math.Abs(arm.Tip.Y - 0.02) * 5 + Math.Abs(arm.Tip.Z - G.SlewAt - reach);
                if (e < error) (error, best) = (e, (boom, stick, tilt));
            }

            if (error > 0.6) throw new InvalidOperationException($"no stance at {reach} m: off by {error:F2}");
            return best;
        }

        public double Reach()
        {
            Hydraulics.TryArm(G.Digger, Boom, Stick, Tilt, contact, out var arm);
            return arm.Tip.Z - G.SlewAt;
        }

        private Hydraulics.Arm Arm()
        {
            if (!Hydraulics.TryArm(G.Digger, Boom, Stick, Tilt, contact, out var arm)) throw new InvalidOperationException("no such pose");
            return arm;
        }

        /// <summary>A body point (z forward and y up from the ground under the machine) from the centre of mass, in the world.</summary>
        private (double z, double y) Turned(double z, double y)
        {
            var (c, s) = (Math.Cos(Nose), Math.Sin(Nose));
            y -= Height;
            return (z * c - y * s, z * s + y * c);
        }

        private (double z, double y) Bucket()
        {
            var tip = Arm().Tip;
            var r = Turned(G.SlewAt + facing * (tip.Z - G.SlewAt), tip.Y);
            return (Z + r.z, Y + r.y);
        }

        private double OnBody() => Arm().Tip.Y;

        private double Off(double downOnly = 0)
        {
            if (anchor == null) return 0;
            var at = Bucket();
            var dz = at.z - anchor.Value.z;
            var dy = Math.Min(0, at.y - anchor.Value.y);
            return Math.Sqrt(dz * dz + dy * dy);
        }

        /// <summary>One step with the levers so: +1 lowers the boom, runs the stick out, curls the bucket out.</summary>
        public void Run(int boomDown, int stickOut, int curl)
        {
            var held = (Boom, Stick, Tilt);
            var high = OnBody();
            var strayed = Off();
            var rates = Hydraulics.Excavator.Speeds(-boomDown, stickOut, curl);
            var boom = Math.Max(G.BoomLow, Math.Min(G.BoomHigh, Boom + rates.boom * Step));
            var stick = Math.Max(G.StickIn, Math.Min(G.StickOut, Stick + rates.stick * Step));
            var tilt = Math.Max(G.TiltShort, Math.Min(G.TiltLong, Tilt + rates.tilt * Step));
            if (G.TryPose(G.Digger, boom, stick, tilt, out _)) (Boom, Stick, Tilt) = (boom, stick, tilt);
            var lifting = boomDown < 0 || OnBody() > high + 0.0001;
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
                Boom = Math.Min(G.BoomHigh, Boom + 0.5);
                if (Boom != before && anchor.Value.y - Bucket().y < was) continue;
                Boom = before;
                break;
            }

            var at = Bucket();
            if (anchor != null && at.y > anchor.Value.y + 0.1) anchor = null;
            if (anchor == null && at.y < -0.02) anchor = (at.z, Math.Max(at.y, -0.05));
            Lowest = Math.Min(Lowest, at.y);

            var mass = Weight / Gravity;
            var body = new PlantMath.Body
            {
                Mass = mass,
                Inverse = new double[,] { { 1 / 57.0, 0, 0 }, { 0, 1 / 70.0, 0 }, { 0, 0, 1 / 30.0 } },   // a 5 by 2.5 m body, roughly
                Velocity = velocity + new V(0, -Gravity * Step, 0),
                Spin = spin,
            };
            var feet = new List<PlantMath.Foot>();
            foreach (var end in new[] { RearEnd, FrontEnd })
            foreach (var side in new[] { -1.2, 1.2 })
            {
                var r = Turned(end, 0);
                var height = Y + r.y;
                if (height < 0.02) feet.Add(new PlantMath.Foot { Arm = new V(side, r.y, r.z), Rise = height < 0 ? -height * 5 : -height / Step });
            }

            V arm = default;
            V? wanted = null;
            List<PlantMath.Limit> limits = null;
            var joints = Hydraulics.Excavator.Joints(Arm(), new[] { boomDown != 0, stickOut != 0, curl != 0 });
            var forward = new V(0, facing * Math.Sin(Nose), facing * Math.Cos(Nose));
            var up = new V(0, Math.Cos(Nose), -Math.Sin(Nose));
            if (anchor != null)
            {
                arm = new V(0, at.y - Y, at.z - Z);
                var away = new V(0, anchor.Value.y - at.y, anchor.Value.z - at.z) * 8;
                if (away.Length > 2) away *= 2 / away.Length;
                wanted = away;
                var friction = Math.Tan((wall + (hooked ? 45 : 0)) * Math.PI / 180);
                limits = PlantMath.Limits(joints, forward, up, SoilForce.Swing(Math.Abs(Reach())), friction, 0, 1, Step);
            }

            var result = PlantMath.Solve(ref body, arm, wanted, limits, feet, grip, SoilForce.TrackLength);
            Stalled = result.Stalled;
            if (anchor != null)
            {
                var (x, z) = (0.0, anchor.Value.z - at.z);
                PlantMath.Trail(ref x, ref z);
                anchor = (at.z + z, anchor.Value.y);
            }
            if (anchor != null)
            {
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
            Nose -= spin.X * Step;   // a positive turn about X takes the nose down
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

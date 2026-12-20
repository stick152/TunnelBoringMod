using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The circuit (traffic pattern) flown round a runway, with no game types: where its corners are, how high, and which way each leg points. Take-offs climb straight out to circuit height
    /// before turning; landings join the downwind leg, turn base and then final; a go-around climbs straight ahead and joins the downwind leg again.
    /// All positions are in the world's metres; compass headings are degrees, 0 = +Z, 90 = +X. Heights are metres above the strip's surface.
    /// </summary>
    internal static class CircuitMath
    {
        public const float TouchMargin = 8f;       // the touchdown point is this far in from the end the aircraft lands from
        public const float Offset = 100f;          // how far to the side of the strip the downwind leg runs: about four turn radii, so a turn is complete before the next leg
        public const float FinalLength = 140f;     // the final fix, this far before the touchdown point (17 m up on the 0.12 glide)
        public const float Extend = 60f;           // the downwind leg starts this far past the far end of the strip
        public const float ClimbGradient = 0.2f;   // metres up per metre along for a climb-out: 2 m/s at the 10 m/s slow speed
        public const float DescentGradient = 0.2f; // the steepest let-down on the circuit legs: 2 m/s at 10 m/s, under the 3 m/s limit
        public const float LiftoffRoll = 50f;      // the roll the take-off needs before it is flying
        public const float MinHeight = 30f;        // the lowest circuit, above the strip
        public const float TreeMargin = 15f;       // kept over the tallest thing under the circuit

        public enum Leg { Departure, Crosswind, Downwind, Base, Final }

        /// <summary>A corner of the circuit: where to be, how high, which leg it starts and the compass heading that leg points (toward the next corner; the last one keeps its heading).</summary>
        public struct Corner
        {
            public float X, Z;
            public float Alt;
            public float Heading;
            public Leg Leg;
        }

        /// <summary>A strip seen from the end the aircraft starts from or lands from: the origin is that end, the direction runs down the strip, and the circuit is on one side of it.</summary>
        public struct Frame
        {
            public float OX, OZ;   // the near end of the strip
            public float Dir;      // compass heading of the take-off or landing run
            public float Length;   // of the strip
            public int Side;       // +1 the circuit is on the right of the run, -1 on the left
            public float Displace; // the touchdown point is this much further in than <see cref="TouchMargin"/> (a displaced threshold: trees in the lane, worked out per strip end)

            public float DX { get { return (float)Math.Sin(Dir * Math.PI / 180.0); } }
            public float DZ { get { return (float)Math.Cos(Dir * Math.PI / 180.0); } }

            /// <summary>The world position <paramref name="along"/> metres down the run from the near end and <paramref name="across"/> metres to its right.</summary>
            public void At(float along, float across, out float x, out float z)
            {
                x = OX + along * DX + across * DZ;
                z = OZ + along * DZ - across * DX;
            }
        }

        /// <summary>The frame of a strip that starts at (sx, sz) and runs <paramref name="length"/> metres along <paramref name="heading"/>, seen from its start (<paramref name="fromStart"/>) or from its far end.</summary>
        public static Frame FrameFor(float sx, float sz, float heading, float length, bool fromStart, int side, float displace = 0f)
        {
            var r = heading * Math.PI / 180.0;
            var f = new Frame { Length = length, Side = side < 0 ? -1 : 1, Displace = displace };
            if (fromStart)
            {
                f.OX = sx;
                f.OZ = sz;
                f.Dir = Norm(heading);
            }
            else
            {
                f.OX = sx + length * (float)Math.Sin(r);
                f.OZ = sz + length * (float)Math.Cos(r);
                f.Dir = Norm(heading + 180f);
            }

            return f;
        }

        /// <summary>The circuit height above the strip: the minimum, or <see cref="TreeMargin"/> over the tallest thing under the circuit, and no higher than the let-down legs can come down from.</summary>
        public static float Height(float tallestUnder, float stripLength)
        {
            return Math.Min(Math.Max(MinHeight, tallestUnder + TreeMargin), MaxHeight(stripLength));
        }

        /// <summary>The highest circuit that can still be let down to the final fix at <see cref="DescentGradient"/> over the base and downwind legs.</summary>
        public static float MaxHeight(float stripLength)
        {
            return FinalFixHeight() + DescentGradient * (Offset + stripLength + Extend + FinalLength - TouchMargin);
        }

        /// <summary>The height of the final fix: the glide path over the touchdown point, this far out.</summary>
        public static float FinalFixHeight()
        {
            return GyroMath.GlideHeight(FinalLength);
        }

        /// <summary>The corners of a landing circuit, from the start of the downwind leg: past the far end, base corner, final fix, touchdown point.</summary>
        public static List<Corner> Landing(Frame f, float height)
        {
            var corners = new List<Corner>();
            var off = f.Side * Offset;
            var fixAlt = FinalFixHeight();
            var baseAlt = Math.Min(height, fixAlt + DescentGradient * Offset);
            AddCorner(corners, f, f.Length + Extend, off, height, Leg.Downwind);
            var touch = TouchMargin + f.Displace;
            AddCorner(corners, f, touch - FinalLength, off, baseAlt, Leg.Base);
            AddCorner(corners, f, touch - FinalLength, 0f, fixAlt, Leg.Final);
            AddCorner(corners, f, touch, 0f, 0f, Leg.Final);
            SetHeadings(corners);
            return corners;
        }

        /// <summary>A go-around from <paramref name="along"/> metres down the run and <paramref name="alt"/> up: straight ahead until circuit height, across to the downwind line, then the landing circuit again.</summary>
        public static List<Corner> GoAround(Frame f, float height, float along, float alt)
        {
            var corners = new List<Corner>();
            var off = f.Side * Offset;
            // straight ahead along the extended centre line until beyond the far end of the strip (the standard pattern: the crosswind turn is made past the departure end, never abeam the strip), and until circuit height
            var turnAt = Math.Max(along + Math.Max(height - alt, 0f) / ClimbGradient, f.Length + Extend);
            AddCorner(corners, f, turnAt, 0f, height, Leg.Departure);
            AddCorner(corners, f, turnAt, off, height, Leg.Downwind); // the corner across begins the downwind leg
            foreach (var c in Landing(f, height))
            {
                if (c.Leg == Leg.Downwind)
                {
                    continue; // the crosswind corner above is already on the downwind line: the leg to the base corner starts there
                }

                corners.Add(c);
            }

            SetHeadings(corners);
            return corners;
        }

        /// <summary>A take-off: lift-off, then straight out on the run's heading to circuit height, then across to the downwind line (turning to wherever it is going from there).</summary>
        public static List<Corner> Departure(Frame f, float height)
        {
            var corners = new List<Corner>();
            var climbEnd = LiftoffRoll + height / ClimbGradient;
            AddCorner(corners, f, LiftoffRoll, 0f, 0f, Leg.Departure);
            AddCorner(corners, f, climbEnd, 0f, height, Leg.Departure);
            AddCorner(corners, f, climbEnd, f.Side * Offset, height, Leg.Crosswind);
            SetHeadings(corners);
            return corners;
        }

        /// <summary>Where to join the downwind leg from here: the nearest point on it, level at circuit height, kept clear of the base corner.</summary>
        public static Corner Join(Frame f, float height, float x, float z)
        {
            float dx = x - f.OX, dz = z - f.OZ;
            var along = dx * f.DX + dz * f.DZ;
            var lo = TouchMargin + f.Displace - FinalLength + Offset / 2f; // not right on the corner: room to turn onto the leg
            var hi = f.Length + Extend;
            var corners = new List<Corner>();
            AddCorner(corners, f, Math.Min(Math.Max(along, lo), hi), f.Side * Offset, height, Leg.Downwind);
            var c = corners[0];
            c.Heading = Norm(f.Dir + 180f);
            return c;
        }

        /// <summary>Whether it is lined up for a straight-in final: past the final fix's distance from the touchdown point, within <paramref name="degrees"/> of the run's line from there.</summary>
        public static bool OnFinal(Frame f, float x, float z, float degrees)
        {
            float tx, tz;
            f.At(TouchMargin + f.Displace, 0f, out tx, out tz);
            float dx = tx - x, dz = tz - z;
            var dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist < 50f)
            {
                return false;
            }

            var bearing = (float)(Math.Atan2(dx, dz) * 180.0 / Math.PI);
            return Math.Abs(DeltaAngle(bearing, f.Dir)) <= degrees;
        }

        private static void AddCorner(List<Corner> list, Frame f, float along, float across, float alt, Leg leg)
        {
            float x, z;
            f.At(along, across, out x, out z);
            list.Add(new Corner { X = x, Z = z, Alt = alt, Leg = leg });
        }

        private static void SetHeadings(List<Corner> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (i + 1 < list.Count)
                {
                    var c = list[i];
                    c.Heading = Norm((float)(Math.Atan2(list[i + 1].X - c.X, list[i + 1].Z - c.Z) * 180.0 / Math.PI));
                    list[i] = c;
                }
                else if (i > 0)
                {
                    var c = list[i];
                    c.Heading = list[i - 1].Heading;
                    list[i] = c;
                }
            }
        }

        public static float Norm(float degrees)
        {
            var d = degrees % 360f;
            return d < 0f ? d + 360f : d;
        }

        public static float DeltaAngle(float a, float b)
        {
            var d = Norm(b - a);
            return d > 180f ? d - 360f : d;
        }
    }
}

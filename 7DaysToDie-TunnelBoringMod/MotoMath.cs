using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The arithmetic of the motorcycle's running gear: when each valve lifts, and how a chain's links go round. Lengths are the model's own,
    /// in the main mesh's space (up y, forward z). Game-free, unit-tested.
    /// </summary>
    internal static class MotoMath
    {
        internal const float Lift = 0.012f, Open = 0.3f;   // m, and the part of the four-stroke cycle a valve is open

        // cylinders going round the crank, in the order they fire
        private static readonly int[] Fires = { 0, 4, 1, 5, 2, 6, 3, 7 };

        /// <summary>
        /// How far a valve's gear is out, m, with the engine this far through its cycle (1 = two turns of the crank). Cylinders 0, 2, 4, 6 then
        /// 1, 3, 5, 7 fire a quarter turn apart; the second valve of a cylinder opens after the first.
        /// </summary>
        internal static float Valve(float cycle, int cylinder, int valve)
        {
            var at = cycle - Fires[cylinder] / 8f - valve * 0.27f;
            at -= (float)Math.Floor(at);
            return at < Open ? Lift * (float)Math.Sin(Math.PI * at / Open) : 0f;
        }

        internal sealed class Chain
        {
            public float Pitch, Radius;          // between links, and of the curve round the sprocket
            public float Y, Z;                   // that sprocket's middle
            public Run Top, Bottom;

            /// <summary>
            /// Where a point of the chain goes when the chain has moved <paramref name="by"/> (less than a link: the links are alike, so that is
            /// all that is ever needed). Positive is the way a wheel turns driving forward: the top run toward the far sprocket.
            /// </summary>
            internal void Move(float y, float z, float by, out float movedY, out float movedZ)
            {
                var top = Top.Off(y, z, Y, Z);
                var bottom = Bottom.Off(y, z, Y, Z);
                var run = top <= bottom ? Top : Bottom;
                if (Math.Min(top, bottom) < 0.04f)
                {
                    var step = run == Top ? by : -by;
                    movedY = y + run.AlongY * step;
                    movedZ = z + run.AlongZ * step;
                    return;
                }

                // round the sprocket: turned about its middle
                var turn = by / Radius;
                float cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn);
                movedY = Y + (y - Y) * cos - (z - Z) * sin;
                movedZ = Z + (y - Y) * sin + (z - Z) * cos;
            }
        }

        /// <summary>A straight stretch of chain: a point on it, and its direction away from the sprocket.</summary>
        internal sealed class Run
        {
            public float Y, Z, AlongY, AlongZ;

            // how far the point is off this run; endless behind the sprocket's middle, where the run has not begun
            internal float Off(float y, float z, float middleY, float middleZ) =>
                (y - middleY) * AlongY + (z - middleZ) * AlongZ <= 0f ? float.MaxValue : Math.Abs((y - Y) * AlongZ - (z - Z) * AlongY);
        }

        /// <summary>From the gearbox back to the rear wheel.</summary>
        internal static readonly Chain Rear = new Chain
        {
            Pitch = 0.014f, Radius = 0.135f, Y = 0.341f, Z = -1.594f,
            Top = new Run { Y = 0.3824f, Z = -1.1245f, AlongY = -0.1939f, AlongZ = 0.981f },
            Bottom = new Run { Y = 0.201f, Z = -1.1495f, AlongY = -0.0094f, AlongZ = 0.99996f },
        };

        /// <summary>From the gearbox up to the crank.</summary>
        internal static readonly Chain Primary = new Chain
        {
            Pitch = 0.016f, Radius = 0.1f, Y = 0.2545f, Z = -0.7965f,
            Top = new Run { Y = 0.4877f, Z = -0.534f, AlongY = 0.4302f, AlongZ = 0.9028f },
            Bottom = new Run { Y = 0.3683f, Z = -0.4684f, AlongY = 0.5894f, AlongZ = 0.8078f },
        };

        // the rear arm's hinge, and what it carries or is tied to: its axle, the gearbox sprocket, and the shock's two ends (up, forward)
        internal const float PivotY = 0.166f, PivotZ = -0.862f, AxleY = 0.341f, AxleZ = -1.594f, GearY = 0.2545f, GearZ = -0.7965f;
        internal const float ShockTopY = 0.668f, ShockTopZ = -0.782f, ShockFootY = 0.493f, ShockFootZ = -1.012f;

        private const float DriveEvery = 9f, Open1 = 3f, Shut = 7f;   // s: one spell of driving on the lift, throttle opened, closed

        /// <summary>The throttle, 0 to 1, this many seconds into driving on the lift: idling, opened, closed again.</summary>
        internal static float Throttle(float since) => Ramp(since % DriveEvery, 0.5f, 0.3f);

        /// <summary>How fast the back wheel turns then, as a share of flat out: it winds up behind the throttle and coasts down after it.</summary>
        internal static float Wheel(float since) => Ramp(since % DriveEvery, 1.5f, 2f);

        private static float Ramp(float at, float up, float down) =>
            Math.Max(0f, Math.Min(1f, at < Shut ? (at - Open1) / up : Math.Min(1f, (Shut - Open1) / up) - (at - Shut) / down));

        /// <summary>Suspension travel, m: up (wheel into the bike) is positive.</summary>
        internal const float ExhaustHeld = -1.062f, ExhaustFree = -0.512f;   // forward of the mesh: where the exhaust rests on the frame, and the engine

        /// <summary>
        /// How much of the engine's tremble a point of the exhaust this far forward takes: all of it at the engine, none from where the pipes
        /// rest on the frame back.
        /// </summary>
        internal static float Trembles(float forward)
        {
            var share = Math.Max(0f, Math.Min(1f, (forward - ExhaustHeld) / (ExhaustFree - ExhaustHeld)));
            return share * share * (3f - 2f * share);
        }

        // The supercharger mod, in the mesh's own space: its pulley's axle (up, forward), and the belt's teeth, which are only in the texture
        internal const float PulleyY = 0.363f, PulleyZ = -0.023f, PulleyRadius = 0.052f, ToothPitch = 0.0098f, ToothInTexture = 0.00232f;

        /// <summary>Whether a corner is the pulley's: its disc out at the side, or the hub behind it.</summary>
        internal static bool Pulley(float right, float up, float forward)
        {
            var off = Math.Sqrt((up - PulleyY) * (up - PulleyY) + (forward - PulleyZ) * (forward - PulleyZ));
            return right >= 0.245f && off <= 0.056f || right >= 0.215f && off <= 0.0245f;
        }

        /// <summary>Whether a corner is on one of the belt's toothed faces, by its place across the texture.</summary>
        internal static bool Toothed(float right, float u) =>
            right > 0.2565f && right < 0.2695f && (u >= 0.012f && u <= 0.016f || u >= 0.273f && u <= 0.277f || u >= 0f && u <= 0.003f);

        /// <summary>
        /// Which way the belt runs in the texture on one face: 1 if the texture's v grows the way the belt goes, -1 if against. The top run goes
        /// forward, to the pulley, and the bottom run back. The face's corners are (up, forward) and their places along the texture.
        /// </summary>
        internal static int BeltWay(float y0, float z0, float v0, float y1, float z1, float v1, float y2, float z2, float v2)
        {
            // how fast v grows going forward, on this face
            float ay = y1 - y0, az = z1 - z0, by = y2 - y0, bz = z2 - z0;
            float aa = ay * ay + az * az, ab = ay * by + az * bz, bb = by * by + bz * bz, det = aa * bb - ab * ab;
            if (Math.Abs(det) < 1e-12f) return 0;
            var forward = (az * ((v1 - v0) * bb - (v2 - v0) * ab) + bz * ((v2 - v0) * aa - (v1 - v0) * ab)) / det;
            // the bottom run is the straight line from (0.509, -0.333) to (0.322, -0.046)
            var top = (y0 + y1 + y2) / 3f > 0.509f - ((z0 + z1 + z2) / 3f + 0.333f) * 0.652f + 0.02f;
            return Math.Sign(forward) * (top ? 1 : -1);
        }

        internal const float RearDroop = -0.06f, RearBump = 0.01f, ForkDroop = -0.07f, ForkBump = 0.02f;

        /// <summary>How far the rear arm has turned, radians, for the axle to have risen this far.</summary>
        internal static float ArmAngle(float travel) => travel / (PivotZ - AxleZ);

        /// <summary>Where a point carried by the rear arm is with the arm turned this far.</summary>
        internal static void Arm(float y, float z, float angle, out float toY, out float toZ)
        {
            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
            toY = PivotY + (y - PivotY) * cos - (z - PivotZ) * sin;
            toZ = PivotZ + (y - PivotY) * sin + (z - PivotZ) * cos;
        }

        /// <summary>
        /// Where a point of the back chain is with the arm turned: the chain swings about the gearbox sprocket to follow the axle, and is let out or
        /// drawn in the little the distance between them changes.
        /// </summary>
        internal static void ChainSwing(float y, float z, float angle, out float toY, out float toZ)
        {
            Arm(AxleY, AxleZ, angle, out var axleY, out var axleZ);
            float wasY = AxleY - GearY, wasZ = AxleZ - GearZ, nowY = axleY - GearY, nowZ = axleZ - GearZ;
            var was = (float)Math.Sqrt(wasY * wasY + wasZ * wasZ);
            var now = (float)Math.Sqrt(nowY * nowY + nowZ * nowZ);
            var along = ((y - GearY) * wasY + (z - GearZ) * wasZ) / was;
            var across = ((y - GearY) * wasZ - (z - GearZ) * wasY) / was;
            along += (now - was) * Math.Max(0f, Math.Min(1f, along / was));
            toY = GearY + (along * nowY + across * nowZ) / now;
            toZ = GearZ + (along * nowZ - across * nowY) / now;
        }

        internal enum Fork { Still, Slides, Leg }

        private const float BelowBridge = -0.45f, LegEnd = -0.6f;

        /// <summary>Where the fork's long tubes are parted, inside the sleeves round them, where it cannot be seen.</summary>
        internal const float LegSplit = -0.42f;

        /// <summary>
        /// What a piece of the front fork does, by how far up the fork it reaches (the fork mesh's own up). A leg is a tube from the axle up to
        /// the handlebars: below <see cref="LegSplit"/> it slides, above it stays. The sleeves it slides through stay.
        /// </summary>
        internal static Fork ForkPiece(float low, float high)
        {
            if (high < BelowBridge) return Fork.Slides;
            return low < LegEnd ? Fork.Leg : Fork.Still;
        }

        /// <summary>
        /// A triangle cut level at <paramref name="at"/>, its corners this far up: the corners of what is left below (or above), in order. Each is
        /// <c>t</c> of the way from one of the triangle's corners to another.
        /// </summary>
        internal static List<(int from, int to, float t)> Clip(float[] up, float at, bool below)
        {
            var left = new List<(int, int, float)>();
            for (var a = 0; a < 3; a++)
            {
                var b = (a + 1) % 3;
                bool keeps = below ? up[a] <= at : up[a] >= at, next = below ? up[b] <= at : up[b] >= at;
                if (keeps) left.Add((a, a, 0f));
                if (keeps != next) left.Add((a, b, (at - up[a]) / (up[b] - up[a])));
            }

            return left;
        }

        /// <summary>
        /// This frame's movement of a chain, held to under half a link (more than that looks like going backwards).
        /// </summary>
        internal static float Seen(float travel, float pitch) => Math.Max(-0.4f * pitch, Math.Min(0.4f * pitch, travel));
    }
}

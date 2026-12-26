using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Flight training: rings in the air round the pattern of the runway in use, for the one driving a gyrocopter near it: the next one and three after it. They follow the circuit the
    /// autopilot would fly (same runway end, side and height). Off while a survey is flown (its own rings are up) or with <c>tbm gyro rings off</c>.
    /// </summary>
    internal static class PatternRings
    {
        public static bool Enabled = true;

        /// <summary>The rings on show, the next one first (world coordinates).</summary>
        public static readonly List<GateMath.Gate> Shown = new List<GateMath.Gate>();

        private const float Reach = 700f;   // a runway this near starts them
        private const float Leave = 1200f;  // and they stay until this far from its touchdown point
        private const float Radius = 10f;
        private static Runway.Approach strip;
        private static bool has;
        private static List<PatternMath.Ring> rings;
        private static float ground, nextPick;

        public static void Tick()
        {
            Shown.Clear();
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            var gyro = me != null ? me.AttachedToEntity as EntityVGyroCopter : null;
            if (!Enabled || gyro == null || gyro.AttachedMainEntity != me || SurveyFlight.Flying)
            {
                has = false;
                return;
            }

            var pos = gyro.position;
            var forward = gyro.transform.forward;
            var flat = new Vector2(forward.x, forward.z).normalized;
            if (Time.time >= nextPick)
            {
                nextPick = Time.time + 1f;
                Pick(world, pos, flat);
            }

            if (!has || rings == null || rings.Count == 0)
            {
                return;
            }

            var first = PatternMath.Next(rings, pos.x, pos.z, flat.x, flat.y);
            for (var k = 0; k < 4 && k < rings.Count; k++)
            {
                var r = rings[(first + k) % rings.Count];
                Shown.Add(new GateMath.Gate { X = r.X, Y = ground + r.Alt, Z = r.Z, NX = r.NX, NZ = r.NZ, Ring = true, Radius = Radius });
            }

            GateMarkers.EnsureDrawer();
        }

        /// <summary>The runway end in use: the one the autopilot is flying; on the ground the one lined up with the nose; in the air the one already picked, else the one it would land on.</summary>
        private static void Pick(World world, Vector3 pos, Vector2 forward)
        {
            Runway.Approach a;
            if (!GyroAuto.PatternInUse(out a))
            {
                var onGround = pos.y - GyroAuto.StripLevel(world, pos.x, pos.z) < 3f;
                var keep = has && new Vector2(strip.TX - pos.x, strip.TZ - pos.z).magnitude < Leave;
                if (onGround)
                {
                    if (!Lined(pos, forward, out a))
                    {
                        if (!keep)
                        {
                            has = false;
                        }

                        return;
                    }
                }
                else if (keep)
                {
                    return;
                }
                else
                {
                    bool aligned, high;
                    if (!GyroAuto.RunwayChoice(world, pos, out a, out aligned, out high))
                    {
                        has = false;
                        return;
                    }
                }
            }

            if (has && a.SX == strip.SX && a.SZ == strip.SZ && a.FromStart == strip.FromStart)
            {
                return;
            }

            strip = a;
            has = true;
            int side;
            float height;
            GyroAuto.TrainingCircuit(world, a, out side, out height, out ground);
            rings = PatternMath.Rings(CircuitMath.FrameFor(a.SX, a.SZ, a.SHeading, a.Length, a.FromStart, side, a.Displace), height);
            Tbm.Log.Out($"Pattern rings: {rings.Count} round the strip at {a.SX:0} {a.SZ:0} from its {(a.FromStart ? "start" : "far")} end, {(side > 0 ? "right" : "left")}-hand, {height:0} m above it");
        }

        /// <summary>Of the runways here, the end whose take-off run the nose points down.</summary>
        private static bool Lined(Vector3 pos, Vector2 forward, out Runway.Approach best)
        {
            best = default(Runway.Approach);
            var bestD = float.MaxValue;
            foreach (var a in Runway.Approaches(pos.x, pos.z, Reach))
            {
                var heading = Mathf.Atan2(forward.x, forward.y) * Mathf.Rad2Deg;
                var d = new Vector2(a.TX - pos.x, a.TZ - pos.z).magnitude;
                if (Mathf.Abs(Mathf.DeltaAngle(heading, a.Heading)) < 60f && d < bestD)
                {
                    bestD = d;
                    best = a;
                }
            }

            return bestD < float.MaxValue;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace TunnelBoringMod
{
    /// <summary>What a bucket on an arm meets in the ground, and what it takes to move it: the same for every machine that digs.</summary>
    internal static class ArmGround
    {
        /// <summary>What of the bucket is going into the ground: the deepest of it that faces the way it is moving.</summary>
        internal struct Meeting
        {
            public SoilForce.Soil soil;
            public float buried;
            public BucketShape.Face face;
            public float down, length;   // how far that face looks down, 0 to 1, and how much of the back is in the ground
            public Point at;             // where on the bucket, as modelled: the cylinders' force is worked out there
        }

        private static bool Worse(Meeting one, Meeting than) =>
            than.soil == null || one.soil.Cohesion > than.soil.Cohesion || one.soil.Cohesion == than.soil.Cohesion && one.buried > than.buried;

        internal static string On(BucketShape.Face face) => face == BucketShape.Face.Teeth ? "at the teeth" : face == BucketShape.Face.Mouth ? "in the mouth" : "on the flat";

        /// <summary>
        /// The bucket's outline against the ground as it moves. <paramref name="from"/> and <paramref name="to"/> give where a point of
        /// the outline is in the world (Unity's), so far to one side of the middle, now and next; <paramref name="outward"/> the
        /// world's direction an outline's outward one will face.
        /// </summary>
        internal static Meeting Against(BucketShape.Sample[] shape, float halfWide, Func<Point, float, Vector3> from, Func<Point, float, Vector3> to, Func<Point, Vector3> outward)
        {
            var under = new List<float>();   // the heights of the back that looks down
            var front = new Meeting();       // the teeth or the mouth
            var back = new Meeting();
            foreach (var s in shape)
            {
                for (var k = -1; k <= 1; k++)
                {
                    var there = to(s.At, k * halfWide * 0.9f);
                    var moved = there - from(s.At, k * halfWide * 0.9f);
                    var out_ = outward(s.Out);
                    if (k == 0 && s.Face == BucketShape.Face.Back && out_.y < -0.6f) under.Add(there.y);
                    var depth = DiggerTrench.Buried(there + global::Origin.position, out var soil);
                    if (soil == null || depth < 0.02f) continue;
                    if (moved.sqrMagnitude < 1e-6f || Vector3.Dot(moved.normalized, out_) < 0.25f) continue;
                    var here = new Meeting { soil = soil, buried = depth, face = s.Face, down = Mathf.Clamp01(-out_.y), at = s.At };
                    if (s.Face == BucketShape.Face.Back) { if (Worse(here, back)) back = here; }
                    else if (Worse(here, front)) front = here;
                }
            }

            // a flat as deep as the teeth bears for them: they only go in alone when they are the lowest thing
            var met = back.soil != null && (front.soil == null || back.soil.Cohesion > front.soil.Cohesion ||
                back.soil.Cohesion == front.soil.Cohesion && back.buried >= front.buried - 0.08f) ? back : front;
            // a curved floor still puts about a third of a metre down
            var lowest = under.Count == 0 ? 0f : under.Min();
            met.length = Mathf.Max(0.3f, under.Count(y => y <= lowest + 0.1f) * 0.15f);
            return met;
        }

        /// <summary>
        /// What it takes to make that ground give: the teeth and the mouth cut it; the back cannot, and has to crush it down from under
        /// or shove it from behind.
        /// </summary>
        internal static double Need(Meeting met, double wide)
        {
            if (met.face != BucketShape.Face.Back) return SoilForce.Cut(met.soil, Mathf.Min(met.buried, 1f), wide);
            if (met.down > 0.6f) return SoilForce.Bearing(met.soil, met.buried, wide, met.length);
            return SoilForce.Side(met.soil, met.buried) * wide / SoilForce.BucketSide;
        }

        /// <summary>
        /// How far a point (Unity's) is under what is below it, leaving out the machine's own colliders and whatever
        /// <paramref name="skip"/> says; very negative over nothing.
        /// </summary>
        internal static float Sunk(Vector3 point, Transform vehicle, Transform body, Func<Vector3, bool> skip = null)
        {
            var ground = float.MinValue;
            // from a little above the point: what is under it, not a roof or a branch over it
            foreach (var hit in Physics.RaycastAll(point + Vector3.up, Vector3.down, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.point.y <= ground || hit.transform.IsChildOf(vehicle) || hit.transform.IsChildOf(body)) continue;
                if (skip != null && skip(hit.point)) continue;
                ground = hit.point.y;
            }

            var sunk = ground - point.y;
            // well under, the ray starts under the ground too and finds nothing, which would read as lifted clear: the terrain itself knows
            var buried = DiggerTrench.Buried(point + global::Origin.position, out _, false);   // blocks stop the ray where they really are
            if (buried > 0.8f && !(skip != null && skip(point))) sunk = Mathf.Max(sunk, buried);
            return sunk;
        }

        /// <summary>A body's inverse inertia in the world's axes, for <see cref="PlantMath"/>.</summary>
        internal static double[,] Inverse(Rigidbody body)
        {
            var turn = body.rotation * body.inertiaTensorRotation;
            var inverse = new double[3, 3];
            var axes = new[] { turn * Vector3.right, turn * Vector3.up, turn * Vector3.forward };
            var tensor = body.inertiaTensor;
            for (var k = 0; k < 3; k++)
            for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++) inverse[i, j] += axes[k][i] * axes[k][j] / tensor[k];
            return inverse;
        }

        internal static PlantMath.V Of(Vector3 v) => new PlantMath.V(v.x, v.y, v.z);
        internal static Vector3 Unity(PlantMath.V v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
    }
}

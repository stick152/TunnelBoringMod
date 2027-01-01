using System.Linq;
using UnityEngine;
using G = TunnelBoringMod.ExcavatorLinkage;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: one part of a machine that can bear on the ground: a bucket or a stabiliser's pad. Where it is into the ground it pushes the
    /// machine up, and holds the spot it took against being pushed or pulled along, as the excavator's bucket does.
    /// </summary>
    internal class GroundContact
    {
        private readonly Transform part, machine;
        private readonly Vector3[] ends;   // the part's outermost points, in its mesh's own space
        private Vector3[] probes;          // and where they are, in the body's
        private Vector3 anchor;
        private int touching = -1;

        private readonly float least;   // what it grips with however lightly it rests, per kilogram

        private readonly bool slides;   // a bucket: flat on the ground it has only steel's friction
        private const float Level = 0.08f, Long = 0.3f;   // metres: points this near the deepest, this far apart, are a flat

        /// <summary>It rests on a flat of itself rather than an edge or a point.</summary>
        internal bool Flat { get; private set; }
        /// <summary>What it holds by along the ground, as a share of the load on it.</summary>
        internal float Grip { get; private set; } = (float)G.GripFriction;
        /// <summary>A bucket pulled backward: its lip follows and cannot dig in.</summary>
        internal bool Trailing { get; private set; }
        /// <summary>The machine is being driven: a bucket only slides then (what its lip cuts or stalls on is not borne here).</summary>
        internal bool Driven;
        /// <summary>What it last put on the body along the ground, in the game's newtons.</summary>
        internal Vector3 Along { get; private set; }

        internal bool Touching => touching >= 0;
        /// <summary>Where it last touched (Unity's).</summary>
        internal Vector3 Point { get; private set; }
        /// <summary>It is pushing hard enough to be taking weight.</summary>
        internal bool Bearing { get; private set; }
        /// <summary>What is under it, and how far into that it is.</summary>
        internal string On { get; private set; } = "";
        private string under = "";

        /// <param name="part">What moves, with its mesh.</param>
        /// <param name="machine">The vehicle, whose own colliders are not ground.</param>
        internal GroundContact(Transform part, Transform machine, double least = 0, bool slides = false)
        {
            this.slides = slides;
            this.least = (float)least;
            this.part = part;
            this.machine = machine;
            var points = part.GetComponent<MeshFilter>().sharedMesh.vertices;
            // the furthest each way, out to the faces and corners of a box
            var ways = from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } from z in new[] { -1, 0, 1 }
                       where x != 0 || y != 0 || z != 0 select new Vector3(x, y, z);
            ends = points.Length == 0 ? points : ways.Select(w => points.OrderByDescending(p => Vector3.Dot(p, w)).First()).Distinct().ToArray();
        }

        /// <summary>Call once the part has been moved for this frame.</summary>
        internal void Probe(Transform body)
        {
            if (part == null) return;
            probes = ends.Select(p => body.InverseTransformPoint(part.TransformPoint(p))).ToArray();
        }

        /// <summary>How far the lowest point is into the ground (negative: clear), which one, and where it is.</summary>
        internal float Depth(Transform body, out int which, out Vector3 at)
        {
            which = -1;
            at = default;
            var deepest = -0.05f;
            if (probes == null) return deepest;
            for (var i = 0; i < probes.Length; i++)
            {
                var point = body.TransformPoint(probes[i]);
                var ground = float.MinValue;
                // from a little above the point: what is under it, not a roof or a branch over it
                foreach (var hit in Physics.RaycastAll(point + Vector3.up, Vector3.down, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    // ground stands still: another vehicle or a body is not something to push off
                    if (hit.point.y > ground && hit.rigidbody == null && !Growing(hit.collider.name) && !hit.transform.IsChildOf(machine) && !hit.transform.IsChildOf(body))
                    {
                        ground = hit.point.y;
                        under = hit.collider.name;
                    }
                }

                if (ground - point.y > deepest)
                {
                    deepest = ground - point.y;
                    which = i;
                    at = point;
                }
            }

            return deepest;
        }

        /// <summary>How far apart along the ground the points lie that are about as low as the lowest.</summary>
        private float Spread(Transform body, float lowest)
        {
            var low = probes.Select(body.TransformPoint).Where(p => p.y <= lowest + Level).ToList();
            var most = 0f;
            var ahead = machine.forward;
            foreach (var p in low) most = Mathf.Max(most, Mathf.Abs(Vector3.Dot(p - low[0], ahead)));
            return most;
        }

        /// <summary>A shrub, cactus or tree gives way: it is not ground.</summary>
        private static bool Growing(string name) =>
            new[] { "plant", "tree", "grass", "cactus" }.Any(word => name.StartsWith(word, System.StringComparison.OrdinalIgnoreCase));

        /// <summary>The part is cutting the ground, not resting on it.</summary>
        internal void Free()
        {
            touching = -1;
            Bearing = false;
            Along = Vector3.zero;
        }

        /// <summary>Each physics step: the push up and the hold on the ground.</summary>
        internal void Bear(Rigidbody body)
        {
            var sunk = Depth(body.transform, out var which, out var at);
            if (which < 0 || sunk <= 0f) { touching = -1; Bearing = false; Along = Vector3.zero; return; }
            var level = new Vector3(at.x, 0f, at.z);
            if (which != touching) anchor = level;
            touching = which;
            Point = at;

            var moving = body.GetPointVelocity(at);
            var up = (float)G.BearUp(body.mass, sunk, moving.y);
            var off = anchor - level;
            if (off.magnitude > G.GripSlip) anchor = level + (off = off.normalized * (float)G.GripSlip);
            // a lip or a corner digs in and holds; a flat only slides on the ground, as its steel does on that soil
            Flat = slides && Spread(body.transform, at.y) > Long;
            var along = (off * (float)G.GripStiff - new Vector3(moving.x, 0f, moving.z) * (float)G.GripDamp) * body.mass;
            // held forward is pulled back
            Trailing = slides && Vector3.Dot(along, machine.forward) > 0f;
            Grip = Flat || Trailing || slides && Driven ? (float)SoilForce.Sliding(DiggerTrench.Under(at + global::Origin.position)) : (float)G.GripFriction;
            along = Vector3.ClampMagnitude(along, Grip * Mathf.Max(up, least * body.mass));
            Bearing = up > body.mass;
            On = $"{under} {sunk:0.00}{(Flat ? " flat" : "")}{(Trailing ? " trailing" : "")}";
            Along = along;
            body.WakeUp();
            body.AddForceAtPosition(along + Vector3.up * up, at, ForceMode.Force);
        }
    }
}

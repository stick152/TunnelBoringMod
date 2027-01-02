using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the digger models are one mesh each, but their wheels are separate shells. This moves the shells inside each tyre's bounds into a
    /// mesh of their own on a pivot at the tyre's centre, turns them by the distance the vehicle travels, and yaws the front ones by the
    /// truck's steering angle; a steering wheel turns with them. Looks only: the truck's wheel colliders still do the driving, and nothing follows the suspension.
    /// </summary>
    internal class DiggerWheels : MonoBehaviour
    {
        private struct Wheel
        {
            public Transform Pivot;
            public Vector3 Axle, Up;  // the vehicle's right and up, in the pivot's parent
            public float Steers;   // times the truck's steering angle: 1 front, -1 a forklift's back, 0 neither
            public float Radius, Angle;
            public bool Drives;
            public bool Swings;                // on a front axle that swings on a pin
            public Vector3 Rest, Pin, Fore;    // its place, the pin and the vehicle's forward, in the pivot's parent
            public Vector3 King;               // and the king pin it steers about, inboard of it
        }

        private readonly List<Wheel> wheels = new List<Wheel>();
        private readonly List<Mesh> made = new List<Mesh>();
        private Transform vehicle;
        private EntityVehicle driven;
        private Vector3 last;
        private bool rearSteer;
        private float proud;
        // the steering wheel's parts, which turn about the column, and what holds the driver's hands, which turns less
        private Transform rim;
        private Vector3 rimColumn;
        private readonly List<KeyValuePair<Transform, Vector3>> helm = new List<KeyValuePair<Transform, Vector3>>();

        private const float HelmLock = 90f;   // the steering wheel at full lock
        // the hands ride the wheel this far, then it slides through them: the arms only reach its lower half
        private const float HandLock = 30f;

        /// <summary>
        /// seeds: a point inside each tyre, from the vehicle's origin (right, up, forward) with the model at rest.
        /// proud: how far a hub may stand out past its tyre's outer face and still be the wheel's.
        /// rimmed: a flat tyre on a sound rim. The tyre's true radius, how far the hub is below the tyre's top and ahead of the middle of its
        /// length, all measured off the model; dual: how far inward of each back wheel a second tyre stands (the model has none). Such wheels
        /// also ride up and down with the truck's suspension. Null: the digger's kind of sag.
        /// </summary>
        internal static DiggerWheels Split(Transform model, Transform vehicle, Vector3[] seeds, bool rearSteer = false, float proud = 0f,
            (float radius, float belowTop, float ahead, float dual)? rimmed = null)
        {
            var spinner = model.gameObject.AddComponent<DiggerWheels>();
            spinner.vehicle = vehicle;
            spinner.rearSteer = rearSteer;
            spinner.proud = proud;
            spinner.rimmed = rimmed;
            spinner.driven = vehicle.GetComponent<EntityVehicle>();
            spinner.last = vehicle.position;
            if (spinner.driven != null) machines[spinner.driven] = spinner;
            var group = model.GetComponentInChildren<LODGroup>(true);
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                try
                {
                    spinner.Cut(model, filter, group, seeds);
                }
                catch (System.Exception e)
                {
                    Tbm.Log.Out($"Digger spike wheels: {filter.name} could not be cut: {e}");
                }
            }

            return spinner;
        }

        private (float radius, float belowTop, float ahead, float dual)? rimmed;

        // the lowest the rounded back and front tyres reach below the ground, with their axles (from the vehicle's origin)
        private float rearSunk, frontSunk;
        private Vector3 rearAxle, frontAxle;

        /// <summary>
        /// Round tyres are deeper than the sagging ones: how to raise the model (and tip it forward, the back ones being deeper) so that both
        /// pairs stand on the ground. Turn first, about the front axle, then the lift.
        /// </summary>
        internal bool Stance(out Vector3 pivot, out Quaternion tip, out float lift)
        {
            pivot = new Vector3(0f, frontAxle.y, frontAxle.z);
            tip = Quaternion.identity;
            lift = frontSunk;
            var apart = frontAxle.z - rearAxle.z;
            if (apart < 0.5f) return false;
            tip = Quaternion.AngleAxis(Mathf.Asin(Mathf.Clamp((rearSunk - frontSunk) / apart, -0.2f, 0.2f)) * Mathf.Rad2Deg, Vector3.right);
            return true;
        }

        private void Cut(Transform model, MeshFilter filter, LODGroup group, Vector3[] seeds)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) return;

            var positions = MeshCopy.Positions(mesh);
            var pieces = MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f);

            var boxes = pieces.Select(piece => RestBox(model, filter, positions, piece)).ToList();

            var taken = new HashSet<int>();
            for (var w = 0; w < seeds.Length; w++)
            {
                // the pieces come largest first: the tyre is the first one holding the seed
                var tyre = boxes.FindIndex(b => b.Contains(seeds[w]));
                if (tyre < 0)
                {
                    Tbm.Log.Out($"Digger spike wheels: {filter.name}: no tyre at {seeds[w]}");
                    continue;
                }

                var limit = boxes[tyre];
                limit.Expand(0.06f);
                if (seeds[w].x < 0f) limit.min += Vector3.left * proud;
                else limit.max += Vector3.right * proud;
                // the tyres are modelled sagging, flat underneath: the axle is half the length below the top, not the middle of the outline
                var radius = Mathf.Max(0.1f, boxes[tyre].size.z / 2f);
                var axle = new Vector3(boxes[tyre].center.x, boxes[tyre].max.y - radius, boxes[tyre].center.z);
                if (rimmed is var (true_, belowTop, ahead, _))
                {
                    radius = true_;
                    axle = new Vector3(axle.x, boxes[tyre].max.y - belowTop, boxes[tyre].center.z + ahead);
                }

                var corners = new List<int>();
                var count = 0;
                for (var i = 0; i < pieces.Count; i++)
                {
                    var off = boxes[i].center - axle;
                    off.x = 0f;
                    // inside the tyre's outline, and about the axle: a part that only sits in the outline's corner stays on the body
                    if (taken.Contains(i) || off.magnitude > 0.6f * radius || !limit.Contains(boxes[i].min) || !limit.Contains(boxes[i].max)) continue;
                    taken.Add(i);
                    corners.AddRange(pieces[i].Corners);
                    count++;
                }

                var centre = Local(model, filter, axle);
                if (rimmed.HasValue)
                {
                    // the low-detail meshes aren't in even slices: they show the full one's wheel instead
                    if (rebuilt.TryGetValue(w, out var full))
                    {
                        foreach (var one in full) AlsoShow(group, renderer, one);
                        continue;
                    }
                }

                // only a sagging tyre (shorter than it is long) wants rounding: on a round one with few points the rounding dents the sidewall
                Mesh shaped;
                if (rimmed.HasValue) shaped = Reshaped(model, filter, mesh, corners, axle, centre, mesh.name + " wheel" + w);
                else
                {
                    var round = boxes[tyre].size.y < 0.95f * boxes[tyre].size.z
                        ? Rounded(model, filter, mesh, pieces[tyre].Corners, axle, radius)
                        : System.Tuple.Create<Dictionary<int, Vector3>, Dictionary<int, Vector3>>(null, null);
                    shaped = MeshCopy.Subset(mesh, corners, centre, mesh.name + " wheel" + w, round.Item1, round.Item2);
                }

                var pivot = Part(filter, renderer, group, "wheel" + w, centre, Keep(shaped));
                if (rimmed.HasValue)
                {
                    var shown = rebuilt[w] = new List<Renderer> { pivot.GetComponent<MeshRenderer>() };
                    if (seeds[w].z < 0f && rimmed.Value.dual > 0f)
                    {
                        // a twin beside it, toward the middle: a child, so it turns and rides with the outer one
                        var inward = filter.transform.InverseTransformDirection(vehicle.right) * (seeds[w].x < 0f ? rimmed.Value.dual : -rimmed.Value.dual);
                        var twin = Part(filter, renderer, group, "wheel" + w + "inner", centre + inward, shaped);
                        twin.SetParent(pivot, true);
                        shown.Add(twin.GetComponent<MeshRenderer>());
                    }
                }
                if (seeds[w].z > 0f)
                {
                    frontAxle = axle;
                    frontSunk = radius - axle.y;
                }
                else
                {
                    rearAxle = axle;
                    rearSunk = radius - axle.y;
                }

                var size = boxes[tyre].size;
                wheels.Add(new Wheel { Pivot = pivot, Axle = filter.transform.InverseTransformDirection(vehicle.right), Up = filter.transform.InverseTransformDirection(vehicle.up), Steers = rearSteer ? (seeds[w].z > 0f ? 0f : -1f) : (seeds[w].z > 0f ? 1f : 0f), Radius = radius, Drives = Drives(seeds[w].z) });
                Tbm.Log.Out($"Digger spike wheels: {filter.name} wheel {w}: {count} pieces, {corners.Count / 3} triangles, tyre {size.x:0.00} wide, {size.y:0.00} high, {size.z:0.00} long, axle ({axle.x:0.00}, {axle.y:0.00}, {axle.z:0.00})");
            }

            var rest = new List<int>();
            for (var i = 0; i < pieces.Count; i++)
            {
                if (!taken.Contains(i)) rest.AddRange(pieces[i].Corners);
            }

            filter.sharedMesh = Keep(MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name + " body"));
        }

        /// <summary>A point of a mesh as the vehicle sees it with the model at rest (right, up, forward), whatever the truck is doing now.</summary>
        internal static Vector3 Rest(Transform model, MeshFilter filter, Vector3 point)
        {
            return model.localPosition + model.localRotation * model.InverseTransformPoint(filter.transform.TransformPoint(point));
        }

        private static Bounds RestBox(Transform model, MeshFilter filter, float[] positions, MeshPieces.Piece piece)
        {
            // from the points themselves: a box round the piece's own box swells once the model is tipped
            var box = new Bounds();
            var first = true;
            foreach (var v in piece.Corners)
            {
                var at = Rest(model, filter, new Vector3(positions[v * 3], positions[v * 3 + 1], positions[v * 3 + 2]));
                if (first) box = new Bounds(at, Vector3.zero);
                else box.Encapsulate(at);
                first = false;
            }

            return box;
        }

        /// <summary>
        /// Turns the pieces that lie wholly inside a box (from the vehicle's origin, at rest) half way round the upright axis at
        /// <paramref name="axis"/>: a swivel seat. Returns how many pieces each mesh gave up.
        /// </summary>
        internal static string Turn(Transform model, Transform vehicle, Bounds limit, float axis)
        {
            var spinner = model.GetComponent<DiggerWheels>();
            if (spinner == null) return "This model has no parts to turn.";
            var counts = spinner.Lift(model, Within(limit), new Vector3(0f, limit.center.y, axis), "turned",
                (part, filter) =>
                {
                    var about = Quaternion.AngleAxis(180f, filter.transform.InverseTransformDirection(vehicle.up));
                    part.localRotation = about;
                    spinner.seat.Add(new KeyValuePair<Transform, Quaternion>(part, about));
                });
            return "Turned: " + counts + " pieces.";
        }

        // the turned seat's parts, and their turn
        private readonly List<KeyValuePair<Transform, Quaternion>> seat = new List<KeyValuePair<Transform, Quaternion>>();

        /// <summary>Swings the turned seat back the way the model has it, to the rear arm, or forward again.</summary>
        internal void SeatFacesRear(bool rear)
        {
            foreach (var part in seat)
            {
                if (part.Key != null) part.Key.localRotation = rear ? Quaternion.identity : part.Value;
            }
        }

        /// <summary>
        /// Takes the steering wheel's pieces (those wholly inside the box) off the body, to turn about the column. The centre and the column
        /// (pointing at the driver) are from the vehicle's origin, at rest.
        /// </summary>
        internal void Steering(Transform model, Bounds limit, Vector3 centre, Vector3 column)
        {
            var counts = Lift(model, Within(limit), centre, "helm",
                (part, filter) => helm.Add(new KeyValuePair<Transform, Vector3>(part, filter.transform.InverseTransformDirection(vehicle.TransformDirection(column)))));
            Tbm.Log.Out($"Digger spike steering wheel: {counts} pieces");
        }

        /// <summary>The front axle's lean, degrees, positive the right wheel up: see <see cref="SwingFrontAxle"/>.</summary>
        internal float AxleRoll;

        /// <summary>How far the drive wheels turned this frame, degrees.</summary>
        internal float DriveRoll { get; private set; }

        /// <summary>
        /// The front wheels ride an axle that swings about a pin (from the vehicle's origin, at rest), and steer about king pins
        /// <paramref name="king"/> to each side of it.
        /// </summary>
        internal void SwingFrontAxle(Transform model, Vector3 pin, float king)
        {
            for (var i = 0; i < wheels.Count; i++)
            {
                var wheel = wheels[i];
                var filter = wheel.Pivot.parent.GetComponent<MeshFilter>();
                var at = Rest(model, filter, wheel.Pivot.localPosition);
                if (at.z < pin.z - 0.5f) continue;
                wheel.King = Local(model, filter, new Vector3(at.x < pin.x ? pin.x - king : pin.x + king, at.y, at.z));
                wheel.Swings = true;
                wheel.Rest = wheel.Pivot.localPosition;
                wheel.Pin = Local(model, filter, pin);
                wheel.Fore = filter.transform.InverseTransformDirection(vehicle.forward);
                wheels[i] = wheel;
            }
        }

        /// <summary>How high the truck's two front wheels stand in its own frame, and how far apart.</summary>
        internal bool FrontHeights(out float left, out float right, out float apart)
        {
            left = right = apart = 0f;
            float leftAt = 0f, rightAt = 0f;
            var found = 0;
            foreach (var wheel in wheels)
            {
                if (!wheel.Swings || wheel.Pivot == null) continue;
                var under = Under(wheel);
                if (under == null) continue;
                under.GetWorldPose(out var at, out _);
                var seen = vehicle.InverseTransformPoint(at);
                if (seen.x < 0f)
                {
                    left = seen.y;
                    leftAt = seen.x;
                    found |= 1;
                }
                else
                {
                    right = seen.y;
                    rightAt = seen.x;
                    found |= 2;
                }
            }

            apart = rightAt - leftAt;
            return found == 3 && apart > 0.2f;
        }

        private const float PedalTravel = 0.035f;   // metres

        private sealed class Pedal
        {
            public Transform Moved;
            public Vector3 At, Down;   // in the mesh's own space: at rest, and the way to the floor
            public bool Gas;
            public float Pressed;
        }

        private readonly List<Pedal> pedals = new List<Pedal>();

        /// <summary>Takes the two pedals off the body, to go down as the driver drives or backs.</summary>
        internal void Pedals(Transform model, Bounds brake, Bounds gas)
        {
            foreach (var one in new[] { brake, gas })
            {
                var isGas = one == gas;
                var counts = Lift(model, Within(one), one.center, isGas ? "tbmGas" : "tbmBrake",
                    (part, filter) => pedals.Add(new Pedal
                    {
                        Moved = part, At = part.localPosition, Gas = isGas,
                        Down = filter.transform.InverseTransformVector(vehicle.TransformVector(new Vector3(0f, -0.6f, 0.8f) * PedalTravel)),
                    }));
                Tbm.Log.Out($"Digger spike {(isGas ? "gas" : "brake")} pedal: {counts} pieces");
            }
        }

        /// <summary><paramref name="rim"/>, a child of the vehicle at the steering wheel's centre holding the hands, to turn part of the way with it.</summary>
        internal void Hold(Transform rim, Vector3 column)
        {
            this.rim = rim;
            rimColumn = column;
        }

        private static System.Func<Bounds, bool> Within(Bounds limit)
        {
            return box => limit.Contains(box.min) && limit.Contains(box.max);
        }

        /// <summary>Moves the chosen pieces (by their bounds, at rest) into a part of their own with its origin at <paramref name="origin"/>. Returns the counts.</summary>
        internal string Lift(Transform model, System.Func<Bounds, bool> chosen, Vector3 origin, string name, System.Action<Transform, MeshFilter> place)
        {
            var counts = LiftMany(model, (box, triangles) => chosen(box) ? name : null, _ => origin, (_, part, filter) => place(part, filter));
            return string.Join(", ", counts.Select(c => c.Key + " " + (c.Value.TryGetValue(name, out var n) ? n : 0)));
        }

        /// <summary>
        /// Sorts a model's pieces (by their bounds at rest, and triangle count) into named parts, each with its own origin; a null name
        /// stays where it is. One pass over each mesh, however many parts. Returns how many pieces each mesh gave to each name.
        /// </summary>
        internal List<KeyValuePair<string, Dictionary<string, int>>> LiftMany(Transform model, System.Func<Bounds, int, string> naming,
            System.Func<string, Vector3> origin, System.Action<string, Transform, MeshFilter> place)
        {
            var group = model.GetComponentInChildren<LODGroup>(true);
            var counts = new List<KeyValuePair<string, Dictionary<string, int>>>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name.StartsWith("wheel") || filter.name.StartsWith("tbm") || filter.name == "turned" || filter.name == "helm" || filter.name == "loader" || filter.name == "rear" || filter.name == "forks") continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = filter.sharedMesh;
                if (renderer == null) continue;

                var taken = new Dictionary<string, List<int>>();
                var rest = new List<int>();
                var count = new Dictionary<string, int>();
                var positions = MeshCopy.Positions(mesh);
                foreach (var piece in MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f))
                {
                    var name = naming(RestBox(model, filter, positions, piece), piece.Triangles);
                    if (name == null)
                    {
                        rest.AddRange(piece.Corners);
                        continue;
                    }

                    if (!taken.TryGetValue(name, out var list))
                    {
                        taken[name] = list = new List<int>();
                        count[name] = 0;
                    }

                    list.AddRange(piece.Corners);
                    count[name]++;
                }

                counts.Add(new KeyValuePair<string, Dictionary<string, int>>(filter.name, count));
                if (taken.Count == 0) continue;

                foreach (var part in taken)
                {
                    var centre = Local(model, filter, origin(part.Key));
                    place(part.Key, Part(filter, renderer, group, part.Key, centre, Keep(MeshCopy.Subset(mesh, part.Value, centre, mesh.name + " " + part.Key))), filter);
                }

                filter.sharedMesh = Keep(MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name));
            }

            return counts;
        }

        /// <summary>A second copy of a part cut from <paramref name="filter"/>'s mesh, in the same place, drawn with another mesh.</summary>
        internal Transform Copy(Transform model, MeshFilter filter, Transform part, Mesh mesh, string name)
        {
            return Part(filter, filter.GetComponent<MeshRenderer>(), model.GetComponentInChildren<LODGroup>(true), name, part.localPosition, Keep(mesh));
        }

        /// <summary>The other way from Rest: a point seen from the vehicle's origin, in a mesh's own space.</summary>
        private static Vector3 Local(Transform model, MeshFilter filter, Vector3 rest)
        {
            return filter.transform.InverseTransformPoint(model.TransformPoint(Quaternion.Inverse(model.localRotation) * (rest - model.localPosition)));
        }

        /// <summary>A child of the mesh's object holding one part of it, shown at the same level of detail.</summary>
        internal static Transform Part(MeshFilter filter, MeshRenderer renderer, LODGroup group, string name, Vector3 centre, Mesh mesh)
        {
            var part = new GameObject(name).transform;
            part.gameObject.layer = filter.gameObject.layer;
            part.gameObject.tag = filter.gameObject.tag;   // the game repaints what is tagged
            part.SetParent(filter.transform, false);
            part.localPosition = centre;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = part.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials = renderer.sharedMaterials;
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            r.SetPropertyBlock(properties);
            r.shadowCastingMode = renderer.shadowCastingMode;
            if (group != null)
            {
                var lods = group.GetLODs();
                for (var l = 0; l < lods.Length; l++)
                {
                    if (lods[l].renderers.Contains(renderer)) lods[l].renderers = lods[l].renderers.Append(r).ToArray();
                }

                group.SetLODs(lods);
            }

            return part;
        }

        /// <summary>The tyre's vertices and normals with the sag taken out, in the mesh's own space.</summary>
        private System.Tuple<Dictionary<int, Vector3>, Dictionary<int, Vector3>> Rounded(Transform model, MeshFilter filter, Mesh mesh, List<int> corners, Vector3 axle, float radius)
        {
            var vertices = corners.Distinct().ToList();
            var positions = MeshCopy.Positions(mesh);
            var normals = mesh.HasVertexAttribute(VertexAttribute.Normal) ? MeshCopy.Normals(mesh) : null;
            var points = new float[vertices.Count * 3];
            for (var i = 0; i < vertices.Count; i++)
            {
                var v = vertices[i] * 3;
                var at = Rest(model, filter, new Vector3(positions[v], positions[v + 1], positions[v + 2]));
                points[i * 3] = at.x;
                points[i * 3 + 1] = at.y;
                points[i * 3 + 2] = at.z;
            }

            var stretch = TyreShape.Round(points, axle.y, axle.z, radius);
            var moved = new Dictionary<int, Vector3>();
            var turned = new Dictionary<int, Vector3>();
            for (var i = 0; i < vertices.Count; i++)
            {
                moved[vertices[i]] = Local(model, filter, new Vector3(points[i * 3], points[i * 3 + 1], points[i * 3 + 2]));
                if (normals == null) continue;
                var v = vertices[i] * 3;
                var normal = model.localRotation * model.InverseTransformDirection(filter.transform.TransformDirection(new Vector3(normals[v], normals[v + 1], normals[v + 2])));
                normal = new Vector3(normal.x / stretch[i * 2], normal.y / stretch[i * 2 + 1], normal.z).normalized;
                turned[vertices[i]] = filter.transform.InverseTransformDirection(model.TransformDirection(Quaternion.Inverse(model.localRotation) * normal));
            }

            return System.Tuple.Create(moved, turned);
        }

        private readonly Dictionary<int, List<Renderer>> rebuilt = new Dictionary<int, List<Renderer>>();   // rimmed wheels by seed

        /// <summary>Draws <paramref name="also"/> at every level of detail that draws <paramref name="renderer"/>.</summary>
        private static void AlsoShow(LODGroup group, Renderer renderer, Renderer also)
        {
            if (group == null) return;
            var lods = group.GetLODs();
            for (var l = 0; l < lods.Length; l++)
            {
                if (lods[l].renderers.Contains(renderer) && !lods[l].renderers.Contains(also)) lods[l].renderers = lods[l].renderers.Append(also).ToArray();
            }

            group.SetLODs(lods);
        }

        /// <summary>The wheel with its flat tyre replaced: see <see cref="TyreShape.Lathe"/>.</summary>
        private Mesh Reshaped(Transform model, MeshFilter filter, Mesh mesh, List<int> corners, Vector3 axle, Vector3 centre, string name)
        {
            var positions = MeshCopy.Positions(mesh);
            var points = new float[mesh.vertexCount * 3];
            foreach (var v in corners)
            {
                var at = Rest(model, filter, new Vector3(positions[v * 3], positions[v * 3 + 1], positions[v * 3 + 2]));
                points[v * 3] = at.x;
                points[v * 3 + 1] = at.y;
                points[v * 3 + 2] = at.z;
            }

            // the bus: rim within 0.42 of the axle, the tyre's texture left of u 0.295 and above v 0.85, the slice 44 degrees ahead of the top sound
            var wheel = TyreShape.Lathe(points, MeshCopy.Uvs(mesh), corners, axle.y, axle.z, 0.42f, 0.295f, 0.85f, 44f);
            var placed = new List<Vector3>();
            for (var i = 0; i < wheel.From.Count; i++)
            {
                placed.Add(Local(model, filter, new Vector3(wheel.Points[i * 3], wheel.Points[i * 3 + 1], wheel.Points[i * 3 + 2])) - centre);
            }

            var about = filter.transform.InverseTransformDirection(vehicle.right);
            var uvs = new List<Vector2>();
            for (var i = 0; i < wheel.From.Count; i++) uvs.Add(new Vector2(wheel.Uvs[i * 2], wheel.Uvs[i * 2 + 1]));
            return MeshCopy.Copies(mesh, wheel.From, uvs, placed, wheel.Turns.Select(d => Quaternion.AngleAxis(d, about)).ToList(), wheel.Triangles, name);
        }

        /// <summary>
        /// Puts a wheel where the truck's suspension has it, so its tyre is on whatever the wheel collider stands on, however the body
        /// sits on its springs.
        /// </summary>
        private void Ride(Wheel wheel, WheelCollider under)
        {
            under.GetWorldPose(out var at, out _);
            var want = vehicle.InverseTransformPoint(at).y - (under.radius - wheel.Radius);
            var have = vehicle.InverseTransformPoint(wheel.Pivot.position).y;
            wheel.Pivot.position += vehicle.up * (want - have);
        }

        private float reportAt = -1f;

        /// <summary>Once, when the vehicle has settled: where the ground and the wheels are, from the vehicle's origin.</summary>
        private void ReportRide()
        {
            if (reportAt < 0f) reportAt = Time.time + 8f;
            if (reportAt == float.MaxValue || Time.time < reportAt) return;
            reportAt = float.MaxValue;
            foreach (var wheel in wheels)
            {
                var under = Under(wheel);
                if (under == null) continue;
                under.GetWorldPose(out var at, out _);
                var ground = under.GetGroundHit(out var hit) ? vehicle.InverseTransformPoint(hit.point).y.ToString("0.000") : "none";
                Tbm.Log.Out($"Digger spike bus ride: {under.name} settled, wheel centre {vehicle.InverseTransformPoint(at).y:0.000}, ground {ground}, tyre centre drawn {vehicle.InverseTransformPoint(wheel.Pivot.position).y:0.000}");
            }
        }

        internal Mesh Keep(Mesh mesh)
        {
            made.Add(mesh);
            return mesh;
        }

        private const float AirSpin = 540f;   // degrees a second a free drive wheel turns at full throttle

        /// <summary>The front wheels drive a forklift (it steers by its back ones), the back wheels everything else.</summary>
        private bool Drives(float forwardOfOrigin) => rearSteer ? forwardOfOrigin > 0f : forwardOfOrigin <= 0f;

        private static readonly Dictionary<EntityVehicle, DiggerWheels> machines = new Dictionary<EntityVehicle, DiggerWheels>();

        internal static DiggerWheels Of(EntityVehicle vehicle) => machines.TryGetValue(vehicle, out var wheels) ? wheels : null;

        /// <summary>
        /// The truck underneath drives all its wheels. With the machine's drive wheels all off the ground, the others are given no motor:
        /// they would pull it along.
        /// </summary>
        internal void Idle(bool planted)
        {
            if (driven == null || driven.PhysicsTransform == null) return;
            if (colliders == null || colliders.Length == 0 || colliders[0] == null) colliders = driven.PhysicsTransform.GetComponentsInChildren<WheelCollider>();
            var any = false;
            foreach (var c in colliders)
            {
                if (!Drives(vehicle.InverseTransformPoint(c.transform.position).z)) continue;
                if (c.GetGroundHit(out _)) return;
                any = true;
            }

            if (!any) return;
            foreach (var c in colliders)
            {
                // planted on its arm, a trace: a wheel with none sticks where it stands
                if (!Drives(vehicle.InverseTransformPoint(c.transform.position).z)) c.motorTorque = planted ? 0.01f : 0f;
            }
        }
        private WheelCollider[] colliders;

        /// <summary>The truck's own wheel nearest a tyre of ours.</summary>
        private WheelCollider Under(Wheel wheel)
        {
            if (colliders == null || colliders.Length == 0 || colliders[0] == null)
            {
                if (driven == null || driven.PhysicsTransform == null) return null;
                colliders = driven.PhysicsTransform.GetComponentsInChildren<WheelCollider>();
            }

            var at = vehicle.InverseTransformPoint(wheel.Pivot.position);
            WheelCollider nearest = null;
            var best = float.MaxValue;
            foreach (var c in colliders)
            {
                var off = vehicle.InverseTransformPoint(c.transform.position) - at;
                off.y = 0f;
                if (off.sqrMagnitude < best)
                {
                    best = off.sqrMagnitude;
                    nearest = c;
                }
            }

            return nearest;
        }

        private void LateUpdate()
        {
            var steer = driven != null ? driven.wheelDir : 0f;   // what the game gives the truck's two front wheel colliders
            var moved = vehicle.position - last;
            last = vehicle.position;
            var forward = Vector3.Dot(moved, vehicle.forward);
            if (Mathf.Abs(forward) > 3f) forward = 0f;   // a teleport or the floating origin moving, not driving

            var rig = driven != null ? VehicleShaker.Of(driven) : null;
            var throttle = rig != null ? rig.Throttle : driven != null && driven.HasDriver && driven.movementInput != null ? Mathf.Clamp(driven.movementInput.moveForward, -1f, 1f) : 0f;
            for (var i = 0; i < wheels.Count; i++)
            {
                var wheel = wheels[i];
                // in the air only a drive wheel turns, and only for a driver asking to go
                var under = Under(wheel);
                var roll = rig != null ? rig.Spin * Time.deltaTime
                    : under != null && !under.GetGroundHit(out _)
                    ? (wheel.Drives ? throttle * AirSpin * Time.deltaTime : 0f)
                    : forward / wheel.Radius * Mathf.Rad2Deg;
                wheel.Angle = Mathf.Repeat(wheel.Angle + roll, 360f);
                // rolled about its axle first, then steered about the upright through its hub
                var swing = wheel.Swings ? Quaternion.AngleAxis(AxleRoll, wheel.Fore) : Quaternion.identity;
                var turn = Quaternion.AngleAxis(wheel.Steers * steer, wheel.Up);
                if (wheel.Swings) wheel.Pivot.localPosition = wheel.Pin + swing * (wheel.King + turn * (wheel.Rest - wheel.King) - wheel.Pin);
                wheel.Pivot.localRotation = swing * turn * Quaternion.AngleAxis(wheel.Angle, wheel.Axle);
                if (rimmed.HasValue && under != null) Ride(wheel, under);
                if (wheel.Drives) DriveRoll = roll;
                wheels[i] = wheel;
            }

            if (rimmed.HasValue) ReportRide();

            foreach (var pedal in pedals)
            {
                pedal.Pressed = Mathf.MoveTowards(pedal.Pressed, (pedal.Gas ? throttle > 0.1f : throttle < -0.1f) ? 1f : 0f, Time.deltaTime * 6f);
                if (pedal.Moved != null) pedal.Moved.localPosition = pedal.At + pedal.Down * pedal.Pressed;
            }

            if (helm.Count == 0 || driven == null) return;
            var round = steer / Mathf.Max(1f, driven.GetVehicle().SteerAngleMax) * HelmLock;
            foreach (var part in helm)
            {
                // positive about the column is clockwise as the driver sees it: a right turn
                if (part.Key != null) part.Key.localRotation = Quaternion.AngleAxis(round, part.Value);
            }

            if (rim != null) rim.localRotation = Quaternion.AngleAxis(Mathf.Clamp(round, -HandLock, HandLock), rimColumn);
        }

        private void OnDestroy()
        {
            if (!ReferenceEquals(driven, null) && Of(driven) == this) machines.Remove(driven);
            foreach (var mesh in made)
            {
                Destroy(mesh);
            }
        }
    }

    /// <summary>Copies an unreadable mesh back from the graphics card, and builds new meshes from parts of it.</summary>
    internal static class MeshCopy
    {
        internal static float[] Positions(Mesh mesh)
        {
            return Attribute(mesh, VertexAttribute.Position, out _);
        }

        internal static float[] Normals(Mesh mesh)
        {
            var values = Attribute(mesh, VertexAttribute.Normal, out var size);
            var normals = new float[mesh.vertexCount * 3];
            for (var v = 0; v < mesh.vertexCount; v++)
            {
                for (var i = 0; i < 3; i++)
                {
                    normals[v * 3 + i] = values[v * size + i];
                }
            }

            return normals;
        }

        internal static float[] Uvs(Mesh mesh)
        {
            var values = Attribute(mesh, VertexAttribute.TexCoord0, out var size);
            var uvs = new float[mesh.vertexCount * 2];
            for (var v = 0; v < mesh.vertexCount; v++)
            {
                uvs[v * 2] = values[v * size];
                uvs[v * 2 + 1] = values[v * size + 1];
            }

            return uvs;
        }

        internal static int[] Triangles(Mesh mesh)
        {
            byte[] bytes;
            using (var buffer = mesh.GetIndexBuffer())
            {
                bytes = new byte[buffer.count * buffer.stride];
                buffer.GetData(bytes);
            }

            var wide = mesh.indexFormat == IndexFormat.UInt32;
            var triangles = new List<int>();
            for (var m = 0; m < mesh.subMeshCount; m++)
            {
                var part = mesh.GetSubMesh(m);
                if (part.topology != MeshTopology.Triangles) continue;
                for (var i = part.indexStart; i < part.indexStart + part.indexCount; i++)
                {
                    triangles.Add(part.baseVertex + (wide ? System.BitConverter.ToInt32(bytes, i * 4) : System.BitConverter.ToUInt16(bytes, i * 2)));
                }
            }

            return triangles.ToArray();
        }

        /// <summary>Which submesh draws each vertex.</summary>
        private static int[] SubmeshOf(Mesh mesh)
        {
            var all = Triangles(mesh);
            var drawn = new int[mesh.vertexCount];
            var at = 0;
            for (var m = 0; m < mesh.subMeshCount; m++)
            {
                var part = mesh.GetSubMesh(m);
                if (part.topology != MeshTopology.Triangles) continue;
                for (var i = 0; i < part.indexCount; i++) drawn[all[at++]] = m;
            }

            return drawn;
        }

        /// <summary>A new mesh of the given triangle corners, with its origin moved to <paramref name="origin"/>; some vertices can be reshaped.</summary>
        internal static Mesh Subset(Mesh source, List<int> corners, Vector3 origin, string name, Dictionary<int, Vector3> moved = null, Dictionary<int, Vector3> turned = null)
        {
            var index = new Dictionary<int, int>();
            var from = new List<int>();
            var triangles = new int[corners.Count];
            for (var i = 0; i < corners.Count; i++)
            {
                if (!index.TryGetValue(corners[i], out var at))
                {
                    index[corners[i]] = at = from.Count;
                    from.Add(corners[i]);
                }

                triangles[i] = at;
            }

            var mesh = new Mesh { name = name };
            if (from.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(Pick(source, VertexAttribute.Position, from).Select((v, i) => (moved != null && moved.TryGetValue(from[i], out var at) ? at : (Vector3)v) - origin).ToList());
            if (source.HasVertexAttribute(VertexAttribute.Normal)) mesh.SetNormals(Pick(source, VertexAttribute.Normal, from).Select((v, i) => turned != null && turned.TryGetValue(from[i], out var n) ? n : (Vector3)v).ToList());
            if (source.HasVertexAttribute(VertexAttribute.Tangent)) mesh.SetTangents(Pick(source, VertexAttribute.Tangent, from));
            if (source.HasVertexAttribute(VertexAttribute.TexCoord0)) mesh.SetUVs(0, Pick(source, VertexAttribute.TexCoord0, from).Select(v => (Vector2)v).ToList());
            if (source.HasVertexAttribute(VertexAttribute.TexCoord1)) mesh.SetUVs(1, Pick(source, VertexAttribute.TexCoord1, from).Select(v => (Vector2)v).ToList());
            if (source.HasVertexAttribute(VertexAttribute.Color)) mesh.SetColors(Pick(source, VertexAttribute.Color, from).Select(v => (Color)v).ToList());
            if (source.subMeshCount == 1)
            {
                mesh.SetTriangles(triangles, 0);
            }
            else
            {
                // two materials: each triangle goes back into the submesh its first corner was drawn in
                var drawn = SubmeshOf(source);
                mesh.subMeshCount = source.subMeshCount;
                for (var m = 0; m < source.subMeshCount; m++)
                {
                    var own = new List<int>();
                    for (var i = 0; i < triangles.Length; i += 3)
                    {
                        if (drawn[corners[i]] == m) own.AddRange(new[] { triangles[i], triangles[i + 1], triangles[i + 2] });
                    }

                    mesh.SetTriangles(own, m);
                }
            }

            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A new mesh whose vertices are copies of <paramref name="source"/>'s, each put at a new place with its own texture place, and its
        /// normal and tangent turned.
        /// </summary>
        internal static Mesh Copies(Mesh source, List<int> from, List<Vector2> uvs, List<Vector3> places, List<Quaternion> turns, List<int> triangles, string name)
        {
            var mesh = new Mesh { name = name };
            if (from.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(places);
            if (source.HasVertexAttribute(VertexAttribute.Normal)) mesh.SetNormals(Pick(source, VertexAttribute.Normal, from).Select((v, i) => turns[i] * (Vector3)v).ToList());
            if (source.HasVertexAttribute(VertexAttribute.Tangent))
            {
                mesh.SetTangents(Pick(source, VertexAttribute.Tangent, from).Select((v, i) =>
                {
                    var t = turns[i] * (Vector3)v;
                    return new Vector4(t.x, t.y, t.z, v.w);
                }).ToList());
            }

            mesh.SetUVs(0, uvs);
            if (source.HasVertexAttribute(VertexAttribute.TexCoord1)) mesh.SetUVs(1, Pick(source, VertexAttribute.TexCoord1, from).Select(v => (Vector2)v).ToList());
            if (source.HasVertexAttribute(VertexAttribute.Color)) mesh.SetColors(Pick(source, VertexAttribute.Color, from).Select(v => (Color)v).ToList());
            if (source.subMeshCount == 1)
            {
                mesh.SetTriangles(triangles, 0);
            }
            else
            {
                var drawn = SubmeshOf(source);
                mesh.subMeshCount = source.subMeshCount;
                for (var m = 0; m < source.subMeshCount; m++)
                {
                    var own = new List<int>();
                    for (var i = 0; i < triangles.Count; i += 3)
                    {
                        if (drawn[from[triangles[i]]] == m) own.AddRange(new[] { triangles[i], triangles[i + 1], triangles[i + 2] });
                    }

                    mesh.SetTriangles(own, m);
                }
            }

            mesh.RecalculateBounds();
            return mesh;
        }

        private static List<Vector4> Pick(Mesh mesh, VertexAttribute attribute, List<int> vertices)
        {
            var values = Attribute(mesh, attribute, out var size);
            return vertices.Select(v => new Vector4(values[v * size], size > 1 ? values[v * size + 1] : 0f, size > 2 ? values[v * size + 2] : 0f, size > 3 ? values[v * size + 3] : 0f)).ToList();
        }

        private static float[] Attribute(Mesh mesh, VertexAttribute attribute, out int size)
        {
            var stream = mesh.GetVertexAttributeStream(attribute);
            var offset = mesh.GetVertexAttributeOffset(attribute);
            var format = mesh.GetVertexAttributeFormat(attribute);
            size = mesh.GetVertexAttributeDimension(attribute);
            var stride = mesh.GetVertexBufferStride(stream);
            var bytes = new byte[mesh.vertexCount * stride];
            using (var buffer = mesh.GetVertexBuffer(stream))
            {
                buffer.GetData(bytes);
            }

            var values = new float[mesh.vertexCount * size];
            for (var v = 0; v < mesh.vertexCount; v++)
            {
                for (var i = 0; i < size; i++)
                {
                    var at = v * stride + offset;
                    float value;
                    switch (format)
                    {
                        case VertexAttributeFormat.Float32: value = System.BitConverter.ToSingle(bytes, at + i * 4); break;
                        case VertexAttributeFormat.Float16: value = Mathf.HalfToFloat(System.BitConverter.ToUInt16(bytes, at + i * 2)); break;
                        case VertexAttributeFormat.UNorm8: value = bytes[at + i] / 255f; break;
                        case VertexAttributeFormat.SNorm8: value = Mathf.Max((sbyte)bytes[at + i] / 127f, -1f); break;
                        case VertexAttributeFormat.UNorm16: value = System.BitConverter.ToUInt16(bytes, at + i * 2) / 65535f; break;
                        case VertexAttributeFormat.SNorm16: value = Mathf.Max(System.BitConverter.ToInt16(bytes, at + i * 2) / 32767f, -1f); break;
                        default: throw new System.NotSupportedException(attribute + " is " + format);
                    }

                    values[v * size + i] = value;
                }
            }

            return values;
        }
    }
}

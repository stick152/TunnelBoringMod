using System.Collections.Generic;
using UnityEngine;
using Role = TunnelBoringMod.Truck4x4Shape.Role;

namespace TunnelBoringMod
{
    /// <summary>
    /// A trial 4x4 (<c>vehicleTbm4x4</c>, beside the vanilla one to compare with) with its underside working: both axles ride and lean with their wheels, the leaf springs bend, the shocks and
    /// radius arms follow, the knuckles and both steering bars turn with the wheels, the drive shafts spin and the exhaust shakes.
    /// The game moves the wheels up and down; the axles follow them and the wheels lean with their axle. Looks only: the driving is the game's. All figures are the model's own
    /// (right, up, forward), measured from its pieces and checked posed offline.
    /// </summary>
    internal class Truck4x4Rig : MonoBehaviour
    {
        private const string EntityName = "vehicleTbm4x4";
        private const float BodyFollows = 0.5f;   // of the ground's lift and lean, in the flex

        private const float WheelRest = 0.63f, WheelRadius = 0.64f;
        private const float FrontZ = 1.43f, RearZ = -1.425f, AxleY = 0.64f, Track = 1.197f;
        private const float ArmEnd = 0.78f, ArmLength = 0.26f, Travel = 0.3f, ShaftRatio = 3f;

        /// <summary>Work the wheels, axles, steering and body about, to be looked at standing still.</summary>
        internal static bool Flex;

        private sealed class Part
        {
            public Role Role;
            public Transform Moved;
            public Mesh Mesh;               // of a part that bends
            public Vector3[] Rest, Now;
        }

        private struct Rigid
        {
            public Quaternion Turn;
            public Vector3 Shift;
            public Vector3 this[Vector3 p] => Turn * p + Shift;
        }

        private readonly List<Part> parts = new List<Part>();
        private readonly List<Mesh> made = new List<Mesh>();
        private readonly Transform[] wheels = new Transform[4];   // front left, front right, rear left, rear right
        // where the game last had each wheel, and what was put there instead
        private readonly Vector3[] gameAt = new Vector3[4], wroteAt = new Vector3[4];
        private readonly Quaternion[] gameTurn = new Quaternion[4], wroteTurn = new Quaternion[4];
        private Vector3 bodyAt;
        private Quaternion bodyTurn;
        private bool waving;
        private Transform model;
        private EntityVehicle driven;
        private Vector3 last;
        private float shaft, shake, lowest, highest;
        private readonly float[] height = new float[4], drawn = { float.NaN, float.NaN, float.NaN, float.NaN };
        private float drawnSteer = float.NaN, drawnShaft = float.NaN;

        internal static bool Is(EntityVehicle vehicle) => EntityClass.list[vehicle.entityClass].entityClassName == EntityName;

        internal static void Appeared(EntityVehicle vehicle)
        {
            if (GameManager.IsDedicatedServer || !Is(vehicle)) return;
            try
            {
                Fit(vehicle);
            }
            catch (System.Exception e)
            {
                Tbm.Log.Out($"4x4: could not be rigged: {e}");
            }
        }

        internal static string Command(List<string> p)
        {
            if (p.Count < 2 || p[1].ToLowerInvariant() != "flex") return "tbm 4x4 flex";
            Flex = !Flex;
            return Flex ? "4x4: flexing. Run it again to stop." : "4x4: still.";
        }

        private static void Fit(EntityVehicle vehicle)
        {
            var filters = new List<MeshFilter>();
            foreach (var filter in vehicle.transform.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null && filter.sharedMesh.name.StartsWith("4X4undercarriage")) filters.Add(filter);
            }

            if (filters.Count == 0)
            {
                Tbm.Log.Out("4x4: no underside found to rig");
                return;
            }

            var model = filters[0].transform.parent;
            if (model.GetComponent<Truck4x4Rig>() != null) return;
            var rig = model.gameObject.AddComponent<Truck4x4Rig>();
            rig.model = model;
            rig.driven = vehicle;
            rig.last = vehicle.transform.position;
            foreach (var group in vehicle.transform.GetComponentsInChildren<LODGroup>(true))
            {
                for (var w = 0; w < 4; w++)
                {
                    if (group.name == "Wheel" + w) rig.wheels[w] = group.transform;
                }
            }

            rig.bodyAt = model.localPosition;
            rig.bodyTurn = model.localRotation;
            for (var w = 0; w < 4; w++)
            {
                if (rig.wheels[w] == null) continue;
                rig.gameAt[w] = rig.wroteAt[w] = rig.wheels[w].localPosition;
                rig.gameTurn[w] = rig.wroteTurn[w] = rig.wheels[w].localRotation;
            }

            foreach (var filter in filters) rig.Cut(filter, model.GetComponent<LODGroup>());
        }

        private void Cut(MeshFilter filter, LODGroup group)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) return;

            var positions = MeshCopy.Positions(mesh);
            var taken = new Dictionary<Role, List<int>>();
            var rest = new List<int>();
            foreach (var piece in MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f))
            {
                var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var hi = -lo;
                foreach (var v in piece.Corners)
                {
                    var at = new Vector3(positions[v * 3], positions[v * 3 + 1], positions[v * 3 + 2]);
                    lo = Vector3.Min(lo, at);
                    hi = Vector3.Max(hi, at);
                }

                var role = Truck4x4Shape.Match(lo.x, lo.y, lo.z, hi.x, hi.y, hi.z);
                var into = rest;
                if (role != Role.None && !taken.TryGetValue(role, out into)) taken[role] = into = new List<int>();
                into.AddRange(piece.Corners);
            }

            var found = new List<string>();
            foreach (var one in taken)
            {
                var cut = MeshCopy.Subset(mesh, one.Value, Vector3.zero, mesh.name + " " + one.Key);
                made.Add(cut);
                var part = new Part { Role = one.Key, Moved = DiggerWheels.Part(filter, renderer, group, "tbm4x4 " + one.Key, Vector3.zero, cut) };
                if (Bends(one.Key))
                {
                    part.Mesh = cut;
                    part.Rest = cut.vertices;
                    part.Now = (Vector3[])part.Rest.Clone();
                    cut.MarkDynamic();
                }

                parts.Add(part);
                found.Add(one.Key + " " + one.Value.Count / 3);
            }

            var left = MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name);
            made.Add(left);
            filter.sharedMesh = left;
            Tbm.Log.Out($"4x4: {mesh.name} triangles cut: {string.Join(", ", found)}");
        }

        private static bool Bends(Role role) =>
            role >= Role.SpringFL && role <= Role.ArmRR || role == Role.ShaftRear;

        private Rigid Axle(float left, float right, float z)
        {
            var turn = Quaternion.AngleAxis(Mathf.Atan2(right - left, 2f * Track) * Mathf.Rad2Deg, Vector3.forward);
            var pivot = new Vector3(0f, AxleY, z);
            return new Rigid { Turn = turn, Shift = pivot - turn * pivot + Vector3.up * ((left + right) / 2f) };
        }

        private void LateUpdate()
        {
            if (driven == null) return;
            var moved = driven.transform.position - last;
            last = driven.transform.position;
            var forward = Vector3.Dot(moved, driven.transform.forward);
            if (Mathf.Abs(forward) > 3f) forward = 0f;   // a teleport or the floating origin moving
            shaft = Mathf.Repeat(shaft + forward / WheelRadius * Mathf.Rad2Deg * ShaftRatio, 360f);

            var steer = driven.wheelDir;
            Recall();
            if (Flex) Wave(out steer);
            else if (waving) Still();
            for (var w = 0; w < 4; w++)
            {
                var y = wheels[w] != null ? model.InverseTransformPoint(wheels[w].position).y - WheelRest : 0f;
                height[w] = Mathf.Clamp(y, -Travel, Travel);
            }

            Lean();
            Report();

            var running = driven.HasDriver;
            shake += Time.deltaTime * 80f;
            var quake = running ? (Vector3.right * Mathf.Sin(shake) + Vector3.up * Mathf.Sin(shake * 1.37f + 1f)) * 0.0025f : Vector3.zero;

            var lifted = false;
            for (var w = 0; w < 4; w++) lifted |= !(Mathf.Abs(height[w] - drawn[w]) < 0.001f);
            var steered = !(Mathf.Abs(steer - drawnSteer) < 0.05f);
            var spun = !(Mathf.Abs(Mathf.DeltaAngle(shaft, drawnShaft)) < 0.5f);
            if (lifted) System.Array.Copy(height, drawn, 4);
            if (steered) drawnSteer = steer;
            if (spun) drawnShaft = shaft;

            var front = Axle(drawn[0], drawn[1], FrontZ);
            var rear = Axle(drawn[2], drawn[3], RearZ);
            var turn = Quaternion.AngleAxis(drawnSteer, Vector3.up);
            var slide = turn * (Vector3.forward * ArmLength) - Vector3.forward * ArmLength;
            foreach (var part in parts)
            {
                if (part.Moved == null) continue;
                switch (part.Role)
                {
                    case Role.FrontAxle:
                        Place(part, front);
                        break;
                    case Role.RearAxle:
                        Place(part, rear);
                        break;
                    case Role.KnuckleL:
                    case Role.KnuckleR:
                        // turned on the end of its arm, where the two bars meet it, and carried along with them
                        var tip = new Vector3(part.Role == Role.KnuckleL ? -ArmEnd : ArmEnd, 0.62f, 1.69f);
                        Place(part, new Rigid { Turn = front.Turn * turn, Shift = front.Turn * (tip + slide - turn * tip) + front.Shift });
                        break;
                    case Role.Tie:
                    case Role.Drag:
                        // slid across by the arms, neither stretched nor bent
                        Place(part, new Rigid { Turn = front.Turn, Shift = front.Turn * slide + front.Shift });
                        break;
                    case Role.ShaftFront:
                        var axis = Quaternion.AngleAxis(drawnShaft, new Vector3(0f, 0.27f, 1.74f));
                        var on = new Vector3(0f, 0.84f, -0.64f);
                        Place(part, new Rigid { Turn = axis, Shift = on - axis * on });
                        break;
                    case Role.Exhaust:
                        part.Moved.localPosition = quake;
                        break;
                    default:
                        if (lifted || (spun && part.Role == Role.ShaftRear)) Bend(part, front, rear);
                        break;
                }
            }
        }

        /// <summary>Takes note of where the game has put the wheels, wherever it has since the last frame.</summary>
        private void Recall()
        {
            for (var w = 0; w < 4; w++)
            {
                if (wheels[w] == null) continue;
                if (wheels[w].localPosition != wroteAt[w]) gameAt[w] = wroteAt[w] = wheels[w].localPosition;
                if (wheels[w].localRotation != wroteTurn[w]) gameTurn[w] = wroteTurn[w] = wheels[w].localRotation;
            }
        }

        /// <summary>
        /// The flex: each wheel goes up and down as if over lumps, the front ones steering, and the body heaves, rolls and pitches
        /// part of the way after them. The axles follow from where that leaves the wheels under the body, as they do on the road.
        /// </summary>
        private void Wave(out float steer)
        {
            waving = true;
            var t = Time.time * 1.5f;
            steer = 30f * Mathf.Sin(t * 0.5f);
            var lump = new float[4];
            for (var w = 0; w < 4; w++)
            {
                lump[w] = 0.18f * Mathf.Sin(t + (w == 1 || w == 2 ? Mathf.PI * 0.8f : 0f) + (w > 1 ? 1.4f : 0f));
                if (wheels[w] == null) continue;
                var at = gameAt[w];
                at.y = WheelRest + lump[w];
                wheels[w].localPosition = wroteAt[w] = at;
            }

            var heave = (lump[0] + lump[1] + lump[2] + lump[3]) / 4f;
            var roll = Mathf.Atan2((lump[1] + lump[3] - lump[0] - lump[2]) / 2f, 2f * Track) * Mathf.Rad2Deg;
            var pitch = Mathf.Atan2((lump[0] + lump[1] - lump[2] - lump[3]) / 2f, FrontZ - RearZ) * Mathf.Rad2Deg;
            // about the middle of the body; negative about the right lifts the front
            var turn = Quaternion.AngleAxis(roll * BodyFollows, Vector3.forward) * Quaternion.AngleAxis(-pitch * BodyFollows, Vector3.right);
            var middle = new Vector3(0f, 1.2f, 0f);
            model.localRotation = bodyTurn * turn;
            model.localPosition = bodyAt + bodyTurn * (middle - turn * middle + Vector3.up * (heave * BodyFollows));
        }

        /// <summary>The flex is over: the body and wheels go back where they were.</summary>
        private void Still()
        {
            waving = false;
            model.localPosition = bodyAt;
            model.localRotation = bodyTurn;
            for (var w = 0; w < 4; w++)
            {
                if (wheels[w] == null) continue;
                wheels[w].localPosition = wroteAt[w] = gameAt[w];
                wheels[w].localRotation = wroteTurn[w] = gameTurn[w];
            }
        }

        /// <summary>Wheels on a solid axle lean with it: the game stands them upright.</summary>
        private void Lean()
        {
            for (var w = 0; w < 4; w++)
            {
                if (wheels[w] == null) continue;
                var pair = w < 2 ? 0 : 2;
                var lean = Mathf.Atan2(height[pair + 1] - height[pair], 2f * Track) * Mathf.Rad2Deg;
                var turned = gameTurn[w];
                if (waving) turned = Quaternion.Euler(0f, w < 2 ? 30f * Mathf.Sin(Time.time * 0.75f) : 0f, 0f);
                var body = Quaternion.Inverse(wheels[w].parent.rotation) * model.rotation;
                wheels[w].localRotation = wroteTurn[w] = body * Quaternion.AngleAxis(lean, Vector3.forward) * turned;
            }
        }

        private static void Place(Part part, Rigid at)
        {
            part.Moved.localRotation = at.Turn;
            part.Moved.localPosition = at.Shift;
        }

        private void Bend(Part part, Rigid front, Rigid rear)
        {
            var role = part.Role;
            var side = role == Role.SpringFL || role == Role.SpringRL || role == Role.ShockFL || role == Role.ShockRL || role == Role.ArmFL || role == Role.ArmRL ? -1f : 1f;
            var ahead = role == Role.SpringFL || role == Role.SpringFR || role == Role.ShockFL || role == Role.ShockFR || role == Role.ArmFL || role == Role.ArmFR;
            var axle = ahead ? front : rear;
            var z = ahead ? 1f : -1f;
            switch (role)
            {
                case Role.SpringFL:
                case Role.SpringFR:
                case Role.SpringRL:
                case Role.SpringRR:
                    var middle = ahead ? FrontZ : RearZ;
                    var held = new Vector3(side * 0.51f, 0.77f, middle);
                    var rise = axle[held] - held;
                    for (var i = 0; i < part.Rest.Length; i++)
                    {
                        // the ends stay in their eyes, the middle goes with the axle
                        var p = part.Rest[i];
                        var end = ahead ? (p.z > middle ? 1.95f : 0.81f) : (p.z > middle ? -0.81f : -1.95f);
                        var along = (p.z - middle) / (end - middle);
                        part.Now[i] = p + rise * Mathf.Clamp01(1f - along * along);
                    }

                    break;
                case Role.ShockFL:
                case Role.ShockFR:
                case Role.ShockRL:
                case Role.ShockRR:
                    var top = new Vector3(side * 0.72f, 1.6f, z * 1.11f);
                    var foot = new Vector3(side * 0.86f, 0.79f, z * 1.46f);
                    Link(part, part.Rest, top, foot, top, axle[foot], 0.72f);
                    break;
                case Role.ShaftRear:
                    var from = new Vector3(0f, 0.835f, -0.68f);
                    var to = new Vector3(0f, 0.83f, -0.94f);
                    var spin = Quaternion.AngleAxis(drawnShaft, to - from);
                    for (var i = 0; i < part.Rest.Length; i++) part.Now[i] = from + spin * (part.Rest[i] - from);
                    Link(part, part.Now, from, to, from, rear[to], 0.6f);
                    break;
                default:
                    var pin = new Vector3(side * 0.34f, 0.94f, z * 0.17f);
                    var eye = new Vector3(side * 0.61f, 0.63f, z * 1.25f);
                    Link(part, part.Rest, pin, eye, pin, axle[eye], 0.5f);
                    break;
            }

            part.Mesh.vertices = part.Now;
            part.Mesh.RecalculateBounds();
        }

        /// <summary>
        /// A part between two joints, moved to where the joints are now: it turns to lie along them, and the points past
        /// <paramref name="split"/> of the way go with the far joint, so it slides or stretches to fit.
        /// </summary>
        private static void Link(Part part, Vector3[] source, Vector3 near, Vector3 far, Vector3 nearNow, Vector3 farNow, float split)
        {
            var along = far - near;
            var turn = Quaternion.FromToRotation(along, farNow - nearNow);
            for (var i = 0; i < source.Length; i++)
            {
                var p = source[i];
                part.Now[i] = Vector3.Dot(p - near, along) / along.sqrMagnitude > split ? farNow + turn * (p - far) : nearNow + turn * (p - near);
            }
        }

        /// <summary>The furthest the wheels have been seen from their rest, each time it grows by 5 cm.</summary>
        private void Report()
        {
            if (Flex) return;
            foreach (var h in height)
            {
                if (h > highest + 0.05f || h < lowest - 0.05f)
                {
                    highest = Mathf.Max(highest, h);
                    lowest = Mathf.Min(lowest, h);
                    Tbm.Log.Out($"4x4: wheel travel seen {lowest:0.00} to {highest:0.00} m; now {height[0]:0.00} {height[1]:0.00} {height[2]:0.00} {height[3]:0.00}");
                    return;
                }
            }
        }

        private void OnDestroy()
        {
            foreach (var mesh in made) Destroy(mesh);
        }
    }
}

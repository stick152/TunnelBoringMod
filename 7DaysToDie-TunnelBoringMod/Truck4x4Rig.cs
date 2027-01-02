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
        private const float ArmEnd = 0.78f, ArmAhead = 1.69f, KingPin = 0.98f, WheelFrontZ = 1.427f, Travel = 0.45f, ShaftRatio = 3f;
        private const float ArmEyeOut = 0.61f;

        /// <summary>Work the wheels, axles, steering and body about, to be looked at standing still.</summary>
        internal static bool Flex;

        /// <summary>Hold the body still and push up under the tyres, and let the axles answer on their springs; the strength, 0 off.</summary>
        internal static float Push;

        // one push after another: which tyres (front left, front right, rear left, rear right) and how hard each, N
        internal static readonly (string name, float[] force)[] Pushes =
        {
            ("front left", new[] { 1000f, 0f, 0f, 0f }),
            ("front right", new[] { 0f, 1000f, 0f, 0f }),
            ("rear left", new[] { 0f, 0f, 1000f, 0f }),
            ("rear right", new[] { 0f, 0f, 0f, 1000f }),
            ("both front", new[] { 3000f, 3000f, 0f, 0f }),
            ("both rear", new[] { 0f, 0f, 3000f, 3000f }),
            ("left side", new[] { 1000f, 0f, 1000f, 0f }),
            ("right side", new[] { 0f, 1000f, 0f, 1000f }),
            ("front left and rear right", new[] { 1000f, 0f, 0f, 1000f }),
            ("all four", new[] { 3000f, 3000f, 3000f, 3000f }),
        };
        private const float PushFor = 1.5f, PushEvery = 3.5f;   // seconds: held, then let go
        private AxleShake frontShake, rearShake;
        private float pushing;
        private int pushed = -1;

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
        // the inner hub of each wheel, which belongs to the knuckle or the axle and does not go round
        private readonly List<(Transform part, int wheel, Quaternion within)> hubs = new List<(Transform, int, Quaternion)>();
        private readonly List<Mesh> made = new List<Mesh>();
        private readonly Transform[] wheels = new Transform[4];   // front left, front right, rear left, rear right
        // how high the game last had each wheel, and where it was put instead
        private readonly float[] gameY = new float[4];
        private readonly Vector3[] wroteAt = new Vector3[4];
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
            var sub = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (sub == "shake")
            {
                Flex = false;
                Push = 0f;
                return VehicleShaker.Command(p, 2, "4x4");
            }

            if (sub == "push")
            {
                var strength = 1f;
                if (p.Count > 2 && !float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out strength)) return "tbm 4x4 push [strength]";
                Push = Push > 0f && p.Count < 3 ? 0f : Mathf.Clamp(strength, 0f, 5f);
                Flex = false;
                return Push > 0f ? "4x4: pushing the tyres, body held. Run it again to stop." : "4x4: still.";
            }

            if (sub == "spin")
            {
                float idle = 0f, full = 0f;
                var style = System.Globalization.NumberStyles.Float;
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                if (p.Count == 4 && float.TryParse(p[2], style, culture, out idle) && float.TryParse(p[3], style, culture, out full))
                {
                    Truck4x4Body.IdleTurns = Mathf.Clamp(idle, 0f, 100f);
                    Truck4x4Body.FullTurns = Mathf.Clamp(full, 0f, 100f);
                }
                else if (p.Count != 2) return "tbm 4x4 spin [idle full]";

                return $"4x4: blower pulley {Truck4x4Body.IdleTurns} turns a second idling, {Truck4x4Body.FullTurns} flat out.";
            }

            if (sub == "plow")
            {
                var body = Nearest();
                if (body == null) return "4x4: no trial 4x4 within 20 m.";
                return body.Plow == null ? "4x4: no plow model found." : body.Plow.Work(p.Count > 2 ? p[2].ToLowerInvariant() : "");
            }

            if (sub == "doors" || sub == "hood" || sub == "tailgate")
            {
                var word = p.Count > 2 ? p[2].ToLowerInvariant() : "";
                if (word != "" && word != "open" && word != "shut") return $"tbm 4x4 {sub} [open|shut]";
                var body = Nearest();
                return body == null ? "4x4: no trial 4x4 within 20 m." : body.Work(sub, word == "" ? (bool?)null : word == "open");
            }

            if (sub != "flex") return Usage;
            Flex = !Flex;
            Push = 0f;
            return Flex ? "4x4: flexing. Run it again to stop." : "4x4: still.";
        }

        private const string Usage = "tbm 4x4 plow <pose>, doors|hood|tailgate [open|shut], spin [idle full], or flex|push|shake [strength]";

        private static Truck4x4Body Nearest()
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer();
            Truck4x4Body best = null;
            var near = 20f * 20f;
            foreach (var body in FindObjectsOfType<Truck4x4Body>())
            {
                if (player == null) break;
                var away = (body.transform.position + Origin.position - player.position).sqrMagnitude;
                if (away >= near) continue;
                near = away;
                best = body;
            }

            return best;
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
                rig.wroteAt[w] = rig.wheels[w].localPosition;
                rig.gameY[w] = rig.wroteAt[w].y;
                rig.gameTurn[w] = rig.wroteTurn[w] = rig.wheels[w].localRotation;
            }

            foreach (var filter in filters) rig.Cut(filter, model.GetComponent<LODGroup>());
            Truck4x4Body.Fit(vehicle, model);
            for (var w = 0; w < 4; w++)
            {
                if (rig.wheels[w] == null) continue;
                foreach (var filter in rig.wheels[w].GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh != null && filter.sharedMesh.name.StartsWith("4X4truckWheels")) rig.CutHub(filter, w);
                }
            }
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

        /// <summary>
        /// Takes the inner hub out of a wheel's mesh, to be held still while the wheel turns round it. It is the piece wholly on the
        /// truck's side of the wheel's middle (the mesh's +x, on both sides of the truck) and no bigger than the hub.
        /// </summary>
        private void CutHub(MeshFilter filter, int wheel)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) return;

            var positions = MeshCopy.Positions(mesh);
            var hub = new List<int>();
            var rest = new List<int>();
            foreach (var piece in MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f))
            {
                var inner = true;
                foreach (var v in piece.Corners)
                {
                    float x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
                    inner &= x > 0.02f && Mathf.Abs(y) < 0.32f && Mathf.Abs(z) < 0.32f;
                }

                (inner ? hub : rest).AddRange(piece.Corners);
            }

            if (hub.Count == 0)
            {
                Tbm.Log.Out($"4x4: no inner hub found in {mesh.name}");
                return;
            }

            var cut = MeshCopy.Subset(mesh, hub, Vector3.zero, mesh.name + " hub");
            var left = MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name);
            made.Add(cut);
            made.Add(left);
            var part = DiggerWheels.Part(filter, renderer, wheels[wheel].GetComponent<LODGroup>(), "tbm4x4 hub", Vector3.zero, cut);
            filter.sharedMesh = left;
            hubs.Add((part, wheel, Quaternion.Inverse(wheels[wheel].rotation) * filter.transform.rotation));
        }

        private static bool Bends(Role role) =>
            role >= Role.SpringFL && role <= Role.ArmRR || role == Role.ShaftRear;

        private Rigid Axle(float left, float right, float z)
        {
            var turn = Quaternion.AngleAxis(Mathf.Atan2(right - left, 2f * Track) * Mathf.Rad2Deg, Vector3.forward);
            var pivot = new Vector3(0f, AxleY, z);
            var axle = new Rigid { Turn = turn, Shift = pivot - turn * pivot + Vector3.up * ((left + right) / 2f) };

            // The radius arms are bars of one length, so the axle swings on them: it goes fore or aft as it rises and falls,
            // and askew when one side does more than the other. Twice, because turning it askew shifts the arm eyes a little.
            var ahead = z > 0f;
            for (var pass = 0; pass < 2; pass++)
            {
                var near = Slide(axle, -1f, ahead);
                var far = Slide(axle, 1f, ahead);
                var askew = Quaternion.AngleAxis(Mathf.Asin(Mathf.Clamp((near - far) / (2f * ArmEyeOut), -1f, 1f)) * Mathf.Rad2Deg, Vector3.up);
                var middle = axle[pivot];
                axle = new Rigid { Turn = askew * axle.Turn, Shift = askew * (axle.Shift - middle) + middle + Vector3.forward * ((near + far) / 2f) };
            }

            return axle;
        }

        // a radius arm's two joints: on the chassis, and on the axle
        private static Vector3 ArmPin(float side, bool ahead) => new Vector3(side * 0.34f, 0.94f, ahead ? 0.17f : -0.17f);
        private static Vector3 ArmEye(float side, bool ahead) => new Vector3(side * ArmEyeOut, 0.63f, ahead ? 1.25f : -1.25f);

        /// <summary>How far fore (or aft, negative) the axle's eye has to go for its arm to keep its length.</summary>
        private static float Slide(Rigid axle, float side, bool ahead)
        {
            var pin = ArmPin(side, ahead);
            var eye = ArmEye(side, ahead);
            var now = axle[eye];
            var reach = (eye - pin).sqrMagnitude - (now.x - pin.x) * (now.x - pin.x) - (now.y - pin.y) * (now.y - pin.y);
            return pin.z + (ahead ? 1f : -1f) * Mathf.Sqrt(Mathf.Max(reach, 0f)) - now.z;
        }

        private void LateUpdate()
        {
            if (driven == null) return;
            var moved = driven.transform.position - last;
            last = driven.transform.position;
            var forward = Vector3.Dot(moved, driven.transform.forward);
            if (Mathf.Abs(forward) > 3f) forward = 0f;   // a teleport or the floating origin moving
            var rolled = forward / WheelRadius * Mathf.Rad2Deg + (VehicleShaker.Of(driven)?.Spin ?? 0f) * Time.deltaTime;
            shaft = Mathf.Repeat(shaft + rolled * ShaftRatio, 360f);

            var steer = driven.wheelDir;
            Recall();
            if (Flex) Wave(out steer);
            else
            {
                if (waving) Still();
                for (var w = 0; w < 4; w++) height[w] = Mathf.Clamp(wheels[w] != null ? gameY[w] - WheelRest : 0f, -Travel, Travel);
                if (Push > 0f) Shake();
                else frontShake = null;
            }

            Report();

            var running = driven.HasDriver || VehicleShaker.Of(driven) != null;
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
                        // one with its wheel: turned about the same king pin, by the same angle
                        var pin = King(part.Role == Role.KnuckleL ? -1f : 1f);
                        Place(part, new Rigid { Turn = front.Turn * turn, Shift = front.Turn * (pin - turn * pin) + front.Shift });
                        break;
                    case Role.Tie:
                        Span(part, front, turn, 0.54f);
                        break;
                    case Role.Drag:
                        Span(part, front, turn, 0.65f);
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

            Wheels(front, rear, turn);
        }

        private static Vector3 King(float side) => new Vector3(side * KingPin, AxleY, FrontZ);

        /// <summary>
        /// A bar from one knuckle's arm to the other's, its ends kept on both. The two arms' ends do not keep quite the same distance,
        /// so the bar is let out or drawn in evenly over its whole length, a few per cent, which does not show.
        /// </summary>
        private static void Span(Part part, Rigid front, Quaternion turn, float high)
        {
            var near = new Vector3(-ArmEnd, high, ArmAhead);
            var far = new Vector3(ArmEnd, high, ArmAhead);
            var left = King(-1f);
            var right = King(1f);
            var nearNow = front[left + turn * (near - left)];
            var farNow = front[right + turn * (far - right)];
            var aim = Quaternion.FromToRotation(far - near, farNow - nearNow);
            var stretch = (farNow - nearNow).magnitude / (far - near).magnitude;
            part.Moved.localScale = new Vector3(stretch, 1f, 1f);
            part.Moved.localRotation = aim;
            part.Moved.localPosition = nearNow - aim * new Vector3(near.x * stretch, near.y, near.z);
        }

        /// <summary>
        /// Puts the wheels on their axle, and the front ones on their knuckles, so neither can come apart from what carries it: the
        /// game's own stand upright and steer about their own middles. Their roll is the game's.
        /// </summary>
        private void Wheels(Rigid front, Rigid rear, Quaternion turn)
        {
            for (var w = 0; w < 4; w++)
            {
                if (wheels[w] == null) continue;
                var ahead = w < 2;
                var side = w % 2 == 0 ? -1f : 1f;
                var axle = ahead ? front : rear;
                var at = new Vector3(side * Track, WheelRest, ahead ? WheelFrontZ : RearZ);
                var steered = Quaternion.identity;
                if (ahead)
                {
                    var pin = King(side);
                    at = pin + turn * (at - pin);
                    steered = turn;
                }

                var roll = waving ? Quaternion.identity : Quaternion.Inverse(ahead ? Quaternion.AngleAxis(driven.wheelDir, Vector3.up) : Quaternion.identity) * gameTurn[w];
                var body = Quaternion.Inverse(wheels[w].parent.rotation) * model.rotation;
                wheels[w].position = model.TransformPoint(axle[at]);
                wheels[w].localRotation = body * axle.Turn * steered * roll;
                foreach (var hub in hubs)
                {
                    // the roll undone
                    if (hub.wheel == w) hub.part.localRotation = Quaternion.Inverse(hub.within) * Quaternion.Inverse(roll) * hub.within;
                }

                wroteAt[w] = wheels[w].localPosition;
                wroteTurn[w] = wheels[w].localRotation;
            }
        }

        /// <summary>Takes note of where the game has put the wheels, wherever it has since the last frame.</summary>
        private void Recall()
        {
            for (var w = 0; w < 4; w++)
            {
                if (wheels[w] == null) continue;
                if (wheels[w].localPosition != wroteAt[w]) gameY[w] = wheels[w].localPosition.y;   // the game only ever sets the height
                if (wheels[w].localRotation != wroteTurn[w]) gameTurn[w] = wroteTurn[w] = wheels[w].localRotation;
            }
        }

        /// <summary>The pushes under the tyres, on top of where the truck stands; between them the axles settle on their own.</summary>
        private void Shake()
        {
            if (frontShake == null)
            {
                frontShake = new AxleShake();
                rearShake = new AxleShake();
                pushing = 0f;
                pushed = -1;
            }

            var number = (int)(pushing / PushEvery);
            var push = Pushes[number % Pushes.Length];
            var held = pushing - number * PushEvery < PushFor ? Push : 0f;
            if (number != pushed)
            {
                pushed = number;
                var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
                if (player != null) GameManager.ShowTooltip(player, "Pushing: " + push.name);
            }

            var dt = Time.deltaTime;
            pushing += dt;
            frontShake.Step(dt, push.force[0] * held, push.force[1] * held);
            rearShake.Step(dt, push.force[2] * held, push.force[3] * held);
            height[0] += frontShake.Left;
            height[1] += frontShake.Right;
            height[2] += rearShake.Left;
            height[3] += rearShake.Right;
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
            }

            var heave = (lump[0] + lump[1] + lump[2] + lump[3]) / 4f;
            var roll = Mathf.Atan2((lump[1] + lump[3] - lump[0] - lump[2]) / 2f, 2f * Track) * Mathf.Rad2Deg;
            var pitch = Mathf.Atan2((lump[0] + lump[1] - lump[2] - lump[3]) / 2f, FrontZ - RearZ) * Mathf.Rad2Deg;
            // about the middle of the body; negative about the right lifts the front
            var turn = Quaternion.AngleAxis(roll * BodyFollows, Vector3.forward) * Quaternion.AngleAxis(-pitch * BodyFollows, Vector3.right);
            var middle = new Vector3(0f, 1.2f, 0f);
            model.localRotation = bodyTurn * turn;
            model.localPosition = bodyAt + bodyTurn * (middle - turn * middle + Vector3.up * (heave * BodyFollows));
            for (var w = 0; w < 4; w++)
            {
                if (wheels[w] == null) continue;
                var ground = new Vector3(w % 2 == 0 ? -Track : Track, WheelRest + lump[w], w < 2 ? WheelFrontZ : RearZ);
                height[w] = Mathf.Clamp(model.InverseTransformPoint(wheels[w].parent.TransformPoint(ground)).y - WheelRest, -Travel, Travel);
            }
        }

        /// <summary>The flex is over: the body goes back where it was, and the wheels follow the game again.</summary>
        private void Still()
        {
            waving = false;
            model.localPosition = bodyAt;
            model.localRotation = bodyTurn;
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
                    var pin = ArmPin(side, ahead);
                    var eye = ArmEye(side, ahead);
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
            if (Flex || Push > 0f) return;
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

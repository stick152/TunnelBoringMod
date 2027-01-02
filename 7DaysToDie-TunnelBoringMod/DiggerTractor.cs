using System.Collections.Generic;
using InControl;
using UnityEngine;
using Act = TunnelBoringMod.ShakeMath.Act;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: everything on the farm tractor that can move, beyond the wheels, steering wheel and pedals (<see cref="DiggerWheels"/>):
    /// the front axle swings on its pin with the ground, the steering cylinder follows the wheels, the drive shaft turns, the engine and
    /// its pipes shake while someone is aboard, the seat bounces, the levers move, the shackles swing and the hood lifts. Looks only.
    /// All figures are the model's own (right, up, forward), measured from its pieces.
    /// </summary>
    internal class DiggerTractor : MonoBehaviour
    {
        private sealed class Piece
        {
            public string Name;
            public Vector3 Lo, Hi;      // a piece lying wholly inside is this one
            public Vector3 Pivot;
        }

        // the smallest boxes first: the small pieces lie inside the big ones' boxes
        private static readonly Piece[] Pieces =
        {
            One("tbmLoopFrontL", -0.273f, 0.09f, 2.035f, -0.161f, 0.254f, 2.074f, new Vector3(-0.217f, 0.25f, 2.054f)),
            One("tbmLoopFrontR", 0.146f, 0.09f, 2.035f, 0.258f, 0.254f, 2.074f, new Vector3(0.202f, 0.25f, 2.054f)),
            One("tbmLoopRearL", -0.404f, 0.493f, -1.333f, -0.292f, 0.657f, -1.283f, new Vector3(-0.348f, 0.655f, -1.308f)),
            One("tbmLoopRearR", 0.282f, 0.493f, -1.333f, 0.394f, 0.657f, -1.283f, new Vector3(0.338f, 0.655f, -1.308f)),
            One("tbmLeverRange", -0.36f, 0.902f, -1.056f, -0.308f, 1.094f, -0.98f, new Vector3(-0.334f, 0.91f, -0.99f)),
            One("tbmLeverGear", -0.366f, 0.854f, -0.711f, -0.307f, 1.064f, -0.585f, new Vector3(-0.336f, 0.86f, -0.7f)),
            One("tbmLeverBrake", 0.289f, 0.859f, -1.059f, 0.371f, 1.064f, -0.684f, new Vector3(0.33f, 0.875f, -1.03f)),
            One("tbmThrottle", -0.327f, 1.084f, -0.283f, -0.024f, 1.221f, -0.196f, new Vector3(-0.03f, 1.095f, -0.206f)),
            One("tbmShaft", -0.061f, 0.223f, -1.006f, 0.061f, 0.429f, -0.347f, new Vector3(0f, 0.326f, -0.676f)),
            One("tbmSeat rail", -0.253f, 0.947f, -1.24f, 0.246f, 1.153f, -1.151f, Vector3.zero),
            One("tbmSeat", -0.215f, 0.725f, -1.147f, 0.208f, 1.359f, -0.624f, Vector3.zero),
            One("tbmCylinder", -0.473f, 0.034f, 1.575f, 0.156f, 0.173f, 1.714f, Pin),
            One("tbmHose upper", -0.027f, 0.789f, 1.095f, 0.196f, 0.929f, 1.477f, Vector3.zero),
            One("tbmHose lower", -0.193f, 0.295f, 1.097f, 0.165f, 0.436f, 1.479f, Vector3.zero),
            One("tbmHood cleaner", -0.327f, 0.816f, 0.612f, -0.017f, 1.455f, 0.923f, Hinge),
            One("tbmHood lamp L", -0.648f, 0.585f, 1.407f, -0.391f, 0.822f, 1.654f, Hinge),
            One("tbmHood lamp R", 0.39f, 0.585f, 1.407f, 0.648f, 0.822f, 1.654f, Hinge),
            One("tbmHood", -0.456f, 0.537f, 0.262f, 0.452f, 1.253f, 1.854f, Hinge),
            One("tbmAxle", -0.657f, -0.181f, 1.201f, 0.654f, 0.262f, 1.707f, Pin),
            One("tbmExhaust", -0.514f, 0.368f, 0.301f, 0.556f, 1.902f, 1.092f, Vector3.zero),
            One("tbmEngine", -0.415f, 0.124f, -0.386f, 0.409f, 1.057f, 1.34f, Vector3.zero),
        };

        private static Vector3 Pin => new Vector3(0f, 0.1f, 1.47f);       // the front axle's centre pin
        private static Vector3 Hinge => new Vector3(0f, 1.24f, 0.28f);    // the hood lifts from its back edge

        private static Piece One(string name, float x0, float y0, float z0, float x1, float y1, float z1, Vector3 pivot) =>
            new Piece { Name = name, Lo = new Vector3(x0, y0, z0), Hi = new Vector3(x1, y1, z1), Pivot = pivot };

        private const float HoodOpen = 40f, HoodSpeed = 45f;      // degrees, and degrees a second
        private const float ShaftRatio = 4f;                      // shaft turns for one of the back wheels
        private const float SwingMost = 12f;                      // the front axle, degrees each way
        private const float KingPin = 0.51f;                      // to each side of the axle's middle: the knuckles turn about these
        private const float RodEnd = 0.3f;                        // the cylinder's points further out than this ride the knuckle's arm
        // from the left king pin to the cylinder's end ahead of the axle; and from either to the tie rod's behind it
        private static readonly Vector3 CylinderArm = new Vector3(0.07f, 0f, 0.17f), TieArm = new Vector3(0f, 0f, -0.195f);
        private const float LoopLength = 0.08f, LoopMost = 45f;
        private const float HighRange = 6.5f;                     // m/s, above the ordinary top speed

        private sealed class Part
        {
            public string Name;
            public Transform Moved;
            public Vector3 At;                          // in the parent mesh's space, as are the axes
            public Vector3 Right, Up, Forward, Own;     // Own: a shaft's or column's axis
            public float Swing, SwingSpeed;             // a shackle's
            public Vector3 King;                        // a knuckle's king pin, from the part's origin; the tie rod's arm
        }

        private sealed class Rod
        {
            public Mesh Mesh;
            public Vector3[] Rest;
            public bool[] Moves;
            public Transform Frame;                     // whose space the points are in
            public Vector3 Arm;                         // from its king pin to its end, in the vehicle's frame
        }

        private readonly List<Part> parts = new List<Part>();
        private readonly List<Rod> rods = new List<Rod>();
        private Transform vehicle;
        private EntityVehicle driven;
        private DiggerWheels wheels;
        private DiggerSpike spike;
        private float shaft, roll, hood, shake, bounce, bounceSpeed, steered = float.NaN;
        private float gear, range, brake, throttleAt;
        private Vector3 last, velocity;
        private bool wasAboard;

        /// <summary>The hood stands open.</summary>
        internal bool Open;

        /// <summary><paramref name="at"/>: where the model's own origin is, seen from the vehicle's.</summary>
        internal static DiggerTractor Split(Transform model, Transform vehicle, DiggerWheels cutter, Vector3 at, DiggerSpike spike)
        {
            var it = model.gameObject.AddComponent<DiggerTractor>();
            it.vehicle = vehicle;
            it.wheels = cutter;
            it.spike = spike;
            it.driven = vehicle.GetComponent<EntityVehicle>();
            it.last = vehicle.position;
            var counts = cutter.LiftMany(model, (box, triangles) => Name(box.min - at, box.max - at),
                name => at + Find(name).Pivot,
                (name, part, filter) => it.Take(model, at, name, part, filter));
            foreach (var mesh in counts)
            {
                var found = new List<string>();
                foreach (var c in mesh.Value) found.Add(c.Key + " " + c.Value);
                Tbm.Log.Out($"Digger spike tractor: {mesh.Key}: {string.Join(", ", found)}");
            }

            cutter.SwingFrontAxle(model, at + Pin, KingPin);
            it.Headlamps(at);
            return it;
        }

        private static string Name(Vector3 lo, Vector3 hi)
        {
            const float slack = 0.03f;   // the lower levels of detail are a little different
            foreach (var p in Pieces)
            {
                if (lo.x >= p.Lo.x - slack && lo.y >= p.Lo.y - slack && lo.z >= p.Lo.z - slack && hi.x <= p.Hi.x + slack && hi.y <= p.Hi.y + slack && hi.z <= p.Hi.z + slack) return p.Name;
            }

            return null;
        }

        private static Piece Find(string name) => System.Array.Find(Pieces, p => p.Name == name);

        private void Take(Transform model, Vector3 at, string name, Transform moved, MeshFilter filter)
        {
            System.Func<Vector3, Vector3> own = v => filter.transform.InverseTransformDirection(vehicle.TransformDirection(v)).normalized;
            var part = new Part { Name = name, Moved = moved, At = moved.localPosition, Right = own(Vector3.right), Up = own(Vector3.up), Forward = own(Vector3.forward) };
            if (name == "tbmShaft") part.Own = own(new Vector3(0f, 0.182f, 0.983f));
            if (name == "tbmThrottle") part.Own = own(new Vector3(0f, 0.233f, -0.973f));
            parts.Add(part);
            if (name == "tbmCylinder") Bend(model, at, filter, moved, CylinderArm, x => x < -RodEnd);
            if (name == "tbmAxle") SplitAxle(model, at, filter, part);
        }

        /// <summary>A rod whose chosen points (by how far right of the middle) follow a knuckle's arm.</summary>
        private void Bend(Transform model, Vector3 at, MeshFilter filter, Transform moved, Vector3 arm, System.Func<float, bool> far)
        {
            var mesh = moved.GetComponent<MeshFilter>().sharedMesh;
            var points = mesh.vertices;
            var moves = new bool[points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                moves[i] = far(DiggerWheels.Rest(model, filter, moved.localPosition + points[i]).x - at.x);
            }

            rods.Add(new Rod { Mesh = mesh, Rest = points, Moves = moves, Frame = filter.transform, Arm = arm });
        }

        /// <summary>
        /// The axle is one piece by position, but its knuckles, hubs and tie rod halves only touch the beam: they share no corners with
        /// it. Takes them off it, to steer with the wheels.
        /// </summary>
        private void SplitAxle(Transform model, Vector3 at, MeshFilter filter, Part axle)
        {
            var mesh = axle.Moved.GetComponent<MeshFilter>().sharedMesh;
            var points = mesh.vertices;
            var triangles = mesh.triangles;
            var up = new int[points.Length];
            for (var i = 0; i < up.Length; i++) up[i] = i;
            int Top(int v)
            {
                while (up[v] != v) v = up[v] = up[up[v]];
                return v;
            }

            for (var i = 0; i < triangles.Length; i += 3)
            {
                up[Top(triangles[i + 1])] = Top(triangles[i]);
                up[Top(triangles[i + 2])] = Top(triangles[i]);
            }

            var seenAt = new Vector3[points.Length];
            var lo = new Dictionary<int, Vector3>();
            var hi = new Dictionary<int, Vector3>();
            foreach (var v in triangles)
            {
                var seen = seenAt[v] = DiggerWheels.Rest(model, filter, axle.Moved.localPosition + points[v]) - at;
                var top = Top(v);
                lo[top] = lo.TryGetValue(top, out var l) ? Vector3.Min(l, seen) : seen;
                hi[top] = hi.TryGetValue(top, out var h) ? Vector3.Max(h, seen) : seen;
            }

            var groups = new Dictionary<string, List<int>>();
            for (var i = 0; i < triangles.Length; i += 3)
            {
                var top = Top(triangles[i]);
                var name = AxleBit(lo[top], hi[top]);
                // the steering arms share corners with the beam, so they are told triangle by triangle
                if (name == "tbmAxle") name = ArmBit(seenAt[triangles[i]], seenAt[triangles[i + 1]], seenAt[triangles[i + 2]]);
                if (!groups.TryGetValue(name, out var list)) groups[name] = list = new List<int>();
                list.Add(triangles[i]);
                list.Add(triangles[i + 1]);
                list.Add(triangles[i + 2]);
            }

            foreach (var group in groups)
            {
                if (group.Key == "tbmAxle") continue;
                var bit = wheels.Copy(model, filter, axle.Moved, MeshCopy.Subset(mesh, group.Value, Vector3.zero, mesh.name + " " + group.Key), group.Key);
                var right = group.Key.EndsWith("R");
                var king = at + Pin + new Vector3(right ? KingPin : -KingPin, 0f, 0f);
                var offset = filter.transform.InverseTransformVector(vehicle.TransformVector(king - (at + Pin)));
                if (group.Key == "tbmTie") offset = filter.transform.InverseTransformVector(vehicle.TransformVector(TieArm));
                parts.Add(new Part { Name = group.Key, Moved = bit, At = axle.At, Right = axle.Right, Up = axle.Up, Forward = axle.Forward, King = offset });
            }

            if (groups.TryGetValue("tbmAxle", out var beam)) axle.Moved.GetComponent<MeshFilter>().sharedMesh = wheels.Keep(MeshCopy.Subset(mesh, beam, Vector3.zero, mesh.name + " beam"));
            var found = new List<string>();
            foreach (var group in groups) found.Add(group.Key + " " + group.Value.Count / 3);
            Tbm.Log.Out($"Digger spike tractor: {filter.name} axle triangles: {string.Join(", ", found)}");
        }

        /// <summary>A beam triangle that is part of a steering arm: out by an end, reaching back to the tie rod or forward to the cylinder.</summary>
        private static string ArmBit(Vector3 a, Vector3 b, Vector3 c)
        {
            var out_ = Mathf.Min(Mathf.Abs(a.x), Mathf.Min(Mathf.Abs(b.x), Mathf.Abs(c.x)));
            var back = Mathf.Min(a.z, Mathf.Min(b.z, c.z));
            var front = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            if (out_ <= 0.36f || (back >= 1.36f && front <= 1.59f)) return "tbmAxle";
            return a.x < 0f ? "tbmKnuckle L" : "tbmKnuckle R";
        }

        private static string AxleBit(Vector3 lo, Vector3 hi)
        {
            // knuckles and hubs: wholly out at an end
            if (lo.x > 0.45f) return "tbmKnuckle R";
            if (hi.x < -0.45f) return "tbmKnuckle L";
            // the tie rod, behind the axle and above it: its middle section and the two halves, in more bits at a distance
            if (lo.z > 1.18f && hi.z < 1.36f && lo.y > 0.01f && hi.y < 0.19f && lo.x > -0.5f && hi.x < 0.5f) return "tbmTie";

            return "tbmAxle";
        }

        /// <summary>The truck's headlights, still where its own lamps were: move them to the tractor's.</summary>
        private void Headlamps(Vector3 at)
        {
            var mesh = driven != null ? driven.GetVehicle().GetMeshTransform() : null;
            var lights = mesh != null ? mesh.Find("M/HeadLights/Lights") ?? mesh.Find("HeadLights/Lights") : null;
            if (lights == null)
            {
                Tbm.Log.Out("Digger spike tractor: no headlights found to move");
                return;
            }

            var found = lights.GetComponentsInChildren<Light>(true);
            foreach (var light in found)
            {
                var side = vehicle.InverseTransformPoint(light.transform.position).x;
                light.transform.position = vehicle.TransformPoint(at + new Vector3(side < -0.05f ? -0.52f : side > 0.05f ? 0.52f : 0f, 0.7f, 1.68f));
            }

            Tbm.Log.Out($"Digger spike tractor: {found.Length} headlights moved to the lamps");
        }

        private void Update()
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            var aboard = player != null && driven != null && player.AttachedToEntity == driven;
            if (aboard)
            {
                var ui = LocalPlayerUI.GetUIForPlayer(player);
                var free = ui != null && !ui.windowManager.IsInputActive() && !ui.windowManager.IsModalWindowOpen();
                if (free && (Input.GetKeyDown(KeyCode.Backslash) || InputManager.ActiveDevice.DPadRight.WasPressed))
                {
                    Open = !Open;
                    GameManager.ShowTooltip(player, Open ? "Hood: open" : "Hood: shut");
                }
            }

            wasAboard = aboard;
        }

        private void LateUpdate()
        {
            var dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f || driven == null) return;

            // how the body is speeding up, from where it was; a jump is a teleport or the floating origin
            var moved = vehicle.position - last;
            last = vehicle.position;
            var now = moved.sqrMagnitude > 9f ? velocity : moved / dt;
            var push = (now - velocity) / dt;
            velocity = now;
            var forwardPush = Mathf.Clamp(Vector3.Dot(push, vehicle.forward), -20f, 20f);
            var upPush = Mathf.Clamp(Vector3.Dot(push, vehicle.up), -20f, 20f);
            var speed = Vector3.Dot(now, vehicle.forward);

            var rig = VehicleShaker.Of(driven);
            var running = driven.HasDriver || rig != null;
            var throttle = driven.HasDriver && driven.movementInput != null ? Mathf.Clamp(driven.movementInput.moveForward, -1f, 1f) : 0f;
            if (rig != null)
            {
                // as if it were going, forwards and back: the levers, the seat and the shackles all answer
                throttle = Mathf.Sign(rig.Spin) * rig.Throttle;
                speed = rig.Spin / 36f;
                forwardPush = 8f * Mathf.Sin(Time.time * 3f);
                upPush = 5f * Mathf.Sin(Time.time * 7f);
            }

            // the front axle lies as its two wheels stand, about the pin
            var lean = 0f;
            if (wheels.FrontHeights(out var left, out var right, out var apart)) lean = Mathf.Clamp(Mathf.Atan2(right - left, apart) * Mathf.Rad2Deg, -SwingMost, SwingMost);
            roll = Mathf.MoveTowards(roll, lean, 60f * dt);
            wheels.AxleRoll = roll;

            shaft = Mathf.Repeat(shaft + wheels.DriveRoll * ShaftRatio, 360f);
            hood = Mathf.MoveTowards(hood, Open || rig?.Open(Act.Hood) == true ? HoodOpen : 0f, HoodSpeed * dt);
            shake += dt * (11f + 6f * Mathf.Abs(throttle)) * 2f * Mathf.PI;
            var quake = running ? 0.0025f + 0.0025f * Mathf.Abs(throttle) : 0f;

            // a sprung seat
            bounceSpeed += (-144f * bounce - 8.4f * bounceSpeed - upPush) * dt;
            bounce = Mathf.Clamp(bounce + bounceSpeed * dt, -0.05f, 0.05f);

            gear = Mathf.MoveTowards(gear, throttle > 0.1f ? 12f : throttle < -0.1f ? -12f : 0f, 90f * dt);
            range = Mathf.MoveTowards(range, Mathf.Abs(speed) > HighRange ? 14f : 0f, 90f * dt);
            brake = Mathf.MoveTowards(brake, running ? 0f : -16f, 60f * dt);
            throttleAt = Mathf.MoveTowards(throttleAt, Mathf.Abs(throttle) * -18f, 60f * dt);

            foreach (var part in parts)
            {
                if (part.Moved == null) continue;
                var rattle = (part.Right * Mathf.Sin(shake) + part.Up * Mathf.Sin(shake * 1.37f + 1f)) * quake;
                switch (part.Name)
                {
                    case "tbmAxle":
                    case "tbmCylinder":
                        part.Moved.localRotation = Quaternion.AngleAxis(roll, part.Forward);
                        break;
                    case "tbmTie":
                        // slid across by the knuckles' arms, and leaning with the axle
                        var tilt = Quaternion.AngleAxis(roll, part.Forward);
                        var swung = Quaternion.AngleAxis(driven.wheelDir, part.Up);
                        part.Moved.localPosition = part.At + tilt * (swung * part.King - part.King);
                        part.Moved.localRotation = tilt;
                        break;
                    case "tbmKnuckle L":
                    case "tbmKnuckle R":
                        // turned about its king pin, and leaning with the axle
                        var lie = Quaternion.AngleAxis(roll, part.Forward);
                        var turn = Quaternion.AngleAxis(driven.wheelDir, part.Up);
                        part.Moved.localPosition = part.At + lie * (part.King - turn * part.King);
                        part.Moved.localRotation = lie * turn;
                        break;
                    case "tbmShaft":
                        part.Moved.localRotation = Quaternion.AngleAxis(shaft, part.Own);
                        break;
                    case "tbmEngine":
                    case "tbmExhaust":
                        part.Moved.localPosition = part.At + rattle;
                        break;
                    case "tbmHose upper":
                    case "tbmHose lower":
                        part.Moved.localPosition = part.At + rattle * 0.5f;
                        break;
                    case "tbmSeat":
                    case "tbmSeat rail":
                        part.Moved.localPosition = part.At + part.Up * bounce;
                        break;
                    case "tbmLeverGear":
                        part.Moved.localRotation = Quaternion.AngleAxis(gear, part.Right);
                        break;
                    case "tbmLeverRange":
                        part.Moved.localRotation = Quaternion.AngleAxis(range, part.Right);
                        break;
                    case "tbmLeverBrake":
                        part.Moved.localRotation = Quaternion.AngleAxis(brake, part.Right);
                        break;
                    case "tbmThrottle":
                        part.Moved.localRotation = Quaternion.AngleAxis(throttleAt, part.Own);
                        break;
                    default:
                        if (part.Name.StartsWith("tbmHood"))
                        {
                            // negative about the right lifts the front
                            part.Moved.localRotation = Quaternion.AngleAxis(-hood, part.Right);
                            part.Moved.localPosition = part.At + rattle * 0.4f;
                        }
                        else if (part.Name.StartsWith("tbmLoop"))
                        {
                            Dangle(part, dt, forwardPush, upPush);
                        }

                        break;
                }
            }

            Steer();

            // the driver rides the seat
            if (wasAboard && spike.Seat.HasValue && GameManager.Instance?.World?.GetPrimaryPlayer() is EntityPlayerLocal player && player.AttachedToEntity == driven)
            {
                player.ModelTransform.localPosition = spike.Seat.Value + Vector3.up * bounce;
            }
        }

        /// <summary>A shackle hangs from its top, swung by the body's speeding up and stopped by what is behind it.</summary>
        private static void Dangle(Part part, float dt, float forwardPush, float upPush)
        {
            var front = part.Name.StartsWith("tbmLoopFront");
            var angle = part.Swing * Mathf.Deg2Rad;
            var speed = part.SwingSpeed;
            var out_ = front ? -1f : 1f;   // away from the body: positive about the right is backward
            for (var i = 0; i < 4; i++)
            {
                speed += (-9.81f / LoopLength * Mathf.Sin(angle) - 3f * speed + (forwardPush + out_ * 0.3f * Mathf.Abs(upPush)) / LoopLength) * dt / 4f;
                angle += speed * dt / 4f;
                var held = front ? Mathf.Clamp(angle, -LoopMost * Mathf.Deg2Rad, 0f) : Mathf.Clamp(angle, 0f, LoopMost * Mathf.Deg2Rad);
                if (held != angle) speed = -0.3f * speed;
                angle = held;
            }

            part.Swing = angle * Mathf.Rad2Deg;
            part.SwingSpeed = speed;
            part.Moved.localRotation = Quaternion.AngleAxis(part.Swing, part.Right);
        }

        /// <summary>The cylinder's rod goes out and in with the left knuckle's arm.</summary>
        private void Steer()
        {
            var steer = driven.wheelDir;
            if (Mathf.Approximately(steer, steered)) return;
            steered = steer;
            foreach (var c in rods)
            {
                if (c.Mesh == null || c.Frame == null) continue;
                var by = Quaternion.AngleAxis(steer, Vector3.up) * c.Arm - c.Arm;   // in the vehicle's own frame
                var shift = c.Frame.InverseTransformVector(vehicle.TransformVector(by));
                var points = (Vector3[])c.Rest.Clone();
                for (var i = 0; i < points.Length; i++)
                {
                    if (c.Moves[i]) points[i] += shift;
                }

                c.Mesh.vertices = points;
                c.Mesh.RecalculateBounds();
            }
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Piece = TunnelBoringMod.Truck4x4Engine.Piece;
using Act = TunnelBoringMod.ShakeMath.Act;

namespace TunnelBoringMod
{
    /// <summary>
    /// The top half of the trial 4x4: doors, hood and tailgate that open, and the supercharger's pulleys and throttle plates working. The plow is <see cref="Truck4x4Plow"/>. A door also swings
    /// open as someone gets in or out on its side. Under the hood sits the game's loose car engine. Looks only.
    /// </summary>
    internal class Truck4x4Body : MonoBehaviour
    {
        private const float DoorOpen = 65f, HoodOpen = 45f, GateOpen = 90f;   // degrees
        private const float DoorSpeed = 110f, HoodSpeed = 40f, GateSpeed = 110f;   // degrees a second
        private const float DoorFor = 1.4f;   // seconds a door stays open as someone gets in or out
        private const float HoodOff = 0.6f, HoodOffFor = 1f;   // the blower's hood: how far it is lifted before it is set aside, m and s
        private const float ShutPlate = 75f, OpenPlate = -15f;   // throttle plates, from as modelled
        // blower pulley, turns a second, idling and flat out. A real one does some 12 to 80, which on screen would seem to crawl or run backwards;
        // set to be judged by eye, with tbm 4x4 spin
        internal static float IdleTurns = 10f, FullTurns = 25f;

        // hinge lines, in the model's own metres, from the model's hinge pieces
        private static readonly Vector3 DoorHingeL = new Vector3(-0.835f, 1.5f, 0.771f), DoorHingeR = new Vector3(0.835f, 1.5f, 0.771f);
        private static readonly Vector3 HoodHinge = new Vector3(0f, 1.866f, 0.825f);

        // the loose car engine of the game's car parts: 80% of its size, its top just under the hood and under the blower's base,
        // its crank pulley forward, behind the blower's lower one
        private const string EngineBlock = "decoCarMotorFlat";
        private const float EngineSize = 0.8f;
        private static readonly Vector3 EngineAt = new Vector3(-0.002f, 1.351f, 1.146f);

        internal bool DoorsOpen, HoodIsOpen, GateIsOpen;
        internal Truck4x4Plow Plow;
        private Transform engine;
        private float quake;

        private EntityVehicle driven;
        private Transform gate;
        private bool gateMoving, gateDown;
        private readonly List<Transform> leftDoor = new List<Transform>(), rightDoor = new List<Transform>(), hood = new List<Transform>();
        private readonly List<Transform> blowerHood = new List<Transform>(), plates = new List<Transform>(), blower = new List<Transform>(), crank = new List<Transform>();
        private readonly List<Mesh> made = new List<Mesh>();
        private readonly float[] doorAt = new float[2], doorFor = new float[2];
        private readonly bool[] sat = new bool[2];
        private float hoodAt, liftAt, plate = ShutPlate, turned;

        internal static void Fit(EntityVehicle vehicle, Transform model)
        {
            var body = model.gameObject.AddComponent<Truck4x4Body>();
            body.driven = vehicle;
            body.gate = model.Find("TailGate");
            var group = model.GetComponent<LODGroup>();
            var bodies = new List<MeshFilter>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                if (mesh.name.StartsWith("4X4doorL")) body.leftDoor.Add(filter.transform);
                else if (mesh.name.StartsWith("4X4doorR")) body.rightDoor.Add(filter.transform);
                else if (mesh.name.StartsWith("4X4hood"))
                {
                    var all = new List<int>(MeshCopy.Triangles(mesh));
                    filter.sharedMesh = body.Lined(MeshCopy.Subset(mesh, all, Vector3.zero, mesh.name));
                    body.hood.Add(filter.transform);
                }
                else if (mesh.name.StartsWith("4X4superChargher")) body.Cut(filter, group);
                else if (mesh.name.StartsWith("4X4body")) bodies.Add(filter);
                else if (mesh.name.StartsWith("4X4plow"))
                {
                    if (body.Plow == null) body.Plow = model.gameObject.AddComponent<Truck4x4Plow>();
                    body.Plow.Cut(filter, group);
                }
            }

            if (body.Plow != null)
            {
                body.Plow.Drive(vehicle);
                foreach (var filter in bodies) body.Plow.CutBumper(filter, group);
            }

            body.PutEngine(group, model);
            Swing(body.plates, new Vector3(0f, Truck4x4Engine.ThrottleY, Truck4x4Engine.ThrottleZ), Vector3.right, ShutPlate);
            for (var seat = 0; seat < 2; seat++) body.sat[seat] = vehicle.GetAttached(seat) != null;
            Tbm.Log.Out($"4x4: doors {body.leftDoor.Count}+{body.rightDoor.Count}, hood {body.hood.Count}, tailgate {(body.gate != null ? 1 : 0)}, " +
                        $"blower hood {body.blowerHood.Count}, throttle {body.plates.Count}, pulleys {body.blower.Count}+{body.crank.Count}");
        }

        /// <summary>The engine's three levels of detail, copied from the block's model into the truck's own.</summary>
        private void PutEngine(LODGroup group, Transform model)
        {
            var block = Block.GetBlockByName(EngineBlock);
            var prefab = block != null ? DataLoader.LoadAsset<Transform>(block.Properties.GetString("Model")) : null;
            if (prefab == null || group == null)
            {
                Tbm.Log.Out("4x4: no engine model found");
                return;
            }

            engine = new GameObject("tbm4x4 engine").transform;
            engine.SetParent(model, false);
            engine.localPosition = EngineAt;
            engine.localScale = Vector3.one * EngineSize;
            var body = model.GetComponentInChildren<MeshRenderer>(true);
            var lods = group.GetLODs();
            for (var l = 0; l < 3; l++)
            {
                var from = prefab.Find("LOD" + l);
                var filter = from != null ? from.GetComponent<MeshFilter>() : null;
                var renderer = from != null ? from.GetComponent<MeshRenderer>() : null;
                if (filter == null || renderer == null) continue;

                var part = new GameObject("LOD" + l);
                part.layer = body != null ? body.gameObject.layer : model.gameObject.layer;
                part.transform.SetParent(engine, false);
                part.transform.localPosition = from.localPosition;
                part.transform.localRotation = from.localRotation;
                part.transform.localScale = from.localScale;
                part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var drawn = part.AddComponent<MeshRenderer>();
                drawn.sharedMaterials = renderer.sharedMaterials;
                if (l < lods.Length) lods[l].renderers = lods[l].renderers.Append(drawn).ToArray();
            }

            group.SetLODs(lods);
        }

        private void Cut(MeshFilter filter, LODGroup group)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) return;

            var positions = MeshCopy.Positions(mesh);
            var taken = new Dictionary<Piece, List<int>>();
            var rest = new List<int>();
            List<int> Into(Piece piece)
            {
                if (piece == Piece.Still) return rest;
                if (!taken.TryGetValue(piece, out var list)) taken[piece] = list = new List<int>();
                return list;
            }

            foreach (var found in MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f))
            {
                var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var hi = -lo;
                foreach (var v in found.Corners)
                {
                    var at = new Vector3(positions[v * 3], positions[v * 3 + 1], positions[v * 3 + 2]);
                    lo = Vector3.Min(lo, at);
                    hi = Vector3.Max(hi, at);
                }

                var piece = Truck4x4Engine.Match(lo.x, lo.y, lo.z, hi.x, hi.y, hi.z);
                var corners = new List<int>(found.Corners);
                if (piece != Piece.BeltAndPulley)
                {
                    Into(piece).AddRange(corners);
                    continue;
                }

                // three corners to a triangle: those all near the pulley's middle are the pulley, the others the belt
                for (var i = 0; i + 2 < corners.Count; i += 3)
                {
                    var round = true;
                    for (var k = 0; k < 3; k++)
                    {
                        float dx = positions[corners[i + k] * 3] - Truck4x4Engine.PulleyX, dy = positions[corners[i + k] * 3 + 1] - Truck4x4Engine.PulleyY;
                        round &= dx * dx + dy * dy <= Truck4x4Engine.PulleyRadius * Truck4x4Engine.PulleyRadius;
                    }

                    Into(round ? Piece.BeltAndPulley : Piece.Still).AddRange(corners.GetRange(i, 3));
                }
            }

            foreach (var one in taken)
            {
                var cut = MeshCopy.Subset(mesh, one.Value, Vector3.zero, mesh.name + " " + one.Key);
                if (one.Key == Piece.Hood) cut = Lined(cut);
                else made.Add(cut);
                var part = DiggerWheels.Part(filter, renderer, group, "tbm4x4 " + one.Key, Vector3.zero, cut);
                (one.Key == Piece.Hood ? blowerHood : one.Key == Piece.Butterfly ? plates : one.Key == Piece.BlowerPulley ? blower : crank).Add(part);
            }

            var left = MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name);
            made.Add(left);
            filter.sharedMesh = left;
        }

        /// <summary>
        /// The mesh given an inside: the model's hood is a single skin, not there at all seen from underneath. Every triangle gets a twin that faces
        /// the other way, with the same piece of the texture.
        /// </summary>
        private Mesh Lined(Mesh mesh)
        {
            var count = mesh.vertexCount;
            var lined = new Mesh { name = mesh.name, indexFormat = count * 2 > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : mesh.indexFormat };
            lined.vertices = Twice(mesh.vertices, v => v);
            if (mesh.normals.Length == count) lined.normals = Twice(mesh.normals, n => -n);
            if (mesh.tangents.Length == count) lined.tangents = Twice(mesh.tangents, t => new Vector4(t.x, t.y, t.z, -t.w));
            if (mesh.uv.Length == count) lined.uv = Twice(mesh.uv, v => v);
            if (mesh.uv2.Length == count) lined.uv2 = Twice(mesh.uv2, v => v);
            if (mesh.colors32.Length == count) lined.colors32 = Twice(mesh.colors32, c => c);
            lined.subMeshCount = mesh.subMeshCount;
            for (var m = 0; m < mesh.subMeshCount; m++)
            {
                var front = mesh.GetTriangles(m);
                var both = new int[front.Length * 2];
                front.CopyTo(both, 0);
                for (var i = 0; i < front.Length; i += 3)
                {
                    both[front.Length + i] = front[i] + count;
                    both[front.Length + i + 1] = front[i + 2] + count;
                    both[front.Length + i + 2] = front[i + 1] + count;
                }

                lined.SetTriangles(both, m);
            }

            lined.RecalculateBounds();
            Destroy(mesh);
            made.Add(lined);
            return lined;
        }

        private static T[] Twice<T>(T[] of, System.Func<T, T> other) => of.Concat(of.Select(other)).ToArray();

        /// <summary><c>tbm 4x4 doors|hood|tailgate [open|shut]</c>.</summary>
        internal string Work(string what, bool? open)
        {
            switch (what)
            {
                case "doors":
                    DoorsOpen = open ?? !DoorsOpen;
                    return DoorsOpen ? "4x4: doors open." : "4x4: doors shut.";
                case "hood":
                    HoodIsOpen = open ?? !HoodIsOpen;
                    var blown = blowerHood.Count > 0 && blowerHood[0].gameObject.transform.parent.gameObject.activeInHierarchy;
                    if (blown) return HoodIsOpen ? "4x4: hood lifted off the blower." : "4x4: hood back on.";
                    return HoodIsOpen ? "4x4: hood up." : "4x4: hood down.";
                default:
                    GateIsOpen = open ?? !GateIsOpen;
                    gateMoving = true;
                    return GateIsOpen ? "4x4: tailgate down." : "4x4: tailgate up.";
            }
        }

        private void LateUpdate()
        {
            if (driven == null) return;
            var dt = Time.deltaTime;
            var rig = VehicleShaker.Of(driven);

            for (var seat = 0; seat < 2; seat++)
            {
                var now = driven.GetAttached(seat) != null;
                if (now != sat[seat]) doorFor[seat] = DoorFor;
                sat[seat] = now;
                doorFor[seat] -= dt;
                var was = doorAt[seat];
                doorAt[seat] = Mathf.MoveTowards(was, DoorsOpen || doorFor[seat] > 0f || rig?.Open(Act.Doors) == true ? DoorOpen : 0f, DoorSpeed * dt);
                // the driver sits on the left; a left door opens by turning one way about its hinge, a right one the other
                if (doorAt[seat] != was) Swing(seat == 0 ? leftDoor : rightDoor, seat == 0 ? DoorHingeL : DoorHingeR, Vector3.up, seat == 0 ? doorAt[seat] : -doorAt[seat]);
            }

            var hoodUp = HoodIsOpen || rig?.Open(Act.Hood) == true;
            var hoodWas = hoodAt;
            hoodAt = Mathf.MoveTowards(hoodAt, hoodUp ? HoodOpen : 0f, HoodSpeed * dt);
            if (hoodAt != hoodWas) Swing(hood, HoodHinge, Vector3.right, -hoodAt);

            // round the blower no hinge would do: it is lifted straight up and set aside
            var liftWas = liftAt;
            liftAt = Mathf.MoveTowards(liftAt, hoodUp ? 1f : 0f, dt / HoodOffFor);
            if (liftAt != liftWas)
            {
                foreach (var part in blowerHood)
                {
                    part.localPosition = Vector3.up * (HoodOff * Mathf.SmoothStep(0f, 1f, liftAt));
                    part.gameObject.SetActive(liftAt < 1f);
                }
            }

            var down = GateIsOpen || rig?.Open(Act.Tailgate) == true;
            gateMoving |= down != gateDown;
            gateDown = down;
            if (gateMoving && gate != null)
            {
                var to = Quaternion.Euler(down ? -GateOpen : 0f, 0f, 0f);
                gate.localRotation = Quaternion.RotateTowards(gate.localRotation, to, GateSpeed * dt);
                gateMoving = Quaternion.Angle(gate.localRotation, to) > 0.01f;
            }

            Engine(dt);
        }

        private void Engine(float dt)
        {
            var rig = VehicleShaker.Of(driven);
            var running = rig != null || driven.HasDriver && driven.IsEngineRunning;
            var input = driven.movementInput;
            var pedal = rig != null ? rig.Throttle : running && input != null ? Mathf.Clamp01(Mathf.Abs(input.moveForward)) : 0f;

            var was = plate;
            plate = Mathf.MoveTowards(plate, Mathf.Lerp(ShutPlate, OpenPlate, pedal), 400f * dt);
            if (plate != was) Swing(plates, new Vector3(0f, Truck4x4Engine.ThrottleY, Truck4x4Engine.ThrottleZ), Vector3.right, plate);

            if (engine != null)
            {
                // a running engine trembles on its mounts
                quake += dt * 70f;
                engine.localPosition = EngineAt + (running ? new Vector3(Mathf.Sin(quake), Mathf.Sin(quake * 1.41f), 0f) * Mathf.Lerp(0.002f, 0.004f, pedal) : Vector3.zero);
            }

            if (!running) return;
            turned = Mathf.Repeat(turned + Mathf.Lerp(IdleTurns, FullTurns, pedal) * 360f * dt, 360f * 97f);
            Swing(blower, new Vector3(Truck4x4Engine.BlowerX, Truck4x4Engine.BlowerY, 0f), Vector3.forward, Mathf.Repeat(turned, 360f));
            // the belt takes both round at one rim speed, so the small one goes the faster
            Swing(crank, new Vector3(Truck4x4Engine.PulleyX, Truck4x4Engine.PulleyY, 0f), Vector3.forward, Mathf.Repeat(turned * 0.092f / 0.0485f, 360f));
        }

        /// <summary>Turns parts about a line through <paramref name="hinge"/>; each part's own space is the model's.</summary>
        private static void Swing(List<Transform> parts, Vector3 hinge, Vector3 axis, float degrees)
        {
            var turn = Quaternion.AngleAxis(degrees, axis);
            foreach (var part in parts)
            {
                if (part == null) continue;
                part.localRotation = turn;
                part.localPosition = hinge - turn * hinge;
            }
        }

        private void OnDestroy()
        {
            foreach (var mesh in made) Destroy(mesh);
        }
    }
}

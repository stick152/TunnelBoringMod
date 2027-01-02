using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A trial motorcycle (<c>vehicleTbmMotorcycle</c>, beside the vanilla one to compare with) with its running gear working: the radial engine's sixteen
    /// pushrods lift in firing order and the engine trembles, both chains run and the gearbox sprocket turns. (The kickstand stays: the model has it
    /// tight under the frame, and no swing lifts it without going through something.)
    /// Looks only: the riding is the game's.
    /// </summary>
    internal class MotoRig : MonoBehaviour
    {
        private const string EntityName = "vehicleTbmMotorcycle";
        private const float WheelRadius = 0.385f, ChainPerTurn = 0.03f;
        private static readonly Vector3 Sprocket = new Vector3(0.2045f, 0.2545f, -0.7965f);

        /// <summary>Crank turns a second, idling and flat out, as seen: a real engine's would only blur.</summary>
        internal static float IdleTurns = 6f, FullTurns = 14f;

        /// <summary>Idle the engines of parked bikes, to be looked at.</summary>
        internal static bool Show;

        private sealed class Bending
        {
            public int Role;
            public Mesh Mesh;
            public Transform Moved;
            public Vector3[] Rest, Now;
            public bool[] Neck;     // of a tappet: the corners that go with its rod
        }

        private readonly List<Transform> engine = new List<Transform>(), sprockets = new List<Transform>();
        private readonly List<(Transform part, int valve)> rods = new List<(Transform, int)>();
        private readonly List<Bending> tappets = new List<Bending>(), chains = new List<Bending>();
        private readonly List<Mesh> made = new List<Mesh>();
        private readonly float[] lifted = new float[MotoShape.Rods];
        private readonly List<Bending> rearEnd = new List<Bending>();
        private readonly List<Transform> fork = new List<Transform>();
        private readonly List<(Transform part, Vector3 at, Quaternion turned)> luggage = new List<(Transform, Vector3, Quaternion)>();
        private readonly List<Bending> pipes = new List<Bending>();
        private readonly List<(Transform part, Vector3 at)> blower = new List<(Transform, Vector3)>();
        private readonly List<Transform> pulleys = new List<Transform>();
        private readonly List<(Mesh mesh, Vector2[] rest, Vector2[] now, int[] way)> belts = new List<(Mesh, Vector2[], Vector2[], int[])>();
        private float beltAt, pulleyAt;
        private Transform model;
        private Transform frontWheel, rearWheel, forkMesh;
        private Vector3 frontWheelAt, rearWheelAt;
        private float posedFront, posedRear;
        private EntityVehicle driven;
        private Vector3 last;

        /// <summary>Where the suspension is, m from where the model was made; up positive.</summary>
        internal float Front, Rear;
        private float cycle, quake, rearAt, primaryAt, sprocketAt;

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
                Tbm.Log.Out($"moto: could not be rigged: {e}");
            }
        }

        internal static string Command(List<string> p)
        {
            var sub = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (sub == "run")
            {
                Show = !Show;
                return Show ? "moto: parked bikes idling. Run it again to stop." : "moto: parked bikes still.";
            }

            if (sub == "lift" || sub == "shake") return VehicleShaker.Command(p, 2, "motorcycle", sub == "lift");
            if (sub != "spin") return "tbm moto lift, shake, run, or spin [idle full]";
            if (p.Count == 4 && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var idle) && float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var full))
            {
                IdleTurns = Mathf.Clamp(idle, 0f, 60f);
                FullTurns = Mathf.Clamp(full, 0f, 60f);
            }
            else if (p.Count != 2) return "tbm moto spin [idle full]";

            return $"moto: crank {IdleTurns} turns a second idling, {FullTurns} flat out.";
        }

        private static void Fit(EntityVehicle vehicle)
        {
            var filters = new List<MeshFilter>();
            foreach (var filter in vehicle.transform.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null && filter.sharedMesh.name.StartsWith("bike_LOD")) filters.Add(filter);
            }

            if (filters.Count == 0)
            {
                Tbm.Log.Out("moto: no model found to rig");
                return;
            }

            var model = filters[0].transform.parent;
            if (model.GetComponent<MotoRig>() != null) return;
            var rig = model.gameObject.AddComponent<MotoRig>();
            rig.driven = vehicle;
            rig.last = vehicle.transform.position;
            foreach (var filter in filters) rig.Cut(filter, model.GetComponent<LODGroup>());
            rig.Suspend(vehicle, model);
        }

        private void Cut(MeshFilter filter, LODGroup group)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) return;

            var positions = MeshCopy.Positions(mesh);
            var taken = new SortedDictionary<int, List<int>>();
            var rest = new List<int>();
            foreach (var piece in MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f))
            {
                var role = MotoShape.Match(piece.Lo[0], piece.Lo[1], piece.Lo[2], piece.Hi[0], piece.Hi[1], piece.Hi[2]);
                var into = rest;
                if (role != MotoShape.None && !taken.TryGetValue(role, out into)) taken[role] = into = new List<int>();
                into.AddRange(piece.Corners);
            }

            var triangles = new List<string>();
            foreach (var one in taken)
            {
                var role = one.Key;
                var cut = MeshCopy.Subset(mesh, one.Value, Vector3.zero, mesh.name + " " + role);
                made.Add(cut);
                var moved = DiggerWheels.Part(filter, renderer, group, "tbmMoto " + role, Vector3.zero, cut);
                if (role == MotoShape.Engine) engine.Add(moved);
                else if (role == MotoShape.Sprocket) sprockets.Add(moved);
                else if (role == MotoShape.ChainRear || role == MotoShape.ChainPrimary) chains.Add(Bends(role, cut, moved));
                else if (role >= MotoShape.Arm && role < MotoShape.Rod) rearEnd.Add(Bends(role, cut, moved));
                else if (role >= MotoShape.Tappet) tappets.Add(Neck(Bends(role - MotoShape.Tappet, cut, moved)));
                else rods.Add((moved, role - MotoShape.Rod));
                if (role < MotoShape.Rod) triangles.Add(role + ":" + one.Value.Count / 3);
            }

            var left = MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name);
            made.Add(left);
            filter.sharedMesh = left;
            Tbm.Log.Out($"moto: {mesh.name} cut: {rods.Count} rods, {tappets.Count} tappets so far; role:triangles {string.Join(", ", triangles)}");
        }

        /// <summary>The fork's sliding half, the two wheels, and the mods that ride on the rear arm.</summary>
        private void Suspend(EntityVehicle vehicle, Transform model)
        {
            this.model = model;
            foreach (var group in vehicle.transform.GetComponentsInChildren<LODGroup>(true))
            {
                if (group.name == "Wheel0") frontWheel = group.transform;
                else if (group.name == "Wheel1") rearWheel = group.transform;
            }

            if (frontWheel != null) frontWheelAt = frontWheel.localPosition;
            if (rearWheel != null) rearWheelAt = rearWheel.localPosition;

            var forks = new List<MeshFilter>();
            var exhausts = new List<MeshFilter>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                var name = filter.sharedMesh.name;
                if (name.StartsWith("frontFork_LOD")) forks.Add(filter);
                else if (name.StartsWith("MOD_exhaust")) exhausts.Add(filter);
                else if (name.StartsWith("MOD_superCharger")) blower.Add((filter.transform, filter.transform.localPosition));
                else if (name.StartsWith("MOD_seat") || name.StartsWith("MOD_storage")) luggage.Add((filter.transform, filter.transform.localPosition, filter.transform.localRotation));
            }

            foreach (var filter in exhausts)
            {
                var copy = MeshCopy.Subset(filter.sharedMesh, new List<int>(MeshCopy.Triangles(filter.sharedMesh)), Vector3.zero, filter.sharedMesh.name);
                made.Add(copy);
                filter.sharedMesh = copy;
                pipes.Add(Bends(0, copy, filter.transform));
            }

            foreach (var pair in blower) CutBlower(pair.part.GetComponent<MeshFilter>());

            foreach (var filter in forks) CutFork(filter, filter.GetComponentInParent<LODGroup>());
            Tbm.Log.Out($"moto: suspension: {rearEnd.Count} rear parts, {fork.Count} fork parts, {luggage.Count} mod meshes on the arm, {pipes.Count} exhaust and {blower.Count} supercharger meshes trembling, wheels {(frontWheel != null ? 1 : 0) + (rearWheel != null ? 1 : 0)}");
        }

        /// <summary>The supercharger's pulley cut out to turn, and the belt's toothed faces found so that their teeth can run.</summary>
        private void CutBlower(MeshFilter filter)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) return;

            var positions = MeshCopy.Positions(mesh);
            var corners = MeshCopy.Triangles(mesh);
            var pulley = new List<int>();
            var rest = new List<int>();
            for (var i = 0; i + 2 < corners.Length; i += 3)
            {
                var all = true;
                for (var c = 0; c < 3; c++)
                {
                    var at = corners[i + c] * 3;
                    all &= MotoMath.Pulley(positions[at], positions[at + 1], positions[at + 2]);
                }

                var into = all ? pulley : rest;
                into.Add(corners[i]);
                into.Add(corners[i + 1]);
                into.Add(corners[i + 2]);
            }

            var round = MeshCopy.Subset(mesh, pulley, Vector3.zero, mesh.name + " pulley");
            made.Add(round);
            pulleys.Add(DiggerWheels.Part(filter, renderer, filter.GetComponentInParent<LODGroup>(), "tbmMoto pulley", Vector3.zero, round));

            var left = MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name);
            left.MarkDynamic();
            made.Add(left);
            filter.sharedMesh = left;

            var places = left.vertices;
            var uv = left.uv;
            var way = new int[uv.Length];
            var triangles = left.triangles;
            for (var i = 0; i + 2 < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                if (!MotoMath.Toothed(places[a].x, uv[a].x) || !MotoMath.Toothed(places[b].x, uv[b].x) || !MotoMath.Toothed(places[c].x, uv[c].x)) continue;
                var goes = MotoMath.BeltWay(places[a].y, places[a].z, uv[a].y, places[b].y, places[b].z, uv[b].y, places[c].y, places[c].z, uv[c].y);
                way[a] = way[b] = way[c] = goes;
            }

            belts.Add((left, uv, (Vector2[])uv.Clone(), way));
        }

        /// <summary>The pulley turns and the belt's teeth run, while the engine does.</summary>
        private void Blow(float dt, float turns)
        {
            if (blower.Count == 0 || blower[0].part == null || !blower[0].part.gameObject.activeInHierarchy) return;
            var round = turns * 0.5f * dt * 360f;
            pulleyAt = Mathf.Repeat(pulleyAt + round, 360f);
            var pivot = new Vector3(0f, MotoMath.PulleyY, MotoMath.PulleyZ);
            foreach (var part in pulleys) Swing(part, pivot, pulleyAt);

            beltAt = Mathf.Repeat(beltAt + MotoMath.Seen(round * Mathf.Deg2Rad * MotoMath.PulleyRadius, MotoMath.ToothPitch), MotoMath.ToothPitch);
            var along = beltAt / MotoMath.ToothPitch * MotoMath.ToothInTexture;
            foreach (var (mesh, rest, now, way) in belts)
            {
                // the teeth move on as the place they are read from moves back
                for (var i = 0; i < rest.Length; i++) now[i] = new Vector2(rest[i].x, rest[i].y - way[i] * along);
                mesh.uv = now;
            }
        }

        private void CutFork(MeshFilter filter, LODGroup group)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) return;
            if (forkMesh == null) forkMesh = filter.transform;

            var positions = MeshCopy.Positions(mesh);
            var taken = new SortedDictionary<MotoMath.Fork, List<int>>();
            var rest = new List<int>();
            foreach (var piece in MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f))
            {
                var what = MotoMath.ForkPiece(piece.Lo[1], piece.Hi[1]);
                var into = rest;
                if (what != MotoMath.Fork.Still && !taken.TryGetValue(what, out into)) taken[what] = into = new List<int>();
                into.AddRange(piece.Corners);
            }

            foreach (var one in taken)
            {
                if (one.Key == MotoMath.Fork.Slides)
                {
                    Slider(MeshCopy.Subset(mesh, one.Value, Vector3.zero, mesh.name + " slides"));
                    continue;
                }

                Slider(Parted(mesh, positions, one.Value, true));
                var stays = Parted(mesh, positions, one.Value, false);
                made.Add(stays);
                DiggerWheels.Part(filter, renderer, group, "tbmMoto leg tops", Vector3.zero, stays);
            }

            void Slider(Mesh cut)
            {
                made.Add(cut);
                fork.Add(DiggerWheels.Part(filter, renderer, group, "tbmMoto fork slider", Vector3.zero, cut));
            }

            var left = MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name);
            made.Add(left);
            filter.sharedMesh = left;
        }

        /// <summary>The fork's tubes below or above where they part.</summary>
        private static Mesh Parted(Mesh mesh, float[] positions, List<int> corners, bool below)
        {
            var uvs = MeshCopy.Uvs(mesh);
            var from = new List<int>();
            var places = new List<Vector3>();
            var texture = new List<Vector2>();
            var turns = new List<Quaternion>();
            var triangles = new List<int>();
            var up = new float[3];
            for (var i = 0; i + 2 < corners.Count; i += 3)
            {
                for (var c = 0; c < 3; c++) up[c] = positions[corners[i + c] * 3 + 1];
                var left = MotoMath.Clip(up, MotoMath.LegSplit, below);
                var first = places.Count;
                foreach (var (a, b, t) in left)
                {
                    int va = corners[i + a], vb = corners[i + b];
                    from.Add(t < 0.5f ? va : vb);
                    places.Add(Vector3.Lerp(new Vector3(positions[va * 3], positions[va * 3 + 1], positions[va * 3 + 2]), new Vector3(positions[vb * 3], positions[vb * 3 + 1], positions[vb * 3 + 2]), t));
                    texture.Add(Vector2.Lerp(new Vector2(uvs[va * 2], uvs[va * 2 + 1]), new Vector2(uvs[vb * 2], uvs[vb * 2 + 1]), t));
                    turns.Add(Quaternion.identity);
                }

                for (var k = 2; k < left.Count; k++) triangles.AddRange(new[] { first, first + k - 1, first + k });
            }

            return MeshCopy.Copies(mesh, from, texture, places, turns, triangles, mesh.name + (below ? " leg" : " leg top"));
        }

        private static Bending Bends(int role, Mesh mesh, Transform moved)
        {
            mesh.MarkDynamic();
            var rest = mesh.vertices;
            return new Bending { Role = role, Mesh = mesh, Moved = moved, Rest = rest, Now = (Vector3[])rest.Clone() };
        }

        private static Bending Neck(Bending tappet)
        {
            var n = MotoShape.TappetNeck[tappet.Role];
            var at = new Vector3(n[0], n[1], n[2]);
            var axis = new Vector3(n[3], n[4], n[5]);
            tappet.Neck = new bool[tappet.Rest.Length];
            for (var i = 0; i < tappet.Rest.Length; i++) tappet.Neck[i] = Vector3.Dot(tappet.Rest[i] - at, axis) > 0f;
            return tappet;
        }

        private static Vector3 Axis(int rod)
        {
            var a = MotoShape.RodAxis[rod];
            return new Vector3(a[0], a[1], a[2]);
        }

        private void LateUpdate()
        {
            if (driven == null) return;
            var dt = Time.deltaTime;
            var travelled = driven.transform.position - last;
            last = driven.transform.position;
            var forward = Vector3.Dot(travelled, driven.transform.forward);
            if (Mathf.Abs(forward) > 3f) forward = 0f;   // a teleport or the floating origin moving

            var rig = VehicleShaker.Of(driven);
            var onRig = rig != null;
            var throttle = rig?.Throttle ?? 0f;
            var running = Show || onRig || driven.HasDriver && driven.IsEngineRunning;
            var input = driven.movementInput;
            var pedal = driven.HasDriver && input != null ? Mathf.Clamp01(Mathf.Abs(input.moveForward)) : throttle;

            if (running) Engine(dt, Mathf.Lerp(IdleTurns, FullTurns, pedal), pedal);

            // the back chain goes with the back wheel, and never with the engine alone
            var rear = (forward / WheelRadius + (rig?.Spin ?? 0f) * Mathf.Deg2Rad * dt) * MotoMath.Rear.Radius;
            rear = MotoMath.Seen(rear, MotoMath.Rear.Pitch);
            var primary = running ? MotoMath.Seen(Mathf.Lerp(IdleTurns, FullTurns, pedal) * ChainPerTurn * dt, MotoMath.Primary.Pitch) : 0f;
            var bent = Mathf.Abs(Rear - posedRear) > 0.0005f;
            if (rear != 0f || bent)
            {
                rearAt = Mathf.Repeat(rearAt + rear, MotoMath.Rear.Pitch);
                Run(MotoShape.ChainRear, MotoMath.Rear, rearAt, MotoMath.ArmAngle(Rear));
            }

            if (bent) PoseRear();
            if (Mathf.Abs(Front - posedFront) > 0.0005f) PoseFork();
            PlaceWheels();
            ShowBlower();

            if (primary != 0f)
            {
                primaryAt = Mathf.Repeat(primaryAt + primary, MotoMath.Primary.Pitch);
                Run(MotoShape.ChainPrimary, MotoMath.Primary, primaryAt, 0f);
                sprocketAt = Mathf.Repeat(sprocketAt + primary / MotoMath.Primary.Radius * Mathf.Rad2Deg, 360f);
                foreach (var part in sprockets) Swing(part, Sprocket, sprocketAt);
            }
        }

        /// <summary>
        /// The model has a supercharger, switched off, and the game's motorcycle never switches it on (its engine names no mod part, unlike the
        /// minibike's and the 4x4's), so this one does: on while the mod is in.
        /// </summary>
        private void ShowBlower()
        {
            if (blower.Count == 0 || blower[0].part == null) return;
            var housing = blower[0].part.parent.gameObject;
            var fitted = driven.GetVehicle().ModTags.Test_Bit(FastTags<TagGroup.Global>.GetBit("speed"));
            if (housing.activeSelf != fitted) housing.SetActive(fitted);
        }

        private void Engine(float dt, float turns, float pedal)
        {
            quake += dt * 70f;
            var shake = new Vector3(Mathf.Sin(quake), Mathf.Sin(quake * 1.41f), 0f) * Mathf.Lerp(0.0015f, 0.003f, pedal);
            cycle = Mathf.Repeat(cycle + turns / 2f * dt, 1f);   // a valve opens once in two turns
            for (var k = 0; k < MotoShape.Rods; k++) lifted[k] = MotoMath.Valve(cycle, MotoShape.Cylinder[k], MotoShape.Valve[k]);
            foreach (var part in engine) part.localPosition = shake;
            foreach (var (part, k) in rods) part.localPosition = shake + Axis(k) * lifted[k];
            foreach (var tappet in tappets)
            {
                var by = Axis(tappet.Role) * lifted[tappet.Role];
                for (var i = 0; i < tappet.Rest.Length; i++) tappet.Now[i] = tappet.Neck[i] ? tappet.Rest[i] + by : tappet.Rest[i];
                tappet.Mesh.vertices = tappet.Now;
                tappet.Moved.localPosition = shake;
            }

            // what is bolted to the engine: the exhaust (held by the frame further back) and the supercharger
            foreach (var pipe in pipes)
            {
                if (!pipe.Moved.gameObject.activeInHierarchy) continue;
                for (var i = 0; i < pipe.Rest.Length; i++) pipe.Now[i] = pipe.Rest[i] + shake * MotoMath.Trembles(pipe.Rest[i].z);
                pipe.Mesh.vertices = pipe.Now;
            }

            Blow(dt, turns);
            if (engine.Count == 0) return;
            foreach (var (part, at) in blower)
            {
                // the mods' meshes share the main mesh's space
                if (part != null) part.localPosition = at + part.parent.InverseTransformVector(engine[0].parent.TransformVector(shake));
            }
        }

        private void Run(int role, MotoMath.Chain chain, float by, float arm)
        {
            foreach (var one in chains)
            {
                if (one.Role != role) continue;
                for (var i = 0; i < one.Rest.Length; i++)
                {
                    var p = one.Rest[i];
                    chain.Move(p.y, p.z, by, out var y, out var z);
                    if (arm != 0f) MotoMath.ChainSwing(y, z, arm, out y, out z);
                    one.Now[i] = new Vector3(p.x, y, z);
                }

                one.Mesh.vertices = one.Now;
            }
        }

        private void PoseRear()
        {
            posedRear = Rear;
            var angle = MotoMath.ArmAngle(Rear);
            var turn = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.right);
            var pivot = new Vector3(0f, MotoMath.PivotY, MotoMath.PivotZ);
            foreach (var part in rearEnd)
            {
                if (part.Role == MotoShape.Arm)
                {
                    part.Moved.localRotation = turn;
                    part.Moved.localPosition = pivot - turn * pivot;
                    continue;
                }

                for (var i = 0; i < part.Rest.Length; i++) part.Now[i] = Shock(part.Rest[i], angle);
                part.Mesh.vertices = part.Now;
                part.Mesh.RecalculateBounds();
            }

            foreach (var (part, at, turned) in luggage)
            {
                if (part == null) continue;
                part.localPosition = at;
                part.localRotation = turned;
                // the mods' meshes share the main mesh's space
                part.RotateAround(part.TransformPoint(pivot), part.TransformDirection(Vector3.right), angle * Mathf.Rad2Deg);
            }
        }

        /// <summary>A corner of the shock with the arm turned: the top stays, the foot goes with the arm.</summary>
        private static Vector3 Shock(Vector3 p, float angle)
        {
            var top = new Vector3(0f, MotoMath.ShockTopY, MotoMath.ShockTopZ);
            var foot = new Vector3(0f, MotoMath.ShockFootY, MotoMath.ShockFootZ);
            MotoMath.Arm(foot.y, foot.z, angle, out var y, out var z);
            var now = new Vector3(foot.x, y, z);
            var turn = Quaternion.FromToRotation(foot - top, now - top);
            // it shortens along its whole length, spring and all
            var axis = (foot - top).normalized;
            var along = Vector3.Dot(p - top, axis);
            var across = p - top - axis * along;
            return top + turn * (axis * (along * (now - top).magnitude / (foot - top).magnitude) + across);
        }

        private void PoseFork()
        {
            posedFront = Front;
            var by = Vector3.up * Front;
            foreach (var part in fork) part.localPosition = by;
        }

        /// <summary>The wheels on the ends of the fork and the arm; the game leaves their height alone, and turns them.</summary>
        private void PlaceWheels()
        {
            if (frontWheel != null && forkMesh != null) frontWheel.localPosition = frontWheelAt + frontWheel.parent.InverseTransformVector(forkMesh.TransformVector(Vector3.up * Front));
            if (rearWheel == null) return;
            MotoMath.Arm(MotoMath.AxleY, MotoMath.AxleZ, MotoMath.ArmAngle(Rear), out var y, out var z);
            rearWheel.localPosition = rearWheelAt + new Vector3(0f, y - MotoMath.AxleY, z - MotoMath.AxleZ);
        }

        /// <summary>Turns a part about a line across the bike through <paramref name="pivot"/>; the part's own space is the mesh's.</summary>
        private static void Swing(Transform part, Vector3 pivot, float degrees)
        {
            var turn = Quaternion.AngleAxis(degrees, Vector3.right);
            part.localRotation = turn;
            part.localPosition = pivot - turn * pivot;
        }

        private void OnDestroy()
        {
            foreach (var mesh in made) Destroy(mesh);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using InControl;
using UnityEngine;
using P = TunnelBoringMod.LoaderLinkage.Part;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the backhoe's front loader and its joystick. The arms, bucket, links and cylinders are cut from the model and moved by
    /// <see cref="LoaderLinkage"/>; the arrow keys or the right stick are the joystick (back raises, forward lowers, left curls, right dumps;
    /// a right stick click gives the stick back to the view), and the driver's
    /// right hand leaves the steering wheel for it. Nothing is scooped; the bucket bears on the ground (see <see cref="DiggerRear"/>).
    /// </summary>
    internal class DiggerLoader : MonoBehaviour
    {
        /// <summary>A moving part, at one level of detail, and how to get from the vehicle's directions to its parent's.</summary>
        private sealed class Moving
        {
            public P Part;
            public Transform At;
            public Vector3 Home, Forward, Up, Right;   // in the parent: its modelled place, and a metre of the vehicle's forward and up
            public Vector3[] Modelled;                 // a cylinder's vertices, to slide its rod
            public Mesh Mesh;
        }

        private const float LeverForward = 18f, LeverSide = 15f;   // degrees the joystick tips
        private const float HoldOn = 1.5f;                          // seconds the right hand stays on it after the last move

        private readonly List<Moving> parts = new List<Moving>();
        private readonly List<Mesh> made = new List<Mesh>();
        private Transform vehicle, lever, rest, reach;
        internal Transform Grip;          // where the right hand goes on the joystick
        private Vector2 stick;            // x: left, y: forward, -1 to 1
        private Material black;
        private double lift, tilt = LoaderLinkage.TiltRest;
        private double shownLift = double.NaN, shownTilt;
        private float held = float.MinValue, onLever;

        private bool looking;   // the right stick turns the operator's head, not the joystick

        /// <summary>The right stick is on the joystick, not turning the operator's head.</summary>
        internal bool HoldsView(InputDevice pad) =>
            !looking && !DiggerRear.Digging && new Vector2(pad.RightStick.X, pad.RightStick.Y).sqrMagnitude > 0.01f;

        private MeshFilter bucketMesh;
        private readonly List<Vector3> bucketRest = new List<Vector3>();   // its points as modelled, in the linkage's coordinates
        private BucketShape.Sample[] shape;

        /// <summary>The bucket's outline, side on, once there is a bucket.</summary>
        internal BucketShape.Sample[] Shape
        {
            get
            {
                if (shape != null || bucketRest.Count == 0) return shape;
                HalfWide = (bucketRest.Max(v => v.x) - bucketRest.Min(v => v.x)) / 2f;
                shape = BucketShape.Of(bucketRest.Select(v => new LoaderLinkage.Point(v.z, v.y)), LoaderLinkage.BucketPin, 0.15);
                Tbm.Log.Out($"Loader bucket: {2f * HalfWide:F2} m wide, {shape.Min(s => s.At.Z):F2} to {shape.Max(s => s.At.Z):F2} forward, {shape.Min(s => s.At.Y):F2} to {shape.Max(s => s.At.Y):F2} up.");
                return shape;
            }
        }

        internal float HalfWide { get; private set; }

        /// <summary>The joystick now: x curling, y forward (lowering).</summary>
        internal Vector2 Joy => stick;

        /// <summary>Where a point of the bucket (as modelled, so far to one side) is now, in the world (Unity's).</summary>
        internal Vector3 World(LoaderLinkage.Point rest, float x)
        {
            var built = Quaternion.Inverse(builtTurn) * (new Vector3(x, (float)rest.Y, (float)rest.Z) - atRest);
            return bucketMesh.transform.TransformPoint(bucketLocal.MultiplyPoint3x4(builtToWorld.MultiplyPoint3x4(built)));
        }

        private Vector3 atRest;           // where the model stood when the bucket was measured
        private Quaternion builtTurn;
        private Matrix4x4 builtToWorld, bucketLocal;    // from the model's space to the world then, and from that to the bucket's own

        /// <summary>The poses now and with the joystick held for <paramref name="ahead"/> seconds more.</summary>
        internal bool Poses(float ahead, out LoaderLinkage.Pose now, out LoaderLinkage.Pose next)
        {
            next = default;
            if (!LoaderLinkage.TryPose(lift, tilt, out now)) return false;
            double up = lift, length = tilt;
            LoaderLinkage.Move(ref up, ref length, -stick.y * LoaderLinkage.LiftSpeed * ahead, -stick.x * LoaderLinkage.TiltSpeed * ahead);
            return LoaderLinkage.TryPose(up, length, out next);
        }

        internal string Where => $"lift {lift:0}, bucket {tilt:0.00}";

        /// <summary>The bucket, for what bears on the ground.</summary>
        internal Transform Bucket => parts.FirstOrDefault(m => m.Part == P.Bucket)?.At;

        /// <summary>The bucket is as far into the ground as the arms can push it.</summary>
        internal bool Stalled;

        /// <summary>Cuts the loader's parts from the model (at rest, before it is stood on its tyres).</summary>
        internal static DiggerLoader Split(Transform model, Transform vehicle, DiggerWheels cutter)
        {
            var loader = model.gameObject.AddComponent<DiggerLoader>();
            loader.vehicle = vehicle;
            var counts = new List<string>();
            foreach (var part in new[] { P.Arm, P.Bucket, P.LiftCylinder, P.TiltCylinder, P.Rocker, P.Coupler })
            {
                var pin = Pin(part);
                var which = part;
                counts.Add(part + ": " + cutter.Lift(model, box => LoaderLinkage.Of(box.min.x, box.min.y, box.min.z, box.max.x, box.max.y, box.max.z) == which,
                    new Vector3(0f, (float)pin.Y, (float)pin.Z), "loader", (at, filter) => loader.Add(which, at, filter)));
            }

            Tbm.Log.Out("Digger spike loader: " + string.Join("; ", counts));
            return loader;
        }

        private static LoaderLinkage.Point Pin(P part)
        {
            switch (part)
            {
                case P.Bucket: return LoaderLinkage.BucketPin;
                case P.LiftCylinder: return LoaderLinkage.LiftBase;
                case P.TiltCylinder: return LoaderLinkage.TiltBase;
                case P.Rocker: return LoaderLinkage.RockerPin;
                case P.Coupler: return LoaderLinkage.TiltRod;
                default: return LoaderLinkage.ArmPivot;
            }
        }

        private void Add(P part, Transform at, MeshFilter filter)
        {
            var parent = filter.transform;
            var moving = new Moving
            {
                Part = part,
                At = at,
                Home = at.localPosition,
                Forward = parent.InverseTransformVector(vehicle.forward),
                Up = parent.InverseTransformVector(vehicle.up),
                Right = parent.InverseTransformDirection(vehicle.right),
            };
            if (part == P.LiftCylinder || part == P.TiltCylinder)
            {
                moving.Mesh = at.GetComponent<MeshFilter>().sharedMesh;
                moving.Modelled = moving.Mesh.vertices;
            }

            parts.Add(moving);
            if (part != P.Bucket || bucketMesh != null) return;
            bucketMesh = at.GetComponent<MeshFilter>();
            bucketRest.AddRange(bucketMesh.sharedMesh.vertices.Select(v => DiggerWheels.Rest(transform, bucketMesh, v)));
            // kept from before the machine is stood on its tyres and the loader moves: the model and bucket may go anywhere after
            var model = transform;
            atRest = model.localPosition;
            bucketLocal = bucketMesh.transform.worldToLocalMatrix;
            builtToWorld = model.localToWorldMatrix;
            builtTurn = model.localRotation;
        }

        /// <summary>
        /// The joystick, in the model's own paint (a steel spot for the rod, a rubber one for the knob), and the two places the right hand
        /// can be: on the wheel (<paramref name="onWheel"/>) or on the knob. Returns the one the hand follows.
        /// </summary>
        internal Transform Joystick(Transform model, Vector3 foot, Vector3 wrist, Quaternion tipped, Transform onWheel)
        {
            rest = onWheel;
            // the lever tips about its foot, from a home tipped as the machine is
            var home = new GameObject("tbmDiggerLeverHome").transform;
            home.SetParent(vehicle, false);
            home.localPosition = foot;
            home.localRotation = tipped;
            lever = new GameObject("tbmDiggerLever").transform;
            lever.SetParent(home, false);

            var body = model.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "helm");
            if (body != null)
            {
                Rod(lever, "tbmLeverRod", body, 0f, 0.25f, 0.018f, null);
                Rod(lever, "tbmLeverKnob", body, 0.23f, 0.30f, 0.033f, black != null ? black : Rubber());
            }

            Grip = new GameObject("tbmDiggerGrip").transform;
            Grip.SetParent(lever, false);
            Grip.localPosition = wrist;
            // round the knob from the right: picked from the cab view among a handful of rolls
            Grip.localEulerAngles = new Vector3(-8f, 74f, 180f);

            reach = new GameObject("tbmDiggerHandR").transform;
            reach.SetParent(vehicle, false);
            reach.SetPositionAndRotation(onWheel.position, onWheel.rotation);
            return reach;
        }

        /// <summary>A lever of our own on <paramref name="on"/>: a rod in the model's paint with a black knob at the top.</summary>
        internal void Lever(Transform on, MeshFilter paint, float height, float rod, float knob) => Lever(on, paint, height, rod, knob, knob);

        /// <summary>As above, with a knob <paramref name="half"/> as long each way as a grip for a whole hand is.</summary>
        internal void Lever(Transform on, MeshFilter paint, float height, float rod, float knob, float half)
        {
            Rod(on, "tbmLeverRod", paint, 0f, height - half, rod, null);
            Rod(on, "tbmLeverKnob", paint, height - half, height + half, knob, black != null ? black : Rubber());
        }

        /// <summary>A dull black, for the knob: the model's own shader takes no tint.</summary>
        private Material Rubber()
        {
            var shader = Shader.Find("Standard");
            if (shader == null) return null;
            black = new Material(shader) { color = new Color(0.03f, 0.03f, 0.03f) };
            black.SetFloat("_Glossiness", 0.25f);
            return black;
        }

        /// <summary>
        /// A bar with eight sides standing on the lever's foot, painted all over with one point of a part's picture, or in
        /// <paramref name="own"/> material.
        /// </summary>
        private void Rod(Transform on, string name, MeshFilter paint, float from, float to, float radius, Material own)
        {
            var uv = paint.sharedMesh.uv.Length > 0 ? paint.sharedMesh.uv[0] : Vector2.zero;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (var i = 0; i < 8; i++)
            {
                var a = i * Mathf.PI / 4f;
                var b = (i + 1) * Mathf.PI / 4f;
                var at = vertices.Count;
                var normal = new Vector3(Mathf.Cos((a + b) / 2f), 0f, Mathf.Sin((a + b) / 2f));
                foreach (var (angle, height) in new[] { (a, from), (a, to), (b, to), (b, from) })
                {
                    vertices.Add(new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius));
                    normals.Add(normal);
                }

                triangles.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
                // the end cap
                triangles.AddRange(new[] { vertices.Count, at + 2, at + 1 });
                vertices.Add(new Vector3(0f, to, 0f));
                normals.Add(Vector3.up);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, Enumerable.Repeat(uv, vertices.Count).ToList());
            mesh.SetTangents(Enumerable.Repeat(new Vector4(1f, 0f, 0f, 1f), vertices.Count).ToList());
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            made.Add(mesh);

            var rod = new GameObject(name);
            rod.layer = paint.gameObject.layer;
            rod.transform.SetParent(on, false);
            rod.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = paint.GetComponent<MeshRenderer>();
            var r = rod.AddComponent<MeshRenderer>();
            if (own != null)
            {
                r.sharedMaterial = own;
                return;
            }

            r.sharedMaterials = renderer.sharedMaterials;
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            r.SetPropertyBlock(properties);
        }

        /// <summary>Sets the loader to a place, for testing without the keys.</summary>
        internal string Set(float toLift, float toTilt)
        {
            if (!LoaderLinkage.TryPose(toLift, toTilt, out _)) return "The linkage can't reach that.";
            lift = toLift;
            tilt = toTilt;
            held = Time.time;
            return "Loader set.";
        }

        private bool Driving()
        {
            if (DiggerRear.Digging) return false;   // the arrow keys are the rear arm's then
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null || player.AttachedToEntity == null || player.AttachedToEntity.transform != vehicle) return false;
            var ui = LocalPlayerUI.GetUIForPlayer(player);
            return ui != null && !ui.windowManager.IsInputActive() && !ui.windowManager.IsModalWindowOpen();
        }

        private (double lift, double tilt)? before;   // as it was before the shaker took it

        private void LateUpdate()
        {
            var wanted = Vector2.zero;
            if (Driving())
            {
                var pad = InputManager.ActiveDevice;
                if (pad.RightStickButton.WasPressed)
                {
                    looking = !looking;
                    GameManager.ShowTooltip(GameManager.Instance.World.GetPrimaryPlayer() as EntityPlayerLocal,
                        looking ? "Right stick: looking around" : "Right stick: front loader");
                }

                if (!looking)
                {
                    wanted.x -= RearControls.Dead(pad.RightStick.X, 0.25f);
                    wanted.y += RearControls.Dead(pad.RightStick.Y, 0.25f);
                }

                if (Input.GetKey(KeyCode.LeftArrow)) wanted.x += 1f;
                if (Input.GetKey(KeyCode.RightArrow)) wanted.x -= 1f;
                if (Input.GetKey(KeyCode.UpArrow)) wanted.y += 1f;
                if (Input.GetKey(KeyCode.DownArrow)) wanted.y -= 1f;
                wanted = new Vector2(Mathf.Clamp(wanted.x, -1f, 1f), Mathf.Clamp(wanted.y, -1f, 1f));
            }

            // on the shaker the joystick itself is worked: the arms up and down, then the bucket curled and dumped
            var rig = vehicle != null ? VehicleShaker.Of(vehicle.GetComponentInParent<EntityVehicle>()) : null;
            if (rig != null)
            {
                if (before == null) before = (lift, tilt);
                wanted = new Vector2(rig.Lever(ShakeMath.Act.Stick), -rig.Lever(ShakeMath.Act.Boom));
            }
            else if (before != null)
            {
                (lift, tilt) = before.Value;
                before = null;
                shownLift = double.NaN;
            }

            if (wanted != Vector2.zero) held = Time.time;
            var wants = Time.time - held < HoldOn ? 1f : 0f;
            onLever = Mathf.MoveTowards(onLever, wants, Time.deltaTime * 3f);
            // the lever moves once the hand has got there
            stick = Vector2.MoveTowards(stick, onLever > 0.9f ? wanted : Vector2.zero, Time.deltaTime * 8f);
            var liftBy = -stick.y * LoaderLinkage.LiftSpeed * Time.deltaTime;
            if (Stalled && liftBy < 0f) liftBy = 0f;
            LoaderLinkage.Move(ref lift, ref tilt, liftBy, -stick.x * LoaderLinkage.TiltSpeed * Time.deltaTime);

            if (lever != null)
            {
                lever.localRotation = Quaternion.AngleAxis(stick.y * LeverForward, Vector3.right) * Quaternion.AngleAxis(stick.x * LeverSide, Vector3.forward);
                var t = Mathf.SmoothStep(0f, 1f, onLever);
                reach.SetPositionAndRotation(Vector3.Lerp(rest.position, Grip.position, t), Quaternion.Slerp(rest.rotation, Grip.rotation, t));
            }

            if (lift != shownLift || tilt != shownTilt) Show();
        }

        private void Show()
        {
            if (!LoaderLinkage.TryPose(lift, tilt, out var pose)) return;
            shownLift = lift;
            shownTilt = tilt;
            foreach (var m in parts)
            {
                if (m.At == null) continue;
                double turn;
                var from = Pin(m.Part);
                var to = from;
                switch (m.Part)
                {
                    case P.Arm: turn = pose.Arm; break;
                    case P.Bucket: turn = pose.Bucket; to = pose.Bucketed; break;
                    case P.Rocker: turn = pose.Rocker; to = pose.Rocked; break;
                    case P.Coupler: turn = pose.Coupler; to = pose.Joint; break;
                    case P.LiftCylinder:
                        turn = pose.Lifter;
                        Slide(m, LoaderLinkage.LiftBase, LoaderLinkage.LiftRod, pose.LiftLength);
                        break;
                    default:
                        turn = pose.Tilter;
                        Slide(m, LoaderLinkage.TiltBase, LoaderLinkage.TiltRod, pose.TiltLength);
                        break;
                }

                m.At.localPosition = m.Home + m.Forward * (float)(to.Z - from.Z) + m.Up * (float)(to.Y - from.Y);
                // about the vehicle's right, a positive turn tips forward down
                m.At.localRotation = Quaternion.AngleAxis(-(float)turn, m.Right);
            }
        }

        private static void Slide(Moving m, LoaderLinkage.Point a, LoaderLinkage.Point b, double length)
        {
            var modelled = LoaderLinkage.Distance(a, b);
            var axis = (m.Forward * (float)(b.Z - a.Z) + m.Up * (float)(b.Y - a.Y)) / (float)modelled;   // one metre along, in the parent
            var per = axis / axis.sqrMagnitude;
            var vertices = new Vector3[m.Modelled.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var along = Vector3.Dot(m.Modelled[i], per);
                vertices[i] = m.Modelled[i] + axis * ((float)LoaderLinkage.Slide(along, modelled, length) - along);
            }

            m.Mesh.vertices = vertices;
            m.Mesh.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (reach != null) Destroy(reach.gameObject);
            if (lever != null) Destroy(lever.parent.gameObject);
            foreach (var mesh in made) Destroy(mesh);
            if (black != null) Destroy(black);
        }
    }
}

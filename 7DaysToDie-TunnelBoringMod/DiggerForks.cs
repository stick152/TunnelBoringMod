using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InControl;
using UnityEngine;
using L = TunnelBoringMod.ForkliftLinkage;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the forklift's mast, which tips on its two cylinders, the inner stage that slides up out of it, the carriage and forks that ride up it, and the model's own two levers
    /// beside the seat: the inner one lifts, the outer one tilts. Pulled back they raise and tip back; pushed forward they lower and tip
    /// forward. The right hand leaves the wheel for whichever is in use. Looks only: the forks have no collider and carry nothing.
    /// Everything here is worked in the model's own directions, so the stance it was given doesn't matter.
    /// </summary>
    internal class DiggerForks : MonoBehaviour
    {
        private const float LeverTip = 16f, HandSpeed = 1.6f, Held = 0.8f;
        // the two levers' feet and knobs, in the model: lift, tilt
        private static readonly Vector3[] Feet = { new Vector3(0.185f, 1.02f, -1.485f), new Vector3(0.242f, 1.02f, -1.59f) };
        private static readonly Vector3[] Knobs = { new Vector3(0.175f, 1.155f, -1.46f), new Vector3(0.245f, 1.195f, -1.59f) };
        private static readonly Vector3 Wrist = new Vector3(0.04f, 0.015f, -0.07f);   // from a knob to the wrist, as on the backhoe's joystick

        private enum Part { Carriage, Mast, Inner, Cylinder, LiftLever, TiltLever }

        private const float Outboard = 0.335f, Narrowed = 0.9f;   // the mast's side pins start here; the inner stage is its rails drawn in

        private sealed class Moving
        {
            public Part Part;
            public Transform At;
            public Vector3 Home, Origin;        // its modelled place in the parent, and in the model
            public Vector3 Right, Up, Forward;  // a metre of the model's, in the parent
            public Quaternion Frame;            // the parent's turn in the model
            public Vector3[] Modelled, Rest;    // a cylinder's vertices: as cut, and in the model
            public Mesh Mesh;
        }

        /// <summary>One tine's corners in one of the carriage's meshes, with each corner's place off the tine's own middle.</summary>
        private sealed class Tine
        {
            public Transform Model, Carriage;
            public Mesh Mesh;
            public int[] Corners;
            public float[] Off;   // across the model, from the tine's middle
            public float Side;
        }

        private readonly List<Moving> parts = new List<Moving>();
        private readonly List<Tine> tineShells = new List<Tine>();
        private float shownSpread = float.NaN;
        private float spread = (float)L.SpreadStart;   // used only by a forklift that carries nothing
        private bool spreading;                        // the right stick's left and right move the tines, not the mast
        private Transform vehicle, rest, reach;
        private DiggerLoad load;
        private readonly Transform[] pivots = new Transform[2];   // tip with the levers, holding the grips
        private readonly Transform[] grips = new Transform[2];
        private double height, tilt, shownHeight = double.NaN, shownTilt;
        private Vector2 wanted, stick;          // lift lever, tilt lever: forward is positive
        private readonly float[] used = { float.MinValue, float.MinValue };
        private float onLevers;
        private (double height, double tilt, float spread)? before;   // as it was before the shaker took it
        private bool looking, padLast;
        private GUIStyle cardText;

        internal static DiggerForks Split(Transform model, Transform vehicle, DiggerWheels cutter, Bounds carriage, Vector3 modelAt)
        {
            var forks = model.gameObject.AddComponent<DiggerForks>();
            forks.vehicle = vehicle;
            Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1)
            {
                var b = new Bounds();
                b.SetMinMax(modelAt + new Vector3(x0, y0, z0), modelAt + new Vector3(x1, y1, z1));
                return b;
            }

            var mast = Box(-0.40f, 0.40f, 0.15f, 1.86f, -0.48f, -0.17f);
            var cylinders = new[] { Box(0.31f, 0.46f, 0.68f, 0.97f, -0.76f, -0.26f), Box(-0.46f, -0.31f, 0.68f, 0.97f, -0.76f, -0.26f) };
            var levers = new[] { Box(0.14f, 0.215f, 1f, 1.19f, -1.52f, -1.43f), Box(0.21f, 0.29f, 1f, 1.24f, -1.64f, -1.54f) };
            bool Within(Bounds limit, Bounds box) => limit.Contains(box.min) && limit.Contains(box.max);

            var counts = cutter.LiftMany(model,
                (box, triangles) =>
                    Within(carriage, box) ? "forks" :
                    Within(mast, box) ? "tbmForkMast" :
                    cylinders.Any(c => Within(c, box)) ? "tbmForkCylinder" :
                    Within(levers[0], box) ? "tbmForkLiftLever" :
                    Within(levers[1], box) ? "tbmForkTiltLever" : null,
                name => modelAt + Origin(Named(name)),
                (name, at, filter) =>
                {
                    forks.Add(Named(name), model, at, filter);
                    if (Named(name) == Part.Carriage) forks.FindTines(model, at);
                    if (Named(name) == Part.Mast) forks.Add(Part.Inner, model, cutter.Copy(model, filter, at, InnerMesh(model, at), "tbmForkInner"), filter);
                });
            foreach (var mesh in counts)
            {
                Tbm.Log.Out($"Digger spike forks: {mesh.Key}: " + string.Join(", ", mesh.Value.Select(c => c.Key + " " + c.Value)));
            }

            // the middle of the tines' underside, riding with the carriage
            var carried = forks.parts.FirstOrDefault(p => p.Part == Part.Carriage);
            if (carried != null)
            {
                var tines = new GameObject("tbmForkTines").transform;
                tines.SetPositionAndRotation(model.TransformPoint(new Vector3(0f, 0.11f, 0.45f)), model.rotation);
                tines.SetParent(carried.At, true);
                forks.load = DiggerLoad.On(model, vehicle, tines);
            }

            return forks;
        }

        private static Part Named(string name) =>
            name == "forks" ? Part.Carriage : name == "tbmForkMast" ? Part.Mast : name == "tbmForkCylinder" ? Part.Cylinder : name == "tbmForkLiftLever" ? Part.LiftLever : Part.TiltLever;

        /// <summary>
        /// The inner stage: the mast's own rails, chains and crossbars without its side pins, drawn in to sit inside the outer pair.
        /// A shade shallower too, so no two faces lie in one plane while it is down.
        /// </summary>
        private static Mesh InnerMesh(Transform model, Transform mast)
        {
            var mesh = Instantiate(mast.GetComponent<MeshFilter>().sharedMesh);
            mesh.name += " inner";
            var rest = mesh.vertices.Select(v => model.InverseTransformPoint(mast.TransformPoint(v))).ToArray();
            for (var s = 0; s < mesh.subMeshCount; s++)
            {
                var all = mesh.GetTriangles(s);
                var kept = new List<int>();
                for (var i = 0; i < all.Length; i += 3)
                {
                    if (Mathf.Max(Mathf.Abs(rest[all[i]].x), Mathf.Abs(rest[all[i + 1]].x), Mathf.Abs(rest[all[i + 2]].x)) > Outboard) continue;
                    kept.Add(all[i]);
                    kept.Add(all[i + 1]);
                    kept.Add(all[i + 2]);
                }

                mesh.SetTriangles(kept, s);
            }

            const float middle = -0.32f;   // of the mast, front to back
            mesh.vertices = rest.Select(p => mast.InverseTransformPoint(model.TransformPoint(
                new Vector3(p.x * Narrowed, p.y - 0.004f, middle + (p.z - middle) * 0.94f)))).ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Finds the two tines in the carriage's mesh, so they can be slid along its crossbar.
        /// A tine is a shell of its own in the mesh: narrow, and reaching far forward.
        /// </summary>
        private void FindTines(Transform model, Transform carriage)
        {
            var mesh = carriage.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var rest = vertices.Select(v => model.InverseTransformPoint(carriage.TransformPoint(v))).ToArray();
            var corners = mesh.triangles;
            var owner = Enumerable.Range(0, vertices.Length).ToArray();
            int Root(int i)
            {
                while (owner[i] != i) i = owner[i] = owner[owner[i]];
                return i;
            }

            for (var i = 0; i < corners.Length; i += 3)
            {
                owner[Root(corners[i])] = Root(corners[i + 1]);
                owner[Root(corners[i + 1])] = Root(corners[i + 2]);
            }

            var found = 0;
            foreach (var shell in corners.Distinct().GroupBy(Root))
            {
                var box = new Bounds(rest[shell.Key], Vector3.zero);
                foreach (var i in shell) box.Encapsulate(rest[i]);
                if (box.size.x > 0.13f || box.size.z < 0.8f || Mathf.Abs(box.center.x) < 0.25f) continue;
                var own = shell.ToArray();
                tineShells.Add(new Tine
                {
                    Model = model, Carriage = carriage, Mesh = mesh, Corners = own,
                    Off = own.Select(i => rest[i].x - box.center.x).ToArray(), Side = Mathf.Sign(box.center.x),
                });
                found++;
            }

            Tbm.Log.Out($"Digger spike forks: {found} tines found");
        }

        /// <summary>Each tine this far to its side of the middle.</summary>
        private float Spread
        {
            get => load != null ? load.Spread : spread;
            set
            {
                if (load != null) load.Spread = value;
                else spread = value;
            }
        }

        private void ShowTines()
        {
            var to = Spread;
            if (to == shownSpread) return;
            shownSpread = to;
            foreach (var t in tineShells)
            {
                if (t.Carriage == null) continue;
                // worked from the model's side to side, so the carriage's tip and lift don't come into it
                var across = t.Carriage.InverseTransformVector(t.Model.TransformVector(Vector3.right));
                var vertices = t.Mesh.vertices;
                for (var i = 0; i < t.Corners.Length; i++)
                {
                    var now = vertices[t.Corners[i]];
                    var at = t.Model.InverseTransformPoint(t.Carriage.TransformPoint(now)).x;
                    vertices[t.Corners[i]] = now + across * (t.Side * to + t.Off[i] - at);
                }

                t.Mesh.vertices = vertices;
                t.Mesh.RecalculateBounds();
            }
        }

        /// <summary>What a part turns about, in the model.</summary>
        private static Vector3 Origin(Part part)
        {
            switch (part)
            {
                case Part.Cylinder: return new Vector3(0f, (float)L.BaseUp, (float)L.BaseZ);
                case Part.LiftLever: return Feet[0];
                case Part.TiltLever: return Feet[1];
                default: return new Vector3(0f, (float)L.PivotUp, (float)L.PivotZ);
            }
        }

        private void Add(Part part, Transform model, Transform at, MeshFilter filter)
        {
            var parent = filter.transform;
            Vector3 Of(Vector3 v) => parent.InverseTransformVector(model.TransformVector(v));
            var moving = new Moving
            {
                Part = part,
                At = at,
                Home = at.localPosition,
                Origin = Origin(part),
                Right = Of(Vector3.right),
                Up = Of(Vector3.up),
                Forward = Of(Vector3.forward),
                Frame = Quaternion.Inverse(model.rotation) * parent.rotation,
            };
            if (part == Part.Cylinder)
            {
                moving.Mesh = at.GetComponent<MeshFilter>().sharedMesh;
                moving.Modelled = moving.Mesh.vertices;
                moving.Rest = moving.Modelled.Select(v => model.InverseTransformPoint(at.TransformPoint(v))).ToArray();
            }

            parts.Add(moving);
        }

        /// <summary>
        /// The right hand's two places: on the wheel (<paramref name="onWheel"/>) and on a lever's knob. Returns the one it follows.
        /// </summary>
        internal Transform Hand(Transform model, Transform onWheel)
        {
            rest = onWheel;
            for (var i = 0; i < 2; i++)
            {
                pivots[i] = new GameObject("tbmDiggerForkLever").transform;
                pivots[i].SetParent(model, false);
                pivots[i].localPosition = Feet[i];
                grips[i] = new GameObject("tbmDiggerGrip").transform;
                grips[i].SetParent(pivots[i], false);
                grips[i].localPosition = Knobs[i] + Wrist - Feet[i];
                grips[i].localEulerAngles = new Vector3(-8f, 74f, 180f);
            }

            reach = new GameObject("tbmDiggerHandR").transform;
            reach.SetParent(vehicle, false);
            reach.SetPositionAndRotation(onWheel.position, onWheel.rotation);
            return reach;
        }

        internal string Set(float toHeight, float toTilt, float? apart = null)
        {
            if (apart != null && !(load != null && load.Carrying)) Spread = (float)L.Spread(apart.Value / 2f);
            height = Mathf.Clamp(toHeight, (float)L.LiftBottom, (float)L.LiftTop);
            tilt = Mathf.Clamp(toTilt, (float)L.TiltBack, (float)L.TiltForward);
            return "Forks " + height.ToString("0.00") + " m up, mast tipped " + tilt.ToString("0") + " degrees, tines " + (Spread * 2f).ToString("0.00") + " m apart.";
        }

        internal string Load => load == null ? "This model carries nothing." : load.Report();

        /// <summary>The right stick is on the levers, not turning the operator's head.</summary>
        internal bool HoldsView(InputDevice pad) => !looking && new Vector2(pad.RightStick.X, pad.RightStick.Y).sqrMagnitude > 0.01f;

        private bool Seated(out EntityPlayerLocal player)
        {
            player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null || player.AttachedToEntity == null || player.AttachedToEntity.transform != vehicle) return false;
            var ui = LocalPlayerUI.GetUIForPlayer(player);
            return ui != null && !ui.windowManager.IsInputActive() && !ui.windowManager.IsModalWindowOpen();
        }

        private void LateUpdate()
        {
            wanted = Vector2.zero;
            var apart = 0f;   // the tines: farther apart is positive
            if (Seated(out _))
            {
                float Axis(KeyCode push, KeyCode pull) => (Input.GetKey(push) ? 1f : 0f) - (Input.GetKey(pull) ? 1f : 0f);
                var pad = InputManager.ActiveDevice;
                if (pad.DPadRight.WasPressed) looking = !looking;
                var stickPad = looking ? Vector2.zero : new Vector2(RearControls.Dead(pad.RightStick.X, 0.25f), RearControls.Dead(pad.RightStick.Y, 0.25f));
                var keys = new Vector2(Axis(KeyCode.UpArrow, KeyCode.DownArrow), Axis(KeyCode.RightArrow, KeyCode.LeftArrow));
                if (pad.RightStickButton.WasPressed)
                {
                    spreading = !spreading;
                    padLast = true;
                }

                var spreadKeys = Axis(KeyCode.RightBracket, KeyCode.LeftBracket);
                apart = spreadKeys;
                if (spreading)
                {
                    apart += stickPad.x;
                    if (stickPad != Vector2.zero) padLast = true;
                    stickPad.x = 0f;
                }

                if (spreadKeys != 0f) padLast = false;
                wanted = new Vector2(Mathf.Clamp(keys.x + stickPad.y, -1f, 1f), Mathf.Clamp(keys.y + stickPad.x, -1f, 1f));
                if (stickPad != Vector2.zero || pad.DPadRight.WasPressed) padLast = true;
                else if (keys != Vector2.zero) padLast = false;
            }

            // on the shaker: lift, then tilt, each lever pushed with its joint; then the tines apart and together
            var rig = vehicle != null ? VehicleShaker.Of(vehicle.GetComponentInParent<EntityVehicle>()) : null;
            if (rig != null && !(load != null && load.Carrying))
            {
                if (before == null) before = (height, tilt, Spread);
                wanted = new Vector2(-rig.Lever(ShakeMath.Act.Boom), rig.Lever(ShakeMath.Act.Bucket));
                apart = rig.Lever(ShakeMath.Act.Extras);
            }
            else if (before != null)
            {
                (height, tilt, Spread) = before.Value;
                before = null;
            }

            if (wanted.x != 0f) used[0] = Time.time;
            if (wanted.y != 0f) used[1] = Time.time;
            var lift = Time.time - used[0] < Held;
            var tips = Time.time - used[1] < Held;
            var t = Time.deltaTime;
            onLevers = Mathf.MoveTowards(onLevers, lift || tips ? 1f : 0f, t * 3f);

            if (reach != null && rest != null)
            {
                // on one knob, or spread across both
                var i = lift ? 0 : 1;
                var at = lift && tips ? (grips[0].position + grips[1].position) / 2f : grips[i].position;
                var s = Mathf.SmoothStep(0f, 1f, onLevers);
                var to = Vector3.Lerp(rest.position, at, s);
                // moves with the machine, and crosses from knob to knob at a hand's pace
                reach.position = onLevers >= 1f ? Vector3.MoveTowards(reach.position, to, HandSpeed * t) : to;
                reach.rotation = Quaternion.Slerp(rest.rotation, grips[i].rotation, s);
            }

            // a lever moves once the hand has got there
            stick = Vector2.MoveTowards(stick, onLevers > 0.9f ? wanted : Vector2.zero, t * 8f);
            for (var i = 0; i < 2; i++)
            {
                if (pivots[i] != null) pivots[i].localRotation = Quaternion.AngleAxis(stick[i] * LeverTip, Vector3.right);
            }

            if (apart != 0f && !(load != null && load.Carrying))
            {
                Spread = (float)L.Spread(Spread + Mathf.Clamp(apart, -1f, 1f) * L.SpreadSpeed * t);
            }

            height = Mathf.Clamp((float)(height - stick.x * L.LiftSpeed * t), (float)L.LiftBottom, (float)L.LiftTop);
            tilt = Mathf.Clamp((float)(tilt + stick.y * L.TiltSpeed * t), (float)L.TiltBack, (float)L.TiltForward);
            Show();
            if (rig == null) load?.Tick(height);
            ShowTines();
        }

        private void Show()
        {
            var mast = Quaternion.AngleAxis((float)tilt, Vector3.right);   // about the model's right, a positive turn tips forward
            var moved = height != shownHeight || tilt != shownTilt;
            shownHeight = height;
            shownTilt = tilt;
            L.Cylinder(tilt, out var length, out var turn);
            foreach (var m in parts)
            {
                if (m.At == null) continue;
                switch (m.Part)
                {
                    case Part.LiftLever: Turn(m, Quaternion.AngleAxis(stick.x * LeverTip, Vector3.right)); break;
                    case Part.TiltLever: Turn(m, Quaternion.AngleAxis(stick.y * LeverTip, Vector3.right)); break;
                    case Part.Mast: if (moved) Turn(m, mast); break;
                    case Part.Carriage:
                        if (!moved) break;
                        Turn(m, mast);
                        m.At.localPosition = m.Home + In(m, mast * Vector3.up * (float)height);
                        break;
                    case Part.Inner:
                        if (!moved) break;
                        Turn(m, mast);
                        m.At.localPosition = m.Home + In(m, mast * Vector3.up * (float)L.InnerRise(height));
                        break;
                    default:
                        if (moved) Stretch(m, length, (float)turn);
                        break;
                }
            }
        }

        private static Vector3 In(Moving m, Vector3 v) => m.Right * v.x + m.Up * v.y + m.Forward * v.z;

        private static void Turn(Moving m, Quaternion by) => m.At.localRotation = Quaternion.Inverse(m.Frame) * by * m.Frame;

        /// <summary>The rod slides out to its length, then barrel and rod turn about the body end together.</summary>
        private static void Stretch(Moving m, double length, float turn)
        {
            var modelled = L.Modelled;
            var along = new Vector3(0f, (float)((L.RodUp - L.BaseUp) / modelled), (float)((L.RodZ - L.BaseZ) / modelled));
            var vertices = new Vector3[m.Modelled.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var at = Vector3.Dot(m.Rest[i] - m.Origin, along);
                var slid = (float)RearLinkage.Slide(at, modelled, length, L.Barrel) - at;
                vertices[i] = m.Modelled[i] + In(m, along * slid);
            }

            m.Mesh.vertices = vertices;
            m.Mesh.RecalculateBounds();
            Turn(m, Quaternion.AngleAxis(-turn, Vector3.right));   // a positive turn raises forward
        }

        /// <summary>The lever controls, on screen while in the seat, for whichever of keys or gamepad was last used.</summary>
        private void OnGUI()
        {
            if (!Seated(out _)) return;
            var wide = "Tines " + (Spread * 200f).ToString("0") + " cm";
            var lines = padLast
                ? new[] { "Forks up / down", "Right stick, back / forward",
                    spreading ? "Tines closer / apart" : "Mast back / forward", "Right stick, left / right",
                    wide, spreading ? "Stick click, back to mast" : "Stick click, to move them",
                    "Look around", "D-pad right, on / off" }
                : new[] { "Forks up / down", "Down / Up arrow", "Mast back / forward", "Left / Right arrow", wide, "[ / ]  closer / apart" };
            var size = Mathf.Clamp(Screen.height / 62, 12, 30);
            if (cardText == null) cardText = new GUIStyle(GUI.skin.label) { wordWrap = false };
            cardText.fontSize = size;
            var row = size * 1.45f;
            var state = load != null ? load.Status : null;
            var box = new Rect(12f, 12f, size * 26f, row * (lines.Length / 2 + (state != null ? 2 : 1)) + 12f);
            var was = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.72f, 0.1f);
            GUI.Label(new Rect(box.x + 10f, box.y + 6f, box.width, row), "FORKLIFT", cardText);
            for (var i = 0; i < lines.Length; i += 2)
            {
                var y = box.y + 6f + row * (i / 2 + 1);
                GUI.Label(new Rect(box.x + 10f, y, size * 10f, row), lines[i], cardText);
                GUI.Label(new Rect(box.x + 10f + size * 10f, y, size * 16f, row), lines[i + 1], cardText);
            }

            if (state != null)
            {
                GUI.color = Color.white;
                GUI.Label(new Rect(box.x + 10f, box.y + 6f + row * (lines.Length / 2 + 1), box.width, row), state, cardText);
            }

            GUI.color = was;
        }

        private void OnDestroy()
        {
            if (reach != null) Destroy(reach.gameObject);
        }
    }

    /// <summary>The forklift's, farm truck's and backhoe's right stick click is their own; while the right stick is on the forklift's levers or the loader's joystick, it does not also turn the operator's head.</summary>
    [HarmonyPatch(typeof(EntityVehicle), "MoveByAttachedEntity")]
    internal static class DiggerForkLookPatch
    {
        public static void Prefix(out bool __state) => __state = EntityVehicle.isTurnTowardsLook;

        public static void Postfix(EntityVehicle __instance, EntityPlayerLocal __0, bool __state)
        {
            var worn = DiggerSpike.Of(__instance);
            var forks = worn?.Forks;
            var loader = worn?.Loader;
            if (forks == null && loader == null && worn?.Truck == null) return;
            // the click is the tines' on a forklift, the right door's on the farm truck and the right stick's use on the backhoe
            if (InputManager.ActiveDevice.RightStickButton.WasPressed) EntityVehicle.isTurnTowardsLook = __state;
            var held = forks != null ? forks.HoldsView(InputManager.ActiveDevice) : loader != null && loader.HoldsView(InputManager.ActiveDevice);
            if (held && __0 != null && __0.movementInput != null) __0.movementInput.rotation = Vector3.zero;
        }
    }

    /// <summary>The game brings the heading you had on foot into the seat: on boarding, look where the seat faces instead.</summary>
    internal class DiggerBoarding : MonoBehaviour
    {
        internal DiggerSpike Owner;
        private bool wasAboard;
        private float facingUntil;   // held briefly, as the game sets its camera up over the first frames
        private bool steeredByCamera;   // the operator's own setting, for when they are out again

        private void LateUpdate()
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            var aboard = player != null && Owner.Vehicle != null && player.AttachedToEntity == Owner.Vehicle;
            if (aboard && !wasAboard)
            {
                facingUntil = Time.time + 0.5f;
                steeredByCamera = EntityVehicle.isTurnTowardsLook;
            }
            else if (!aboard && wasAboard)
            {
                EntityVehicle.isTurnTowardsLook = steeredByCamera;
            }

            wasAboard = aboard;
            // these have steering wheels and levers: never steered by where the operator looks
            if (aboard) EntityVehicle.isTurnTowardsLook = false;
            if (aboard && Time.time < facingUntil) Owner.Face(player, Owner.SeatTurned);
        }

        private void OnDestroy()
        {
            if (wasAboard) EntityVehicle.isTurnTowardsLook = steeredByCamera;
        }
    }
}

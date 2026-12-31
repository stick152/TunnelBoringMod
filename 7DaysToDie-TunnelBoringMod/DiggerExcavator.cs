using System;
using System.Collections.Generic;
using System.Linq;
using InControl;
using UnityEngine;
using G = TunnelBoringMod.ExcavatorLinkage;
using P = TunnelBoringMod.ExcavatorLinkage.Part;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: an excavator. The house swings on the slew ring, carrying the cab, the operator and the arm; the boom, stick and bucket (or the
    /// claw, which also turns and opens) work on their cylinders; the track shoes run round as it moves. Two joysticks and two travel levers
    /// of our own in the cab. Controls are the excavator (ISO) pattern, and joysticks and tracks are all live at once, as on the real thing:
    /// there is no separate driving mode. The arm has no collider, but it bears on the ground; the bucket cuts what it has the force to (DiggerTrench, SoilForce); against what it has not, the arm stalls and the machine takes the strain.
    /// </summary>
    internal class DiggerExcavator : DiggerArm
    {
        private const float StickTip = 16f, TravelTip = 18f;   // degrees the levers tip
        private const float HandSpeed = 1.6f;                  // metres a second from one lever to another
        private const float PivotRate = 0.45f;                 // radians a second, turning on the spot
        private const float HalfGauge = 1.9f;                  // from the middle to each track
        private const float Grip = 0.3f, Behind = 0.07f;       // a lever's knob up from its foot, and the wrist behind it
        private const float ArmForward = 20f, ElbowOut = 0.03f;   // the resting arm: degrees forward of hanging, and how far out of the shoulder
        private const float LegRound = 0.075f, Clear = 0.03f;                     // a leg's thickness about its bone, and room beside it
        private const float KnobRound = 0.018f, KnobHalf = 0.045f;   // a knob that a closed hand fits round
        private const float TravelAhead = 0.05f, TravelApart = 0.045f, TravelLeast = 0.035f;

        /// <summary>A movement in the vehicle's space: turn, then shift.</summary>
        private struct Move
        {
            public Quaternion Turn;
            public Vector3 Shift;

            public static Move None => new Move { Turn = Quaternion.identity };
            public static Move About(Vector3 centre, Quaternion turn) => new Move { Turn = turn, Shift = centre - turn * centre };
            public Vector3 At(Vector3 p) => Turn * p + Shift;
            public Move After(Move first) => new Move { Turn = Turn * first.Turn, Shift = At(first.Shift) };
        }

        /// <summary>A moving part, at one level of detail, and how to get from the vehicle's directions to its parent's.</summary>
        private sealed class Moving
        {
            public P Part;
            public Transform At;
            public Vector3 Home, Origin;               // its modelled place in the parent, and from the vehicle's origin
            public Vector3 Right, Up, Forward;         // a metre of the vehicle's, in the parent
            public Quaternion Frame;                   // the parent's turn from the vehicle's
            public Vector3[] Modelled, Rest;           // vertices to reshape: as cut, and from the vehicle's origin
            public Mesh Mesh;
            public int[] Shoe;                         // a track's: which shoe each vertex is of
            public TrackLoop Loop;
            public Move Now = Move.None;               // how it has moved from its modelled place
            public Vector3[] Ends;                     // a working part's outermost points, from the vehicle's origin
        }

        private readonly List<Moving> parts = new List<Moving>();
        private readonly List<(Transform At, Vector3 Home, Quaternion Turn)> carried = new List<(Transform, Vector3, Quaternion)>();
        private G.Pins pins;
        private Transform vehicle;
        private EntityVehicle driven;
        private bool claw;

        private double swing, boom, stick, tilt, spin, jaws;
        private double leftRun, rightRun;              // metres each track has driven
        private bool shown;
        private Vector3 lastAt;
        private float lastHeading;

        private Vector3 seat;                          // the operator's, with the house ahead
        private Transform home;                        // carries the levers round with the house
        private readonly Transform[] levers = new Transform[4];     // left and right joystick, left and right travel
        private readonly Transform[] grips = new Transform[4];
        private readonly Transform[] hands = new Transform[2];
        private readonly Vector2[] tips = new Vector2[4];
        private Vector4 wanted;                        // the four arm levers: left sideways and fore, right fore and sideways
        private Vector2 travel;                        // each track's lever
        private float pivot;                           // turning on the spot, -1 to 1
        private float sat;                             // seconds aboard until the levers are fitted to the operator; -1 once done
        private float mouseX, mouseY;
        private bool padLast;
        private GUIStyle cardText;

        private Vector2 driving;                       // forward and right, asked for of the tracks
        private int across = -1;                       // the hand that has left its joystick to take both travel levers
        private bool travelling;                       // each hand on its own travel lever: driving, with the arm left alone
        private readonly float[] busy = new float[2];  // until when each hand stays with its joystick
        private int mouseSide = -1;                    // the joystick the mouse is on
        private bool looking;                          // the gamepad's right stick turns the head
        private bool rotating;                         // the gamepad's left stick turns the claw sideways, and does not swing
        private bool gripping;                         // the gamepad's right stick works the jaws sideways, and does not tip the claw
        private readonly List<Vector3> probes = new List<Vector3>();   // the working points, in the body's own space
        private int touching = -1;                     // which of them is on the ground
        private Vector3 anchor;
        private float depth;
        private readonly DiggerTrench trench = new DiggerTrench();
        private float cutting;                         // until when the ground is giving way to the bucket
        private bool Cutting => Time.time < cutting;
        private float load;                            // how hard the arm is working, 0 to 1
        private float react;                           // the tracks turning under a swing that cannot move: -1 to 1
        private string strain = "";                    // what has the arm stopped, for the card
        private float strainLogged;
        private Point? teeth;                          // the bucket's far point, side on, as modelled
        private string gauges = "";                    // what each joint is carrying, for the card
        private float gauged;
        private const float Ahead = 0.15f;             // seconds looked ahead for what a movement meets

        internal override Vector2 Driving => driving;
        internal override bool Planted => touching >= 0;
        internal override bool HoldsView(InputDevice pad) => Input.GetMouseButton(0) || Input.GetMouseButton(1) ||
            (!looking && new Vector2(pad.RightStick.X, pad.RightStick.Y).sqrMagnitude > 0.01f);

        internal override bool TurnsSeat => false;
        internal override float Swung => (float)swing;

        internal override Transform Hand(AvatarIKGoal goal) => goal == AvatarIKGoal.LeftHand ? hands[0] : goal == AvatarIKGoal.RightHand ? hands[1] : null;

        private static Vector3 Side(Point p, float right = 0f) => new Vector3(right, (float)(p.Y + G.Up), (float)p.Z);

        /// <summary>Cuts the machine's moving parts from the model.</summary>
        internal static DiggerExcavator Split(Transform model, Transform vehicle, bool claw)
        {
            var it = model.gameObject.AddComponent<DiggerExcavator>();
            it.vehicle = vehicle;
            it.driven = vehicle.GetComponent<EntityVehicle>();
            it.claw = claw;
            it.pins = claw ? G.Claw : G.Digger;
            it.tilt = LoaderLinkage.Distance(it.pins.TiltBase, it.pins.Joint);
            it.lastAt = vehicle.position;
            it.lastHeading = vehicle.eulerAngles.y;

            var cutter = model.GetComponent<DiggerWheels>();
            var counts = cutter.LiftMany(model,
                (box, triangles) =>
                {
                    var part = G.Of(claw, box.min.x, box.min.y - G.Up, box.min.z, box.max.x, box.max.y - G.Up, box.max.z, triangles);
                    return part == P.None ? null : "tbmExc" + part;
                },
                name => it.Origin(Named(name)),
                (name, at, filter) => it.Add(Named(name), at, filter));

            foreach (var mesh in counts)
            {
                Tbm.Log.Out($"Digger spike excavator: {mesh.Key}: " + string.Join(", ", mesh.Value.Select(c => c.Key.Substring(6) + " " + c.Value)));
            }

            return it;
        }

        private static P Named(string name) => (P)System.Enum.Parse(typeof(P), name.Substring(6));

        /// <summary>The pin a part turns on, from the vehicle's origin.</summary>
        private Vector3 Origin(P part)
        {
            switch (part)
            {
                case P.Boom: return Side(pins.Boom);
                case P.BoomCylinder: return Side(pins.BoomBase);
                case P.Stick: return Side(pins.Stick);
                case P.StickCylinder: return Side(pins.StickBase);
                case P.TiltCylinder: return Side(pins.TiltBase);
                case P.Rocker: return Side(pins.Rocker);
                case P.Coupler: return Side(pins.Joint);
                case P.Bucket:
                case P.Head: return Side(pins.Bucket);
                case P.OuterJaw: return Side(pins.OuterJaw);
                case P.InnerJaw: return Side(pins.InnerJaw);
                case P.OuterCylinder: return Side(pins.OuterBase);
                case P.InnerCylinder: return Side(pins.InnerBase);
                default: return new Vector3(0f, 2f, (float)G.SlewAt);
            }
        }

        private void Add(P part, Transform at, MeshFilter filter)
        {
            var parent = filter.transform;
            var m = new Moving
            {
                Part = part,
                At = at,
                Home = at.localPosition,
                Origin = Origin(part),
                Right = parent.InverseTransformVector(vehicle.right),
                Up = parent.InverseTransformVector(vehicle.up),
                Forward = parent.InverseTransformVector(vehicle.forward),
                Frame = Quaternion.Inverse(vehicle.rotation) * parent.rotation,
            };

            var shoes = part == P.LeftShoe || part == P.RightShoe;
            var working = part == P.Bucket || part == P.OuterJaw || part == P.InnerJaw || part == P.Head;
            if (shoes || working || part == P.Hose || part.ToString().EndsWith("Cylinder"))
            {
                m.Mesh = at.GetComponent<MeshFilter>().sharedMesh;
                m.Modelled = m.Mesh.vertices;
                var model = transform;
                m.Rest = m.Modelled.Select(v => DiggerWheels.Rest(model, at.GetComponent<MeshFilter>(), v)).ToArray();
            }

            if (shoes) Loop(m);
            if (working) m.Ends = Ends(m.Rest);
            parts.Add(m);
        }

        /// <summary>The points furthest each way, side on: the ones that can meet the ground.</summary>
        private static Vector3[] Ends(Vector3[] points) => points.Length == 0 ? points : Enumerable.Range(0, 12).Select(i =>
        {
            var a = i * Mathf.PI / 6f;
            var way = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
            return points.OrderByDescending(p => Vector3.Dot(p, way)).First();
        }).Distinct().ToArray();

        /// <summary>Which shoe each of a track's vertices is of, and the path they run on.</summary>
        private static void Loop(Moving m)
        {
            var positions = m.Modelled.SelectMany(v => new[] { v.x, v.y, v.z }).ToArray();
            var shoes = MeshPieces.Find(positions, m.Mesh.triangles, 0.001f);
            m.Shoe = new int[m.Modelled.Length];
            var centres = new List<Point>();
            for (var s = 0; s < shoes.Count; s++)
            {
                var box = new Bounds(m.Rest[shoes[s].Corners[0]], Vector3.zero);
                foreach (var v in shoes[s].Corners)
                {
                    m.Shoe[v] = s;
                    box.Encapsulate(m.Rest[v]);
                }

                centres.Add(new Point(box.center.z, box.center.y - G.Up));
            }

            m.Loop = new TrackLoop(centres);
        }

        /// <summary>
        /// Puts the levers in the cab and makes the hands, and takes along with the house the smoke and fire of the engine.
        /// <paramref name="leftHand"/> and <paramref name="rightHand"/> give each hand's place and turn on the joystick.
        /// </summary>
        internal void Stand(Transform model, Vector3 operatorSeat, Vector3 stack, Vector3 engine, Transform smoke, Transform leftHand, Transform rightHand)
        {
            seat = operatorSeat;
            var mesh = vehicle.GetComponent<EntityVehicle>().GetVehicle().GetMeshTransform();
            foreach (var t in new[] { smoke, mesh.Find("Particles/p_damaged"), mesh.Find("Particles/p_broken") })
            {
                if (t != null) carried.Add((t, vehicle.InverseTransformPoint(t.position), Quaternion.Inverse(vehicle.rotation) * t.rotation));
            }

            if (leftHand == null || rightHand == null) return;

            var painter = model.gameObject.AddComponent<DiggerLoader>();   // for its lever-making only
            painter.enabled = false;
            var paint = model.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "tbmExcLeftShoe");
            home = new GameObject("tbmDiggerCab").transform;
            home.SetParent(vehicle, false);
            for (var i = 0; i < 4; i++)
            {
                var onWheel = i % 2 == 0 ? leftHand : rightHand;
                var out_ = i % 2 == 0 ? -1f : 1f;
                var wrist = onWheel.localPosition;
                // a joystick's knob a wrist's length ahead of where the hands were judged to sit; the travel levers inboard and further on
                var foot = i < 2
                    ? new Vector3(wrist.x, wrist.y - Grip, wrist.z + Behind)
                    : new Vector3(operatorSeat.x + out_ * 0.07f, wrist.y - 0.56f, wrist.z + Behind + 0.16f);
                var length = i < 2 ? Grip : 0.5f;

                var base_ = new GameObject("tbmDiggerLeverHome").transform;
                base_.SetParent(home, false);
                base_.localPosition = foot;
                levers[i] = new GameObject("tbmDiggerLever").transform;
                levers[i].SetParent(base_, false);
                if (paint != null) painter.Lever(levers[i], paint, length, i < 2 ? 0.012f : 0.01f, KnobRound, KnobHalf);

                grips[i] = new GameObject("tbmDiggerGrip").transform;
                grips[i].SetParent(levers[i], false);
                grips[i].localPosition = new Vector3(0f, length, -Behind);
                grips[i].rotation = onWheel.rotation;
            }

            for (var h = 0; h < 2; h++)
            {
                hands[h] = new GameObject("tbmDiggerExcHand").transform;
                hands[h].SetParent(vehicle, false);
                hands[h].SetPositionAndRotation(grips[h + 2].position, grips[h + 2].rotation);
            }
        }

        internal string Where() => $"Excavator: swing {swing:F0}, boom {boom:F0}, stick {stick:F0}, bucket {tilt:F2}" + (claw ? $", turn {spin:F0}, jaws {jaws:F0}" : "") + $"; tracks {leftRun:F2}/{rightRun:F2}, heading {vehicle.eulerAngles.y:F0}, at ({vehicle.position.x:F1}, {vehicle.position.z:F1}), height {vehicle.position.y:F2}, nose up {Mathf.DeltaAngle(vehicle.eulerAngles.x, 0f):F1}; arm {(Planted ? $"on the ground {depth:F2} m" : "clear")}.";

        /// <summary>Sets the arm to a place, for testing without the keys.</summary>
        internal string Set(float toSwing, float toBoom, float toStick, float toTilt, float toSpin, float toJaws)
        {
            if (!G.TryPose(pins, toBoom, toStick, toTilt, out _)) return "The linkage can't reach that.";
            swing = toSwing;
            boom = toBoom;
            stick = toStick;
            tilt = toTilt;
            spin = toSpin;
            jaws = toJaws;
            shown = false;
            return "Arm set.";
        }

        private void LateUpdate()
        {
            var keys = Keys(out var player);
            var aboard = player != null && driven != null && player.AttachedToEntity == driven;
            if (Here && !aboard) Owner.Dig(false);
            else if (aboard && !Here) Owner.Dig(true);   // the levers are live from the moment the operator sits down
            var pad = InputManager.ActiveDevice;

            var t = Time.deltaTime;
            wanted = Vector4.zero;
            var turnClaw = 0f;
            var moveJaws = 0f;
            driving = Vector2.zero;   // forward, and to the right
            if (keys && aboard && Here) driving = Read(pad, out turnClaw, out moveJaws);
            else mouseX = mouseY = 0f;
            if (!aboard) rotating = gripping = false;
            var drive = driving;
            Hands(drive != Vector2.zero);

            // each track's lever: both forward to go, one against the other to turn
            travel = new Vector2(Mathf.Clamp(drive.x + drive.y, -1f, 1f), Mathf.Clamp(drive.x - drive.y, -1f, 1f));
            pivot = Mathf.Abs(drive.x) < 0.1f ? Mathf.Clamp(drive.y, -1f, 1f) : 0f;

            Levers(aboard, t);
            var was = (swing, boom, stick, tilt, spin, jaws, leftRun, rightRun);
            RearControls.Work(true, tips[0].x, tips[0].y, tips[1].y, tips[1].x, out var swingLeft, out var boomDown, out var stickOut, out var curl);
            var held = (swing, boom, stick, tilt, spin, jaws);   // to go back to, if the ground will not give
            react = 0f;
            strain = "";
            var slowed = 1f - 0.7f * load;   // the pumps slow as the load rises
            load = 0f;

            // the stick and bucket draw through the ground, with what their cylinders have where they are
            var give = -1;                                   // a held joint the ground is forcing back
            var giveWay = 0f;                                // and which way: positive raises, or lengthens the bucket cylinder
            if (!claw && aboard && (stickOut != 0f || curl != 0f))
            {
                var nextBoom = Clamp(boom - boomDown * G.BoomSpeed * Ahead, G.BoomLow, G.BoomHigh);
                var nextStick = Clamp(stick + stickOut * G.StickSpeed * Ahead, G.StickIn, G.StickOut);
                var nextTilt = Clamp(tilt + curl * G.TiltSpeed * Ahead, G.TiltShort, G.TiltLong);
                var met = Meets(swing, nextBoom, nextStick, nextTilt);
                if (met.soil == null) cutting = Time.time + 0.4f;
                else if (Teeth() is Point tip && Hydraulics.TryArm(pins, boom, stick, tilt, tip, out var arm) && Hydraulics.TryArm(pins, nextBoom, nextStick, nextTilt, tip, out var next))
                {
                    var way = new Point(next.Tip.Z - arm.Tip.Z, next.Tip.Y - arm.Tip.Y);
                    var far = Math.Sqrt(way.Z * way.Z + way.Y * way.Y);
                    if (far > 0.001)
                    {
                        way = new Point(way.Z / far, way.Y / far);
                        var driven = new[] { boomDown != 0f, stickOut != 0f, curl != 0f };
                        var push = Hydraulics.At(arm, way, driven);
                        var side = Mathf.Abs(Mathf.DeltaAngle(0f, (float)swing));
                        var stands = Hydraulics.Stands(way, Math.Abs(arm.Tip.Z - G.SlewAt), side < 45f || side > 135f ? 2.2 : 1.2,
                            DiggerTrench.Under(vehicle.position + global::Origin.position).Track);
                        var need = SoilForce.Cut(met.soil, Mathf.Min(met.buried, 1f), SoilForce.BucketWide);
                        var has = Math.Min(push.Has, stands);
                        Gauge(push, need);
                        if (need <= has)
                        {
                            cutting = Time.time + 0.4f;
                            load = Mathf.Clamp01((float)(need / has));
                        }
                        else if (stands < push.Has)
                        {
                            // the machine gives first: the bearing on the ground lifts or drags it
                            cutting = 0f;
                            strain = $"MACHINE GIVES in {met.soil.Name}: needs {need:F0} kN, stands {stands:F0}";
                        }
                        else if (push.Limit >= 0 && !driven[push.Limit])
                        {
                            cutting = Time.time + 0.4f;
                            give = push.Limit;
                            giveWay = -Mathf.Sign((float)push.About[give]) * (give == Hydraulics.Bucket ? Mathf.Sign((float)arm.Lever[give]) : 1f);
                            strain = $"{Hydraulics.Names[give].ToUpperInvariant()} FORCED BACK in {met.soil.Name}: needs {need:F0} kN, holds {push.Has:F0}";
                        }
                        else if (push.Limit >= 0)
                        {
                            cutting = Time.time + 0.4f;
                            strain = $"{Hydraulics.Names[push.Limit].ToUpperInvariant()} STALLED in {met.soil.Name}: needs {need:F0} kN, has {push.Has:F0}";
                            stickOut = curl = boomDown = 0f;
                        }
                    }
                }
            }

            var swingStep = (float)(-swingLeft * G.SwingSpeed * t * slowed);
            if (swingStep != 0f && !claw && aboard)
            {
                // sideways: the bucket's flank against whatever it is turning into
                var met = Meets(swing + Mathf.Sign(swingStep) * 3.0, boom, stick, tilt);
                if (met.soil != null)
                {
                    var need = SoilForce.Side(met.soil, met.buried);
                    var has = SoilForce.Swing(Reach());
                    if (need >= has)
                    {
                        strain = $"SWING STALLED on {met.soil.Name}: needs {need:F0} kN, has {has:F0}";
                        var grip = SoilForce.Pivot(DiggerTrench.Under(vehicle.position + global::Origin.position), Lifted());
                        if (grip < SoilForce.SwingTorque) react = Mathf.Sign(swingStep) * (float)(1 - grip / SoilForce.SwingTorque);
                        swingStep = 0f;
                    }
                    else
                    {
                        load = Mathf.Max(load, (float)(need / has));
                        swingStep *= 1f - 0.8f * (float)(need / has);
                        cutting = Time.time + 0.4f;
                    }
                }
            }

            swing = Mathf.Repeat((float)(swing + swingStep) + 180f, 360f) - 180f;
            var toBoom = Clamp(boom - boomDown * G.BoomSpeed * t * slowed, G.BoomLow, G.BoomHigh);
            var toStick = Clamp(stick + stickOut * G.StickSpeed * t * slowed, G.StickIn, G.StickOut);
            var toTilt = Clamp(tilt + curl * G.TiltSpeed * t * slowed, G.TiltShort, G.TiltLong);
            if (give == Hydraulics.Boom) toBoom = Clamp(boom + giveWay * G.BoomSpeed * 0.5f * t, G.BoomLow, G.BoomHigh);
            if (give == Hydraulics.Stick) toStick = Clamp(stick + giveWay * G.StickSpeed * 0.5f * t, G.StickIn, G.StickOut);
            if (give == Hydraulics.Bucket) toTilt = Clamp(tilt + giveWay * G.TiltSpeed * 0.5f * t, G.TiltShort, G.TiltLong);
            if (G.TryPose(pins, toBoom, toStick, toTilt, out _))
            {
                boom = toBoom;
                stick = toStick;
                tilt = toTilt;
            }

            // driving with the bucket in the ground drags it through what the tracks can shift, and is held by what they cannot
            if (!claw && aboard && driving != Vector2.zero)
            {
                var met = Meets(swing, boom, stick, tilt, true);
                if (met.soil != null)
                {
                    var need = SoilForce.Side(met.soil, met.buried);
                    var has = SoilForce.Weight * DiggerTrench.Under(vehicle.position + global::Origin.position).Track;
                    if (need < has) cutting = Time.time + 0.4f;
                    else strain = $"HELD by the bucket in {met.soil.Name}: needs {need:F0} kN, tracks have {has:F0}";
                }
            }

            if (strain.Length > 0 && Time.time > strainLogged)
            {
                strainLogged = Time.time + 1f;
                Tbm.Log.Out($"Excavator strain: {strain}; reach {Reach():F1} m, lifted {Lifted():F2}, tracks turning {react:F2}.");
            }

            if (claw)
            {
                spin = Mathf.Repeat((float)(spin + turnClaw * G.SpinSpeed * t) + 180f, 360f) - 180f;
                jaws = Clamp(jaws + moveJaws * G.JawSpeed * t, G.JawShut, G.JawOpen);
            }

            Tracks();
            var swung = Mathf.DeltaAngle((float)was.swing, (float)swing);
            var moved = !shown || was != (swing, boom, stick, tilt, spin, jaws, leftRun, rightRun);
            if (moved) Show();
            Probe();
            if (moved && !Cutting && depth > G.StallDepth && Deepest(out _, out _) > depth + 0.002f)
            {
                (swing, boom, stick, tilt, spin, jaws) = held;
                swung = 0f;
                Show();
                Probe();
            }

            depth = Deepest(out _, out _);
            if (Cutting) Cut();
            trench.Work();
            Cab(player, aboard, swung);
        }

        /// <summary>
        /// What the operator is asking of the machine, from keys, the mouse and the gamepad together: the arm goes to the joysticks, and
        /// the driving asked for is returned. Keys: WASD drive, and a held mouse button puts that joystick on the mouse. Gamepad: the
        /// sticks are the joysticks, each trigger runs its own track (backwards with that side's bumper held), and a click of a stick changes
        /// what its sideways does: the left from swinging to turning the claw, the right from tipping the claw to working its jaws.
        /// D-pad right lets the right stick look around.
        /// </summary>
        private Vector2 Read(InputDevice pad, out float turnClaw, out float moveJaws)
        {
            var side = Input.GetMouseButton(1) ? 1 : Input.GetMouseButton(0) ? 0 : -1;
            if (side != mouseSide) mouseX = mouseY = 0f;
            mouseSide = side;
            if (side >= 0)
            {
                mouseX = RearControls.Push(mouseX, Input.GetAxis("Mouse X"), RearControls.MouseTravel);
                mouseY = RearControls.Push(mouseY, Input.GetAxis("Mouse Y"), RearControls.MouseTravel);
            }

            var wasd = new Vector2(Axis(KeyCode.W, KeyCode.S), Axis(KeyCode.D, KeyCode.A));
            var keyRight = new Vector2(Axis(KeyCode.RightArrow, KeyCode.LeftArrow), Axis(KeyCode.UpArrow, KeyCode.DownArrow));

            var leftTrack = pad.LeftTrigger.Value * (pad.LeftBumper.IsPressed ? -1f : 1f);
            var rightTrack = pad.RightTrigger.Value * (pad.RightBumper.IsPressed ? -1f : 1f);
            var padDrive = new Vector2(leftTrack + rightTrack, leftTrack - rightTrack) / 2f;
            if (padDrive.magnitude < 0.05f) padDrive = Vector2.zero;

            if (pad.DPadRight.WasPressed) looking = !looking;
            if (claw && pad.RightStickButton.WasPressed) gripping = !gripping;
            if (claw && pad.LeftStickButton.WasPressed) rotating = !rotating;
            var stickLeft = new Vector2(pad.LeftStick.X, pad.LeftStick.Y);
            var stickRight = new Vector2(pad.RightStick.X, pad.RightStick.Y);
            var padLeft = rotating ? new Vector2(0f, stickLeft.y) : stickLeft;
            var padRight = looking ? Vector2.zero : gripping ? new Vector2(0f, stickRight.y) : stickRight;
            var padTurn = rotating ? RearControls.Dead(stickLeft.x, 0.25f) : 0f;   // not from a push meant for the stick
            var padJaws = gripping && !looking ? RearControls.Dead(stickRight.x, 0.25f) : 0f;

            var mouse = new Vector2(RearControls.Dead(mouseX, RearControls.MouseDead), RearControls.Dead(mouseY, RearControls.MouseDead));
            var left = padLeft + (side == 0 ? mouse : Vector2.zero);
            var right = keyRight + padRight + (side == 1 ? mouse : Vector2.zero);

            // a hand stays with its joystick a moment after it comes to rest, so it isn't forever going back and forth
            if (side == 0 || left.magnitude > 0.2f || padTurn != 0f) busy[0] = Time.time + 0.8f;
            if (side == 1 || right.magnitude > 0.2f || padJaws != 0f) busy[1] = Time.time + 0.8f;

            turnClaw = Mathf.Clamp(Axis(KeyCode.Period, KeyCode.Comma) + padTurn, -1f, 1f);
            moveJaws = Mathf.Clamp(Axis(KeyCode.C, KeyCode.Z) + padJaws, -1f, 1f);   // to the right opens

            if (pad.LeftStickButton.WasPressed || stickLeft.magnitude > 0.3f || stickRight.magnitude > 0.3f || padDrive != Vector2.zero || pad.RightStickButton.WasPressed || pad.DPadRight.WasPressed) padLast = true;
            else if (wasd != Vector2.zero || keyRight != Vector2.zero || side >= 0 || turnClaw != 0f || moveJaws != 0f) padLast = false;

            RearControls.Levers(left.x, left.y, right.x, right.y, out wanted.x, out wanted.y, out wanted.z, out wanted.w);
            return Vector2.ClampMagnitude(wasd + padDrive, 1.42f);
        }

        /// <summary>
        /// Where the hands go. Driving with the arm at rest, one on each travel lever; driving and working one joystick, the other hand
        /// takes both travel levers; working both joysticks, they stay there and the tracks go by the pedals.
        /// </summary>
        private void Hands(bool drives)
        {
            var left = Time.time < busy[0];
            var right = Time.time < busy[1];
            travelling = drives && !left && !right;
            across = drives && left != right ? (left ? 1 : 0) : -1;
        }

        /// <summary>The lever a hand belongs on: its joystick, or its travel lever.</summary>
        private int On(int h) => travelling || h == across ? 2 + h : h;

        /// <summary>
        /// The ground the bucket would go further into with the arm so (or, standing, is in): the hardest of it, and how deep.
        /// </summary>
        private (SoilForce.Soil soil, float buried) Meets(double toSwing, double toBoom, double toStick, double toTilt, bool standing = false)
        {
            if (!G.TryPose(pins, toBoom, toStick, toTilt, out var next) || !G.TryPose(pins, boom, stick, tilt, out var now)) return (null, 0f);
            var there = Columns(Move.About(new Vector3(0f, 0f, (float)G.SlewAt), Quaternion.AngleAxis((float)toSwing, Vector3.up)).After(From(next.Bucket)));
            var here = standing ? null : Columns(House.After(From(now.Bucket)));
            SoilForce.Soil worst = null;
            var buried = 0f;
            var most = 0.0;
            foreach (var column in there)
            {
                var (depth, soil) = column.Value;
                if (soil == null || depth < 0.1f) continue;
                if (here != null && here.TryGetValue(column.Key, out var was) && depth < was.depth + 0.03f) continue;
                var need = SoilForce.Side(soil, depth);
                if (need <= most) continue;
                (most, worst, buried) = (need, soil, depth);
            }

            return (worst, buried);
        }

        /// <summary>For each column of cells the bucket is over, how deep its lowest point there is in the ground.</summary>
        private Dictionary<Vector2i, (float depth, SoilForce.Soil soil)> Columns(Move head)
        {
            var lowest = new Dictionary<Vector2i, Vector3>();
            foreach (var m in parts)
            {
                if (m.Part != P.Bucket || m.Rest == null || m.At == null) continue;
                foreach (var v in m.Rest)
                {
                    var at = vehicle.TransformPoint(head.At(v)) + global::Origin.position;
                    var column = new Vector2i(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z));
                    if (!lowest.TryGetValue(column, out var was) || at.y < was.y) lowest[column] = at;
                }
            }

            return lowest.ToDictionary(c => c.Key, c => (DiggerTrench.Buried(c.Value, out var soil), soil));
        }

        /// <summary>The bucket's point furthest from its pin, side on, as modelled.</summary>
        private Point? Teeth()
        {
            if (teeth != null) return teeth;
            var most = 0.0;
            foreach (var m in parts)
            {
                if (m.Part != P.Bucket || m.Rest == null) continue;
                foreach (var v in m.Rest)
                {
                    var p = new Point(v.z, v.y - G.Up);
                    var away = LoaderLinkage.Distance(p, pins.Bucket);
                    if (away <= most) continue;
                    (most, teeth) = (away, p);
                }
            }

            if (teeth != null) Tbm.Log.Out($"Excavator teeth: {teeth.Value.Z:F2} forward, {teeth.Value.Y:F2} up, {most:F2} m from the bucket's pin.");
            return teeth;
        }

        /// <summary>Each joint's load against what it can carry, for the card.</summary>
        private void Gauge(Hydraulics.Push push, double need)
        {
            gauged = Time.time + 1.5f;
            gauges = "Hydraulics: " + string.Join(", ", Enumerable.Range(0, 3).Select(j => $"{Hydraulics.Names[j]} {Math.Min(999, 100 * need / push.Each[j]):F0}%"));
        }

        /// <summary>How far out from the swing's axis the bucket is.</summary>
        private float Reach()
        {
            if (!G.TryPose(pins, boom, stick, tilt, out var pose)) return 6f;
            var pin = From(pose.Bucket).At(Side(pins.Bucket));
            return Mathf.Abs(pin.z - (float)G.SlewAt);
        }

        /// <summary>How much of the machine's weight the planted arm is holding up, 0 to 1.</summary>
        private float Lifted()
        {
            if (!Planted || depth <= 0f) return 0f;
            return Mathf.Clamp01((float)(G.BearUp(1, depth, 0) / Physics.gravity.magnitude));
        }

        /// <summary>Tells the trench where the bucket is.</summary>
        private void Cut()
        {
            foreach (var m in parts)
            {
                if (m.Part != P.Bucket || m.Rest == null || m.At == null) continue;
                foreach (var v in m.Rest) trench.Touch(vehicle.TransformPoint(m.Now.At(v)) + global::Origin.position);
            }
        }

        /// <summary>The working points as they stand now, kept in the body's space for the physics.</summary>
        private void Probe()
        {
            probes.Clear();
            var body = driven != null ? driven.PhysicsTransform : null;
            if (body == null) return;
            var seen = new HashSet<P>();
            foreach (var m in parts)
            {
                if (m.Ends == null || m.At == null || !seen.Add(m.Part)) continue;
                foreach (var end in m.Ends) probes.Add(body.InverseTransformPoint(vehicle.TransformPoint(m.Now.At(end))));
            }
        }

        /// <summary>How far the lowest working point is into the ground, which one, and where it is.</summary>
        private float Deepest(out int which, out Vector3 at)
        {
            which = -1;
            at = default;
            var deepest = -0.05f;
            var body = driven != null ? driven.PhysicsTransform : null;
            if (body == null) return deepest;
            for (var i = 0; i < probes.Count; i++)
            {
                var point = body.TransformPoint(probes[i]);
                var ground = float.MinValue;
                // from a little above the point: what is under it, not a roof or a branch over it
                foreach (var hit in Physics.RaycastAll(point + Vector3.up, Vector3.down, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (hit.point.y > ground && !hit.transform.IsChildOf(vehicle) && !hit.transform.IsChildOf(body)) ground = hit.point.y;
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

        /// <summary>The planted arm holds the ground: pushing down lifts the machine, and drawing it in or out drags the machine along.</summary>
        private void Bear(Rigidbody body)
        {
            if (!claw) Teeth();
            var sunk = Deepest(out var which, out var at);
            if (Cutting || which < 0 || sunk <= 0f) { touching = -1; return; }   // cut ground holds nothing up: no resistance yet
            var level = new Vector3(at.x, 0f, at.z);
            if (which != touching) anchor = level;
            touching = which;

            var moving = body.GetPointVelocity(at);
            var up = (float)G.BearUp(body.mass, sunk, moving.y);
            if (teeth is Point tip && Hydraulics.TryArm(pins, boom, stick, tilt, tip, out var arm))
            {
                var press = Hydraulics.At(arm, new Point(0, -1), new bool[3]).Has;
                up = Mathf.Min(up, (float)(body.mass * Physics.gravity.magnitude * press / SoilForce.Weight));
            }

            var off = anchor - level;
            if (off.magnitude > G.GripSlip) anchor = level + (off = off.normalized * (float)G.GripSlip);
            var along = (off * (float)G.GripStiff - new Vector3(moving.x, 0f, moving.z) * (float)G.GripDamp) * body.mass;
            along = Vector3.ClampMagnitude(along, (float)G.GripMost(body.mass, up));
            body.WakeUp();
            body.AddForceAtPosition(along + Vector3.up * up, at, ForceMode.Force);
        }

        /// <summary>The levers tip, and each hand goes to its joystick to work the arm or to the travel levers to drive.</summary>
        private void Levers(bool aboard, float t)
        {
            // as the levers count: x is left-positive sideways, so RearControls.Work reads them straight back
            var aims = new[]
            {
                new Vector2(wanted.x, wanted.y), new Vector2(wanted.w, wanted.z),
                new Vector2(0f, travel.x), new Vector2(0f, travel.y),
            };
            for (var i = 0; i < 4; i++)
            {
                var h = i % 2;
                // whose hand moves it: a travel lever with no hand on it is on its pedal
                var hand = i < 2 ? h : across >= 0 ? across : travelling ? h : -1;
                var mine = i >= 2 || On(h) == i;
                // a lever moves once its hand has got there
                var held = mine && (hand < 0 || hands[hand] == null || Vector3.Distance(hands[hand].position, Holding(hand).position) < 0.08f);
                tips[i] = Vector2.MoveTowards(tips[i], held || !aboard ? aims[i] : Vector2.zero, t * 8f);
                if (levers[i] != null) levers[i].localRotation = Quaternion.AngleAxis(tips[i].y * (i < 2 ? StickTip : TravelTip), Vector3.right) * Quaternion.AngleAxis(tips[i].x * StickTip, Vector3.forward);
            }
        }

        /// <summary>Where a hand belongs: its joystick, its travel lever, or across both travel levers.</summary>
        private (Vector3 position, Quaternion rotation) Holding(int h)
        {
            var i = On(h);
            var at = grips[i].position;
            if (h == across) at += (levers[3 - h].TransformPoint(0f, 0.5f, 0f) - levers[2 + h].TransformPoint(0f, 0.5f, 0f)) / 2f;
            return (at, grips[i].rotation);
        }

        /// <summary>How far each track has run: the distance travelled, and the difference turning makes.</summary>
        private void Tracks()
        {
            var moved = vehicle.position - lastAt;
            lastAt = vehicle.position;
            var turned = Mathf.DeltaAngle(lastHeading, vehicle.eulerAngles.y) * Mathf.Deg2Rad;
            lastHeading = vehicle.eulerAngles.y;
            var forward = Vector3.Dot(moved, vehicle.forward);
            if (Mathf.Abs(forward) > 3f) return;   // a teleport or the floating origin moving, not driving
            if (Mathf.Abs(forward) < 0.0005f && Mathf.Abs(turned) < 0.0002f) return;   // settling on its springs
            // tracks turning under a stalled swing: the house stays where the bucket holds it
            if (react != 0f) swing = Mathf.Repeat((float)swing - turned * Mathf.Rad2Deg + 180f, 360f) - 180f;
            leftRun += forward + turned * HalfGauge;
            rightRun += forward - turned * HalfGauge;
        }

        /// <summary>Turns a side-plane movement into one in the vehicle's space.</summary>
        private static Move From(G.Frame f)
        {
            var turn = Quaternion.AngleAxis(-(float)f.Turn, Vector3.right);   // a positive turn raises forward
            return new Move { Turn = turn, Shift = Side(f.Apply(default)) - turn * Side(default) };
        }

        private Move House => Move.About(new Vector3(0f, 0f, (float)G.SlewAt), Quaternion.AngleAxis((float)swing, Vector3.up));

        private void Show()
        {
            if (!G.TryPose(pins, boom, stick, tilt, out var pose)) return;
            shown = true;
            var house = House;
            var head = house.After(From(pose.Bucket));
            var turned = head.After(Move.About(new Vector3(0f, 0f, (float)G.SpinAt), Quaternion.AngleAxis((float)spin, Vector3.up)));
            G.Jaw(pins, true, jaws, out var outer, out var outerCylinder);
            G.Jaw(pins, false, jaws, out var inner, out var innerCylinder);

            foreach (var m in parts)
            {
                if (m.At == null) continue;
                switch (m.Part)
                {
                    case P.House: Place(m, house); break;
                    case P.Boom: Place(m, house.After(From(pose.Boom))); break;
                    case P.Stick: Place(m, house.After(From(pose.Stick))); break;
                    case P.Rocker: Place(m, house.After(From(pose.Rocker))); break;
                    case P.Coupler: Place(m, house.After(From(pose.Coupler))); break;
                    case P.Bucket: Place(m, head); break;
                    case P.Head: Place(m, turned); break;
                    case P.OuterJaw: Place(m, turned.After(From(outer))); break;
                    case P.InnerJaw: Place(m, turned.After(From(inner))); break;
                    case P.BoomCylinder: Cylinder(m, pins.BoomBase, pins.BoomRod, pose.BoomCylinder, house, 2.2); break;
                    case P.StickCylinder: Cylinder(m, pins.StickBase, pins.StickRod, pose.StickCylinder, house, 1.6); break;
                    case P.TiltCylinder: Cylinder(m, pins.TiltBase, pins.Joint, pose.TiltCylinder, house, 1.25); break;
                    case P.OuterCylinder: Cylinder(m, pins.OuterBase, pins.OuterRod, outerCylinder, turned, 0.5); break;
                    case P.InnerCylinder: Cylinder(m, pins.InnerBase, pins.InnerRod, innerCylinder, turned, 0.55); break;
                    case P.Hose: Hose(m, pose, house); break;
                    case P.LeftShoe: Shoes(m, leftRun); break;
                    case P.RightShoe: Shoes(m, rightRun); break;
                }
            }

            foreach (var c in carried)
            {
                if (c.At != null) c.At.SetPositionAndRotation(vehicle.TransformPoint(house.At(c.Home)), vehicle.rotation * house.Turn * c.Turn);
            }

            if (home != null)
            {
                home.localPosition = house.Shift;
                home.localRotation = house.Turn;
            }
        }

        private static Vector3 In(Moving m, Vector3 v) => m.Right * v.x + m.Up * v.y + m.Forward * v.z;

        private static void Place(Moving m, Move move)
        {
            m.Now = move;
            m.At.localPosition = m.Home + In(m, move.At(m.Origin) - m.Origin);
            m.At.localRotation = Quaternion.Inverse(m.Frame) * move.Turn * m.Frame;
        }

        /// <summary>A cylinder's barrel and rod turn together, and the rod's end slides out to its length.</summary>
        private static void Cylinder(Moving m, Point a, Point b, G.Cylinder cylinder, Move carried, double barrel)
        {
            var along = (Side(b) - Side(a)) / (float)cylinder.Modelled;   // one metre along, as modelled
            var vertices = new Vector3[m.Modelled.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var at = Vector3.Dot(m.Rest[i] - Side(a), along);
                var slid = (float)RearLinkage.Slide(at, cylinder.Modelled, cylinder.Length, barrel) - at;
                vertices[i] = m.Modelled[i] + In(m, along * slid);
            }

            m.Mesh.vertices = vertices;
            m.Mesh.RecalculateBounds();
            Place(m, carried.After(From(cylinder.Frame)));
        }

        private void Hose(Moving m, G.Pose pose, Move house)
        {
            var vertices = new Vector3[m.Modelled.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var bent = G.Hose(pins, pose, new Point(m.Rest[i].z, m.Rest[i].y - G.Up));
                vertices[i] = m.Modelled[i] + In(m, Side(bent, m.Rest[i].x) - m.Rest[i]);
            }

            m.Mesh.vertices = vertices;
            m.Mesh.RecalculateBounds();
            Place(m, house);
        }

        private static void Shoes(Moving m, double run)
        {
            var moves = new Move[m.Shoe.Length == 0 ? 0 : m.Shoe.Max() + 1];
            for (var s = 0; s < moves.Length; s++) moves[s] = From(m.Loop.Move(s, run));
            var vertices = new Vector3[m.Modelled.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                vertices[i] = m.Modelled[i] + In(m, moves[m.Shoe[i]].At(m.Rest[i]) - m.Rest[i]);
            }

            m.Mesh.vertices = vertices;
            m.Mesh.RecalculateBounds();
        }

        /// <summary>
        /// Sets the levers to the person in the seat, once their pose has settled: upper arm hanging a little forward, forearm level, hand on
        /// the joystick. Worked out from their own shoulders and arm lengths.
        /// </summary>
        private void Fit(EntityPlayerLocal player, bool aboard)
        {
            if (!aboard) { sat = 0f; return; }
            if (sat < 0f || (sat += Time.deltaTime) < 1.5f || levers[0] == null) return;
            sat = -1f;
            var posed = player.GetComponentInChildren<IKController>();   // the body the hands are posed on
            if (posed == null) { Tbm.Log.Out("Excavator sticks not fitted: the operator has no hand posing."); return; }
            for (var side = 0; side < 2; side++)
            {
                // the arm's own constraint names its bones
                var arm = posed.rigConstraints[(int)(side == 0 ? AvatarIKGoal.LeftHand : AvatarIKGoal.RightHand)].tbConstraint;
                if (arm == null || arm.data.root == null || arm.data.mid == null || arm.data.tip == null)
                {
                    Tbm.Log.Out("Excavator sticks not fitted: the body has no arm bones.");
                    return;
                }

                var shoulder = arm.data.root;
                var elbow = arm.data.mid;
                var hand = arm.data.tip;
                var upper = Vector3.Distance(shoulder.position, elbow.position);
                var fore = Vector3.Distance(elbow.position, hand.position);
                var from = home.InverseTransformPoint(shoulder.position);   // in the cab's own space, however far the house has swung
                var wrist = new Vector3(from.x + (side == 0 ? -ElbowOut : ElbowOut),
                    from.y - upper * Mathf.Cos(ArmForward * Mathf.Deg2Rad),
                    from.z + upper * Mathf.Sin(ArmForward * Mathf.Deg2Rad) + fore);
                var out_ = side == 0 ? -1f : 1f;
                var prefix = side == 0 ? "Left" : "Right";
                var hip = Bone(posed.transform, prefix + "UpLeg");
                var knee = Bone(posed.transform, prefix + "Leg");
                var ankle = Bone(posed.transform, prefix + "Foot");

                // the joystick stands outside the thigh; the travel lever between the legs
                var outward = Mathf.Abs(wrist.x - seat.x);
                var travelAt = wrist.z + Behind + TravelAhead;
                var inward = TravelApart;
                if (hip != null && knee != null && ankle != null)
                {
                    outward = Mathf.Max(outward, (LegAt(hip.Value, knee.Value, ankle.Value, wrist.z + Behind).x - seat.x) * out_ + LegRound + Clear);
                    inward = Mathf.Clamp((LegAt(hip.Value, knee.Value, ankle.Value, travelAt).x - seat.x) * out_ - LegRound - Clear, TravelLeast, TravelApart);
                    Tbm.Log.Out($"Excavator sticks: {prefix} leg hip {hip.Value:F2}, knee {knee.Value:F2}, ankle {ankle.Value:F2}; joystick {outward:F2} out, travel lever {inward:F2} out from the middle of the seat.");
                }

                var was = levers[side].parent.localPosition.y + Grip;
                levers[side].parent.localPosition = new Vector3(seat.x + out_ * outward, wrist.y - Grip, wrist.z + Behind);
                levers[side + 2].parent.localPosition = new Vector3(seat.x + out_ * inward, wrist.y - 0.56f, travelAt);
                // each hand is centred on its knob, and the knob is turned to run through the fingers
                var fingers = hand.GetComponentsInChildren<Transform>();
                var joints = new[] { "HandMiddle1", "HandMiddle2", "HandMiddle3", "HandThumb3", "HandIndex1", "HandPinky1" }
                    .Select(n => fingers.FirstOrDefault(t => t.name == prefix + n)).Where(t => t != null)
                    .Select(t => Quaternion.Inverse(hand.rotation) * (t.position - hand.position)).ToArray();
                if (joints.Length == 6)
                {
                    var across = joints[4] - joints[5];   // little finger to forefinger
                    var axis = across.normalized;
                    var fist = (joints[0] + joints[1] + joints[2] + joints[3]) / 4f;
                    var along = axis * Vector3.Dot((joints[4] + joints[5]) / 2f - fist, axis);   // to the middle of the hand's width
                    foreach (var i in new[] { side, side + 2 })
                    {
                        var top = new Vector3(0f, i < 2 ? Grip : 0.5f, 0f);
                        grips[i].localPosition = top - levers[i].InverseTransformVector(grips[i].rotation * fist);
                        var knob = levers[i].Find("tbmLeverKnob");
                        if (knob == null) continue;
                        var lean = levers[i].InverseTransformDirection(grips[i].rotation * axis);
                        knob.localRotation = Quaternion.FromToRotation(Vector3.up, lean.y < 0f ? -lean : lean);
                        knob.localPosition = top + levers[i].InverseTransformVector(grips[i].rotation * along) - knob.localRotation * top;
                    }

                    Tbm.Log.Out($"Excavator sticks: {prefix} fist {fist.ToString("F3")} from the wrist, {across.magnitude:F3} across the knuckles.");
                }
                else
                {
                    Tbm.Log.Out($"Excavator sticks: {prefix} hand, fingers not found among " + string.Join(", ", fingers.Select(t => t.name)));
                }

                Tbm.Log.Out($"Excavator sticks fitted, {prefix}: shoulder ({from.x:F2}, {from.y:F2}, {from.z:F2}), upper arm {upper:F2}, forearm {fore:F2}; wrist height {was:F2} -> {wrist.y:F2}, seat {seat.y:F2}.");
            }
        }

        /// <summary>A bone's place in the cab, or null.</summary>
        private Vector3? Bone(Transform body, string name)
        {
            var bone = body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == name);
            return bone == null ? (Vector3?)null : home.InverseTransformPoint(bone.position);
        }

        /// <summary>Where a leg is, as far forward as <paramref name="forward"/>: along the thigh to the knee, then down the shin.</summary>
        private static Vector3 LegAt(Vector3 hip, Vector3 knee, Vector3 ankle, float forward)
        {
            var a = forward <= knee.z ? hip : knee;
            var b = forward <= knee.z ? knee : ankle;
            return Vector3.Lerp(a, b, Mathf.Approximately(a.z, b.z) ? 0f : Mathf.InverseLerp(a.z, b.z, forward));
        }

        /// <summary>The operator goes round with the house: seat, facing, view and hands.</summary>
        private void Cab(EntityPlayerLocal player, bool aboard, float swung)
        {
            var at = House.At(seat);
            Owner.Seat = at;
            if (aboard)
            {
                var facing = driven.GetAttachedToInfo(0).enterRotation;
                player.ModelTransform.localPosition = at;
                player.ModelTransform.localEulerAngles = facing + new Vector3(0f, (float)swing, 0f);
                if (swung != 0f && player.vp_FPCamera != null) player.vp_FPCamera.yaw3P += swung;   // the view goes with the cab
            }

            Fit(player, aboard);
            for (var h = 0; h < 2; h++)
            {
                if (hands[h] == null || grips[h] == null || grips[2 + h] == null) continue;
                var grip = Holding(h);
                // reach across between levers in the house's own space, so a swinging house doesn't leave the hands behind
                if (swung != 0f) hands[h].SetPositionAndRotation(vehicle.TransformPoint(Move.About(new Vector3(0f, 0f, (float)G.SlewAt), Quaternion.AngleAxis(swung, Vector3.up)).At(vehicle.InverseTransformPoint(hands[h].position))),
                    vehicle.rotation * Quaternion.AngleAxis(swung, Vector3.up) * Quaternion.Inverse(vehicle.rotation) * hands[h].rotation);
                hands[h].position = Vector3.MoveTowards(hands[h].position, grip.position, HandSpeed * Time.deltaTime);
                hands[h].rotation = Quaternion.RotateTowards(hands[h].rotation, grip.rotation, 360f * Time.deltaTime);
            }
        }

        /// <summary>Tracks can turn the machine on the spot, which the truck underneath cannot.</summary>
        private void FixedUpdate()
        {
            if (driven == null || driven.PhysicsTransform == null) return;
            var body = driven.PhysicsTransform.GetComponent<Rigidbody>();
            if (body == null || body.isKinematic) return;
            Bear(body);
            if (strain.Length > 0) body.AddTorque(body.transform.forward * (body.mass * 0.5f * Mathf.Sin(Time.time * 40f)), ForceMode.Force);
            if (react != 0f && Vector3.Dot(body.transform.up, Vector3.up) > 0.7f)
            {
                var turning = body.angularVelocity;
                turning.y = -react * PivotRate;
                body.angularVelocity = turning;
                body.velocity = new Vector3(0f, body.velocity.y, 0f);
                return;
            }

            if (pivot == 0f || Planted || Vector3.Dot(body.transform.up, Vector3.up) < 0.7f) return;
            var spinning = body.angularVelocity;
            spinning.y = pivot * PivotRate;
            body.angularVelocity = spinning;
            // the truck's steered front tyres would turn the spin into driving off: hold it where it is
            body.velocity = new Vector3(0f, body.velocity.y, 0f);
        }

        /// <summary>The controls, on screen while in the seat, for whichever of keys or gamepad was last used.</summary>
        private void OnGUI()
        {
            if (!Here || !Keys(out _)) return;
            var lines = new List<string>(padLast
                ? new[]
                {
                    "Tracks forward", "LT left, RT right",
                    "Track backward", "hold LB / RB with it",
                    rotating ? "Turn claw / stick" : "Swing / stick", "Left stick",
                    "Boom down / up", "Right stick, forward / back",
                    gripping ? "Jaws shut / open" : claw ? "Tip the claw" : "Bucket curl / dump", "Right stick, sideways",
                }
                : new[]
                {
                    "Drive / turn", "W A S D",
                    "Swing / stick", "hold left mouse",
                    "Boom down / up", "hold right mouse, or Up / Down",
                    claw ? "Tip the claw" : "Bucket curl / dump", "hold right mouse, or Left / Right",
                });
            if (claw) lines.AddRange(padLast ? new[] { rotating ? "Back to swing" : "Turn the claw", "click left stick", gripping ? "Back to tipping" : "Work the jaws", "click right stick" } : new[] { "Jaws shut / open", "Z / C", "Turn the claw", ", / ." });
            if (padLast) lines.AddRange(new[] { "Look around", "D-pad right, on / off" });
            if (strain.Length > 0) lines.AddRange(new[] { strain, "" });
            if (Time.time < gauged) lines.AddRange(new[] { gauges, "" });

            var size = Mathf.Clamp(Screen.height / 62, 12, 30);
            if (cardText == null) cardText = new GUIStyle(GUI.skin.label) { wordWrap = false };
            cardText.fontSize = size;
            var row = size * 1.45f;
            var box = new Rect(12f, 12f, size * 26f, row * (lines.Count / 2 + 1) + 12f);
            var was = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.72f, 0.1f);
            GUI.Label(new Rect(box.x + 10f, box.y + 6f, box.width, row), claw ? "GRAPPLE EXCAVATOR (ISO)" : "EXCAVATOR (ISO)", cardText);
            for (var i = 0; i < lines.Count; i += 2)
            {
                var y = box.y + 6f + row * (i / 2 + 1);
                GUI.Label(new Rect(box.x + 10f, y, size * 10f, row), lines[i], cardText);
                GUI.Label(new Rect(box.x + 10f + size * 10f, y, size * 16f, row), lines[i + 1], cardText);
            }

            GUI.color = was;
        }

        private void OnDestroy()
        {
            Owner?.Forget();
            // the particles stay with the truck: turn them back (their places are put back with the truck's)
            foreach (var c in carried)
            {
                if (c.At != null && vehicle != null) c.At.rotation = vehicle.rotation * c.Turn;
            }

            if (home != null) Destroy(home.gameObject);
            foreach (var hand in hands)
            {
                if (hand != null) Destroy(hand.gameObject);
            }
        }
    }
}

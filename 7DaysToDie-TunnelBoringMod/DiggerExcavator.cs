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
            public Move Was;                           // where it was before this frame's levers
            public Vector3[] Hull;                     // the outermost points, both sides, of anything on the arm that plants meet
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
        private float leftSpeed, rightSpeed;           // each track, m/s
        private float swingRate;                       // the house, degrees a second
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
        private float gave;   // degrees the boom has been forced back since the last log line
        private readonly List<Point?> rests = new List<Point?>();   // each probe's place on the bucket, as modelled; none for other parts
        private float heldAt = -1f;   // when the wheels last gave up their grip for the tracks' own
        internal void TracksHeld() => heldAt = Time.time;
        private Vector3 anchor;
        private float depth;
        private readonly DiggerTrench trench = new DiggerTrench(Hydraulics.Excavator, "Excavator");
        private float cutting;                         // until when the ground is giving way to the bucket
        private bool Cutting => Time.time < cutting;
        private float load;                            // how hard the arm is working, 0 to 1
        private float react;                           // the tracks turning under a swing that cannot move: -1 to 1
        private string strain = "";                    // what has the arm stopped, for the card
        private float strainLogged;
        private Point? teeth;                          // the bucket's far point, side on, as modelled
        private BucketShape.Sample[] shape;            // the bucket's outline, side on, as modelled
        private float halfWide;                        // and half its width
        private readonly List<BucketShape.Face> faces = new List<BucketShape.Face>();   // of each working point
        private float borne;
        private bool[] working;                        // the joints being driven, and until when that holds
        private float workingUntil;
        private float share;                           // of the machine's weight on the arm
        private DiggerGrab grab;                       // what the grapple holds
        private Vector3 between;                       // the middle of the jaws, in the vehicle's space
        private float crushed;                         // when to look again for plants in the way
        private float backDepth;                       // how far the back of the bucket is in
        private float bitUntil;                        // the teeth were lately in the ground
        private float rockUntil;                       // while rock holds the arm, it goes in hardly at all
        private float wholeUntil;                      // while the bucket's flank is going through the ground
        private readonly Dictionary<Moving, bool[]> edges = new Dictionary<Moving, bool[]>();   // which of its points can cut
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
            var arm = working || part == P.Boom || part == P.Stick;
            if (shoes || arm || part == P.Hose || part.ToString().EndsWith("Cylinder"))
            {
                m.Mesh = at.GetComponent<MeshFilter>().sharedMesh;
                m.Modelled = m.Mesh.vertices;
                var model = transform;
                m.Rest = m.Modelled.Select(v => DiggerWheels.Rest(model, at.GetComponent<MeshFilter>(), v)).ToArray();
            }

            if (shoes) Loop(m);
            if (working) m.Ends = Ends(m.Rest);
            if (arm) m.Hull = Ends(m.Rest, -0.05f).Concat(Ends(m.Rest, 0.05f)).Distinct().ToArray();
            parts.Add(m);
        }

        /// <summary>The points furthest each way, side on: the ones that can meet the ground.</summary>
        private static Vector3[] Ends(Vector3[] points, float aside = 0f) => points.Length == 0 ? points : Enumerable.Range(0, 12).Select(i =>
        {
            var a = i * Mathf.PI / 6f;
            var way = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
            return points.OrderByDescending(p => Vector3.Dot(p, way) + aside * p.x).First();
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

        private const double CarryBoom = 10;   // degrees: where the shaker holds the boom

        /// <summary>The height in the world of the lowest point of the bucket or grapple with the arm so.</summary>
        private float Lowest(ExcavatorLinkage.Pose pose, double turned)
        {
            var head = Move.About(new Vector3(0f, 0f, (float)G.SlewAt), Quaternion.AngleAxis((float)turned, Vector3.up)).After(From(pose.Bucket));
            var low = float.MaxValue;
            foreach (var m in parts)
            {
                if (m.Ends == null) continue;
                foreach (var v in m.Ends) low = Mathf.Min(low, vehicle.TransformPoint(head.At(v)).y);
            }

            return low + global::Origin.position.y;
        }

        // the arm as it was before the shaker took it
        private (double swing, double boom, double stick, double tilt, double spin, double jaws)? before;

        /// <summary>
        /// The shaker works each joint through its whole reach in turn, with the levers to match, and runs the tracks. A grapple that
        /// holds something keeps its jaws as they are.
        /// </summary>
        private void Shaken(VehicleShaker rig, float t)
        {
            if (before == null) before = (swing, boom, stick, tilt, spin, jaws);
            var was = before.Value;
            var toSwing = rig.Sweep(ShakeMath.Act.Swing, was.swing, was.swing - 170, was.swing + 170);
            // the boom is carried raised while the others move, or the ground would stop them
            var carry = was.boom + (Math.Max(was.boom, CarryBoom) - was.boom) * Mathf.Clamp01(rig.Since / 3f);
            var toBoom = rig.Sweep(ShakeMath.Act.Boom, carry, G.BoomLow, G.BoomHigh);
            var toStick = rig.Sweep(ShakeMath.Act.Stick, was.stick, G.StickIn, G.StickOut);
            var toTilt = rig.Sweep(ShakeMath.Act.Bucket, was.tilt, G.TiltShort, G.TiltLong);
            // nothing goes into the ground: a move that would is not made (one back up is)
            if (G.TryPose(pins, toBoom, toStick, toTilt, out var next) && G.TryPose(pins, boom, stick, tilt, out var now))
            {
                var low = Lowest(next, toSwing);
                if (low >= rig.Ground || low >= Lowest(now, swing))
                {
                    swing = Mathf.Repeat((float)toSwing + 180f, 360f) - 180f;
                    (boom, stick, tilt) = (toBoom, toStick, toTilt);
                }
            }
            if (claw && !(grab != null && grab.Carrying))
            {
                spin = rig.Sweep(ShakeMath.Act.Extras, was.spin, was.spin - 180, was.spin + 180);
                jaws = rig.Sweep(ShakeMath.Act.Extras, was.jaws, G.JawShut, G.JawOpen);
                shown = false;
            }

            // tips: left lever sideways and fore, right fore and sideways
            wanted = new Vector4(-rig.Lever(ShakeMath.Act.Swing), rig.Lever(ShakeMath.Act.Stick), -rig.Lever(ShakeMath.Act.Boom), rig.Lever(ShakeMath.Act.Bucket));
            var run = rig.Spin / 360f;
            travel = new Vector2(run, run);
            leftRun += run * t;
            rightRun += run * t;
            shown = false;
        }

        private void PutBack()
        {
            (swing, boom, stick, tilt, spin, jaws) = before.Value;
            before = null;
            shown = false;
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
            var rig = driven != null && !aboard ? VehicleShaker.Of(driven) : null;
            if (rig != null) Shaken(rig, t);
            else if (before != null) PutBack();

            Levers(aboard, t);
            var was = (swing, boom, stick, tilt, spin, jaws, leftRun, rightRun);
            RearControls.Work(true, tips[0].x, tips[0].y, tips[1].y, tips[1].x, out var swingLeft, out var boomDown, out var stickOut, out var curl);
            var held = (swing, boom, stick, tilt, spin, jaws);   // to go back to, if the ground will not give
            var high = touching >= 0 && touching < probes.Count ? probes[touching].y : float.MaxValue;   // the planted point, on the body
            var strayed = Strayed();
            react = 0f;
            strain = "";
            var slowed = 1f - 0.7f * load;   // the pumps slow as the load rises
            load = 0f;

            // the stick and bucket draw through the ground, with what their cylinders have where they are
            trench.Scraping = false;
            var give = -1;                                   // a held joint the ground is forcing back
            var giveWay = 0f;                                // and which way: positive raises, or lengthens the bucket cylinder
            if (!claw && aboard && (boomDown != 0f || stickOut != 0f || curl != 0f))
            {
                var soon = Hydraulics.Excavator.Speeds(-boomDown, stickOut, curl);
                var nextBoom = Clamp(boom + soon.boom * Ahead, G.BoomLow, G.BoomHigh);
                var nextStick = Clamp(stick + soon.stick * Ahead, G.StickIn, G.StickOut);
                var nextTilt = Clamp(tilt + soon.tilt * Ahead, G.TiltShort, G.TiltLong);
                var met = Against(nextBoom, nextStick, nextTilt, Vector3.zero);
                if (met.soil != null && Hydraulics.TryArm(pins, boom, stick, tilt, met.at, out var arm) && Hydraulics.TryArm(pins, nextBoom, nextStick, nextTilt, met.at, out var next))
                {
                    var way = new Point(next.Tip.Z - arm.Tip.Z, next.Tip.Y - arm.Tip.Y);
                    var far = Math.Sqrt(way.Z * way.Z + way.Y * way.Y);
                    if (far > 0.001)
                    {
                        way = new Point(way.Z / far, way.Y / far);
                        var driven = new[] { boomDown != 0f, stickOut != 0f, curl != 0f };
                        var push = Hydraulics.Excavator.At(arm, way, driven);
                        (working, workingUntil) = (driven, Time.time + 0.3f);
                        var side = Mathf.Abs(Mathf.DeltaAngle(0f, (float)swing));
                        var stands = Hydraulics.Excavator.Stands(way, Math.Abs(arm.Tip.Z - G.SlewAt), Footing(side),
                            DiggerTrench.Under(vehicle.position + global::Origin.position).Track * (1 - Lifted()));
                        var need = ArmGround.Need(met, SoilForce.BucketWide);
                        var has = Math.Min(push.Has, stands);
                        Gauge(push, need);
                        if (need > has && met.soil.Cohesion > 100) rockUntil = Time.time + 0.5f;
                        // soft rock too much to cut through can still be scraped, if the teeth have a shave's force
                        if (need > has && met.soil == SoilForce.WeakRock && met.face == BucketShape.Face.Teeth &&
                            SoilForce.Cut(met.soil, SoilForce.Shave, SoilForce.BucketWide) <= has)
                        {
                            trench.Scraping = true;
                            cutting = Time.time + 0.4f;
                            load = 1f;
                            strain = $"SCRAPING {met.soil.Name}: needs {need:F0} kN to cut through, has {has:F0}";
                        }
                        else if (need <= has)
                        {
                            cutting = met.face == BucketShape.Face.Back ? 0f : Time.time + 0.4f;
                            load = Mathf.Clamp01((float)(need / has));
                        }
                        else if (push.Limit >= 0 && !driven[push.Limit])
                        {
                            cutting = 0f;
                            give = push.Limit;
                            giveWay = -Mathf.Sign((float)push.About[give]) * (give == Hydraulics.Bucket ? Mathf.Sign((float)arm.Lever[give]) : 1f);
                            strain = $"{Hydraulics.Names[give].ToUpperInvariant()} FORCED BACK in {met.soil.Name} {ArmGround.On(met.face)}: needs {need:F0} kN, holds {push.Has:F0}";
                        }
                        else
                        {
                            // ground that will not cut: the levers still work the cylinders, and whatever is weakest moves. The planted
                            // bucket (Bear) lifts or drags the machine, and the arm is held (below) where nothing gives
                            cutting = 0f;
                        }
                    }
                }
            }

            // the house gathers speed as fast as the swing motor's torque can turn it: more slowly with the arm out. The house's own
            // inertia, t.m2, is assumed; the arm's 3.75 t is taken a little past halfway out
            var inertia = 45 + 3.75 * Math.Pow(0.55 * Reach(), 2);
            swingRate = Mathf.MoveTowards(swingRate, (float)(-swingLeft * G.SwingSpeed * slowed),
                (float)(SoilForce.SwingTorque / inertia * Mathf.Rad2Deg) * t);
            var swingStep = swingRate * t;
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
                        swingStep = swingRate = 0f;
                    }
                    else
                    {
                        load = Mathf.Max(load, (float)(need / has));
                        swingStep *= 1f - 0.8f * (float)(need / has);
                        cutting = wholeUntil = Time.time + 0.4f;
                    }
                }
            }

            swing = Mathf.Repeat((float)(swing + swingStep) + 180f, 360f) - 180f;
            var rates = Hydraulics.Excavator.Speeds(-boomDown, stickOut, curl);
            var toBoom = Clamp(boom + rates.boom * t * slowed, G.BoomLow, G.BoomHigh);
            var toStick = Clamp(stick + rates.stick * t * slowed, G.StickIn, G.StickOut);
            var toTilt = Clamp(tilt + rates.tilt * t * slowed, G.TiltShort, G.TiltLong);
            if (give == Hydraulics.Boom) toBoom = Clamp(boom + Hydraulics.Excavator.Speeds(giveWay, 0, 0).boom * 0.5f * t, G.BoomLow, G.BoomHigh);
            if (give == Hydraulics.Stick) toStick = Clamp(stick + Hydraulics.Excavator.Speeds(0, giveWay, 0).stick * 0.5f * t, G.StickIn, G.StickOut);
            if (give == Hydraulics.Bucket) toTilt = Clamp(tilt + Hydraulics.Excavator.Speeds(0, 0, giveWay).tilt * 0.5f * t, G.TiltShort, G.TiltLong);
            if (G.TryPose(pins, toBoom, toStick, toTilt, out _))
            {
                boom = toBoom;
                stick = toStick;
                tilt = toTilt;
            }

            // driving with the bucket in the ground drags it through what the tracks can shift, and is held by what they cannot
            if (!claw && aboard && driving != Vector2.zero)
            {
                // ahead or back with the house near the line of the tracks, a face of the bucket leads; otherwise its flank does
                var along = Mathf.Abs(driving.x) > 0.1f && Mathf.Abs(Mathf.Cos((float)swing * Mathf.Deg2Rad)) > 0.7f;
                var met = along ? Against(boom, stick, tilt, vehicle.forward * (0.2f * Mathf.Sign(driving.x))) : default(ArmGround.Meeting);
                if (!along)
                {
                    var flank = Meets(swing, boom, stick, tilt, true);
                    (met.soil, met.buried) = (flank.soil, flank.buried);
                }

                if (met.soil != null)
                {
                    var need = along ? ArmGround.Need(met, SoilForce.BucketWide) : SoilForce.Side(met.soil, met.buried);
                    var has = SoilForce.Weight * DiggerTrench.Under(vehicle.position + global::Origin.position).Track;
                    if (need < has && !along) cutting = wholeUntil = Time.time + 0.4f;
                    else if (need < has) cutting = met.face == BucketShape.Face.Back ? 0f : Time.time + 0.4f;
                    else strain = $"HELD by the bucket in {met.soil.Name}: needs {need:F0} kN, tracks have {has:F0}";
                }
            }

            if (strain.Length > 0 && Time.time > strainLogged)
            {
                strainLogged = Time.time + 1f;
                Tbm.Log.Out($"Excavator strain: {strain}; reach {Reach():F1} m, lifted {Lifted():F2}, tracks turning {react:F2}.");
            }

            if (claw && rig == null)
            {
                spin = Mathf.Repeat((float)(spin + turnClaw * G.SpinSpeed * t) + 180f, 360f) - 180f;
                // opening a loaded grapple goes gently, so the grip can be eased without losing it
                var speed = G.JawSpeed * (grab != null && grab.Carrying && moveJaws > 0f ? 0.4 : 1);
                var shuts = Math.Max(G.JawShut, grab?.ShutsAt ?? G.JawShut);
                jaws = Clamp(jaws + moveJaws * speed * t, Math.Min(shuts, jaws), G.JawOpen);
                Grapple(moveJaws);
            }

            Tracks();
            var swung = Mathf.DeltaAngle((float)was.swing, (float)swing);
            var moved = !shown || was != (swing, boom, stick, tilt, spin, jaws, leftRun, rightRun);
            foreach (var m in parts) m.Was = m.Now;
            if (moved) Show();
            Probe();
            // planted, the arm goes only as far ahead of the machine as this; not planted, only so deep. Both readings are taken against
            // the body as it stands this frame, so any growth is the arm's: a margin per frame would let a slow arm creep in
            var stops = Planted
                ? Strayed() > PlantMath.Lead && Strayed() > strayed + 0.0001f
                : (!Cutting || trench.Scraping) && depth > (Time.time < rockUntil ? 0.15 : G.StallDepth) && Deepest(out _, out _) > depth + 0.002f;
            // raising is never refused: the boom going up, or anything that takes the planted point up on the machine
            var lifting = boomDown < 0f || touching >= 0 && touching < probes.Count && probes[touching].y > high + 0.0001f;
            // cutting, the teeth lead: the back must not go on down through what they have not taken out
            if (!claw && Cutting && Time.time >= wholeUntil)
            {
                var back = Deepest(out _, out _, true);
                stops |= back > (float)G.StallDepth && back > backDepth + 0.002f;
            }

            // at the real machine's speeds one frame can be more than the whole lead: take the part of it that fits
            if (moved && stops && !lifting && Planted)
            {
                var to = (boom, stick, tilt);
                for (var part = 0.5; part > 0.1 && stops; part /= 2)
                {
                    boom = held.boom + (to.boom - held.boom) * part;
                    stick = held.stick + (to.stick - held.stick) * part;
                    tilt = held.tilt + (to.tilt - held.tilt) * part;
                    Show();
                    Probe();
                    stops = Strayed() > PlantMath.Lead && Strayed() > strayed + 0.0001f;
                }
            }

            if (moved && stops && !lifting)
            {
                (swing, boom, stick, tilt, spin, jaws) = held;
                swung = 0f;
                if (Planted && strain.Length == 0 && (boomDown != 0f || stickOut != 0f || curl != 0f)) strain = "HELD: the machine has not followed the arm";
                Show();
                Probe();
            }

            if (moved && Resist(held, t, boomDown != 0f || stickOut != 0f || curl != 0f, new[] { boomDown != 0f, stickOut != 0f, curl != 0f }, swingStep))
            {
                swung = 0f;
                Show();
                Probe();
            }

            GiveWay();
            depth = Deepest(out _, out _);
            backDepth = claw ? 0f : Deepest(out _, out _, true);
            if (Cutting) Cut();
            trench.Work();
            Crush(aboard, moved);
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

        /// <summary>The bucket's outline against the ground, moving to this pose and on by <paramref name="shift"/> (in the world's directions).</summary>
        private ArmGround.Meeting Against(double toBoom, double toStick, double toTilt, Vector3 shift)
        {
            if (Shape() == null || !G.TryPose(pins, toBoom, toStick, toTilt, out var next) || !G.TryPose(pins, boom, stick, tilt, out var now)) return default;
            var turn = Move.About(new Vector3(0f, 0f, (float)G.SlewAt), Quaternion.AngleAxis((float)swing, Vector3.up));
            var from = turn.After(From(now.Bucket));
            var to = turn.After(From(next.Bucket));
            Vector3 Rest(Point p, float x) => new Vector3(x, (float)(p.Y + G.Up), (float)p.Z);
            return ArmGround.Against(shape, halfWide,
                (p, x) => vehicle.TransformPoint(from.At(Rest(p, x))),
                (p, x) => vehicle.TransformPoint(to.At(Rest(p, x))) + shift,
                o => vehicle.TransformDirection(to.Turn * new Vector3(0f, (float)o.Y, (float)o.Z)));
        }

        private BucketShape.Sample[] Shape()
        {
            if (shape != null) return shape;
            var bucket = parts.Where(m => m.Part == P.Bucket && m.Rest != null).SelectMany(m => m.Rest).ToList();
            if (bucket.Count == 0) return null;
            halfWide = (bucket.Max(v => v.x) - bucket.Min(v => v.x)) / 2f;
            shape = BucketShape.Of(bucket.Select(v => new Point(v.z, v.y - G.Up)), pins.Bucket, 0.15);
            Tbm.Log.Out($"Excavator bucket: {2f * halfWide:F2} m wide; outline " + string.Join("; ", shape.GroupBy(s => s.Face).Select(g =>
                $"{g.Key} {g.Count()} points, {g.Min(s => s.At.Z):F2} to {g.Max(s => s.At.Z):F2} forward, {g.Min(s => s.At.Y):F2} to {g.Max(s => s.At.Y):F2} up")) + ".");
            return shape;
        }

        /// <summary>For each column of cells the bucket is over, how deep its lowest point there is in the ground.</summary>
        private Dictionary<Vector2i, (float depth, SoilForce.Soil soil)> Columns(Move head)
        {
            var lowest = new Dictionary<Vector2i, Vector3>();
            var highest = new Dictionary<Vector2i, Vector3>();
            foreach (var m in parts)
            {
                if (m.Part != P.Bucket || m.Rest == null || m.At == null) continue;
                foreach (var v in m.Rest)
                {
                    var at = vehicle.TransformPoint(head.At(v)) + global::Origin.position;
                    var column = new Vector2i(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z));
                    if (!lowest.TryGetValue(column, out var was) || at.y < was.y) lowest[column] = at;
                    if (!highest.TryGetValue(column, out var top) || at.y > top.y) highest[column] = at;
                }
            }

            return lowest.ToDictionary(c => c.Key, c =>
            {
                var depth = DiggerTrench.Buried(c.Value, out var soil);
                var over = DiggerTrench.Buried(highest[c.Key], out var above);
                return above == SoilForce.Rock && soil != SoilForce.Rock ? (over, above) : (depth, soil);
            });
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

        /// <summary>The jaws take what they both touch, hold it while they stay shut on it, and let it go when opened.</summary>
        private void Grapple(float moveJaws)
        {
            var head = parts.FirstOrDefault(m => m.Part == P.Head && m.At != null);
            if (head == null) return;
            if (grab == null) grab = new DiggerGrab(transform.gameObject.layer, () => driven != null ? driven.entityId : -1, vehicle);
            grab.Restore(head.At, jaws);
            // between the two jaws' tips, as modelled
            var there = head.Now.At(new Vector3(0f, 3.75f + (float)G.Up, 8.5f));
            between = vehicle.InverseTransformPoint(vehicle.TransformPoint(there));
            grab.Work(head.At, Jaw(P.InnerJaw), Jaw(P.OuterJaw), vehicle.TransformPoint(there), jaws, moveJaws, CanLift(there));
        }

        /// <summary>About sixty points spread over a jaw, in Unity's coordinates.</summary>
        private List<Vector3> Jaw(P part)
        {
            var points = new List<Vector3>();
            foreach (var m in parts)
            {
                if (m.Part != part || m.Rest == null) continue;
                var step = Math.Max(1, m.Rest.Length / 60);
                for (var i = 0; i < m.Rest.Length; i += step) points.Add(vehicle.TransformPoint(m.Now.At(m.Rest[i])));
            }

            return points;
        }

        /// <summary>The most the machine can raise with its jaws there (in the vehicle's space), kN: the cylinders, and not tipping.</summary>
        private double CanLift(Vector3 there)
        {
            var side = Mathf.Abs(Mathf.DeltaAngle(0f, (float)swing));
            var reach = new Vector2(there.x, there.z - (float)G.SlewAt).magnitude;
            var up = new Point(0, 1);
            var most = Hydraulics.Excavator.Stands(up, reach, Footing(side), 0);
            if (Hydraulics.TryArm(pins, boom, stick, tilt, new Point(8.5, 3.75), out var arm)) most = Math.Min(most, Hydraulics.Excavator.At(arm, up, new[] { true, true, true }).Has);
            return most;
        }

        /// <summary>
        /// How far from the middle the machine tips, with the arm this many degrees off straight ahead: the ends of the tracks' flat
        /// run (where DiggerSpike puts the wheels), or their sides.
        /// </summary>
        private static double Footing(float side) => side < 45f ? 2.75 : side > 135f ? 2.45 : 1.9;

        /// <summary>Plants give way to the tracks as it moves, and to the arm.</summary>
        private void Crush(bool aboard, bool moved)
        {
            if (!aboard || Time.time < crushed || driving == Vector2.zero && !moved) return;
            crushed = Time.time + 0.1f;
            var id = GameManager.Instance.World.GetPrimaryPlayerId();
            if (driving != Vector2.zero)
            {
                var ahead = driving.x > 0.1f ? 1.2f : driving.x < -0.1f ? -1.2f : 0f;
                for (var x = -2.4f; x <= 2.41f; x += 0.8f)
                for (var z = -3f + Mathf.Min(0f, ahead); z <= 3f + Mathf.Max(0f, ahead); z += 0.75f)
                {
                    DiggerCrush.At(vehicle.TransformPoint(new Vector3(x, 0.6f, z)) + global::Origin.position, id);
                    DiggerCrush.At(vehicle.TransformPoint(new Vector3(x, 1.5f, z)) + global::Origin.position, id);
                }
            }

        }

        // the cells that stopped the arm last: they go on stopping it while it presses, even if the machine has since rocked into them
        private readonly HashSet<Vector3i> holding = new HashSet<Vector3i>();
        private readonly Dictionary<Vector3i, Vector3> met = new Dictionary<Vector3i, Vector3>(), stood = new Dictionary<Vector3i, Vector3>();
        private float straining;      // until when the last thing pushed on counts as the same push
        private readonly Dictionary<Vector3i, double> owed = new Dictionary<Vector3i, double>();   // damage not yet a whole point

        /// <summary>
        /// The cells the arm is in now, and those it would be in had the levers not moved it; both on the body as it stands this frame,
        /// so that only the arm's own movement, and its driving, tells them apart.
        /// </summary>
        private void Sweep()
        {
            met.Clear();
            stood.Clear();
            var behind = vehicle.forward * (driving.x > 0.1f ? 0.15f : driving.x < -0.1f ? -0.15f : 0f);
            foreach (var m in parts)
            {
                if (m.At == null || m.Hull == null) continue;
                DiggerCrush.Cells(m.Hull.Select(p => vehicle.TransformPoint(m.Now.At(p))).ToArray(), met);
                DiggerCrush.Cells(m.Hull.Select(p => vehicle.TransformPoint(m.Was.At(p)) - behind).ToArray(), stood);
            }
        }

        /// <summary>
        /// What is built or growing stands in the arm's way. It holds the arm while the cylinders work at it (WreckMath) and then gives;
        /// a swing with the speed goes through at a blow; what is too much stops it. The machine takes the push back.
        /// True if the arm has been put back where it was.
        /// </summary>
        private bool Resist((double swing, double boom, double stick, double tilt, double spin, double jaws) held, float dt, bool levering, bool[] used, float swingStep)
        {
            if (dt <= 0f) return false;
            Sweep();
            // everything newly met, each once however many of its cells are: the raw cells too, in case the arm is already in them
            var things = new Dictionary<Vector3i, DiggerCrush.Thing>();
            var cells = new List<Vector3i>();
            var worst = default(DiggerCrush.Thing);
            var place = Vector3.zero;
            var all = 0.0;
            foreach (var pair in met)
            {
                // newly entered, or still being pressed into
                var pressed = holding.Contains(pair.Key) && stood.TryGetValue(pair.Key, out var before) &&
                              Vector3.Dot(pair.Value - before, pair.Key.ToVector3Center() - global::Origin.position - before) > 0f;
                if (stood.ContainsKey(pair.Key) && !pressed || !DiggerCrush.Find(pair.Key, out var thing)) continue;
                cells.Add(pair.Key);
                if (things.ContainsKey(thing.Cell)) continue;
                things.Add(thing.Cell, thing);
                all += thing.Needs;
                if (things.Count > 1 && thing.Needs <= worst.Needs) continue;
                (worst, place) = (thing, pair.Value);
            }

            var found = things.Count > 0;
            var asked = levering || swingStep != 0f || driving != Vector2.zero;
            if (!found || !asked)
            {
                holding.Clear();
                return false;
            }

            // which way the arm is going there, and what it has behind it
            var swinging = Mathf.Abs(swingStep) > 0.0001f;
            var radius = place - vehicle.TransformPoint(new Vector3(0f, 0f, (float)G.SlewAt));
            var reach = Vector3.ProjectOnPlane(radius, vehicle.up).magnitude;
            var way = Vector3.Cross(vehicle.up, radius).normalized * Mathf.Sign(swingStep);
            var has = swinging ? SoilForce.Swing(reach) : 0;
            if (levering && Hydraulics.TryArm(pins, held.boom, held.stick, held.tilt, new Point(8.5, 3.75), out var from) &&
                Hydraulics.TryArm(pins, boom, stick, tilt, new Point(8.5, 3.75), out var to))
            {
                var move = new Point(to.Tip.Z - from.Tip.Z, to.Tip.Y - from.Tip.Y);
                var far = Math.Sqrt(move.Z * move.Z + move.Y * move.Y);
                if (far > 0.0001)
                {
                    move = new Point(move.Z / far, move.Y / far);
                    var push = Math.Min(Hydraulics.Excavator.At(from, move, used).Has,
                        Hydraulics.Excavator.Stands(move, Math.Abs(from.Tip.Z - G.SlewAt), 2.45, SoilForce.Topsoil.Track));
                    if (push > has)
                    {
                        has = push;
                        swinging = false;
                        way = vehicle.TransformDirection(Quaternion.AngleAxis((float)swing, Vector3.up) * new Vector3(0f, (float)move.Y, (float)move.Z)).normalized;
                    }
                }
            }

            if (driving.x != 0f && SoilForce.Weight * SoilForce.Topsoil.Track > has)
            {
                has = SoilForce.Weight * SoilForce.Topsoil.Track;
                swinging = false;
                way = vehicle.forward * Mathf.Sign(driving.x);
            }

            var id = GameManager.Instance.World.GetPrimaryPlayerId();
            var body = driven != null && driven.PhysicsTransform != null ? driven.PhysicsTransform.GetComponent<Rigidbody>() : null;

            // a swing with the speed: its momentum goes through, and comes out slower
            if (swinging)
            {
                var inertia = 45 + 3.75 * Math.Pow(0.55 * Reach(), 2);
                var after = WreckMath.Through(Math.Abs(swingRate) * Mathf.Deg2Rad, inertia, all);
                if (after > 0)
                {
                    foreach (var thing in things.Values) DiggerCrush.Hit(thing, thing.Value.Block.MaxDamage, id);
                    swingRate = Mathf.Sign(swingRate) * (float)after * Mathf.Rad2Deg;
                    Shove(body, -way, place, all * 0.15);
                    holding.Clear();
                    return false;
                }

                // the blow it could not take stops the house dead
                if (Mathf.Abs(swingRate) > 5f) Shove(body, -way, place, inertia * Math.Abs(swingRate) * Mathf.Deg2Rad / Math.Max(1f, reach));
                swingRate = 0f;
            }

            load = 1f;
            var seconds = WreckMath.Seconds(worst.Needs, has);
            Shove(body, -way, place, Math.Min(worst.Needs, has) * dt);
            if (Time.time > straining) owed.Clear();
            straining = Time.time + 0.3f;
            strain = double.IsPositiveInfinity(seconds)
                ? $"STOPPED by {worst.Value.Block.GetBlockName()}: {(double.IsPositiveInfinity(worst.Needs) ? "will not give" : $"needs {worst.Needs:F0} kN, has {has:F0}")}"
                : $"STRAINING at {worst.Value.Block.GetBlockName()}: needs {worst.Needs:F0} kN, has {has:F0}";
            if (Time.time > strainLogged)
            {
                strainLogged = Time.time + 1f;
                Tbm.Log.Out($"Excavator strain: {strain}; reach {reach:F1} m.");
            }

            var broke = false;
            if (!double.IsPositiveInfinity(seconds))
            {
                // all of them at once, in the time the toughest takes
                foreach (var thing in things.Values)
                {
                    owed.TryGetValue(thing.Cell, out var due);
                    due += thing.Value.Block.MaxDamage * dt / seconds;
                    var damage = (int)due;
                    owed[thing.Cell] = due - damage;
                    if (damage > 0) broke |= DiggerCrush.Hit(thing, damage, id);
                }
            }

            if (broke)
            {
                Shove(body, way, place, worst.Needs * 0.2);   // it gives, and the machine lurches after it
                holding.Clear();
                return false;
            }

            if (driving.x != 0f && body != null)
            {
                var onward = Vector3.Dot(body.velocity, way);
                if (onward > 0f && double.IsPositiveInfinity(seconds)) body.velocity -= way * onward;
            }

            (swing, boom, stick, tilt, spin, jaws) = held;
            Show();
            holding.Clear();
            holding.UnionWith(cells);
            return true;
        }

        /// <summary>An impulse on the machine, given in kN.s of the real one's, which weighs <see cref="SoilForce.Weight"/>.</summary>
        private static void Shove(Rigidbody body, Vector3 way, Vector3 at, double impulse)
        {
            if (body == null) return;
            body.WakeUp();
            body.AddForceAtPosition(way * (float)(impulse * body.mass * Physics.gravity.magnitude / SoilForce.Weight), at, ForceMode.Impulse);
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
            return Planted ? share : 0f;
        }

        /// <summary>Whether a point of the bucket belongs to its teeth or mouth, which can cut.</summary>
        private bool Edge(Vector3 v)
        {
            if (Shape() == null) return true;
            var at = new Point(v.z, v.y - G.Up);
            return shape.OrderBy(s => LoaderLinkage.Distance(s.At, at)).First().Face != BucketShape.Face.Back;
        }

        /// <summary>Whether a tooth is under the ground now, or was a moment ago.</summary>
        private bool Bitten()
        {
            foreach (var m in parts)
            {
                if (m.Part != P.Bucket || m.Rest == null || m.At == null) continue;
                for (var i = 0; i < m.Rest.Length; i++)
                {
                    var p = new Point(m.Rest[i].z, m.Rest[i].y - G.Up);
                    if (teeth is Point tip && LoaderLinkage.Distance(p, tip) > 0.25) continue;
                    if (DiggerTrench.Buried(vehicle.TransformPoint(m.Now.At(m.Rest[i])) + global::Origin.position, out _) <= 0.01f) continue;
                    bitUntil = Time.time + 0.3f;
                    return true;
                }
            }

            return Time.time < bitUntil;
        }

        /// <summary>Tells the trench where the bucket is. It digs only behind its teeth, except where its flank sweeps.</summary>
        private void Cut()
        {
            Teeth();
            var bitten = Bitten();
            foreach (var m in parts)
            {
                if (m.Part != P.Bucket || m.Rest == null || m.At == null) continue;
                if (!edges.TryGetValue(m, out var edge)) edges[m] = edge = m.Rest.Select(Edge).ToArray();
                for (var i = 0; i < m.Rest.Length; i++)
                {
                    if (edge[i] && bitten || Time.time < wholeUntil) trench.Touch(vehicle.TransformPoint(m.Now.At(m.Rest[i])) + global::Origin.position);
                }
            }
        }

        /// <summary>The working points as they stand now, kept in the body's space for the physics.</summary>
        private void Probe()
        {
            probes.Clear();
            faces.Clear();
            rests.Clear();
            var body = driven != null ? driven.PhysicsTransform : null;
            if (body == null) return;
            foreach (var part in parts.Where(m => m.Ends != null && m.At != null).GroupBy(m => m.Part))
            {
                var m = part.First();
                foreach (var end in Ends(part.SelectMany(p => p.Rest).ToArray()))
                {
                    probes.Add(body.InverseTransformPoint(vehicle.TransformPoint(m.Now.At(end))));
                    rests.Add(m.Part == P.Bucket ? new Point(end.z, end.y - G.Up) : (Point?)null);
                    faces.Add(claw || Shape() == null ? BucketShape.Face.Teeth : shape.OrderBy(s => LoaderLinkage.Distance(s.At, new Point(end.z, end.y - G.Up))).First().Face);
                }
            }
        }

        /// <summary>How far the lowest working point is into the ground, which one, and where it is.</summary>
        private float Deepest(out int which, out Vector3 at, bool backOnly = false)
        {
            which = -1;
            at = default;
            var deepest = -0.05f;
            var body = driven != null ? driven.PhysicsTransform : null;
            if (body == null) return deepest;
            for (var i = 0; i < probes.Count; i++)
            {
                if (backOnly && faces[i] != BucketShape.Face.Back) continue;
                var point = body.TransformPoint(probes[i]);
                var sunk = Sunk(point, body);
                if (sunk > deepest)
                {
                    deepest = sunk;
                    which = i;
                    at = point;
                }
            }

            return deepest;
        }

        /// <summary>How far a point is under what is below it; very negative over nothing.</summary>
        // the jaws close round a thing they can take, rather than standing on it
        private float Sunk(Vector3 point, Transform body) =>
            ArmGround.Sunk(point, vehicle, body, claw ? Loose : (System.Func<Vector3, bool>)null);

        /// <summary>How far the planted point of the bucket is from where it is planted; coming up off it does not count.</summary>
        private float Strayed()
        {
            var body = driven != null ? driven.PhysicsTransform : null;
            if (body == null || touching < 0 || touching >= probes.Count) return 0f;
            var off = body.TransformPoint(probes[touching]) - anchor;
            off.y = Mathf.Min(0f, off.y);
            return off.magnitude;
        }

        /// <summary>How far the planted point has been carried down below where it is planted.</summary>
        private float Down()
        {
            var body = driven != null ? driven.PhysicsTransform : null;
            return body == null || touching < 0 || touching >= probes.Count ? 0f : anchor.y - body.TransformPoint(probes[touching]).y;
        }

        /// <summary>
        /// A machine its cylinders cannot hold comes down, and it is the arm that folds, not the ground: the boom is forced up (its
        /// relief valve) until the bucket is back where it stands.
        /// </summary>
        private void GiveWay()
        {
            for (var n = 0; n < 12 && Down() > PlantMath.Sag; n++)
            {
                var up = Clamp(boom + 0.5, G.BoomLow, G.BoomHigh);
                if (up == boom || !G.TryPose(pins, up, stick, tilt, out _)) return;
                var held = boom;
                var down = Down();
                boom = up;
                Show();
                Probe();
                if (Down() < down)
                {
                    gave += (float)(up - held);
                    continue;
                }

                boom = held;
                Show();
                Probe();
                return;
            }
        }

        private static bool Loose(Vector3 at) => DiggerGrab.Near(at + global::Origin.position, 0.8f, out _);

        private void Unplant()
        {
            touching = -1;
            share = 0f;
        }

        /// <summary>
        /// The planted arm holds the ground (PlantMath): the body goes where the linkage puts it, so far as the cylinders and the
        /// ground's grip allow. So pushing down lifts the machine, and drawing in or out drags it along.
        /// </summary>
        private void Bear(Rigidbody body)
        {
            if (!claw) Teeth();
            var sunk = Deepest(out var which, out var at);
            if (Cutting) { Unplant(); return; }   // cut ground holds nothing up
            var frame = body.transform;
            if (touching >= 0)
            {
                var was = touching < probes.Count ? Sunk(frame.TransformPoint(probes[touching]), frame) : -1f;
                // lifted clear, carried off, or another part has gone well further in
                if (was < -0.05f || Vector3.Distance(frame.TransformPoint(probes[Mathf.Min(touching, probes.Count - 1)]), anchor) > 1.5f || which >= 0 && which != touching && sunk > was + 0.2f) Unplant();
            }

            if (touching < 0)
            {
                if (which < 0 || sunk <= 0.02f) return;
                touching = which;
                anchor = at + Vector3.up * (sunk - Mathf.Min(sunk, 0.05f));
            }

            // the force at the part that touches: a heel lies much nearer the pins than the teeth do, and gets more of the cylinders
            var contact = (touching < rests.Count ? rests[touching] : null) ?? teeth;
            if (contact == null && !claw || !Hydraulics.TryArm(pins, boom, stick, tilt, contact ?? new Point(8.5, 3.75), out var arm)) return;
            var dt = Time.fixedDeltaTime;
            var point = frame.TransformPoint(probes[touching]);
            var in_ = Mathf.Max(0f, Sunk(point, frame));
            var wanted = Vector3.ClampMagnitude((anchor - point) * 8f, 2f);
            var weight = body.mass * Physics.gravity.magnitude;
            var newtons = weight / SoilForce.Weight;   // the game's newtons to one of the real machine's kN

            var soil = DiggerTrench.Under(point + global::Origin.position);
            var face = faces[touching];
            // teeth hold by the soil in front of them. Where that is too hard to go into, a tooth raked at 45 degrees is hooked on it,
            // and rides up out only when pulled tan(45 + the steel's friction angle) times as hard as it is pressed down. The flat has
            // only steel's friction
            var hooked = face == BucketShape.Face.Teeth && soil.Cohesion >= 1000;
            var bite = face == BucketShape.Face.Teeth && !hooked ? SoilForce.Cut(soil, Mathf.Clamp(in_, 0.1f, 0.5f), SoilForce.BucketWide) : 0;
            var forward = vehicle.TransformDirection(Quaternion.AngleAxis((float)swing, Vector3.up) * Vector3.forward);
            var limits = PlantMath.Limits(Hydraulics.Excavator.Joints(arm, Time.time < workingUntil ? working : new bool[3]), Of(forward), Of(vehicle.up),
                SoilForce.Swing(Reach()), Math.Tan((soil.Wall + (hooked ? 45 : 0)) * Math.PI / 180), bite, newtons, dt);
            // the back of the bucket cannot be pressed harder than the ground under it bears
            if (face == BucketShape.Face.Back) limits.Add(new PlantMath.Limit { Of = new PlantMath.V(0, 1, 0), Most = SoilForce.Bearing(soil, in_, SoilForce.BucketWide, 0.4) * newtons * dt, Name = "ground" });

            var inverse = ArmGround.Inverse(body);

            // the ends of the tracks that are on the ground, as the wheels under them report it
            var feet = new List<PlantMath.Foot>();
            foreach (var wheel in frame.GetComponentsInChildren<WheelCollider>())
            {
                if (wheel.GetGroundHit(out var hit)) feet.Add(new PlantMath.Foot { Arm = Of(hit.point - body.worldCenterOfMass) });
            }

            var under = DiggerTrench.Under(vehicle.position + global::Origin.position);
            var state = new PlantMath.Body { Mass = body.mass, Inverse = inverse, Velocity = Of(body.velocity + Physics.gravity * dt), Spin = Of(body.angularVelocity) };
            var solved = PlantMath.Solve(ref state, Of(point - body.worldCenterOfMass), Of(wanted), limits, feet,
                Time.time - heldAt < 0.1f ? under.Track : 0, SoilForce.TrackLength);
            var impulse = Unity(solved.Impulse);
            {
                var x = (double)(anchor.x - point.x);
                var z = (double)(anchor.z - point.z);
                PlantMath.Trail(ref x, ref z);
                anchor.x = point.x + (float)x;
                anchor.z = point.z + (float)z;
            }

            share = Mathf.Lerp(share, Mathf.Clamp01(impulse.y / dt / weight), 0.2f);
            body.WakeUp();
            body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
            body.AddForce(Unity(solved.Friction), ForceMode.Impulse);
            body.AddTorque(Vector3.up * (float)solved.Twist, ForceMode.Impulse);

            if (Time.time > borne && !claw)
            {
                borne = Time.time + 1f;
                var levers = "";
                for (var j = 0; j < 3; j++) if (Time.time < workingUntil && working[j]) levers += " " + Hydraulics.Names[j];
                Tbm.Log.Out($"Excavator planted {ArmGround.On(face)} at {Reach():F1} m, working{(levers.Length > 0 ? levers : " nothing")}: {in_:F2} m in, up {impulse.y / dt / newtons:F0} kN, going {new Vector2(body.velocity.x, body.velocity.z).magnitude:F2} m/s" +
                    $", along {Math.Sqrt(impulse.x * impulse.x + impulse.z * impulse.z) / dt / newtons:F0} kN, tracks carry {solved.Support / dt / newtons:F0} kN on {feet.Count} ends, off {Strayed():F2} m" +
                    $"{(solved.Slid ? ", dragging" : "")}{(solved.Stalled != null ? ", " + solved.Stalled + " at its limit" : "")}{(gave > 0f ? $", boom gave {gave:F0} deg" : "")}; nose up {Mathf.DeltaAngle(vehicle.eulerAngles.x, 0f):F1}.");
                gave = 0f;
            }
        }

        private static PlantMath.V Of(Vector3 v) => new PlantMath.V(v.x, v.y, v.z);
        private static Vector3 Unity(PlantMath.V v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);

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
            leftRun += forward + turned * (float)(G.Gauge / 2);
            rightRun += forward - turned * (float)(G.Gauge / 2);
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
                    case P.TiltCylinder: Cylinder(m, pins.TiltBase, pins.Joint, pose.TiltCylinder, house, 1.25, 0.13); break;   // its rod's end is 11 cm short of the pin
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
        private static void Cylinder(Moving m, Point a, Point b, G.Cylinder cylinder, Move carried, double barrel, double tail = 0.08)
        {
            var along = (Side(b) - Side(a)) / (float)cylinder.Modelled;   // one metre along, as modelled
            var vertices = new Vector3[m.Modelled.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var at = Vector3.Dot(m.Rest[i] - Side(a), along);
                var slid = (float)RearLinkage.Slide(at, cylinder.Modelled, cylinder.Length, barrel, tail) - at;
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

        /// <summary>The arm bears on the ground, and the tracks drive the machine.</summary>
        private void FixedUpdate()
        {
            if (driven == null || driven.PhysicsTransform == null) return;
            var body = driven.PhysicsTransform.GetComponent<Rigidbody>();
            if (body == null || body.isKinematic) return;
            Bear(body);
            if (grab != null && grab.Carrying)
            {
                var share = (float)(grab.Weight / SoilForce.Weight);
                body.AddForceAtPosition(Physics.gravity * (body.mass * share), vehicle.TransformPoint(between), ForceMode.Force);
            }

            if (strain.Length > 0) body.AddTorque(body.transform.forward * (body.mass * 0.5f * Mathf.Sin(Time.time * 40f)), ForceMode.Force);
            if (react != 0f && Vector3.Dot(body.transform.up, Vector3.up) > 0.7f)
            {
                var turning = body.angularVelocity;
                turning.y = -react * PivotRate;
                body.angularVelocity = turning;
                body.velocity = new Vector3(0f, body.velocity.y, 0f);
                return;
            }

            Travel(body);
        }

        /// <summary>The tracks are running, or coming to rest.</summary>
        internal bool TrackDriving => leftSpeed != 0f || rightSpeed != 0f;

        /// <summary>
        /// Each track runs at what its own lever asks, and the machine goes as the two of them do: both together straight, one alone
        /// about the other, one each way on the spot. Planted on the arm, the truck underneath still drives it.
        /// </summary>
        private void Travel(Rigidbody body)
        {
            var frame = body.transform;
            // a Cat 320 climbs 35 degrees; how quickly the tracks come up to speed is assumed, half a second
            var standing = !Planted && driven.IsEngineRunning && frame.up.y > Mathf.Cos(35f * Mathf.Deg2Rad) && Grounded(frame);
            if (!standing)
            {
                leftSpeed = rightSpeed = 0f;
                return;
            }

            var top = (float)G.TravelSpeed;
            var by = top * 2f * Time.fixedDeltaTime;
            var was = TrackDriving;
            leftSpeed = Mathf.MoveTowards(leftSpeed, Mathf.Clamp(driving.x + driving.y, -1f, 1f) * top, by);
            rightSpeed = Mathf.MoveTowards(rightSpeed, Mathf.Clamp(driving.x - driving.y, -1f, 1f) * top, by);
            if (!was && !TrackDriving) return;
            var ahead = frame.forward;
            var aside = frame.right;
            var velocity = body.velocity;
            velocity -= ahead * Vector3.Dot(velocity, ahead) + aside * Vector3.Dot(velocity, aside);
            body.velocity = velocity + ahead * ((leftSpeed + rightSpeed) / 2f);
            var spin = body.angularVelocity;
            spin += frame.up * ((leftSpeed - rightSpeed) / (float)G.Gauge - Vector3.Dot(spin, frame.up));
            body.angularVelocity = spin;
        }

        private static bool Grounded(Transform frame)
        {
            foreach (var wheel in frame.GetComponentsInChildren<WheelCollider>())
                if (wheel.isGrounded) return true;
            return false;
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
            if (grab != null && grab.Status.Length > 0) lines.AddRange(new[] { grab.Status, "" });
            if (Time.time < gauged) lines.AddRange(new[] { gauges, "" });

            var size = Mathf.Clamp(Screen.height / 62, 12, 30);
            if (cardText == null) cardText = new GUIStyle(GUI.skin.label) { wordWrap = false };
            cardText.fontSize = size;
            var row = size * 1.45f;
            var wide = size * 26f;
            for (var i = 0; i < lines.Count; i += 2)
            {
                if (lines[i + 1].Length == 0) wide = Mathf.Max(wide, cardText.CalcSize(new GUIContent(lines[i])).x + 20f);
            }

            var box = new Rect(12f, 12f, wide, row * (lines.Count / 2 + 1) + 12f);
            var was = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.72f, 0.1f);
            GUI.Label(new Rect(box.x + 10f, box.y + 6f, box.width, row), claw ? "GRAPPLE EXCAVATOR (ISO)" : "EXCAVATOR (ISO)", cardText);
            for (var i = 0; i < lines.Count; i += 2)
            {
                var y = box.y + 6f + row * (i / 2 + 1);
                GUI.Label(new Rect(box.x + 10f, y, lines[i + 1].Length == 0 ? wide : size * 10f, row), lines[i], cardText);
                GUI.Label(new Rect(box.x + 10f + size * 10f, y, size * 16f, row), lines[i + 1], cardText);
            }

            GUI.color = was;
        }

        private void OnDestroy()
        {
            Owner?.Forget();
            grab?.Drop();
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

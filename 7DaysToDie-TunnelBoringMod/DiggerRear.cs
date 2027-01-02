using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InControl;
using UnityEngine;
using P = TunnelBoringMod.RearLinkage.Part;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the backhoe's rear arm, its stabilisers and the six levers that work them. The model has no levers, so they are ours: from the
    /// operator's left, left stabiliser, swing, boom, stick, bucket, right stabiliser (boom and stick change places in the excavator
    /// pattern, see <see cref="RearControls"/>). Keys, mouse or gamepad work them. The parts are cut from the model and moved by
    /// <see cref="RearLinkage"/>. The rear bucket digs and plants (DiggerRearDig); the front bucket and the stabilisers' pads bear on the
    /// ground (<see cref="GroundContact"/>): with the pads and front bucket down the machine stands firm; without them, working the arm
    /// bounces it, and the rear bucket alone lifts and drags it.
    /// </summary>
    internal partial class DiggerRear : DiggerArm
    {
        /// <summary>A moving part, at one level of detail, and how to get from the vehicle's directions to its parent's.</summary>
        private sealed class Moving
        {
            public P Part;
            public Transform At;
            public Vector3 Home, Forward, Up, Right;   // in the parent: its modelled place, and a metre of the vehicle's forward, up and right
            public Vector3[] Modelled;                 // a cylinder's vertices, to slide its rod
            public Mesh Mesh;
        }

        private const int Levers = 6;
        private const float LeverTip = 18f;            // degrees a lever tips either way
        private const float PadDead = 0.25f;           // of a pad stick's travel, each way
        private const float HandSpeed = 1.6f;          // metres a second from one lever to another

        /// <summary>The operator's seat is turned to the rear arm, and the keys work it instead of driving.</summary>
        internal static bool Digging => DiggerSpike.Digger != null;
        internal override bool TurnsSeat => true;

        private readonly List<Moving> parts = new List<Moving>();
        private Transform vehicle;
        private DiggerLoader rods;                      // builds the levers, in the model's paint
        private readonly Transform[] levers = new Transform[Levers];
        private readonly Transform[] grips = new Transform[Levers];
        private readonly float[] tips = new float[Levers];
        private readonly float[] wanted = new float[Levers];
        private readonly Transform[] hands = new Transform[2];      // left, right: what the arms follow while digging
        private readonly int[] inHand = { 1 << 2, 1 << 3 };         // which levers each hand is on, a bit each
        private float mouseX, mouseY;                                // the mouse's lever, while its right button is held
        private bool padLast;                                        // the last thing used, for the card
        private GUIStyle cardText;
        private Transform home;
        private double swing, boom, stick, bucket = RearLinkage.BucketRest, leftLeg, rightLeg;
        private bool leftDown, rightDown, shown;

        private const float Stall = (float)ExcavatorLinkage.StallDepth;
        private const float ArmShare = 0.12f;          // of the machine's weight, thrown about as the arm starts and stops
        private const float Jolt = 2f;                 // the most its speed counts as changing in one frame, metres a second

        private EntityVehicle driven;
        private GroundContact frontBucket, leftPad, rightPad;
        // the game shoves a vehicle that is slow under throttle, to unstick it: not one that is planted or jacked up
        private static readonly AccessTools.FieldRef<Vehicle, float> Unstick = AccessTools.FieldRefAccess<Vehicle, float>("unstickForce");
        private float? shove;
        private Transform bucketPart, leftPadPart, rightPadPart;
        private Vector3 tipWas, tipSpeed;              // the rear bucket, in the vehicle's space
        private bool tracked;

        /// <summary>The rear bucket is planted on the ground: the brake is off, for the arm to move the machine.</summary>
        internal override bool Planted => touching >= 0;
        // the planted bucket lets go and takes hold again as the arm works: a brake going on in between would hold the machine
        internal override bool Rolls => Planted || !PadDown && Time.time < inGround;

        private Rigidbody Body => driven != null && driven.PhysicsTransform != null ? driven.PhysicsTransform.GetComponent<Rigidbody>() : null;

        internal override Transform Hand(AvatarIKGoal goal) => goal == AvatarIKGoal.LeftHand ? hands[0] : goal == AvatarIKGoal.RightHand ? hands[1] : null;

        /// <summary>Cuts the rear end's parts from the model, once it is stood on its tyres.</summary>
        internal static DiggerRear Split(Transform model, Transform vehicle, DiggerWheels cutter)
        {
            var rear = model.gameObject.AddComponent<DiggerRear>();
            rear.vehicle = vehicle;
            rear.driven = vehicle.GetComponentInParent<EntityVehicle>();
            var counts = new List<string>();
            foreach (var part in new[] { P.Post, P.Boom, P.StickCylinder, P.Stick, P.BucketCylinder, P.Rocker, P.Coupler, P.Bucket, P.LeftLeg, P.RightLeg, P.LeftPad, P.RightPad })
            {
                var which = part;
                counts.Add(which + ": " + cutter.Lift(model, box => RearLinkage.Of(box.min.x, box.min.y, box.min.z, box.max.x, box.max.y, box.max.z) == which,
                    Origin(which), "rear", (at, filter) => rear.Add(which, at, filter)));
            }

            Tbm.Log.Out("Digger spike rear arm: " + string.Join("; ", counts));
            return rear;
        }

        private static LoaderLinkage.Point Pin(P part)
        {
            switch (part)
            {
                case P.Boom: return RearLinkage.BoomPivot;
                case P.StickCylinder: return RearLinkage.StickBase;
                case P.Stick: return RearLinkage.StickPivot;
                case P.BucketCylinder: return RearLinkage.BucketBase;
                case P.Rocker: return RearLinkage.RockerPin;
                case P.Coupler: return RearLinkage.Joint;
                case P.Bucket: return RearLinkage.BucketPin;
                default: return new LoaderLinkage.Point(RearLinkage.PostAt, 1.2);
            }
        }

        /// <summary>The pin a part turns on, from the vehicle's origin.</summary>
        private static Vector3 Origin(P part)
        {
            if (part == P.LeftLeg || part == P.RightLeg || part == P.LeftPad || part == P.RightPad)
            {
                var up = RearLinkage.LegPivotUp + (part == P.LeftPad || part == P.RightPad ? RearLinkage.LegLength : 0);
                RearLinkage.LegPoint(part == P.LeftLeg || part == P.LeftPad ? -1 : 1, up, out var x, out var y, out var z);
                return new Vector3((float)x, (float)y, (float)z);
            }

            var pin = Pin(part);
            return new Vector3(0f, (float)pin.Y, (float)pin.Z);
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
                Right = parent.InverseTransformVector(vehicle.right),
            };
            if (part == P.StickCylinder || part == P.BucketCylinder)
            {
                moving.Mesh = at.GetComponent<MeshFilter>().sharedMesh;
                moving.Modelled = moving.Mesh.vertices;
            }

            parts.Add(moving);
            if (part == P.Bucket)
            {
                var mesh = at.GetComponent<MeshFilter>();
                bucketRest.AddRange(mesh.sharedMesh.vertices.Select(v => DiggerWheels.Rest(transform, mesh, v)));
            }

            if (part == P.Bucket && bucketPart == null) bucketPart = at;
            if (part == P.LeftPad && leftPadPart == null) leftPadPart = at;
            if (part == P.RightPad && rightPadPart == null) rightPadPart = at;
        }

        /// <summary>
        /// Stands the six levers behind the seat and makes the two hands.
        /// <paramref name="onWheel"/> gives each hand's turn on the steering wheel, to be turned about for facing backward.
        /// </summary>
        internal void Stand(DiggerLoader painter, Transform model, Quaternion leant, Transform leftOnWheel, Transform rightOnWheel)
        {
            rods = painter;
            GroundContact On(Transform part) => part == null ? null : new GroundContact(part, vehicle);
            frontBucket = painter.Bucket == null ? null : new GroundContact(painter.Bucket, vehicle, slides: true);
            leftPad = On(leftPadPart);
            rightPad = On(rightPadPart);
            home = new GameObject("tbmDiggerLevers").transform;
            home.SetParent(vehicle, false);
            var paint = model.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "helm");
            for (var i = 0; i < Levers; i++)
            {
                // the operator faces backward: their left is the vehicle's right
                var across = 0.23f - i * 0.08f + (i < 3 ? 0.015f : -0.015f);
                var foot = new GameObject("tbmDiggerLeverHome").transform;
                foot.SetParent(home, false);
                foot.localPosition = new Vector3(across, 1.58f, -1.25f);
                foot.localRotation = leant;
                levers[i] = new GameObject("tbmDiggerLever").transform;
                levers[i].SetParent(foot, false);
                if (paint != null) painter.Lever(levers[i], paint, 0.3f, 0.014f, 0.026f);

                grips[i] = new GameObject("tbmDiggerGrip").transform;
                grips[i].SetParent(levers[i], false);
                grips[i].localPosition = new Vector3(0f, 0.3f, 0.07f);
                var onWheel = i < 3 ? leftOnWheel : rightOnWheel;
                grips[i].rotation = Quaternion.AngleAxis(180f, vehicle.up) * onWheel.rotation;
            }

            for (var h = 0; h < 2; h++)
            {
                hands[h] = new GameObject("tbmDiggerRearHand").transform;
                hands[h].SetParent(vehicle, false);
                Target(h, out var at, out var turned);
                hands[h].SetPositionAndRotation(at, turned);
            }
        }

        /// <summary>Moves a hand from the knob it holds (both hands of one side alike), for tuning.</summary>
        internal void Grip(int side, Vector3 from, Vector3 turn)
        {
            for (var i = side * 3; i < side * 3 + 3; i++)
            {
                grips[i].localPosition = from;
                grips[i].localEulerAngles = turn;
            }
        }

        /// <summary>Where the arm is now.</summary>
        internal string Where() => $"Rear arm: swing {swing:F1}, boom {boom:F1}, stick {stick:F1}, bucket {bucket:F2}, legs {leftLeg:F0}/{rightLeg:F0}; on the ground:"
            + (Planted ? " rear bucket" : "") + (frontBucket?.Touching == true ? " front bucket" : "")
            + (leftPad?.Touching == true ? " left pad" : "") + (rightPad?.Touching == true ? " right pad" : "") + ".";

        /// <summary>Sets the arm to a place, for testing without the keys.</summary>
        internal string Set(float toSwing, float toBoom, float toStick, float toBucket, float legs)
        {
            if (!RearLinkage.TryPose(toBoom, toStick, toBucket, out _)) return "The linkage can't reach that.";
            swing = toSwing;
            boom = toBoom;
            stick = toStick;
            bucket = toBucket;
            leftLeg = rightLeg = legs;
            leftDown = rightDown = legs > 0f;
            shown = false;
            return "Rear arm set.";
        }

        /// <summary>The height in the world of the bucket's lowest point, placed so and swung so: as Show places it.</summary>
        private float Lowest(RearLinkage.Place place, double swung)
        {
            var post = new Vector3(0f, 0f, (float)RearLinkage.PostAt);
            var yaw = Quaternion.AngleAxis(-(float)swung, Vector3.up);
            var turn = Quaternion.AngleAxis(-(float)place.Turn, Vector3.right);
            var pin = new Vector3(0f, (float)place.Pin.Y, (float)place.Pin.Z);
            var to = new Vector3(0f, (float)place.At.Y, (float)place.At.Z);
            var low = float.MaxValue;
            foreach (var v in bucketRest) low = Mathf.Min(low, vehicle.TransformPoint(post + yaw * (to + turn * (v - pin) - post)).y);
            return low + global::Origin.position.y;
        }

        // the arm and stabilisers as they were before the shaker took them
        private (double swing, double boom, double stick, double bucket, bool left, bool right)? before;

        /// <summary>The shaker works each joint through its whole reach in turn, the levers to match, and lowers the stabilisers.</summary>
        private void Shaken(VehicleShaker rig)
        {
            if (before == null) before = (swing, boom, stick, bucket, leftDown, rightDown);
            var was = before.Value;
            var toBoom = rig.Sweep(ShakeMath.Act.Boom, was.boom, RearLinkage.BoomHigh, RearLinkage.BoomLow);
            var toStick = rig.Sweep(ShakeMath.Act.Stick, was.stick, RearLinkage.StickOut, RearLinkage.StickIn);
            var toBucket = rig.Sweep(ShakeMath.Act.Bucket, was.bucket, RearLinkage.BucketShort, RearLinkage.BucketLong);
            var toSwing = rig.Sweep(ShakeMath.Act.Swing, was.swing, -RearLinkage.SwingMost, RearLinkage.SwingMost);
            // nothing goes into the ground: a move that would is not made (one back up is)
            if (RearLinkage.TryPose(toBoom, toStick, toBucket, out var next) && RearLinkage.TryPose(boom, stick, bucket, out var now))
            {
                var low = Lowest(next.Bucket, toSwing);
                if (low >= rig.Ground || low >= Lowest(now.Bucket, swing)) (swing, boom, stick, bucket) = (toSwing, toBoom, toStick, toBucket);
            }
            leftDown = was.left || rig.Open(ShakeMath.Act.Extras);
            rightDown = was.right || rig.Open(ShakeMath.Act.Extras);
            wanted[1] = rig.Lever(ShakeMath.Act.Swing);
            var boomLever = rig.Lever(ShakeMath.Act.Boom);
            var stickLever = -rig.Lever(ShakeMath.Act.Stick);   // out is the sweep's low end
            wanted[2] = RearControls.Iso ? stickLever : boomLever;
            wanted[3] = RearControls.Iso ? boomLever : stickLever;
            wanted[4] = rig.Lever(ShakeMath.Act.Bucket);
        }

        private void PutBack()
        {
            var was = before.Value;
            before = null;
            if (RearLinkage.TryPose(was.boom, was.stick, was.bucket, out _)) (swing, boom, stick, bucket) = (was.swing, was.boom, was.stick, was.bucket);
            (leftDown, rightDown) = (was.left, was.right);
            shown = false;
        }

        private void LateUpdate()
        {
            var keys = Keys(out var player);
            var aboard = player != null && player.AttachedToEntity != null && player.AttachedToEntity.transform == vehicle;
            if (Here && !aboard) Owner.Dig(false);
            var pad = InputManager.ActiveDevice;
            if (keys && aboard && (Input.GetKeyDown(KeyCode.J) || pad.DPadRight.WasPressed))
            {
                padLast = pad.DPadRight.WasPressed;
                Owner.Dig(!Here);
            }

            for (var i = 0; i < Levers; i++) wanted[i] = 0f;
            if (Here && keys && aboard) Read(pad);
            else mouseX = mouseY = 0f;

            var down = RearLinkage.LegMost;
            var body = Body;
            // a leg going down stops when its pad can be pushed no further
            bool Stuck(GroundContact pad) => body != null && pad != null && pad.Depth(body.transform, out _, out _) > Stall;
            var leftStuck = leftDown && leftLeg > 0 && Stuck(leftPad);
            var rightStuck = rightDown && rightLeg > 0 && Stuck(rightPad);
            if (leftLeg != (leftDown ? down : 0) && !leftStuck) wanted[0] = leftDown ? 1f : -1f;
            if (rightLeg != (rightDown ? down : 0) && !rightStuck) wanted[5] = rightDown ? 1f : -1f;

            var rig = driven != null && !aboard ? VehicleShaker.Of(driven) : null;
            if (rig != null) Shaken(rig);
            else if (before != null) PutBack();

            Reach();

            var t = Time.deltaTime;
            // a lever moves once its hand has got there
            for (var i = 0; i < Levers; i++)
            {
                var held = !Here || ((inHand[i / 3] & 1 << i) != 0 && AtGrip(i / 3));
                tips[i] = Mathf.MoveTowards(tips[i], held ? wanted[i] : 0f, t * 8f);
                // forward is the way the operator faces: the vehicle's backward
                if (levers[i] != null) levers[i].localRotation = Quaternion.AngleAxis(-tips[i] * LeverTip, Vector3.right);
            }

            var was = (leftLeg, rightLeg);
            // the two stabilisers share the one pump
            var share = tips[0] != 0 && tips[5] != 0 ? 0.5 : 1;
            var speed = RearLinkage.LegMost / (leftDown ? RearLinkage.LegDownSeconds : RearLinkage.LegUpSeconds) * share;
            if (tips[0] != 0 && !leftStuck) leftLeg = Towards(leftLeg, leftDown ? down : 0, speed * t * System.Math.Abs(tips[0]));
            speed = RearLinkage.LegMost / (rightDown ? RearLinkage.LegDownSeconds : RearLinkage.LegUpSeconds) * share;
            if (tips[5] != 0 && !rightStuck) rightLeg = Towards(rightLeg, rightDown ? down : 0, speed * t * System.Math.Abs(tips[5]));
            if (was != (leftLeg, rightLeg)) shown = false;

            // swing: toward the operator's left, the vehicle's right
            RearControls.Work(RearControls.Iso, tips[1], tips[2], tips[3], tips[4], out var swingLeft, out var boomDown, out var stickOut, out var curl);
            if (rig == null) Dig(t, swingLeft, boomDown, stickOut, curl);
            else Show();
            if (body == null || rig != null) return;
            FrontDig(body, aboard);
            leftPad?.Probe(body.transform);
            rightPad?.Probe(body.transform);
            frontBucket?.Probe(body.transform);
            if (rods != null && frontBucket != null) rods.Stalled = !FrontCutting && frontBucket.Depth(body.transform, out _, out _) > Stall;
            Throw(body, t);
        }

        private string noted = "";
        private float notedAt;

        /// <summary>A line in the log when what is on the ground changes, to follow a play-test by.</summary>
        private void Note()
        {
            var now = (Planted ? "rear " : "") + (frontBucket?.Touching == true ? "front " : "")
                + (leftPad?.Touching == true ? "left " : "") + (rightPad?.Touching == true ? "right " : "");
            if (now == noted || Time.time - notedAt < 1f) return;
            noted = now;
            notedAt = Time.time;
            string Of(string name, GroundContact c) => c?.Touching == true ? $" {name} on {c.On};" : "";
            Tbm.Log.Out("Backhoe ground:" + (now.Length == 0 ? " clear" : (Planted ? " rear bucket planted;" : "") + Of("front bucket", frontBucket) + Of("left pad", leftPad) + Of("right pad", rightPad))
                + $" (loader {(rods == null ? "" : rods.Where)})");
        }

        /// <summary>
        /// The arm's weight starting and stopping jolts the machine; what it has down to steady it takes the jolt up.
        /// </summary>
        private void Throw(Rigidbody body, float t)
        {
            if (bucketPart == null || t <= 0f) return;
            var tip = vehicle.InverseTransformPoint(bucketPart.position);
            var speed = tracked ? (tip - tipWas) / t : Vector3.zero;
            var change = Vector3.ClampMagnitude(speed - tipSpeed, Jolt);
            tipWas = tip;
            tipSpeed = speed;
            if (!tracked) { tracked = true; return; }
            var steadied = (leftPad?.Touching == true ? 1 : 0) + (rightPad?.Touching == true ? 1 : 0) + (frontBucket?.Touching == true ? 1 : 0);
            if (steadied == 3 || body.isKinematic || change.sqrMagnitude < 0.0001f) return;
            body.WakeUp();
            body.AddForceAtPosition(-vehicle.TransformDirection(change) * (body.mass * ArmShare * (1f - steadied / 3f)), bucketPart.position, ForceMode.Impulse);
        }

        private void FixedUpdate()
        {
            var body = Body;
            if (body == null || body.isKinematic) return;
            if (frontBucket != null) frontBucket.Driven = !Here && driven.movementInput != null && driven.movementInput.moveForward != 0f;
            if (FrontCutting) frontBucket?.Free();
            else frontBucket?.Bear(body);
            FrontResist(body);
            leftPad?.Bear(body);
            rightPad?.Bear(body);
            BearBucket(body);
            if (strain.Length > 0) body.AddTorque(body.transform.forward * (body.mass * 0.3f * Mathf.Sin(Time.time * 40f)), ForceMode.Force);
            var machine = driven.GetVehicle();
            if (machine == null) return;
            if (shove == null) shove = Unstick(machine);
            Note();
            var held = Planted || Time.time < frontStalled || FrontCutting || frontBucket?.Bearing == true || leftPad?.Bearing == true || rightPad?.Bearing == true
                || !body.GetComponentsInChildren<WheelCollider>().Any(w => w.GetGroundHit(out _));
            Unstick(machine) = held ? 0f : shove.Value;
        }

        private float inGround;

        /// <summary>What the operator is asking for, from keys, the mouse and the gamepad together.</summary>
        private void Read(InputDevice pad)
        {
            var toggleLeft = Input.GetKeyDown(KeyCode.Z);
            var toggleRight = Input.GetKeyDown(KeyCode.C);
            var keyLeft = new Vector2(Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.W, KeyCode.S));
            var keyRight = new Vector2(Axis(KeyCode.RightArrow, KeyCode.LeftArrow), Axis(KeyCode.UpArrow, KeyCode.DownArrow));

            if (Input.GetMouseButton(1))
            {
                mouseX = RearControls.Push(mouseX, Input.GetAxis("Mouse X"), RearControls.MouseTravel);
                mouseY = RearControls.Push(mouseY, Input.GetAxis("Mouse Y"), RearControls.MouseTravel);
            }
            else
            {
                mouseX = mouseY = 0f;   // let go, and it springs back
            }

            var padLeft = new Vector2(RearControls.Dead(pad.LeftStick.X, PadDead), RearControls.Dead(pad.LeftStick.Y, PadDead));
            // with the left trigger held the right stick looks around
            var padRight = pad.LeftTrigger.IsPressed ? Vector2.zero : new Vector2(RearControls.Dead(pad.RightStick.X, PadDead), RearControls.Dead(pad.RightStick.Y, PadDead));
            var padUsed = padLeft.magnitude > 0.3f || padRight.magnitude > 0.3f || pad.LeftBumper.WasPressed || pad.RightBumper.WasPressed;
            if (padUsed) padLast = true;
            else if (keyLeft != Vector2.zero || keyRight != Vector2.zero || Input.GetMouseButton(1) || toggleLeft || toggleRight) padLast = false;

            if (toggleLeft || pad.LeftBumper.WasPressed) leftDown = !leftDown;
            if (toggleRight || pad.RightBumper.WasPressed) rightDown = !rightDown;

            RearControls.Levers(
                keyLeft.x + padLeft.x,
                keyLeft.y + padLeft.y,
                keyRight.x + padRight.x + RearControls.Dead(mouseX, RearControls.MouseDead),
                keyRight.y + padRight.y + RearControls.Dead(mouseY, RearControls.MouseDead),
                out wanted[1], out wanted[2], out wanted[3], out wanted[4]);
        }

        /// <summary>Where a hand belongs: on its lever, or across two neighbours when both are in use.</summary>
        private void Target(int h, out Vector3 at, out Quaternion turned)
        {
            at = Vector3.zero;
            turned = Quaternion.identity;
            var count = 0;
            for (var i = h * 3; i < h * 3 + 3; i++)
            {
                if ((inHand[h] & 1 << i) == 0) continue;
                count++;
                at += (grips[i].position - at) / count;
                turned = count == 1 ? grips[i].rotation : Quaternion.Slerp(turned, grips[i].rotation, 1f / count);
            }
        }

        private bool AtGrip(int h)
        {
            Target(h, out var at, out _);
            return Vector3.Distance(hands[h].position, at) < 0.05f;
        }

        /// <summary>Each hand goes to the arm levers called for on its side, or else to its stabiliser's.</summary>
        private void Reach()
        {
            for (var h = 0; h < 2; h++)
            {
                if (hands[h] == null) return;
                var arm = 0;
                for (var i = h * 3; i < h * 3 + 3; i++)
                {
                    if (i != 0 && i != 5 && wanted[i] != 0f) arm |= 1 << i;
                }

                var leg = h == 0 ? 0 : 5;
                if (arm != 0) inHand[h] = arm;
                else if (wanted[leg] != 0f) inHand[h] = 1 << leg;

                Target(h, out var at, out var turned);
                hands[h].position = Vector3.MoveTowards(hands[h].position, at, HandSpeed * Time.deltaTime);
                hands[h].rotation = Quaternion.RotateTowards(hands[h].rotation, turned, 360f * Time.deltaTime);
            }
        }

        /// <summary>The controls, on screen while digging, for whichever of keys or gamepad was last used.</summary>
        private void OnGUI()
        {
            if (!Here || !Keys(out _)) return;
            var iso = RearControls.Iso;
            var lines = padLast
                ? new[]
                {
                    "Swing", "Left stick, sideways",
                    "Boom down / up", (iso ? "Right" : "Left") + " stick, forward / back",
                    "Stick out / in", (iso ? "Left" : "Right") + " stick, forward / back",
                    "Bucket curl / dump", "Right stick, sideways",
                    "Stabilisers", "LB / RB",
                    "Look around", "LT + right stick",
                    "Drive", "D-pad right",
                }
                : new[]
                {
                    "Swing", "A / D",
                    "Boom down / up", iso ? "Up / Down, or mouse" : "W / S",
                    "Stick out / in", iso ? "W / S" : "Up / Down, or mouse",
                    "Bucket curl / dump", "Left / Right, or mouse",
                    "Stabilisers", "Z / C",
                    "Mouse levers", "hold right button",
                    "Drive", "J",
                };

            var size = Mathf.Clamp(Screen.height / 62, 12, 30);
            if (cardText == null) cardText = new GUIStyle(GUI.skin.label) { wordWrap = false };
            cardText.fontSize = size;
            var row = size * 1.45f;
            var said = new[] { strain, Time.time < gauged ? gauges : "" }.Where(s => s.Length > 0).ToArray();
            var wide = size * 23f;
            foreach (var s in said) wide = Mathf.Max(wide, cardText.CalcSize(new GUIContent(s)).x + 20f);
            var box = new Rect(12f, 12f, wide, row * (lines.Length / 2 + 1 + said.Length) + 12f);
            var was = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.72f, 0.1f);
            GUI.Label(new Rect(box.x + 10f, box.y + 6f, box.width, row), "REAR ARM: " + (iso ? "EXCAVATOR (ISO)" : "BACKHOE (SAE)"), cardText);
            for (var i = 0; i < lines.Length; i += 2)
            {
                var y = box.y + 6f + row * (i / 2 + 1);
                GUI.Label(new Rect(box.x + 10f, y, size * 10f, row), lines[i], cardText);
                GUI.Label(new Rect(box.x + 10f + size * 10f, y, size * 13f, row), lines[i + 1], cardText);
            }

            for (var i = 0; i < said.Length; i++) GUI.Label(new Rect(box.x + 10f, box.y + 6f + row * (lines.Length / 2 + 1 + i), wide, row), said[i], cardText);

            GUI.color = was;
        }

        private void Show()
        {
            if (!RearLinkage.TryPose(boom, stick, bucket, out var pose)) return;
            shown = true;
            // a positive swing takes the bucket, which hangs behind, to the vehicle's right
            var yaw = Quaternion.AngleAxis(-(float)swing, Vector3.up);
            var post = new Vector3(0f, 0f, (float)RearLinkage.PostAt);
            foreach (var m in parts)
            {
                if (m.At == null) continue;
                if (m.Part == P.LeftLeg || m.Part == P.LeftPad || m.Part == P.RightLeg || m.Part == P.RightPad)
                {
                    Stabiliser(m);
                    continue;
                }

                var place = new RearLinkage.Place { Pin = Pin(m.Part), At = Pin(m.Part) };
                switch (m.Part)
                {
                    case P.Boom: place = pose.Boom; break;
                    case P.Stick: place = pose.Stick; break;
                    case P.Rocker: place = pose.Rocker; break;
                    case P.Coupler: place = pose.Coupler; break;
                    case P.Bucket: place = pose.Bucket; break;
                    case P.StickCylinder:
                        place = pose.StickCylinder;
                        Slide(m, RearLinkage.StickBase, RearLinkage.StickRod, pose.StickLength, RearLinkage.StickBarrel);
                        break;
                    case P.BucketCylinder:
                        place = pose.BucketCylinder;
                        Slide(m, RearLinkage.BucketBase, RearLinkage.Joint, pose.BucketLength, RearLinkage.BucketBarrel);
                        break;
                }

                // vehicle space: the pin's place after its own movement, then swung with the post
                var at = post + yaw * (new Vector3(0f, (float)place.At.Y, (float)place.At.Z) - post);
                var moved = at - new Vector3(0f, (float)place.Pin.Y, (float)place.Pin.Z);
                m.At.localPosition = m.Home + m.Right * moved.x + m.Up * moved.y + m.Forward * moved.z;
                // about the vehicle's right, a positive turn tips forward down
                m.At.localRotation = Quaternion.AngleAxis(-(float)swing, m.Up.normalized) * Quaternion.AngleAxis(-(float)place.Turn, m.Right.normalized);
            }
        }

        private static void Slide(Moving m, LoaderLinkage.Point a, LoaderLinkage.Point b, double length, double barrel)
        {
            var modelled = LoaderLinkage.Distance(a, b);
            var axis = (m.Forward * (float)(b.Z - a.Z) + m.Up * (float)(b.Y - a.Y)) / (float)modelled;   // one metre along, in the parent
            var per = axis / axis.sqrMagnitude;
            var vertices = new Vector3[m.Modelled.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var along = Vector3.Dot(m.Modelled[i], per);
                vertices[i] = m.Modelled[i] + axis * ((float)RearLinkage.Slide(along, modelled, length, barrel) - along);
            }

            m.Mesh.vertices = vertices;
            m.Mesh.RecalculateBounds();
        }

        /// <summary>A stabiliser's leg swings out and down on its pivot; the pad rides its top and turns to lie flat.</summary>
        private void Stabiliser(Moving m)
        {
            var side = m.Part == P.LeftLeg || m.Part == P.LeftPad ? -1 : 1;   // the vehicle's
            // the operator faces backward, so the vehicle's right is their left
            var angle = (float)(side > 0 ? leftLeg : rightLeg);
            var out45 = new Vector3(side, 0f, -1f).normalized;
            var axis = Vector3.Cross(Vector3.up, out45);
            var inParent = (m.Right.normalized * axis.x + m.Forward.normalized * axis.z).normalized;
            var turn = angle;
            var moved = Vector3.zero;
            if (m.Part == P.LeftPad || m.Part == P.RightPad)
            {
                var leg = Vector3.up * (float)RearLinkage.LegLength;
                moved = Quaternion.AngleAxis(angle, axis) * leg - leg;
                turn = (float)RearLinkage.PadTurn(angle);
            }

            m.At.localPosition = m.Home + m.Right * moved.x + m.Up * moved.y + m.Forward * moved.z;
            m.At.localRotation = Quaternion.AngleAxis(turn, inParent);
        }

        private void OnDestroy()
        {
            Owner?.Forget();
            if (home != null) Destroy(home.gameObject);
            foreach (var hand in hands)
            {
                if (hand != null) Destroy(hand.gameObject);
            }
        }
    }

    /// <summary>A machine's arm and the operator's controls for it.</summary>
    internal abstract class DiggerArm : MonoBehaviour
    {
        internal DiggerSpike Owner;
        protected bool Here => Owner != null && DiggerSpike.Digger == Owner;   // it is this one's arm being worked

        /// <summary>The operator's seat turns about to work this arm (else it is worked facing the way the machine drives).</summary>
        internal abstract bool TurnsSeat { get; }

        /// <summary>Degrees the operator's part of the machine is turned from straight ahead.</summary>
        internal virtual float Swung => 0f;

        internal abstract Transform Hand(AvatarIKGoal goal);

        /// <summary>Driving asked for while the arm is worked: forward, and to the right.</summary>
        internal virtual Vector2 Driving => Vector2.zero;

        /// <summary>The arm is bearing on the ground, so the brake is off for it to move the machine.</summary>
        internal virtual bool Planted => false;

        /// <summary>The wheels are left free for the arm to move the machine.</summary>
        internal virtual bool Rolls => Planted;

        /// <summary>The mouse or the right stick is on the levers, not turning the operator's head.</summary>
        internal virtual bool HoldsView(InputDevice pad) =>
            Input.GetMouseButton(1) || (!pad.LeftTrigger.IsPressed && new Vector2(pad.RightStick.X, pad.RightStick.Y).sqrMagnitude > 0.01f);

        protected static bool Keys(out EntityPlayerLocal player)
        {
            player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null) return false;
            var ui = LocalPlayerUI.GetUIForPlayer(player);
            return ui != null && !ui.windowManager.IsInputActive() && !ui.windowManager.IsModalWindowOpen();
        }

        protected static float Axis(KeyCode push, KeyCode pull) => (Input.GetKey(push) ? 1f : 0f) - (Input.GetKey(pull) ? 1f : 0f);

        protected static double Towards(double from, double to, double by) => from < to ? System.Math.Min(to, from + by) : System.Math.Max(to, from - by);

        protected static double Clamp(double v, double low, double high) => System.Math.Max(low, System.Math.Min(high, v));
    }

    /// <summary>While the operator works an arm the truck holds its brake, straight, unless the arm's own controls drive or it is planted.</summary>
    [HarmonyPatch(typeof(EntityVehicle), "MoveByAttachedEntity")]
    internal static class DiggerDrivePatch
    {
        public static void Postfix(EntityVehicle __instance, EntityPlayerLocal __0)
        {
            if (DiggerSpike.Digger?.Vehicle != __instance || __instance.movementInput == null) return;
            EntityVehicle.isTurnTowardsLook = false;   // the left mouse button and R3 switch it on
            var player = __0;
            var arm = DiggerSpike.Digger.Arm;
            if (arm == null) return;
            if (player != null && player.movementInput != null && arm.HoldsView(InputManager.ActiveDevice))
            {
                player.movementInput.rotation = Vector3.zero;
            }

            var drive = arm.Driving;
            __instance.movementInput.moveForward = drive.x;
            // an excavator on its tracks steers by them (DiggerExcavator.Travel), not by the truck's front wheels
            __instance.movementInput.moveStrafe = arm is DiggerExcavator && !arm.Planted ? 0f : drive.y;
            __instance.movementInput.down = false;
            __instance.movementInput.running = false;
            __instance.movementInput.jump = drive == Vector2.zero && !arm.Rolls;   // the brake
        }
    }

    /// <summary>A trial machine jacked off its drive wheels stays put.</summary>
    [HarmonyPatch(typeof(EntityVehicle), "SetWheelsForces")]
    internal static class DiggerIdleWheelsPatch
    {
        public static void Postfix(EntityVehicle __instance) =>
            DiggerWheels.Of(__instance)?.Idle(DiggerSpike.Digger?.Vehicle == __instance && DiggerSpike.Digger.Arm?.Rolls == true);
    }

    /// <summary>
    /// Tracks don't roll on their own: planted on its arm and not driving, an excavator is braked, and slides on the grip of tracks
    /// rather than tyres when the arm pulls hard enough.
    /// </summary>
    [HarmonyPatch(typeof(EntityVehicle), "SetWheelsForces")]
    internal static class DiggerTrackHoldPatch
    {
        public static void Postfix(EntityVehicle __instance)
        {
            var digger = DiggerSpike.Digger;
            if (digger?.Vehicle != __instance || !(digger.Arm is DiggerExcavator arm)) return;
            var planted = arm.Planted && arm.Driving == Vector2.zero;
            if (!planted && !arm.TrackDriving) return;
            // the truck's wheels grip as the truck model says, which is not how a track holds: they only carry the weight here, and the
            // arm puts the tracks' own friction on the body (DiggerExcavator.Bear)
            if (planted) arm.TracksHeld();
            foreach (var wheel in __instance.PhysicsTransform.GetComponentsInChildren<WheelCollider>())
            {
                // a trace of torque and no brake: a wheel with neither, or braked, sticks where it stands whatever its friction
                wheel.motorTorque = 0.01f;
                wheel.brakeTorque = 0f;
                var ahead = wheel.forwardFriction;
                ahead.stiffness = 0f;
                wheel.forwardFriction = ahead;
                var aside = wheel.sidewaysFriction;
                aside.stiffness = 0f;
                wheel.sidewaysFriction = aside;
            }
        }
    }

    /// <summary>
    /// A wheel with no torque at all, motor or brake, sticks where it stands: with the arm planted to pull the machine along, a trace of
    /// motor torque lets the wheels roll.
    /// </summary>
    [HarmonyPatch(typeof(EntityVehicle), "SetWheelsForces")]
    internal static class DiggerRollPatch
    {
        public static void Postfix(EntityVehicle __instance, float __0, float __2)
        {
            var digger = DiggerSpike.Digger;
            if (digger?.Vehicle != __instance || __0 != 0f || __2 != 0f || digger.Arm == null || digger.Arm is DiggerExcavator || !digger.Arm.Rolls) return;
            foreach (var wheel in __instance.PhysicsTransform.GetComponentsInChildren<WheelCollider>()) wheel.motorTorque = 0.01f;
        }
    }

    /// <summary>The left bumper works a stabiliser while digging, so it doesn't sound the horn.</summary>
    [HarmonyPatch(typeof(EntityVehicle), "UseHorn")]
    internal static class DiggerHornPatch
    {
        public static bool Prefix(EntityVehicle __instance) =>
            !(DiggerSpike.Digger?.Vehicle == __instance && InputManager.ActiveDevice.LeftBumper.IsPressed);
    }
}

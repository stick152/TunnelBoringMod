using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using P = TunnelBoringMod.RearLinkage.Part;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the backhoe's rear arm, its stabilisers and the six levers that work them. The model has no levers, so they are ours: from the
    /// operator's left, left stabiliser, swing, boom, stick, bucket, right stabiliser. The parts are cut from the model and moved by
    /// <see cref="RearLinkage"/>. Looks only: nothing is dug, nothing has a collider, and the stabilisers don't lift the machine.
    /// </summary>
    internal class DiggerRear : MonoBehaviour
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
        private const float HandSpeed = 1.6f;          // metres a second from one lever to another

        /// <summary>The operator's seat is turned to the rear arm, and the keys work it instead of driving.</summary>
        internal static bool Digging;

        private readonly List<Moving> parts = new List<Moving>();
        private Transform vehicle;
        private DiggerLoader rods;                      // builds the levers, in the model's paint
        private readonly Transform[] levers = new Transform[Levers];
        private readonly Transform[] grips = new Transform[Levers];
        private readonly float[] tips = new float[Levers];
        private readonly float[] wanted = new float[Levers];
        private readonly Transform[] hands = new Transform[2];      // left, right: what the arms follow while digging
        private readonly int[] onLever = { 2, 3 };                  // the boom and the stick
        private Transform home;
        private double swing, boom, stick, bucket = RearLinkage.BucketRest, leftLeg, rightLeg;
        private bool leftDown, rightDown, shown;

        internal Transform Hand(AvatarIKGoal goal) => goal == AvatarIKGoal.LeftHand ? hands[0] : goal == AvatarIKGoal.RightHand ? hands[1] : null;

        /// <summary>Cuts the rear end's parts from the model, once it is stood on its tyres.</summary>
        internal static DiggerRear Split(Transform model, Transform vehicle, DiggerWheels cutter)
        {
            var rear = model.gameObject.AddComponent<DiggerRear>();
            rear.vehicle = vehicle;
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
        }

        /// <summary>
        /// Stands the six levers behind the seat and makes the two hands.
        /// <paramref name="onWheel"/> gives each hand's turn on the steering wheel, to be turned about for facing backward.
        /// </summary>
        internal void Stand(DiggerLoader painter, Transform model, Quaternion leant, Transform leftOnWheel, Transform rightOnWheel)
        {
            rods = painter;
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
                hands[h].SetPositionAndRotation(grips[onLever[h]].position, grips[onLever[h]].rotation);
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

        private bool Keys(out EntityPlayerLocal player)
        {
            player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null) return false;
            var ui = LocalPlayerUI.GetUIForPlayer(player);
            return ui != null && !ui.windowManager.IsInputActive() && !ui.windowManager.IsModalWindowOpen();
        }

        private static float Axis(KeyCode push, KeyCode pull) => (Input.GetKey(push) ? 1f : 0f) - (Input.GetKey(pull) ? 1f : 0f);

        private static double Towards(double from, double to, double by) => from < to ? System.Math.Min(to, from + by) : System.Math.Max(to, from - by);

        private static double Clamp(double v, double low, double high) => System.Math.Max(low, System.Math.Min(high, v));

        private void LateUpdate()
        {
            var keys = Keys(out var player);
            var aboard = player != null && player.AttachedToEntity != null && player.AttachedToEntity.transform == vehicle;
            if (Digging && !aboard) DiggerSpike.Dig(false);
            if (keys && aboard && Input.GetKeyDown(KeyCode.J)) DiggerSpike.Dig(!Digging);

            for (var i = 0; i < Levers; i++) wanted[i] = 0f;
            if (Digging && keys && aboard)
            {
                if (Input.GetKeyDown(KeyCode.Z)) leftDown = !leftDown;
                if (Input.GetKeyDown(KeyCode.C)) rightDown = !rightDown;
                wanted[1] = Axis(KeyCode.A, KeyCode.D);
                wanted[2] = Axis(KeyCode.W, KeyCode.S);
                wanted[3] = Axis(KeyCode.UpArrow, KeyCode.DownArrow);
                wanted[4] = Axis(KeyCode.LeftArrow, KeyCode.RightArrow);
            }

            var down = RearLinkage.LegDown;
            if (leftLeg != (leftDown ? down : 0)) wanted[0] = leftDown ? 1f : -1f;
            if (rightLeg != (rightDown ? down : 0)) wanted[5] = rightDown ? 1f : -1f;

            Reach();

            var t = Time.deltaTime;
            // a lever moves once its hand has got there
            for (var i = 0; i < Levers; i++)
            {
                var held = !Digging || (onLever[i / 3] == i && Vector3.Distance(hands[i / 3].position, grips[i].position) < 0.05f);
                tips[i] = Mathf.MoveTowards(tips[i], held ? wanted[i] : 0f, t * 8f);
                // forward is the way the operator faces: the vehicle's backward
                if (levers[i] != null) levers[i].localRotation = Quaternion.AngleAxis(-tips[i] * LeverTip, Vector3.right);
            }

            var was = (swing, boom, stick, bucket, leftLeg, rightLeg);
            if (tips[0] != 0) leftLeg = Towards(leftLeg, leftDown ? down : 0, RearLinkage.LegSpeed * t * System.Math.Abs(tips[0]));
            if (tips[5] != 0) rightLeg = Towards(rightLeg, rightDown ? down : 0, RearLinkage.LegSpeed * t * System.Math.Abs(tips[5]));
            // swing: toward the operator's left, the vehicle's right
            swing = Clamp(swing + tips[1] * RearLinkage.SwingSpeed * t, -RearLinkage.SwingMost, RearLinkage.SwingMost);
            var toBoom = Clamp(boom + tips[2] * RearLinkage.BoomSpeed * t, RearLinkage.BoomHigh, RearLinkage.BoomLow);
            var toStick = Clamp(stick - tips[3] * RearLinkage.StickSpeed * t, RearLinkage.StickOut, RearLinkage.StickIn);
            var toBucket = Clamp(bucket + tips[4] * RearLinkage.BucketSpeed * t, RearLinkage.BucketShort, RearLinkage.BucketLong);
            if (RearLinkage.TryPose(toBoom, toStick, toBucket, out _))
            {
                boom = toBoom;
                stick = toStick;
                bucket = toBucket;
            }

            if (!shown || was != (swing, boom, stick, bucket, leftLeg, rightLeg)) Show();
        }

        /// <summary>Each hand goes to the lever on its side that was last called for.</summary>
        private void Reach()
        {
            for (var h = 0; h < 2; h++)
            {
                if (hands[h] == null) return;
                // keep the lever in hand while it is wanted; else take the first that is
                if (wanted[onLever[h]] == 0f)
                {
                    for (var i = h * 3; i < h * 3 + 3; i++)
                    {
                        if (wanted[i] != 0f) onLever[h] = i;
                    }
                }

                var grip = grips[onLever[h]];
                hands[h].position = Vector3.MoveTowards(hands[h].position, grip.position, HandSpeed * Time.deltaTime);
                hands[h].rotation = Quaternion.RotateTowards(hands[h].rotation, grip.rotation, 360f * Time.deltaTime);
            }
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
                        Slide(m, RearLinkage.StickBase, RearLinkage.StickRod, pose.StickLength);
                        break;
                    case P.BucketCylinder:
                        place = pose.BucketCylinder;
                        Slide(m, RearLinkage.BucketBase, RearLinkage.Joint, pose.BucketLength);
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

        private static void Slide(Moving m, LoaderLinkage.Point a, LoaderLinkage.Point b, double length)
        {
            var modelled = LoaderLinkage.Distance(a, b);
            var axis = (m.Forward * (float)(b.Z - a.Z) + m.Up * (float)(b.Y - a.Y)) / (float)modelled;   // one metre along, in the parent
            var per = axis / axis.sqrMagnitude;
            var vertices = new Vector3[m.Modelled.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var along = Vector3.Dot(m.Modelled[i], per);
                vertices[i] = m.Modelled[i] + axis * ((float)RearLinkage.Slide(along, modelled, length) - along);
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
            DiggerSpike.Forget();
            if (home != null) Destroy(home.gameObject);
            foreach (var hand in hands)
            {
                if (hand != null) Destroy(hand.gameObject);
            }
        }
    }

    /// <summary>While the operator works the rear arm the truck holds its brake, straight, and takes no driving.</summary>
    [HarmonyPatch(typeof(EntityVehicle), "MoveByAttachedEntity")]
    internal static class DiggerDrivePatch
    {
        public static void Postfix(EntityVehicle __instance)
        {
            if (!DiggerRear.Digging || !DiggerSpike.Is(__instance) || __instance.movementInput == null) return;
            __instance.movementInput.moveForward = 0f;
            __instance.movementInput.moveStrafe = 0f;
            __instance.movementInput.down = false;
            __instance.movementInput.running = false;
            __instance.movementInput.jump = true;   // the brake
        }
    }
}

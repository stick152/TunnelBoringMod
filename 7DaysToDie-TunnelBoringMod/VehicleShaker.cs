using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using Act = TunnelBoringMod.ShakeMath.Act;

namespace TunnelBoringMod
{
    /// <summary>
    /// The shaker rig, for the player's vehicles (the game's and our trial ones, to compare side by side) and for the machines we made
    /// drivable. A vehicle is lifted by its chassis and held with its wheels hanging; unseen pads then push the wheels up, the wheels steer
    /// and spin, and it goes through everything it can move, much of it at once (<see cref="ShakeMath"/>). Each rigged part asks
    /// <see cref="Of"/> what it should be doing. Looks only: nothing is dug, pushed or driven, and turned off it puts everything back.
    /// </summary>
    internal class VehicleShaker : MonoBehaviour
    {
        private const float Rise = 0.8f, Held = 0.8f, Every = 3.5f;    // seconds: a push going up or down, up, and from one to the next
        private const float Raise = 2f, Hang = 2f;                     // seconds: lifting the vehicle, and letting the wheels drop
        private const float Clear = 0.3f;                              // m under a hanging tyre, beyond the suspension's travel
        private const float PadThick = 0.1f;
        private const float TurnEvery = 12f, SpinEvery = 9f;           // seconds: left and right and back, forwards and back
        private const float SpinMost = 360f;                           // degrees a second
        private const float Near = 40f;                                // m from the player

        private static readonly List<VehicleShaker> running = new List<VehicleShaker>();
        private static readonly List<Act> acts = new List<Act>();
        private static readonly AccessTools.FieldRef<VPPedals, Transform> Crank = AccessTools.FieldRefAccess<VPPedals, Transform>("crankT");
        private static readonly AccessTools.FieldRef<VPPedals, Transform[]> Pedals = AccessTools.FieldRefAccess<VPPedals, Transform[]>("pedalTs");

        private EntityVehicle vehicle;
        private string label, kind;
        private Transform body;
        private Rigidbody weight;
        private RigidbodyConstraints free;
        private readonly List<WheelCollider> wheels = new List<WheelCollider>();
        private Rigidbody[] pads;
        private Vector3[] below;                                       // where each pad's top is with its wheel hanging
        private float[] hung, most;
        private Vector3 down, up;                                      // where it stood, and where it is held; world
        private Quaternion level, stood;
        private MotoRig moto;
        private bool tracked, two, shaking, lit, litBefore;
        private float strength, time, lowering, fromFront, fromRear, crank;
        private int placed = -1;
        private string told;

        /// <summary>Seconds since it began shaking.</summary>
        internal float Since { get; private set; }

        /// <summary>The height of the ground it stood on before it was lifted, in the world.</summary>
        internal float Ground { get; private set; }

        /// <summary>How fast the wheels are being spun, degrees a second.</summary>
        internal float Spin { get; private set; }

        /// <summary>The engine runs all the while; this is how far its throttle is open.</summary>
        internal float Throttle { get; private set; }

        internal bool Doing(Act act) => ShakeMath.At(acts, act, Since, out _);

        /// <summary>How far into an act it is, seconds; 0 outside it.</summary>
        internal double Into(Act act)
        {
            ShakeMath.At(acts, act, Since, out var into);
            return into;
        }

        internal bool Open(Act act) => Doing(act) && ShakeMath.Open(Into(act), ShakeMath.Length(act));

        /// <summary>Where a joint should be: <paramref name="rest"/> except in its act.</summary>
        internal double Sweep(Act act, double rest, double low, double high) => Doing(act) ? ShakeMath.Sweep(Into(act), ShakeMath.Length(act), rest, low, high) : rest;

        /// <summary>Which way a joint's lever stands, -1 to 1.</summary>
        internal int Lever(Act act) => Doing(act) ? ShakeMath.Lever(Into(act), ShakeMath.Length(act)) : 0;

        /// <summary>The rig shaking this vehicle, if one is.</summary>
        internal static VehicleShaker Of(EntityVehicle v)
        {
            foreach (var one in running)
            {
                if (one != null && one.vehicle == v && one.shaking && one.lowering <= 0f && one.time >= Raise + Hang) return one;
            }

            return null;
        }

        private static string Usage => "tbm shake [lift | " + string.Join(" | ", System.Array.ConvertAll((Act[])System.Enum.GetValues(typeof(Act)), a => a.ToString().ToLowerInvariant())) + "] [strength]";

        /// <summary>
        /// <c>tbm shake [what] [strength]</c>; <paramref name="only"/> keeps it to one kind of vehicle (4x4, motorcycle). What: lift holds
        /// them still; an act's name does that one over and over. With the rig already up, naming either changes to it; else it sets down.
        /// </summary>
        internal static string Command(List<string> p, int first, string only = null, bool hold = false)
        {
            var strength = 1f;
            Act? wanted = null;
            for (var i = first; i < p.Count; i++)
            {
                if (float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) strength = Mathf.Clamp(number, 0.1f, 1f);
                else if (p[i].EqualsCaseInsensitive("lift")) hold = true;
                else if (System.Enum.TryParse(p[i], true, out Act act)) wanted = act;
                else return Usage;
            }

            running.RemoveAll(one => one == null);
            if (running.Count > 0)
            {
                if (running[0].lowering > 0f) return "Shaker: still setting down.";
                if (wanted != null || !hold && !running[0].shaking)
                {
                    Timetable(wanted);
                    foreach (var one in running) one.Start();
                    return "Shaker: " + (wanted == null ? "shaking." : ShakeMath.Name(wanted.Value) + " only.");
                }

                foreach (var one in running) one.Lower();
                return "Shaker: setting down.";
            }

            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null) return "No player.";

            // every one about, started in the same step, so they go together and can be watched side by side
            var found = new List<string>();
            foreach (var entity in GameManager.Instance.World.Entities.list)
            {
                if (!(entity is EntityVehicle v) || v.HasDriver || Vector3.Distance(player.position, v.position) > Near) continue;
                var name = EntityClass.list[v.entityClass].entityClassName;
                var kind = name == "vehicleTruck4x4" || Truck4x4Rig.Is(v) ? "4x4" : name == "vehicleMotorcycle" || MotoRig.Is(v) ? "motorcycle" : null;
                var ours = name.StartsWith("vehicleTbm") || DiggerSpike.Of(v) != null;
                var theirs = kind != null || name == "vehicleBicycle" || name == "vehicleMinibike" || name == "vehicleGyrocopter";
                if (!ours && !theirs || only != null && kind != only) continue;
                var rig = new GameObject("tbm shaker").AddComponent<VehicleShaker>();
                rig.kind = kind;
                rig.label = (ours ? name.StartsWith("vehicleTbm") ? "trial " : "dressed " : "vanilla ") + name.Replace("vehicleTbm", "").Replace("vehicle", "");
                if (!rig.Take(v, strength, !hold))
                {
                    Destroy(rig.gameObject);
                    continue;
                }

                running.Add(rig);
                found.Add(rig.label);
            }

            if (running.Count == 0) return $"Shaker: no empty vehicle within {Near:0} m.";
            Timetable(wanted);
            Tbm.Log.Out($"Shaker: {string.Join(", ", found)}: {string.Join(", ", acts)}");
            return $"Shaker: lifting {string.Join(", ", found)}{(hold ? "" : ", then shaking")}. Run it again to set them down.";
        }

        /// <summary>The acts of one round: only those something on the rig can do.</summary>
        private static void Timetable(Act? only)
        {
            acts.Clear();
            if (only != null)
            {
                acts.Add(only.Value);
                return;
            }

            foreach (Act act in System.Enum.GetValues(typeof(Act)))
            {
                foreach (var one in running)
                {
                    if (one == null || !one.Has(act)) continue;
                    acts.Add(act);
                    break;
                }
            }
        }

        private bool Has(Act act)
        {
            var name = EntityClass.list[vehicle.entityClass].entityClassName;
            var spike = DiggerSpike.Of(vehicle);
            var trial4x4 = Truck4x4Rig.Is(vehicle);
            var bus = spike?.Coach != null;
            var truck = spike?.Truck != null;
            var arm = spike?.Arm != null;   // the excavators and the backhoe
            switch (act)
            {
                case Act.Suspension: return !tracked;
                case Act.Lights: return vehicle.GetVehicle().FindPart("headlight") != null;
                case Act.Doors: return trial4x4 || truck || bus;
                case Act.StopSigns:
                case Act.Windows: return bus;
                case Act.Hood: return trial4x4 || bus || spike?.Hitch != null;
                case Act.Tailgate: return trial4x4 || name == "vehicleTbmArmyTruck";
                case Act.Wipers: return truck || bus;
                case Act.Plow: return vehicle.GetComponentInChildren<Truck4x4Plow>(true)?.Fitted == true;
                case Act.Swing:
                case Act.Stick: return arm;
                case Act.Boom:
                case Act.Bucket:
                case Act.Extras: return arm || spike?.Forks != null;
                default: return false;
            }
        }

        private bool Take(EntityVehicle taken, float much, bool shake)
        {
            vehicle = taken;
            strength = much;
            shaking = shake;
            body = taken.PhysicsTransform;
            weight = body.GetComponent<Rigidbody>();
            if (weight == null) return false;
            for (var w = 0; ; w++)
            {
                var wheel = body.Find("Wheel" + w);
                var collider = wheel != null ? wheel.GetComponent<WheelCollider>() : null;
                if (collider == null) break;
                wheels.Add(collider);
            }

            if (wheels.Count == 0) return false;
            var name = EntityClass.list[taken.entityClass].entityClassName;
            var spike = DiggerSpike.Of(taken);
            tracked = name == "vehicleTbmExcavator" || name == "vehicleTbmClawExcavator";
            two = wheels.Count == 2;
            moto = taken.transform.GetComponentInChildren<MotoRig>(true);
            pads = new Rigidbody[wheels.Count];
            below = new Vector3[wheels.Count];
            hung = new float[wheels.Count];
            most = new float[wheels.Count];

            var high = 0.8f;
            var lowest = float.MaxValue;
            foreach (var wheel in wheels)
            {
                high = Mathf.Max(high, wheel.suspensionDistance + Clear);
                wheel.GetWorldPose(out var at, out _);
                lowest = Mathf.Min(lowest, at.y - wheel.radius);
            }

            Ground = lowest + Origin.position.y;
            // an excavator stays on the ground, where its levers can be seen: it has no suspension to hang
            if (tracked) high = 0f;

            free = weight.constraints;
            down = body.position + Origin.position;
            up = down + Vector3.up * high;
            stood = body.rotation;
            level = tracked ? stood : Quaternion.Euler(0f, body.eulerAngles.y, 0f);
            litBefore = lit = taken.IsHeadlightOn;
            return true;
        }

        private void Start()
        {
            shaking = true;
            time = Mathf.Min(time, Raise + Hang);
            placed = -1;
            told = null;
        }

        private void Lower()
        {
            lowering = 0.001f;
            Spin = Throttle = 0f;
            Steer(0f);
            Lights(litBefore);
            Motors(0f);
            for (var w = 0; w < pads.Length; w++)
            {
                if (pads[w] != null) Destroy(pads[w].gameObject);
                pads[w] = null;
            }

            if (moto == null) return;
            fromFront = moto.Front;
            fromRear = moto.Rear;
        }

        /// <summary>Held here: its wheels still work, but nothing moves the rest of it.</summary>
        private void Hold(Vector3 at, Quaternion facing)
        {
            weight.constraints = RigidbodyConstraints.FreezeAll;
            weight.position = body.position = at - Origin.position;
            weight.rotation = body.rotation = facing;
            weight.WakeUp();
        }

        private void FixedUpdate()
        {
            if (vehicle == null || body == null || weight == null || vehicle.HasDriver)
            {
                Destroy(gameObject);
                return;
            }

            // a parked vehicle's physics is put to sleep; a force of nothing keeps it awake
            vehicle.AddForce(Vector3.zero, ForceMode.VelocityChange);

            if (lowering > 0f)
            {
                lowering += Time.fixedDeltaTime;
                var share = Mathf.SmoothStep(0f, 1f, lowering / Raise);
                Hold(Vector3.Lerp(up, down, share), level);
                Bike(Mathf.Lerp(fromFront, 0f, share), Mathf.Lerp(fromRear, 0f, share));
                if (share >= 1f) Destroy(gameObject);
                return;
            }

            time += Time.fixedDeltaTime;
            var raised = Mathf.SmoothStep(0f, 1f, time / Raise);
            Hold(Vector3.Lerp(down, up, raised), Quaternion.Slerp(stood, level, raised));
            var dropped = Mathf.SmoothStep(0f, 1f, (time - Raise) / Hang);
            float front = MotoMath.ForkDroop * dropped, rear = MotoMath.RearDroop * dropped;
            if (time < Raise + Hang || !shaking)
            {
                Bike(front, rear);
                return;
            }

            if (pads[0] == null && !tracked) Place();
            var since = time - Raise - Hang;
            Since = since;
            Steer(vehicle.GetVehicle().SteerAngleMax * Mathf.Sin(since * 2f * Mathf.PI / TurnEvery));
            // a motorcycle's back wheel goes with the throttle; the rest go forwards and back
            Throttle = kind == "motorcycle" ? MotoMath.Throttle(since) : Mathf.Abs(Mathf.Sin(since * 2f * Mathf.PI / SpinEvery));
            Spin = SpinMost * (kind == "motorcycle" ? MotoMath.Wheel(since) : Mathf.Sin(since * 2f * Mathf.PI / SpinEvery));
            Lights(Doing(Act.Lights) ? ShakeMath.Blink(Into(Act.Lights)) : litBefore);
            Motors(Throttle);
            if (Doing(Act.Suspension)) Push(Into(Act.Suspension), ref front, ref rear);
            else Rest();
            Tell(since);
            Bike(front, rear);
        }

        /// <summary>The pushes under the wheels, one after another: front, back, each side, corner to corner, all.</summary>
        private void Push(double into, ref float front, ref float rear)
        {
            var count = two ? 3 : Truck4x4Rig.Pushes.Length;
            var number = (int)(into / Every);
            var at = (float)(into - number * Every);
            var which = number % count;
            var four = two ? (which == 0 ? 4 : which == 1 ? 5 : 9) : which;
            var push = Truck4x4Rig.Pushes[four];
            if (number != placed)
            {
                if (placed >= 0) Report(Truck4x4Rig.Pushes[two ? (placed % 3 == 0 ? 4 : placed % 3 == 1 ? 5 : 9) : placed % count].name);
                placed = number;
                System.Array.Clear(most, 0, most.Length);
            }

            var rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(at / Rise) * Mathf.Clamp01((Held + 2f * Rise - at) / Rise));
            for (var w = 0; w < wheels.Count; w++)
            {
                if (pads[w] == null) continue;
                // a little past the full travel, so the top is reached
                var lift = push.force[Corner(w)] > 0f ? (wheels[w].suspensionDistance + 0.02f) * strength * rise : 0f;
                pads[w].MovePosition(below[w] - Origin.position + Vector3.up * (lift - PadThick / 2f - 0.005f));
                most[w] = Mathf.Max(most[w], Travel(w) - hung[w]);
            }

            if (two && which != 1) front = Mathf.Lerp(MotoMath.ForkDroop, MotoMath.ForkBump, rise);
            if (two && which != 0) rear = Mathf.Lerp(MotoMath.RearDroop, MotoMath.RearBump, rise);
        }

        private void Rest()
        {
            placed = -1;
            for (var w = 0; w < wheels.Count; w++)
            {
                if (pads[w] != null) pads[w].MovePosition(below[w] - Origin.position + Vector3.down * (PadThick / 2f + 0.005f));
            }
        }

        /// <summary>Which of the four corners a wheel is nearest: front left, front right, rear left, rear right.</summary>
        private int Corner(int w)
        {
            var at = body.InverseTransformPoint(wheels[w].transform.position);
            if (two) return w == 0 ? 0 : 2;
            return (at.z > 0f ? 0 : 2) + (at.x > 0f ? 1 : 0);
        }

        /// <summary>The trial motorcycle's suspension is driven, not answered by springs: the game gives a motorcycle no wheel travel.</summary>
        private void Bike(float front, float rear)
        {
            if (moto == null) return;
            moto.Front = front;
            moto.Rear = rear;
        }

        private void Update()
        {
            if (vehicle == null || vehicle.HasDriver || !shaking || lowering > 0f) return;
            // the game draws each wheel at this angle, and gets none of its own from a wheel that is not turning
            // (only a motorcycle's back one: nothing drives the front)
            for (var w = kind == "motorcycle" ? 1 : 0; w < vehicle.wheels.Length; w++) vehicle.wheels[w].tireSpin += Spin * Time.deltaTime;

            // the game turns a bicycle's crank only with a rider
            if (vehicle.GetVehicle().FindPart("pedals") is VPPedals pedals && Crank(pedals) != null)
            {
                crank += Spin * Time.deltaTime;
                var t = Crank(pedals);
                t.localEulerAngles = new Vector3(crank, 0f, 0f);
                foreach (var pedal in Pedals(pedals))
                {
                    if (pedal != null) pedal.localRotation = Quaternion.Inverse(t.localRotation);
                }
            }
        }

        private void OnDestroy()
        {
            running.Remove(this);
            if (weight != null) weight.constraints = free;
            if (vehicle == null) return;
            if (vehicle.HasDriver)
            {
                // someone got on: the suspension goes back as it was made
                Bike(0f, 0f);
                return;
            }

            Steer(0f);
            Lights(litBefore);
        }

        private void Lights(bool on)
        {
            if (on == lit) return;
            lit = on;
            vehicle.IsHeadlightOn = on;
        }

        /// <summary>The gyrocopter's rotor and propeller.</summary>
        private void Motors(float share)
        {
            if (vehicle.motors == null) return;
            foreach (var motor in vehicle.motors) motor.rpm = motor.rpmMax * share * 0.5f;
        }

        private void Steer(float degrees)
        {
            vehicle.wheelDir = degrees;
            vehicle.GetVehicle().CurrentSteeringPercent = degrees / Mathf.Max(1f, vehicle.GetVehicle().SteerAngleMax);
            for (var w = 0; w < wheels.Count; w++)
            {
                if (Corner(w) < 2) wheels[w].steerAngle = degrees;
            }
        }

        /// <summary>How high the wheel stands in the vehicle, m.</summary>
        private float Travel(int w)
        {
            wheels[w].GetWorldPose(out var at, out _);
            return body.InverseTransformPoint(at).y;
        }

        /// <summary>A pad just under each hanging tyre, on the layer the wheels look for ground on.</summary>
        private void Place()
        {
            for (var w = 0; w < wheels.Count; w++)
            {
                wheels[w].GetWorldPose(out var at, out _);
                hung[w] = Travel(w);
                below[w] = at + Vector3.down * wheels[w].radius + Origin.position;

                var layer = 0;
                if (Physics.Raycast(at + Vector3.down * (wheels[w].radius + 0.05f), Vector3.down, out var hit, 8f, ~(1 << body.gameObject.layer), QueryTriggerInteraction.Ignore))
                {
                    layer = hit.collider.gameObject.layer;
                }

                var pad = new GameObject("tbm shaker pad " + w) { layer = layer };
                pad.transform.SetParent(transform, false);
                pad.transform.position = below[w] - Origin.position + Vector3.down * (PadThick / 2f + 0.005f);
                pad.transform.rotation = level;
                pad.AddComponent<BoxCollider>().size = two ? new Vector3(0.5f, PadThick, 0.7f) : new Vector3(0.8f, PadThick, 1.1f);
                pads[w] = pad.AddComponent<Rigidbody>();
                pads[w].isKinematic = true;
            }

            Tbm.Log.Out($"Shaker: {label} lifted {(up - down).y:0.00} m, {wheels.Count} wheels, travel {wheels[0].suspensionDistance:0.00} m");
        }

        /// <summary>Says what is going on, each time the push, the arm's joint or the plow changes.</summary>
        private void Tell(float since)
        {
            var parts = new List<string>();
            if (placed >= 0) parts.Add("push " + Truck4x4Rig.Pushes[two ? (placed % 3 == 0 ? 4 : placed % 3 == 1 ? 5 : 9) : placed % Truck4x4Rig.Pushes.Length].name);
            foreach (var act in acts)
            {
                if (ShakeMath.TrackOf(act) != ShakeMath.Track.Body && act != Act.Suspension && Doing(act)) parts.Add(ShakeMath.Name(act));
            }

            var body_ = new List<string>();
            foreach (var act in acts)
            {
                if (ShakeMath.TrackOf(act) == ShakeMath.Track.Body) body_.Add(ShakeMath.Name(act));
            }

            if (body_.Count > 0) parts.Add(string.Join(", ", body_));
            var now = string.Join("; ", parts);
            if (now == told) return;
            told = now;
            Tbm.Log.Out($"Shaker: {label}: {now} at {since:0} s");
            Tooltip("Shaker: " + now);
        }

        private void Tooltip(string text)
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player != null && running.IndexOf(this) == 0) GameManager.ShowTooltip(player, text);
        }

        private void Report(string push)
        {
            if (tracked) return;
            var up_ = new List<string>();
            foreach (var rose in most) up_.Add(rose.ToString("0.00"));
            Tbm.Log.Out($"Shaker: {label}, {push}: wheels came up {string.Join(" ", up_)} m from hanging");
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A lift for motorcycles, the game's or the trial one. The bike is raised and held upright, so it cannot fall over, and the trial one's suspension
    /// drops to hang. Shaking, it then goes from hanging to fully up, front, back and both, while the forks steer, and it is driven in the air: the
    /// engine idles, the throttle opens, the back wheel turns and coasts down again. The game gives a motorcycle no wheel travel, so the movement
    /// is driven, not answered by springs. Turned off, it sets the bike down.
    /// </summary>
    internal class MotoShaker : MonoBehaviour
    {
        private const float Height = 0.8f, Raise = 2f, Drop = 1.5f;     // m; seconds lifting, and letting the suspension down
        private const float Every = 3.5f, Rise = 0.8f, Held = 0.8f;     // seconds from one push to the next, going up or down, up
        private const float TurnEvery = 12f, SpinMost = 360f, Lock = 30f;
        private const float Near = 20f;

        private static readonly List<MotoShaker> running = new List<MotoShaker>();
        private static readonly string[] Pushes = { "front", "rear", "both" };

        private EntityVehicle bike;
        private Transform body;
        private Rigidbody weight;
        private RigidbodyConstraints free;
        private MotoRig rig;
        private Vector3 down, up;
        private Quaternion level, stood;
        private bool shaking;
        private float time, since, lowering, spinning, fromFront, fromRear;
        private int told = -1;

        internal static string Command(bool shake)
        {
            running.RemoveAll(one => one == null);
            if (running.Count > 0)
            {
                if (running[0].lowering > 0f) return "moto: still setting down.";
                // on the lift already: shake starts the shaking, anything else sets down
                if (shake && !running[0].shaking)
                {
                    foreach (var one in running) one.shaking = true;
                    return "moto: shaking.";
                }

                foreach (var one in running) one.Lower();
                return "moto: setting down.";
            }

            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null) return "No player.";

            var trials = 0;
            var others = 0;
            foreach (var entity in GameManager.Instance.World.Entities.list)
            {
                if (!(entity is EntityVehicle vehicle) || vehicle.HasDriver || Vector3.Distance(player.position, vehicle.position) > Near) continue;
                var trial = MotoRig.Is(vehicle);
                if (!trial && EntityClass.list[vehicle.entityClass].entityClassName != "vehicleMotorcycle") continue;
                var one = new GameObject("tbm moto lift").AddComponent<MotoShaker>();
                if (!one.Take(vehicle, shake))
                {
                    Destroy(one.gameObject);
                    continue;
                }

                running.Add(one);
                if (trial) trials++;
                else others++;
            }

            if (running.Count == 0) return $"moto: no empty motorcycle within {Near:0} m.";
            return $"moto: lifting {trials} trial and {others} vanilla{(shake ? ", then shaking" : "")}. Run it again to set them down.";
        }

        /// <summary>How fast the lift is spinning this bike's wheels, degrees a second; 0 when it is not on it.</summary>
        internal static float SpinOf(EntityVehicle vehicle)
        {
            foreach (var one in running)
            {
                if (one != null && one.bike == vehicle) return one.spinning;
            }

            return 0f;
        }

        /// <summary>Whether the lift has this bike's engine running, and how far the throttle is open.</summary>
        internal static bool Drives(EntityVehicle vehicle, out float throttle)
        {
            throttle = 0f;
            foreach (var one in running)
            {
                if (one == null || one.bike != vehicle || !one.shaking || one.lowering > 0f) continue;
                throttle = MotoMath.Throttle(one.since);
                return true;
            }

            return false;
        }

        private bool Take(EntityVehicle vehicle, bool shake)
        {
            bike = vehicle;
            shaking = shake;
            body = vehicle.PhysicsTransform;
            weight = body.GetComponent<Rigidbody>();
            if (weight == null) return false;
            rig = vehicle.transform.GetComponentInChildren<MotoRig>(true);
            free = weight.constraints;
            down = body.position + Origin.position;
            up = down + Vector3.up * Height;
            stood = body.rotation;
            level = Quaternion.Euler(0f, body.eulerAngles.y, 0f);
            return true;
        }

        private void Lower()
        {
            lowering = 0.001f;
            spinning = 0f;
            Steer(0f);
            if (rig == null) return;
            fromFront = rig.Front;
            fromRear = rig.Rear;
        }

        private void Hold(Vector3 at, Quaternion facing)
        {
            weight.constraints = RigidbodyConstraints.FreezeAll;
            weight.position = body.position = at - Origin.position;
            weight.rotation = body.rotation = facing;
            weight.WakeUp();
        }

        private void FixedUpdate()
        {
            if (bike == null || body == null || weight == null || bike.HasDriver)
            {
                Destroy(gameObject);
                return;
            }

            // a parked vehicle's physics is put to sleep; a force of nothing keeps it awake
            bike.AddForce(Vector3.zero, ForceMode.VelocityChange);

            if (lowering > 0f)
            {
                lowering += Time.fixedDeltaTime;
                var share = Mathf.SmoothStep(0f, 1f, lowering / Raise);
                Hold(Vector3.Lerp(up, down, share), level);
                Suspension(Mathf.Lerp(fromFront, 0f, share), Mathf.Lerp(fromRear, 0f, share));
                if (share >= 1f) Destroy(gameObject);
                return;
            }

            time += Time.fixedDeltaTime;
            var raised = Mathf.SmoothStep(0f, 1f, time / Raise);
            Hold(Vector3.Lerp(down, up, raised), Quaternion.Slerp(stood, level, raised));
            if (time < Raise) return;

            var dropped = Mathf.SmoothStep(0f, 1f, (time - Raise) / Drop);
            var front = MotoMath.ForkDroop * dropped;
            var rear = MotoMath.RearDroop * dropped;
            if (shaking && dropped >= 1f)
            {
                since += Time.fixedDeltaTime;
                Steer(Lock * Mathf.Sin(since * 2f * Mathf.PI / TurnEvery));
                spinning = SpinMost * MotoMath.Wheel(since);

                var number = (int)(since / Every);
                var into = since - number * Every;
                var push = number % Pushes.Length;
                if (number != told)
                {
                    told = number;
                    var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
                    if (player != null && running.IndexOf(this) == 0) GameManager.ShowTooltip(player, "Pushing: " + Pushes[push]);
                }

                var lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(into / Rise) * Mathf.Clamp01((Held + 2f * Rise - into) / Rise));
                if (push != 1) front = Mathf.Lerp(MotoMath.ForkDroop, MotoMath.ForkBump, lift);
                if (push != 0) rear = Mathf.Lerp(MotoMath.RearDroop, MotoMath.RearBump, lift);
            }

            Suspension(front, rear);
        }

        private void Suspension(float front, float rear)
        {
            if (rig == null) return;
            rig.Front = front;
            rig.Rear = rear;
        }

        private void Update()
        {
            if (bike == null || bike.HasDriver) return;
            // the game draws each wheel at this angle, and gets none of its own from a wheel that is not turning
            // (only the back one: nothing drives the front)
            if (bike.wheels.Length > 1) bike.wheels[1].tireSpin += spinning * Time.deltaTime;
        }

        private void OnDestroy()
        {
            running.Remove(this);
            if (weight != null) weight.constraints = free;
            if (bike == null || bike.HasDriver)
            {
                // someone got on: the suspension goes back as it was made
                Suspension(0f, 0f);
                return;
            }

            Steer(0f);
        }

        private void Steer(float degrees)
        {
            bike.wheelDir = degrees;
            if (bike.wheels.Length > 0 && bike.wheels[0].wheelC != null) bike.wheels[0].wheelC.steerAngle = degrees;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A shaker rig for a 4x4, the game's or the trial one, to compare them. The truck is lifted by its chassis and held there with its
    /// wheels hanging; then an unseen pad under each tyre carries it from full droop to full compression and back, in the pushes of
    /// <see cref="Truck4x4Rig"/>. Meanwhile the front wheels are turned from lock to lock and all four spun forwards and back, for the
    /// looks only: no torque. Turned off, it sets the truck down again.
    /// </summary>
    internal class Truck4x4Shaker : MonoBehaviour
    {
        private const float Rise = 0.8f, Held = 0.8f, Every = 3.5f;    // seconds: going up or down, up, from one push to the next
        private const float Raise = 2f, Hang = 2f;                     // seconds: lifting the truck, and letting the wheels drop
        private const float Clear = 0.3f;                              // m under a hanging tyre, beyond the suspension's travel
        private const float PadThick = 0.1f;
        private const float TurnEvery = 12f, SpinEvery = 9f;           // seconds: left and right and back, forwards and back
        private const float SpinMost = 360f;                           // degrees a second
        private const float Near = 20f;                                // m from the player

        private static readonly List<Truck4x4Shaker> running = new List<Truck4x4Shaker>();

        private EntityVehicle truck;
        private Transform body;
        private Rigidbody weight;
        private RigidbodyConstraints free;
        private readonly WheelCollider[] wheels = new WheelCollider[4];
        private readonly Rigidbody[] pads = new Rigidbody[4];
        private readonly Vector3[] below = new Vector3[4];             // where each pad's top is with its wheel hanging
        private readonly float[] hung = new float[4], most = new float[4];
        private Vector3 down, up;                                      // where the truck stood, and where it is held; world
        private Quaternion level, stood;
        private float strength, time, lowering, spinning;
        private int placed = -1;

        internal static string Command(List<string> p)
        {
            var strength = 1f;
            if (p.Count > 2 && !float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out strength)) return "tbm 4x4 shake [strength]";
            running.RemoveAll(one => one == null);
            if (running.Count > 0)
            {
                if (running[0].lowering > 0f) return "4x4: still setting down.";
                foreach (var one in running) one.Lower();
                return "4x4: setting down.";
            }

            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null) return "No player.";

            // every 4x4 about, started in the same step, so they are pushed together and can be watched side by side
            var trials = 0;
            var others = 0;
            foreach (var entity in GameManager.Instance.World.Entities.list)
            {
                if (!(entity is EntityVehicle truck) || truck.HasDriver || Vector3.Distance(player.position, truck.position) > Near) continue;
                var trial = Truck4x4Rig.Is(truck);
                if (!trial && EntityClass.list[truck.entityClass].entityClassName != "vehicleTruck4x4") continue;
                var rig = new GameObject("tbm 4x4 shaker").AddComponent<Truck4x4Shaker>();
                if (!rig.Take(truck, Mathf.Clamp(strength, 0.1f, 1f)))
                {
                    Destroy(rig.gameObject);
                    continue;
                }

                running.Add(rig);
                if (trial) trials++;
                else others++;
            }

            if (running.Count == 0) return $"4x4: no empty 4x4 within {Near:0} m.";
            return $"4x4: lifting {trials} trial and {others} vanilla, then shaking them through {running[0].strength * 100f:0}% of their travel. Run it again to set them down.";
        }

        private string Name => Truck4x4Rig.Is(truck) ? "trial 4x4" : "vanilla 4x4";

        /// <summary>How fast the shaker is spinning this truck's wheels, degrees a second; 0 when it is not on it.</summary>
        internal static float SpinOf(EntityVehicle vehicle)
        {
            foreach (var one in running)
            {
                if (one != null && one.truck == vehicle) return one.spinning;
            }

            return 0f;
        }

        private bool Take(EntityVehicle vehicle, float much)
        {
            truck = vehicle;
            strength = much;
            body = vehicle.PhysicsTransform;
            weight = body.GetComponent<Rigidbody>();
            if (weight == null) return false;
            var high = 0f;
            for (var w = 0; w < 4; w++)
            {
                var wheel = body.Find("Wheel" + w);
                wheels[w] = wheel != null ? wheel.GetComponent<WheelCollider>() : null;
                if (wheels[w] == null) return false;
                high = Mathf.Max(high, wheels[w].suspensionDistance + Clear);
            }

            free = weight.constraints;
            down = body.position + Origin.position;
            up = down + Vector3.up * high;
            stood = body.rotation;
            level = Quaternion.Euler(0f, body.eulerAngles.y, 0f);
            return true;
        }

        private void Lower()
        {
            lowering = 0.001f;
            spinning = 0f;
            Steer(0f);
            for (var w = 0; w < 4; w++)
            {
                if (pads[w] != null) Destroy(pads[w].gameObject);
                pads[w] = null;
            }
        }

        /// <summary>The truck held here: its wheels still work, but nothing moves the rest of it.</summary>
        private void Hold(Vector3 at, Quaternion facing)
        {
            weight.constraints = RigidbodyConstraints.FreezeAll;
            weight.position = body.position = at - Origin.position;
            weight.rotation = body.rotation = facing;
            weight.WakeUp();
        }

        private void FixedUpdate()
        {
            if (truck == null || body == null || weight == null || truck.HasDriver)
            {
                Destroy(gameObject);
                return;
            }

            // a parked vehicle's physics is put to sleep; a force of nothing keeps it awake
            truck.AddForce(Vector3.zero, ForceMode.VelocityChange);

            if (lowering > 0f)
            {
                lowering += Time.fixedDeltaTime;
                var share = Mathf.SmoothStep(0f, 1f, lowering / Raise);
                Hold(Vector3.Lerp(up, down, share), level);
                if (share >= 1f) Destroy(gameObject);
                return;
            }

            time += Time.fixedDeltaTime;
            var raised = Mathf.SmoothStep(0f, 1f, time / Raise);
            Hold(Vector3.Lerp(down, up, raised), Quaternion.Slerp(stood, level, raised));
            if (time < Raise + Hang) return;

            if (pads[0] == null) Place();
            var since = time - Raise - Hang;
            Steer(truck.GetVehicle().SteerAngleMax * Mathf.Sin(since * 2f * Mathf.PI / TurnEvery));
            spinning = SpinMost * Mathf.Sin(since * 2f * Mathf.PI / SpinEvery);

            var number = (int)(since / Every);
            var into = since - number * Every;
            if (number != placed)
            {
                if (placed >= 0) Tell(Truck4x4Rig.Pushes[placed % Truck4x4Rig.Pushes.Length].name);
                placed = number;
                for (var w = 0; w < 4; w++) most[w] = 0f;
                var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
                if (player != null && running.IndexOf(this) == 0) GameManager.ShowTooltip(player, "Pushing: " + Truck4x4Rig.Pushes[number % Truck4x4Rig.Pushes.Length].name);
            }

            var rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(into / Rise) * Mathf.Clamp01((Held + 2f * Rise - into) / Rise));
            var push = Truck4x4Rig.Pushes[number % Truck4x4Rig.Pushes.Length];
            for (var w = 0; w < 4; w++)
            {
                // a little past the full travel, so the top is reached
                var lift = push.force[w] > 0f ? (wheels[w].suspensionDistance + 0.02f) * strength * rise : 0f;
                pads[w].MovePosition(below[w] - Origin.position + Vector3.up * (lift - PadThick / 2f - 0.005f));
                most[w] = Mathf.Max(most[w], Travel(w) - hung[w]);
            }
        }

        private void Update()
        {
            if (truck == null || truck.HasDriver) return;
            // the game draws each wheel at this angle, and gets none of its own from a wheel that is not turning
            foreach (var wheel in truck.wheels) wheel.tireSpin += spinning * Time.deltaTime;
        }

        private void OnDestroy()
        {
            running.Remove(this);
            if (weight != null) weight.constraints = free;
            if (truck != null && !truck.HasDriver) Steer(0f);
        }

        private void Steer(float degrees)
        {
            truck.wheelDir = degrees;
            for (var w = 0; w < 2; w++)
            {
                if (wheels[w] != null) wheels[w].steerAngle = degrees;
            }
        }

        /// <summary>How high the wheel stands in the truck, m.</summary>
        private float Travel(int w)
        {
            wheels[w].GetWorldPose(out var at, out _);
            return body.InverseTransformPoint(at).y;
        }

        /// <summary>A pad just under each hanging tyre, on the layer the wheels look for ground on.</summary>
        private void Place()
        {
            for (var w = 0; w < 4; w++)
            {
                wheels[w].GetWorldPose(out var at, out _);
                hung[w] = Travel(w);
                below[w] = at + Vector3.down * wheels[w].radius + Origin.position;

                var layer = 0;
                if (Physics.Raycast(at + Vector3.down * (wheels[w].radius + 0.05f), Vector3.down, out var hit, 5f, ~(1 << body.gameObject.layer), QueryTriggerInteraction.Ignore))
                {
                    layer = hit.collider.gameObject.layer;
                }

                var pad = new GameObject("tbm 4x4 pad " + w) { layer = layer };
                pad.transform.SetParent(transform, false);
                pad.transform.position = below[w] - Origin.position + Vector3.down * (PadThick / 2f + 0.005f);
                pad.transform.rotation = level;
                pad.AddComponent<BoxCollider>().size = new Vector3(0.8f, PadThick, 1.1f);
                pads[w] = pad.AddComponent<Rigidbody>();
                pads[w].isKinematic = true;
            }

            var grounded = 0;
            foreach (var wheel in wheels) grounded += wheel.isGrounded ? 1 : 0;
            Tbm.Log.Out($"4x4: {Name} lifted {(up - down).y:0.00} m, {grounded} wheels still on something; hanging at {hung[0]:0.00} {hung[1]:0.00} {hung[2]:0.00} {hung[3]:0.00} m, "
                        + $"travel {wheels[0].suspensionDistance:0.00} m");
        }

        private void Tell(string push)
        {
            Tbm.Log.Out($"4x4: shake {Name}, {push}: wheels (FL FR RL RR) came up {most[0]:0.00} {most[1]:0.00} {most[2]:0.00} {most[3]:0.00} m from hanging");
        }
    }
}

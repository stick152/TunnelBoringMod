using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>SPIKE: how much a machine's body rocks on its springs, over a few seconds, to the log (<c>tbm digger tilt</c>).</summary>
    internal class DiggerTilt : MonoBehaviour
    {
        private Transform body;
        private WheelCollider[] wheels;
        private float until, rollLow, rollHigh, pitchLow, pitchHigh, squared, hubLow, hubHigh, leanLow, leanHigh;
        private int samples, airborne;

        internal static void Watch(EntityVehicle vehicle, float seconds)
        {
            var watch = vehicle.gameObject.AddComponent<DiggerTilt>();
            watch.body = vehicle.PhysicsTransform;
            watch.wheels = vehicle.PhysicsTransform.GetComponentsInChildren<WheelCollider>();
            watch.until = Time.time + seconds;
            watch.rollLow = watch.pitchLow = watch.hubLow = float.MaxValue;
            watch.rollHigh = watch.pitchHigh = watch.hubHigh = float.MinValue;
            watch.leanLow = float.MaxValue;
            watch.leanHigh = float.MinValue;
        }

        private void FixedUpdate()
        {
            var rb = body.GetComponent<Rigidbody>();
            var roll = Mathf.Asin(Mathf.Clamp(body.right.y, -1f, 1f)) * Mathf.Rad2Deg;
            var pitch = Mathf.Asin(Mathf.Clamp(body.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            rollLow = Mathf.Min(rollLow, roll);
            rollHigh = Mathf.Max(rollHigh, roll);
            pitchLow = Mathf.Min(pitchLow, pitch);
            pitchHigh = Mathf.Max(pitchHigh, pitch);
            // rocking only: the turn about the upright is steering
            var rocking = rb.angularVelocity - Vector3.Project(rb.angularVelocity, Vector3.up);
            squared += rocking.sqrMagnitude;
            samples++;
            var ground = Vector3.zero;
            foreach (var wheel in wheels)
            {
                if (wheel.GetGroundHit(out var hit)) ground += hit.normal;
                if (!wheel.isGrounded) airborne++;
                wheel.GetWorldPose(out var at, out _);
                var hub = body.InverseTransformPoint(at).y;
                hubLow = Mathf.Min(hubLow, hub);
                hubHigh = Mathf.Max(hubHigh, hub);
            }

            if (ground != Vector3.zero)
            {
                // roll against the ground under the wheels, so that a slope doesn't count
                var lean = Mathf.Asin(Mathf.Clamp(Vector3.Dot(body.right, ground.normalized), -1f, 1f)) * Mathf.Rad2Deg;
                leanLow = Mathf.Min(leanLow, lean);
                leanHigh = Mathf.Max(leanHigh, lean);
            }

            if (Time.time < until) return;
            Tbm.Log.Out($"Digger spike tilt: roll {rollLow:0.00} to {rollHigh:0.00}, pitch {pitchLow:0.00} to {pitchHigh:0.00} degrees, leaning {leanLow:0.00} to {leanHigh:0.00} off the ground's slope, rocking {Mathf.Sqrt(squared / samples) * Mathf.Rad2Deg:0.0} degrees/s rms, "
                + $"wheel hubs {hubLow:0.00} to {hubHigh:0.00}, {airborne * 100 / Mathf.Max(1, samples * wheels.Length)}% of wheel time off the ground, speed now {rb.velocity.magnitude:0.0}");
            Destroy(this);
        }
    }
}

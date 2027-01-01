using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the farm tractor as a tractor. Its weight sits where a tractor's does (high, over the back wheels), only the back wheels
    /// drive and brake, and it can be chained by the drawbar (low, safe) or high up behind the seat, where pulling takes it over
    /// backwards (<see cref="TractorStability"/>).
    /// </summary>
    internal class DiggerHitch : MonoBehaviour
    {
        // from the vehicle's origin, which is at the ground
        private static readonly Vector3 Low = new Vector3(0f, 0.45f, -1.75f), High = new Vector3(0f, 1.5f, -1.6f);
        private const float Behind = 4f;                      // m from the hitch to the stake
        private const float Slack = 0.2f, Stiffness = 80000f, Damping = 8000f, Strongest = 60000f;
        private const float CrushedAt = 0.17f;                // of the body's up: about 80 degrees over
        private const int CrushDamage = 80;

        private EntityVehicle vehicle;
        private Rigidbody body;
        private Vector3? stake;                               // in the world
        private Vector3 hitch;                                // in the body's frame
        private float length, pull, clutch;
        private bool lifting, crushed, tipping;
        private LineRenderer chain;
        private GameObject post;

        private readonly List<System.Action> restore = new List<System.Action>();

        /// <summary>Gives the vehicle a tractor's weight, drive and collision. Destroying this component puts it back.</summary>
        internal static DiggerHitch Fit(EntityVehicle vehicle)
        {
            var it = vehicle.gameObject.AddComponent<DiggerHitch>();
            it.vehicle = vehicle;
            it.body = vehicle.PhysicsTransform.GetComponent<Rigidbody>();
            it.Weigh();
            it.Boxes();
            return it;
        }

        private Vector3 InBody(Vector3 fromOrigin) => vehicle.PhysicsTransform.InverseTransformPoint(vehicle.transform.TransformPoint(fromOrigin));

        private void Weigh()
        {
            var colliders = vehicle.PhysicsTransform.GetComponentsInChildren<WheelCollider>();
            float front = 0f, rear = 0f;
            foreach (var w in colliders)
            {
                var z = vehicle.transform.InverseTransformPoint(w.transform.position).z;
                if (z > front) front = z;
                if (z < rear) rear = z;
            }

            // the rear hub stands at the visual tyre's radius over the ground
            const float axle = 0.75f;
            var centre = InBody(new Vector3(0f, axle + TractorStability.AboveAxle, rear + TractorStability.FrontShare * (front - rear)));
            var inertia = body.inertiaTensor;
            var leaning = body.inertiaTensorRotation;
            restore.Add(() =>
            {
                body.inertiaTensor = inertia;
                body.inertiaTensorRotation = leaning;
            });
            body.centerOfMass = centre;

            foreach (var w in vehicle.wheels)
            {
                var wheel = w;
                var at = vehicle.transform.InverseTransformPoint(wheel.wheelC.transform.position);
                var back = at.z < 0f;
                var app = wheel.wheelC.forceAppPointDistance;
                var forward = wheel.forwardFriction;
                var stiffness = wheel.forwardStiffnessBase;
                var travel = wheel.wheelC.suspensionDistance;
                var spring = wheel.wheelC.suspensionSpring;
                restore.Add(() =>
                {
                    wheel.wheelC.forceAppPointDistance = app;
                    wheel.forwardFriction = forward;
                    wheel.forwardStiffnessBase = stiffness;
                    wheel.wheelC.forwardFriction = forward;
                    wheel.wheelC.suspensionDistance = travel;
                    wheel.wheelC.suspensionSpring = spring;
                });

                // pushes where the tyre meets the ground: that is what lifts the front
                wheel.wheelC.forceAppPointDistance = 0f;
                if (!back) continue;
                wheel.forwardFriction = new WheelFrictionCurve
                {
                    extremumSlip = 0.4f, extremumValue = TractorStability.Grip,
                    asymptoteSlip = 0.8f, asymptoteValue = TractorStability.SpinGrip, stiffness = 1f,
                };
                wheel.forwardStiffnessBase = 1f;
                wheel.wheelC.forwardFriction = wheel.forwardFriction;
                // no springs on a tractor's back axle, only the big tyres
                var stiff = spring;
                stiff.spring = 90000f;
                stiff.damper = 9000f;
                wheel.wheelC.suspensionDistance = 0.12f;
                wheel.wheelC.suspensionSpring = stiff;
            }

            Tbm.Log.Out($"Digger spike tractor: mass {body.mass}, centre of mass {body.centerOfMass}, wheels at z {front:0.00} and {rear:0.00}");
        }

        /// <summary>
        /// The truck's collision would prop the front up from behind, so it goes: boxes for the tractor's nose, frame, back wheels and
        /// seat instead, and nothing low behind the back axle.
        /// </summary>
        private void Boxes()
        {
            var frame = vehicle.PhysicsTransform;
            BoxCollider like = null;
            foreach (var one in frame.GetComponentsInChildren<Collider>())
            {
                if (one is WheelCollider || one.isTrigger || !one.enabled) continue;
                if (like == null) like = one as BoxCollider;
                var off = one;
                off.enabled = false;
                restore.Add(() => off.enabled = true);
            }

            if (like == null)
            {
                Tbm.Log.Out("Digger spike tractor: no box collider to copy; it has no collision");
                return;
            }

            // an explicit tensor, or Unity works one out again from the new boxes: 3.5 long, 1.6 high, 1.8 wide
            body.inertiaTensorRotation = Quaternion.identity;
            var tensor = new Vector3(2960f, 3100f, 1160f);
            Box(like, "tbmNose", new Vector3(0f, 1.2f, 0.9f), new Vector3(0.9f, 0.9f, 2.1f));
            Box(like, "tbmFrame", new Vector3(0f, 0.75f, 0.3f), new Vector3(0.8f, 0.5f, 3.2f));
            Box(like, "tbmRear", new Vector3(0f, 1.2f, -1.27f), new Vector3(1.9f, 0.7f, 0.95f));
            Box(like, "tbmSeatTop", new Vector3(0f, 1.5f, -0.65f), new Vector3(0.6f, 0.8f, 0.9f));
            body.inertiaTensor = tensor;
        }

        private void Box(BoxCollider like, string name, Vector3 centre, Vector3 size)
        {
            var box = new GameObject(name) { layer = like.gameObject.layer, tag = like.gameObject.tag };
            box.transform.SetParent(like.transform.parent, false);
            box.transform.position = vehicle.transform.TransformPoint(centre);
            box.transform.rotation = vehicle.transform.rotation;
            var made = box.AddComponent<BoxCollider>();
            made.sharedMaterial = like.sharedMaterial;
            var scale = box.transform.lossyScale;
            made.size = new Vector3(size.x / scale.x, size.y / scale.y, size.z / scale.z);
            restore.Add(() => Destroy(box));
        }

        /// <summary>
        /// A diesel on a governor at the back wheels: full torque while it is held short of its speed, so a tractor that can't move
        /// keeps pulling as hard as it can. Nothing drives or brakes in front.
        /// </summary>
        internal void Drive(float brake)
        {
            var input = vehicle.movementInput;
            var throttle = input != null && vehicle.HasDriver && vehicle.IsEngineRunning ? Mathf.Clamp(input.moveForward, -1f, 1f) : 0f;
            var v = vehicle.GetVehicle();
            var set = throttle >= 0f ? (input != null && input.running ? v.VelocityMaxTurboForward : v.VelocityMaxForward) : v.VelocityMaxBackward;
            var way = Mathf.Sign(throttle);
            clutch = Mathf.Abs(throttle) > 0.1f && brake == 0f ? Mathf.MoveTowards(clutch, 1f, Time.fixedDeltaTime / TractorStability.Clutch) : 0f;
            foreach (var wheel in vehicle.wheels)
            {
                var c = wheel.wheelC;
                if (vehicle.transform.InverseTransformPoint(c.transform.position).z >= 0f)
                {
                    c.motorTorque = 0f;
                    c.brakeTorque = 0f;
                    continue;
                }

                var turning = way * c.rpm * 2f * Mathf.PI * c.radius / 60f;
                c.motorTorque = way * clutch * TractorStability.RearTorque * TractorStability.Load(set, turning);
                // the engine holds it back with no throttle
                c.brakeTorque = brake > 0f ? brake : clutch > 0f ? 0f : 300f;
            }
        }

        /// <summary>Chains the tractor to a stake in the ground behind it.</summary>
        internal string Chain(bool high)
        {
            Unchain();
            hitch = InBody(high ? High : Low);
            var from = vehicle.PhysicsTransform.TransformPoint(hitch);
            var back = -vehicle.PhysicsTransform.forward;
            back.y = 0f;
            var to = from + back.normalized * Behind;
            // the ground under the stake, or level with the tractor if there is none in reach
            to.y = Physics.Raycast(to + Vector3.up * 3f, Vector3.down, out var ground, 10f, 1073807360) ? ground.point.y + 0.3f : vehicle.transform.position.y + 0.3f;
            stake = to + Origin.position;
            length = Vector3.Distance(from, to) + Slack;

            var shader = Shader.Find("Standard");
            post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(post.GetComponent<Collider>());
            post.transform.localScale = new Vector3(0.3f, 0.35f, 0.3f);
            var line = new GameObject("tbmChain");
            chain = line.AddComponent<LineRenderer>();
            chain.positionCount = 2;
            chain.widthMultiplier = 0.05f;
            if (shader != null)
            {
                var iron = new Material(shader) { color = new Color(0.25f, 0.22f, 0.2f) };
                chain.sharedMaterial = iron;
                post.GetComponent<Renderer>().sharedMaterial = iron;
            }

            return high
                ? "Chained high, behind the seat. Pull gently, or not at all: a tractor hitched up there goes over backwards."
                : "Chained by the drawbar. Pull away: the wheels should spin before the front lifts.";
        }

        internal string Unchain()
        {
            if (chain != null) Destroy(chain.gameObject);
            if (post != null) Destroy(post);
            stake = null;
            pull = 0f;
            return "Unchained.";
        }

        /// <summary>Stands the tractor back on its wheels where it is.</summary>
        internal string Right()
        {
            Unchain();
            var frame = vehicle.PhysicsTransform;
            var side = Vector3.ProjectOnPlane(frame.right, Vector3.up);
            var ahead = Vector3.ProjectOnPlane(frame.forward, Vector3.up);
            // over backwards the side still lies level; rolled over sideways the nose does
            if (side.magnitude > ahead.magnitude) ahead = Vector3.Cross(side, Vector3.up);
            var turn = Quaternion.LookRotation(ahead.normalized, Vector3.up);
            var at = frame.position + Vector3.up * 1.2f;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = at;
            body.rotation = turn;
            frame.SetPositionAndRotation(at, turn);
            body.WakeUp();
            return "Back on its wheels.";
        }

        private void FixedUpdate()
        {
            if (vehicle == null || body == null || body.isKinematic) return;
            var frame = vehicle.PhysicsTransform;
            var up = frame.up.y;
            // 35 degrees over: which way, and what it was doing
            if (up > 0.9f) tipping = false;
            else if (up < 0.82f && !tipping)
            {
                tipping = true;
                var way = Mathf.Abs(frame.right.y) > Mathf.Abs(frame.forward.y) ? "sideways" : frame.forward.y > 0f ? "backward" : "forward";
                Tbm.Log.Out($"Digger spike tractor: tipping {way} at {body.velocity.magnitude:0.0} m/s, steering {vehicle.wheelDir:0} degrees, throttle {(vehicle.movementInput != null ? vehicle.movementInput.moveForward : 0f):0.0}, {(stake.HasValue ? "chained" : "no chain")}");
            }

            if (up > 0.8f) crushed = false;
            else if (up < CrushedAt && !crushed)
            {
                crushed = true;
                Tbm.Log.Out($"Digger spike tractor: over, pull {pull / 1000f:0.0} kN, driver {(vehicle.HasDriver ? "aboard" : "away")}");
                vehicle.ApplyCollisionDamageToAttached(CrushDamage);
                Unchain();
            }

            var pitch = Mathf.Asin(Mathf.Clamp(frame.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            var lifted = stake.HasValue && pitch > 15f;
            if (lifted && !lifting) Tbm.Log.Out($"Digger spike tractor: front up {pitch:0} degrees, pull {pull / 1000f:0.0} kN");
            lifting = lifted;

            if (!stake.HasValue) return;
            var from = frame.TransformPoint(hitch);
            var to = stake.Value - Origin.position - from;
            var far = to.magnitude;
            pull = 0f;
            if (far <= length || far < 0.01f) return;
            var along = to / far;
            var parting = -Vector3.Dot(body.GetPointVelocity(from), along);
            pull = Mathf.Clamp(Stiffness * (far - length) + Damping * parting, 0f, Strongest);
            body.WakeUp();
            body.AddForceAtPosition(along * pull, from, ForceMode.Force);
        }

        private void LateUpdate()
        {
            if (!stake.HasValue || chain == null) return;
            var at = stake.Value - Origin.position;
            post.transform.position = at;
            chain.SetPosition(0, vehicle.transform.TransformPoint(hitch));
            chain.SetPosition(1, at);
        }

        private void OnDestroy()
        {
            Unchain();
            for (var i = restore.Count - 1; i >= 0; i--) restore[i]();
            restore.Clear();
        }
    }

    /// <summary>The tractor's own engine and brakes, in place of the truck's on all four.</summary>
    [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.SetWheelsForces))]
    internal static class DiggerTractorDrivePatch
    {
        public static void Postfix(EntityVehicle __instance, float brakeTorque) => DiggerSpike.Of(__instance)?.Hitch?.Drive(brakeTorque);
    }

    /// <summary>The game holds a vehicle from tipping past 70 degrees: not a tractor.</summary>
    [HarmonyPatch(typeof(Vehicle), nameof(Vehicle.UpForce), MethodType.Getter)]
    internal static class DiggerTractorUprightPatch
    {
        public static void Postfix(Vehicle __instance, ref float __result)
        {
            if (DiggerSpike.Of(__instance.entity)?.Hitch != null) __result = 0f;
        }
    }

    /// <summary>The game nudges a vehicle along that has throttle and no speed, which would drag a chained tractor through its chain.</summary>
    [HarmonyPatch(typeof(Vehicle), nameof(Vehicle.UnstickForce), MethodType.Getter)]
    internal static class DiggerTractorUnstickPatch
    {
        public static void Postfix(Vehicle __instance, ref float __result)
        {
            if (DiggerSpike.Of(__instance.entity)?.Hitch != null) __result = 0f;
        }
    }
}

using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the school bus as a bus (<see cref="BusStability"/>): its weight, a governed diesel at the back wheels, brakes, wide
    /// slow steering and a centre of mass high enough to put it over.
    /// </summary>
    internal sealed class DiggerCoach
    {
        // what a timed run from a stop is compared with: the study's m/s and seconds
        private static readonly (float speed, float timed)[] Marks = { (6.97f, 5.1f), (11.89f, 14f), (18.89f, 33.4f), (26.8f, 0f) };

        private readonly EntityVehicle vehicle;
        private readonly Rigidbody body;
        private readonly List<System.Action> restore = new List<System.Action>();
        private float since;
        private int mark = -1;
        private bool tipping;
        private DiggerCoach(EntityVehicle vehicle)
        {
            this.vehicle = vehicle;
            body = vehicle.PhysicsTransform.GetComponent<Rigidbody>();
        }

        /// <summary>
        /// The bus's weight and springs. Call before its collision boxes are made and its wheels levelled, which both go by the
        /// weight.
        /// </summary>
        internal static DiggerCoach Weigh(EntityVehicle vehicle)
        {
            var it = new DiggerCoach(vehicle);
            var mass = it.body.mass;
            it.body.mass = BusStability.Mass;
            it.restore.Add(() => it.body.mass = mass);
            DiggerRoad.NoDrag(vehicle, it.body, it.restore);
            return it;
        }

        /// <summary>The centre of mass, and tyres that push where they meet the road, so a hard turn leans it as far as it should.</summary>
        internal void Balance()
        {
            var centre = body.centerOfMass;
            var at = vehicle.transform.InverseTransformPoint(vehicle.PhysicsTransform.TransformPoint(centre));
            at.y = BusStability.CentreUp;
            body.centerOfMass = vehicle.PhysicsTransform.InverseTransformPoint(vehicle.transform.TransformPoint(at));
            restore.Add(() => body.centerOfMass = centre);
            foreach (var wheel in vehicle.wheels)
            {
                var w = wheel.wheelC;
                var app = w.forceAppPointDistance;
                restore.Add(() => w.forceAppPointDistance = app);
                w.forceAppPointDistance = 0f;
            }

            DiggerRoad.HeavyWheels(vehicle, BusStability.WheelMass, restore);

            var side = vehicle.wheels[0].sideFriction;
            Tbm.Log.Out($"Digger spike bus: mass {body.mass:0}, centre of mass {body.centerOfMass}, side grip {side.extremumValue:0.00} at slip {side.extremumSlip:0.00}, stiffness {vehicle.wheels[0].sideStiffnessBase:0.00}");
        }

        internal void Restore()
        {
            for (var i = restore.Count - 1; i >= 0; i--) restore[i]();
            restore.Clear();
        }

        /// <summary>Every physics step, in place of the truck's engine and brakes on all four.</summary>
        internal void Drive(float brake)
        {
            var frame = vehicle.PhysicsTransform;
            var input = vehicle.movementInput;
            var pedal = input != null && vehicle.HasDriver && vehicle.IsEngineRunning ? Mathf.Clamp(input.moveForward, -1f, 1f) : 0f;
            var way = pedal < 0f ? -1f : 1f;
            var ahead = Vector3.Dot(body.velocity, frame.forward);
            var speed = Mathf.Abs(ahead);
            var set = pedal < 0f ? BusStability.Reverse : input != null && input.running ? BusStability.Top : BusStability.Cruise;
            var driving = Mathf.Abs(pedal) > 0.1f && brake == 0f;
            var push = driving ? BusStability.Push(Mathf.Max(0f, ahead * way), frame.forward.y * way) * TractorStability.Load(set, ahead * way) : 0f;
            // a sleeping body ignores the wheels' torque
            if (driving) body.WakeUp();
            foreach (var wheel in vehicle.wheels)
            {
                var c = wheel.wheelC;
                var back = vehicle.transform.InverseTransformPoint(c.transform.position).z < 0f;
                c.motorTorque = back ? way * push * c.radius / 2f : 0f;
                // the brakes, a parked bus's too
                var hold = brake > 0f || !vehicle.HasDriver ? BusStability.Mass * BusStability.Service : 0f;
                c.brakeTorque = hold * c.radius / 4f;
            }

            // the drag of rolling and air goes on the body: as a brake on the wheels it locked them
            if (!driving && brake == 0f && speed > 0.3f) body.AddForce(-frame.forward * (Mathf.Sign(ahead) * BusStability.Coasting(speed)), ForceMode.Force);

            Time0To(pedal, speed, brake);
            Tip(frame);
        }

        // the log times each run from a stop with the pedal held, against the timed buses
        private void Time0To(float pedal, float speed, float brake)
        {
            if (pedal < 0.5f || brake > 0f)
            {
                mark = -1;
                return;
            }

            if (speed < 0.3f)
            {
                mark = 0;
                since = 0f;
                return;
            }

            if (mark < 0 || mark >= Marks.Length) return;
            since += Time.fixedDeltaTime;
            if (speed < Marks[mark].speed) return;
            var real = Marks[mark].timed > 0f ? $", timed buses {Marks[mark].timed:0.0}" : "";
            Tbm.Log.Out($"Digger spike bus: 0 to {Marks[mark].speed * 2.237f:0} mph in {since:0.0} s{real}");
            mark++;
        }

        private void Tip(Transform frame)
        {
            var up = frame.up.y;
            if (up > 0.95f) tipping = false;
            else if (up < 0.87f && !tipping)
            {
                // 30 degrees over: which way, and what it was doing
                tipping = true;
                var how = Mathf.Abs(frame.right.y) > Mathf.Abs(frame.forward.y) ? "sideways" : "end over end";
                Tbm.Log.Out($"Digger spike bus: tipping {how} at {body.velocity.magnitude:0.0} m/s, steering {vehicle.wheelDir:0} degrees");
            }
        }

        internal static DiggerCoach Of(Vehicle v) => DiggerSpike.Of(v.entity)?.Coach;
    }

    /// <summary>The bus's own engine and brakes.</summary>
    [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.SetWheelsForces))]
    internal static class DiggerBusDrivePatch
    {
        public static void Postfix(EntityVehicle __instance, float brakeTorque) => DiggerSpike.Of(__instance)?.Coach?.Drive(brakeTorque);
    }

    [HarmonyPatch(typeof(Vehicle), nameof(Vehicle.SteerAngleMax), MethodType.Getter)]
    internal static class DiggerBusSteerPatch
    {
        public static void Postfix(Vehicle __instance, ref float __result)
        {
            if (DiggerCoach.Of(__instance) != null) __result = BusStability.SteerAngle;
        }
    }

    [HarmonyPatch(typeof(Vehicle), nameof(Vehicle.SteerRate), MethodType.Getter)]
    internal static class DiggerBusSteerRatePatch
    {
        public static void Postfix(Vehicle __instance, ref float __result)
        {
            if (DiggerCoach.Of(__instance) != null) __result = BusStability.SteerRate;
        }
    }
}

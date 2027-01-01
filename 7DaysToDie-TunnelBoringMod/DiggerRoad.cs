using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: what every machine we convert needs put right in the game's driving. The patches apply by themselves; a machine with
    /// real weight and speeds also calls the methods here as it is set up.
    /// </summary>
    internal static class DiggerRoad
    {
        /// <summary>A machine with an engine and brakes of its own (the tractor, the bus), which the game is not to help along.</summary>
        internal static bool OwnDrive(EntityVehicle entity)
        {
            var spike = DiggerSpike.Of(entity);
            return spike != null && (spike.Hitch != null || spike.Coach != null);
        }

        /// <summary>
        /// Takes off the drag the game and the truck's body put on, which grows with speed and held the bus to 22 mph. Whoever
        /// calls this puts the machine's own drag on.
        /// </summary>
        internal static void NoDrag(EntityVehicle vehicle, Rigidbody body, List<System.Action> restore)
        {
            var held = body.drag;
            body.drag = 0f;
            restore.Add(() => body.drag = held);
            var v = vehicle.GetVehicle();
            var share = v.AirDragVelScale;
            v.AirDragVelScale = 1f;
            restore.Add(() => v.AirDragVelScale = share);
        }

        /// <summary>
        /// Wheels for a heavy machine: the truck's 45 kg ones spin back and forth between physics steps under several tonnes and
        /// drag it down. Also works them out in finer steps at every speed (Unity takes few above walking pace).
        /// </summary>
        internal static void HeavyWheels(EntityVehicle vehicle, float wheelMass, List<System.Action> restore)
        {
            foreach (var wheel in vehicle.wheels)
            {
                var c = wheel.wheelC;
                var mass = c.mass;
                restore.Add(() => c.mass = mass);
                c.mass = wheelMass;
            }

            vehicle.wheels[0].wheelC.ConfigureVehicleSubsteps(5f, 12, 12);
        }
    }

    /// <summary>
    /// The game knocks a vehicle 2 m/s backwards and hops it each time its engine changes up (above 4 m/s). No real one does, and
    /// three of those on the way to 27 mph cost the bus seconds.
    /// </summary>
    [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.AddRelativeForce))]
    internal static class DiggerShiftPatch
    {
        // the gear change is the only thing in the game that calls this
        public static bool Prefix(EntityVehicle __instance) => DiggerSpike.Of(__instance) == null && !Truck4x4Rig.Is(__instance);
    }

    /// <summary>The game holds a vehicle from tipping past 70 degrees: not a tractor, and not a bus.</summary>
    [HarmonyPatch(typeof(Vehicle), nameof(Vehicle.UpForce), MethodType.Getter)]
    internal static class DiggerUprightPatch
    {
        public static void Postfix(Vehicle __instance, ref float __result)
        {
            if (DiggerRoad.OwnDrive(__instance.entity)) __result = 0f;
        }
    }

    /// <summary>
    /// The game nudges a vehicle along that has throttle and no speed, which would drag a chained tractor through its chain and
    /// jump a bus away from the kerb.
    /// </summary>
    [HarmonyPatch(typeof(Vehicle), nameof(Vehicle.UnstickForce), MethodType.Getter)]
    internal static class DiggerUnstickPatch
    {
        public static void Postfix(Vehicle __instance, ref float __result)
        {
            if (DiggerRoad.OwnDrive(__instance.entity)) __result = 0f;
        }
    }
}

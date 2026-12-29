using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The survey station and the shaft digger are junk sledge turrets with the gun switched off. The server's turret code says "on" in its sync packet before our classes
    /// switch it off again, so on a joined game the turret woke, turned and reset many times a second (the whine and the jerking). It is held off where it is acted on.
    /// </summary>
    [HarmonyPatch(typeof(MiniTurretFireController), nameof(MiniTurretFireController.Update))]
    internal static class QuietStandInPatch
    {
        private static void Prefix(EntityTurret ___entityTurret)
        {
            if (___entityTurret is EntitySurveyStation || ___entityTurret is EntityShaftDigger)
            {
                ___entityTurret.IsOn = false;
            }
        }
    }

    /// <summary>
    /// The gyrocopter's pusher propeller is turned by its pilot's throttle input, which the game does not send to the other players: theirs stood still. Another
    /// player's gyrocopter that is moving with someone in it turns it.
    /// </summary>
    [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.FixedUpdateMotors))]
    internal static class RemotePropellerPatch
    {
        private const float Moving = 2f; // m/s

        private static void Postfix(EntityVehicle __instance)
        {
            if (!(__instance is EntityVGyroCopter) || !__instance.isEntityRemote || !__instance.hasDriver || __instance.vehicle.CurrentVelocity.magnitude < Moving)
            {
                return;
            }

            var motors = Traverse.Create(__instance).Field("motors").GetValue<System.Array>();
            if (motors == null || motors.Length < 2)
            {
                return;
            }

            var pusher = Traverse.Create(motors.GetValue(1));
            var max = pusher.Field("rpmMax").GetValue<float>();
            var rpm = pusher.Field("rpm").GetValue<float>();
            pusher.Field("rpm").SetValue(System.Math.Min(max * 0.6f, rpm + 0.1f));
        }
    }

    /// <summary>
    /// Game bug: a joined game smooths a falling tree or block toward <see cref="Entity.targetPos"/>, which spawning never sets. Until the server's first movement
    /// update it is (0,0,0), the map centre: they appeared off to that side and flew back. The spawn position is the first target.
    /// </summary>
    [HarmonyPatch(typeof(Entity), nameof(Entity.InitLocation))]
    internal static class FallingSpawnTargetPatch
    {
        private static void Postfix(Entity __instance, Vector3 _pos, Vector3 _rot)
        {
            if (__instance.isEntityRemote && (__instance is EntityFallingTree || __instance is EntityFallingBlock || __instance is EntityFallingBlocks))
            {
                __instance.targetPos = _pos;
                __instance.targetQRot = Quaternion.Euler(_rot);
            }
        }
    }

    /// <summary>A falling tree takes its exact place and turn from the standing tree's model, after it has spawned: the target follows it there.</summary>
    [HarmonyPatch(typeof(EntityFallingTree), "CreateMesh")]
    internal static class FallingTreeMeshTargetPatch
    {
        private static void Postfix(EntityFallingTree __instance)
        {
            if (__instance.isEntityRemote)
            {
                __instance.targetPos = __instance.position;
                __instance.targetQRot = __instance.transform.rotation;
            }
        }
    }
}

using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Rotating a placeable vehicle before it is set down, like a block. Vanilla (<c>ItemActionSpawnVehicle</c>) faces the vehicle by the player's yaw + 90 and
    /// has no rotate input, so placing one in a tunnel meant shuffling around until it lined up. Here, while a vehicle item is held: left click (Primary)
    /// turns the preview +15 degrees, the reload key (R; X on a controller) turns it -15. The offset applies to the preview, to the space check and to the
    /// spawn (host and client path alike), and resets each time a vehicle item is taken in hand. Applies to every vehicle item, not only ours.
    /// </summary>
    public static class VehiclePlaceRotation
    {
        public const float Step = 15f;

        /// <summary>Holding the key longer than this (seconds) switches from one step on release to a smooth turn.</summary>
        public const float HoldDelay = 0.25f;

        /// <summary>Smooth turn speed in degrees per second.</summary>
        public const float SmoothSpeed = 90f;

        /// <summary>Extra yaw in degrees on top of the player's facing, for the vehicle item currently held by the local player.</summary>
        public static float Offset;

        public static void Turn(EntityPlayerLocal player, float delta)
        {
            Offset = Mathf.Repeat(Offset + delta + 180f, 360f) - 180f;
            GameManager.ShowTooltip(player, "Vehicle rotation: " + Offset.ToString("0") + " deg", false, false, 1.5f);
        }

        /// <summary>The vanilla space check, copied because it is private: raycasts along one axis of the box through a grid of points on the other two.</summary>
        public static bool CheckForSpace(Vector3 localPos, Vector3 dirN, float length, Vector3 axis1N, float axis1Length, Vector3 axis2N, float axis2Length)
        {
            const int mask = 28901376; // vanilla cColliderMask
            var half = dirN * length * 0.5f;
            for (var a = -axis1Length * 0.5f; a <= axis1Length * 0.5f; a += 0.2499f)
            {
                var p1 = localPos + axis1N * a;
                for (var b = -axis2Length * 0.5f; b <= axis2Length * 0.5f; b += 0.2499f)
                {
                    var p = p1 + axis2N * b;
                    if (Physics.Raycast(p - half, dirN, length, mask) || Physics.Raycast(p + half, -dirN, length, mask))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }

    /// <summary>Reads the rotate keys while a vehicle item is held and turns the preview model.</summary>
    [HarmonyPatch(typeof(EntityPlayerLocal), "Update")]
    public static class VehiclePlaceRotationInput
    {
        private static float HoldTime;
        private static bool Smooth;
        private static float lastDir = 1f;

        public static void Postfix(EntityPlayerLocal __instance)
        {
            var inv = __instance.inventory;
            if (inv == null || !(inv.GetHoldingPrimary() is ItemActionSpawnVehicle || inv.GetHoldingSecondary() is ItemActionSpawnVehicle))
            {
                return;
            }

            var ui = LocalPlayerUI.GetUIForPlayer(__instance);
            if (ui == null || ui.windowManager.IsModalWindowOpen() || ui.windowManager.IsInputActive())
            {
                return;
            }

            var actions = __instance.playerInput;
            if (actions != null)
            {
                var left = actions.Primary;
                var right = actions.Reload;
                var rightHeld = right.IsPressed || actions.PermanentActions.Reload.IsPressed;
                if (left.IsPressed || rightHeld)
                {
                    var dir = left.IsPressed ? 1f : -1f;
                    var wasPressed = left.IsPressed ? left.WasPressed : right.WasPressed || actions.PermanentActions.Reload.WasPressed;
                    if (wasPressed)
                    {
                        HoldTime = 0f;
                        Smooth = false;
                    }

                    HoldTime += Time.deltaTime;
                    if (Smooth || HoldTime >= VehiclePlaceRotation.HoldDelay)
                    {
                        Smooth = true;
                        VehiclePlaceRotation.Offset = Mathf.Repeat(VehiclePlaceRotation.Offset + dir * VehiclePlaceRotation.SmoothSpeed * Time.deltaTime + 180f, 360f) - 180f;
                    }
                }
                else if (HoldTime > 0f)
                {
                    // Released: a tap (never reached the smooth turn) steps a fixed amount; a hold ends with the angle shown.
                    var dir = lastDir;
                    if (!Smooth)
                    {
                        VehiclePlaceRotation.Turn(__instance, dir * VehiclePlaceRotation.Step);
                    }
                    else
                    {
                        VehiclePlaceRotation.Turn(__instance, 0f);
                    }

                    HoldTime = 0f;
                    Smooth = false;
                }

                if (left.IsPressed || rightHeld)
                {
                    lastDir = left.IsPressed ? 1f : -1f;
                }
            }

            // The vanilla preview coroutine sets the model's rotation at the end of every frame; setting it again here (before rendering) wins.
            var data = inv.holdingItemData != null && inv.holdingItemData.actionData != null && inv.holdingItemData.actionData.Count > 1
                ? inv.holdingItemData.actionData[1] as ItemActionSpawnVehicle.ItemActionDataSpawnVehicle
                : null;
            if (data != null && data.VehiclePreviewT != null)
            {
                data.VehiclePreviewT.localRotation = Quaternion.Euler(0f, __instance.rotation.y + 90f + VehiclePlaceRotation.Offset, 0f);
            }
        }
    }

    [HarmonyPatch(typeof(ItemActionSpawnVehicle), "StartHolding")]
    public static class VehiclePlaceRotationReset
    {
        public static void Postfix()
        {
            VehiclePlaceRotation.Offset = 0f;
        }
    }

    /// <summary>The space check: the same as vanilla but with the box turned by the offset, so a vehicle turned to fit a tunnel is checked as turned.</summary>
    [HarmonyPatch(typeof(ItemActionSpawnVehicle), "CalcSpawnPosition")]
    public static class VehiclePlaceRotationSpace
    {
        public static bool Prefix(ItemActionSpawnVehicle __instance, ItemActionSpawnVehicle.ItemActionDataSpawnVehicle _actionData, ref Vector3 position, ref bool __result)
        {
            if (Mathf.Approximately(VehiclePlaceRotation.Offset, 0f))
            {
                return true; // vanilla
            }

            var world = _actionData.invData.world;
            var lookRay = _actionData.invData.holdingEntity.GetLookRay();
            __result = false;
            if (Vector3.Dot(lookRay.direction, Vector3.up) == 1f)
            {
                return false;
            }

            position.y = float.MaxValue;
            var size = __instance.vehicleSize;
            var reach = 4f + size.x;
            if (!Voxel.Raycast(world, lookRay, reach + 1.5f, 8454144, 69, 0f))
            {
                return false;
            }

            if ((Voxel.voxelRayHitInfo.hit.pos - lookRay.origin).magnitude > reach)
            {
                position = Voxel.voxelRayHitInfo.hit.pos;
                return false;
            }

            var turn = Quaternion.AngleAxis(VehiclePlaceRotation.Offset, Vector3.up);
            for (var lift = 0.14f; lift < 1.15f; lift += 0.25f)
            {
                position = Voxel.voxelRayHitInfo.hit.pos;
                position.y += lift;
                var across = turn * Vector3.Cross(lookRay.direction, Vector3.up).normalized; // the vehicle's long axis (z size)
                var along = Vector3.Cross(across, Vector3.up);
                var local = position - Origin.position;
                local.y += size.y * 0.5f + 0.05f;
                if (VehiclePlaceRotation.CheckForSpace(local, across, size.z, along, size.x, Vector3.up, size.y)
                    && VehiclePlaceRotation.CheckForSpace(local, along, size.x, across, size.z, Vector3.up, size.y)
                    && VehiclePlaceRotation.CheckForSpace(local, Vector3.up, size.y, across, size.z, along, size.x))
                {
                    __result = true;
                    break;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// The spawn reads the player's yaw twice in <c>ExecuteAction</c> (the client package and the host's own entity). The whole method runs in one frame, so the
    /// yaw is shifted by the offset for its duration and put back afterwards.
    /// </summary>
    [HarmonyPatch(typeof(ItemActionSpawnVehicle), "ExecuteAction")]
    public static class VehiclePlaceRotationSpawn
    {
        public static void Prefix(ItemActionData _actionData, bool _bReleased, out float __state)
        {
            __state = 0f;
            var player = _actionData.invData.holdingEntity as EntityPlayerLocal;
            if (_bReleased && player != null)
            {
                __state = VehiclePlaceRotation.Offset;
                var r = player.rotation;
                r.y += __state;
                player.rotation = r;
            }
        }

        public static void Finalizer(ItemActionData _actionData, float __state)
        {
            var player = _actionData.invData.holdingEntity as EntityPlayerLocal;
            if (__state != 0f && player != null)
            {
                var r = player.rotation;
                r.y -= __state;
                player.rotation = r;
            }
        }
    }
}

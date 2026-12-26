using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The game ignores an allied drone as a melee target but its aim ray still stops on it, so the swing hits nothing. While a local player's swing is aimed,
    /// allied drones sit on the "ignore raycast" layer (2, the one the game puts the swinger on), so the ray reaches the block or enemy behind.
    /// </summary>
    internal static class DroneSwingPatch
    {
        private static readonly List<KeyValuePair<GameObject, int>> Moved = new List<KeyValuePair<GameObject, int>>();

        private static void Hide(ItemActionData data)
        {
            var player = data?.invData?.holdingEntity as EntityPlayerLocal;
            var world = GameManager.Instance.World;
            if (player == null || world == null || Moved.Count > 0)
            {
                return;
            }

            foreach (var e in world.Entities.list)
            {
                if (!(e is EntityDrone drone) || (drone.position - player.position).sqrMagnitude > 64f)
                {
                    continue;
                }

                if (drone.belongsPlayerId != player.entityId && !(drone.OwnerID != null && drone.isAlly(player)))
                {
                    continue;
                }

                HideColliders(drone.transform);
                if (drone.PhysicsTransform != null && !drone.PhysicsTransform.IsChildOf(drone.transform))
                {
                    HideColliders(drone.PhysicsTransform);
                }
            }
        }

        private static void HideColliders(Transform root)
        {
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
            {
                var go = c.gameObject;
                if (go.layer != 2)
                {
                    Moved.Add(new KeyValuePair<GameObject, int>(go, go.layer));
                    go.layer = 2;
                }
            }
        }

        private static void Restore()
        {
            foreach (var m in Moved)
            {
                if (m.Key != null)
                {
                    m.Key.layer = m.Value;
                }
            }

            Moved.Clear();
        }

        [HarmonyPatch(typeof(ItemActionDynamic), nameof(ItemActionDynamic.GetExecuteActionTarget))]
        private static class Aim
        {
            private static void Prefix(ItemActionData _actionData) { Hide(_actionData); }

            private static Exception Finalizer(Exception __exception) { Restore(); return __exception; }
        }

        [HarmonyPatch(typeof(ItemActionDynamic), nameof(ItemActionDynamic.GetExecuteActionGrazeTarget))]
        private static class Sweep
        {
            private static void Prefix(ItemActionData _actionData) { Hide(_actionData); }

            private static Exception Finalizer(Exception __exception) { Restore(); return __exception; }
        }
    }
}

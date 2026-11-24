using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE (not the real feature): drives a vanilla vehicle along a straight line at a fixed speed by moving its
    /// rigidbody ourselves (kinematic), following the ground with raycasts. Tests the "console on a vehicle" idea
    /// without relying on wheel physics. "tbm carrier [speed]" starts on the nearest vehicle, "tbm carrier stop" ends it.
    /// </summary>
    public static class CarrierSpike
    {
        public static EntityVehicle Target;
        public static Vector3 Direction;
        public static float Speed = 2f;
        public static float HeightAboveGround;

        public static string Start(EntityPlayer player, float speed)
        {
            var world = GameManager.Instance?.World;
            if (world == null || player == null)
            {
                return "No world or player.";
            }

            EntityVehicle best = null;
            var bestDist = 10f;
            foreach (var e in world.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v == null)
                {
                    continue;
                }

                var d = Vector3.Distance(v.position, player.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = v;
                }
            }

            if (best == null)
            {
                return "No vehicle within 10 m.";
            }

            var rb = best.vehicleRB;
            if (rb == null)
            {
                return "That vehicle has no rigidbody.";
            }

            var fwd = best.PhysicsTransform.forward;
            fwd.y = 0f;
            Direction = fwd.normalized;
            Speed = speed;
            float gy;
            Vector3 n;
            HeightAboveGround = GroundAt(best, rb.position, out gy, out n) ? rb.position.y - gy : 0.3f;
            best.RBActive = true;
            Target = best;
            return "Carrier spike: driving " + best.GetType().Name + " at " + speed + " m/s along its facing (height above ground " + HeightAboveGround.ToString("0.00") + ").";
        }

        public static void Stop()
        {
            Target = null;
        }

        public static bool GroundAt(EntityVehicle v, Vector3 pos, out float y, out Vector3 normal)
        {
            y = 0f;
            normal = Vector3.up;
            var hits = Physics.RaycastAll(pos + Vector3.up * 2f, Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore);
            var found = false;
            var bestY = float.MinValue;
            foreach (var h in hits)
            {
                if (h.collider == null || h.collider.transform.IsChildOf(v.transform) || h.collider.transform.root == v.PhysicsTransform.root)
                {
                    continue;
                }

                if (h.collider.GetComponentInParent<EntityAlive>() != null)
                {
                    continue; // players, zombies, other vehicles
                }

                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    normal = h.normal;
                    found = true;
                }
            }

            y = bestY;
            return found;
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), "PhysicsFixedUpdate")]
    public static class CarrierSpikePatch
    {
        public static void Postfix(EntityVehicle __instance)
        {
            if (CarrierSpike.Target == null || __instance != CarrierSpike.Target || __instance.isEntityRemote)
            {
                return;
            }

            var rb = __instance.vehicleRB;
            if (rb == null)
            {
                return;
            }

            // A driverless vehicle is put to sleep each tick (PhysicsResetAndSleep snaps the body back to its old
            // position), so keep it awake while we drive it.
            __instance.RBActive = true;

            if (!rb.isKinematic)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
            }

            var dt = Time.fixedDeltaTime;
            var pos = rb.position + CarrierSpike.Direction * (CarrierSpike.Speed * dt);
            float gy;
            Vector3 n;
            if (CarrierSpike.GroundAt(__instance, pos, out gy, out n))
            {
                pos.y = Mathf.Lerp(rb.position.y, gy + CarrierSpike.HeightAboveGround, 0.2f);
            }
            else
            {
                n = Vector3.up;
            }

            var up = Vector3.Slerp(__instance.PhysicsTransform.up, n, 0.1f);
            var look = Quaternion.LookRotation(Vector3.ProjectOnPlane(CarrierSpike.Direction, up), up);
            rb.MovePosition(pos);
            rb.MoveRotation(look);
        }
    }
}

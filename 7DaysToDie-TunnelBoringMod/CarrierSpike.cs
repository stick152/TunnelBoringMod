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

        // Follow mode: glide behind a running boring job (the console block still does the digging in 1 m steps).
        public static BoreJob FollowJob;
        public static Vector3 FollowDir;
        public static float FollowOffsetY;
        public const float FollowSpeed = 2.6f; // a little above the 2 m/s step rate so the vehicle keeps up
        public static readonly List<Vector3> Trail = new List<Vector3>(); // the console's recent cell centres; the vehicle follows the path actually dug, so it never cuts a corner
        public static Vector3i TrailLast;
        public static bool Snap;

        public static Vector3 TrailPoint(Vector3i c, float offsetY)
        {
            return new Vector3(c.x + 0.5f, c.y + offsetY, c.z + 0.5f);
        }

        public static string StartFollow(EntityPlayer player)
        {
            var world = GameManager.Instance?.World;
            if (world == null || player == null)
            {
                return "No world or player.";
            }

            BoreJob job = null;
            var jd = 30f;
            foreach (var j in BoringJobs.All)
            {
                if (j.State != JobState.Running && j.State != JobState.Paused)
                {
                    continue;
                }

                var d = Vector3.Distance(j.ConsolePos.ToVector3Center(), player.position);
                if (d < jd)
                {
                    jd = d;
                    job = j;
                }
            }

            if (job == null)
            {
                return "No running boring job within 30 m. Start the TBM first (then run this beside it).";
            }

            var msg = Start(player, 0f);
            if (Target == null)
            {
                return msg;
            }

            FollowJob = job;
            var far = Vector3.Distance(Target.position, job.ConsolePos.ToVector3Center()) > 3f;
            FollowOffsetY = far ? 0.3f : Target.vehicleRB.position.y + Origin.position.y - job.ConsolePos.y;
            FollowDir = Direction;
            Trail.Clear();
            Trail.Add(TrailPoint(job.ConsolePos, FollowOffsetY));
            TrailLast = job.ConsolePos;
            Snap = far; // too far away: jump straight to the console instead of driving there
            return "Carrier follows job " + job.Id + " (" + Target.GetType().Name + ", height offset " + FollowOffsetY.ToString("0.00") + ").";
        }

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
            FollowJob = null;
            Trail.Clear();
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
            var job = CarrierSpike.FollowJob;
            if (job != null)
            {
                var c = job.ConsolePos;
                if (c != CarrierSpike.TrailLast)
                {
                    CarrierSpike.TrailLast = c;
                    CarrierSpike.Trail.Add(CarrierSpike.TrailPoint(c, CarrierSpike.FollowOffsetY));
                }

                if (CarrierSpike.Snap && CarrierSpike.Trail.Count > 0)
                {
                    rb.position = CarrierSpike.Trail[0] - Origin.position;
                    CarrierSpike.Snap = false;
                }

                // Walk along the trail with this tick's distance budget, a little faster when we are lagging.
                var budget = CarrierSpike.FollowSpeed * (1f + 0.2f * Mathf.Max(0, CarrierSpike.Trail.Count - 2)) * dt;
                var step = rb.position;
                while (budget > 0f && CarrierSpike.Trail.Count > 0)
                {
                    var tp = CarrierSpike.Trail[0] - Origin.position;
                    var dist = Vector3.Distance(step, tp);
                    if (dist <= budget)
                    {
                        step = tp;
                        budget -= dist;
                        if (CarrierSpike.Trail.Count > 1)
                        {
                            CarrierSpike.Trail.RemoveAt(0);
                        }
                        else
                        {
                            break;
                        }
                    }
                    else
                    {
                        step = Vector3.MoveTowards(step, tp, budget);
                        budget = 0f;
                    }
                }

                var goal = CarrierSpike.Trail.Count > 0 ? CarrierSpike.Trail[CarrierSpike.Trail.Count - 1] - Origin.position : step;
                var delta = step - rb.position;
                if (delta.sqrMagnitude > 1e-8f)
                {
                    CarrierSpike.FollowDir = Vector3.Slerp(CarrierSpike.FollowDir, delta.normalized, 0.08f).normalized;
                }

                rb.MovePosition(step);
                rb.MoveRotation(Quaternion.LookRotation(CarrierSpike.FollowDir, Vector3.up));
                if (job.State != JobState.Running && job.State != JobState.Paused && (goal - step).sqrMagnitude < 0.01f)
                {
                    CarrierSpike.Stop(); // the job ended and we arrived
                }

                return;
            }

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

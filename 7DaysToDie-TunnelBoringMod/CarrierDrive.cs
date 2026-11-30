using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Drives a TBM carrier vehicle for its boring job: the vehicle's rigidbody is moved by us (kinematic), so wheel
    /// physics never matter. It glides along the cells the job digs, keeps the vehicle awake (a driverless vehicle is
    /// otherwise put to sleep every tick), tilts with the slope and never rolls. Runs where the vehicle is simulated.
    /// </summary>
    public static class CarrierDrive
    {
        public sealed class State
        {
            public BoreJob Job;
            public readonly List<Vector3> Trail = new List<Vector3>();
            public Vector3i Last;
            public Vector3 Dir;
            public float Slope;
            public float OffsetY;
            public float Pace = 1f;   // smoothed glide speed factor (1 = the throttle pace)
            public float Backed;     // metres driven backwards in a row: a short back-up to the first cell is fine, a long one means the carrier faces the wrong way and must turn round
            public bool Finishing;    // the program is complete: the carrier glides on to the last cell before it parks
        }

        private const float BackLimit = 3f;    // metres a carrier may reverse before it turns round instead
        private const float FollowGap = 1.2f;   // metres the carrier trails the newest dug cell once settled
        private const float CellsPerSecond = 2f; // full throttle: one cell per StepInterval (0.5 s)
        public static float HeightOverride = -1f; // "tbm height <m>": rest height of the vehicle above the floor, -1 = measure

        public static readonly Dictionary<int, State> States = new Dictionary<int, State>();
        private static readonly Dictionary<int, float> ParkedRest = new Dictionary<int, float>(); // rest height above the floor of each parked carrier
        public static readonly Dictionary<int, Vector3> Parked = new Dictionary<int, Vector3>(); // finished carriers are held where they stopped until someone drives them (WORLD position: the physics frame shifts with the floating origin)

        /// <summary>Forget every drive and parking hold (a world is closing: entity ids and the physics origin do not carry over).</summary>
        public static void Reset()
        {
            States.Clear();
            Parked.Clear();
            ParkedRest.Clear();
        }

        public static bool IsDriven(EntityVehicle v)
        {
            return v != null && States.ContainsKey(v.entityId);
        }

        public static void Bind(BoreJob job, EntityVehicle vehicle)
        {
            if (States.ContainsKey(vehicle.entityId))
            {
                return;
            }

            Parked.Remove(vehicle.entityId);
            var rb = vehicle.vehicleRB;
            var s = new State { Job = job, Last = job.ConsolePos };
            var yaw = (float)job.Walker.Yaw * Mathf.Deg2Rad;
            s.Dir = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            var here = rb != null ? rb.position + Origin.position : vehicle.position;
            // Rest height of the vehicle above the real ground (measured with a ray, not from the entity position).
            float gy;
            Vector3 gn;
            var rest = 0.3f;
            if (rb != null && CarrierSpike.GroundAt(vehicle, rb.position, out gy, out gn))
            {
                rest = rb.position.y - gy;
            }

            if (HeightOverride >= 0f)
            {
                rest = HeightOverride;
            }

            s.OffsetY = rest;
            Log.Out($"[{TunnelBoringModApi.ModId}] Carrier {vehicle.entityId} bound: rest height {rest:0.00} m above ground, vehicle y {here.y:0.00}, job cell y {job.ConsolePos.y}");
            s.Trail.Add(here);
            s.Trail.Add(Point(job.ConsolePos, s.OffsetY));
            States[vehicle.entityId] = s;
        }

        /// <summary>Hold a finished carrier in place (no handbrake exists for a driverless vehicle) until a player gets on it.</summary>
        private static bool Park(EntityVehicle vehicle)
        {
            Vector3 at;
            if (!Parked.TryGetValue(vehicle.entityId, out at))
            {
                return false;
            }

            var rb = vehicle.vehicleRB;
            if (rb == null || vehicle.HasDriver)
            {
                Parked.Remove(vehicle.entityId);
                return false;
            }

            vehicle.RBActive = true;
            if (!rb.isKinematic)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
            }

            var here = at - Origin.position;
            float rest;
            float gy;
            Vector3 gn;
            if (ParkedRest.TryGetValue(vehicle.entityId, out rest) && CarrierSpike.GroundAt(vehicle, here, out gy, out gn) && gy + rest > here.y && gy + rest - here.y < 1.5f)
            {
                // The floor ramp under the stop was built after the carrier passed: lift it onto the floor instead of leaving it in the blocks.
                here.y = gy + rest;
                Parked[vehicle.entityId] = here + Origin.position;
            }

            rb.MovePosition(here);
            return true;
        }

        /// <summary>The job is over: forget the drive and hold the vehicle where it stands.</summary>
        private static bool Hold(EntityVehicle vehicle, State s)
        {
            States.Remove(vehicle.entityId);
            ParkedRest[vehicle.entityId] = s.OffsetY;
            if (vehicle.vehicleRB != null)
            {
                Parked[vehicle.entityId] = vehicle.vehicleRB.position + Origin.position;
            }

            return Park(vehicle);
        }

        private static Vector3 Point(Vector3i c, float offsetY)
        {
            return new Vector3(c.x + 0.5f, c.y + offsetY, c.z + 0.5f);
        }

        /// <summary>One physics tick of the drive for this vehicle; returns false if it is not (or no longer) driven.</summary>
        public static bool Tick(EntityVehicle vehicle)
        {
            State s;
            if (!States.TryGetValue(vehicle.entityId, out s))
            {
                return Park(vehicle);
            }

            var over = !BoringJobs.IsActive(s.Job) || (s.Job.State != JobState.Running && s.Job.State != JobState.Paused);
            if (over && !s.Finishing && s.Job.State == JobState.Done && vehicle.vehicleRB != null)
            {
                s.Finishing = true; // a program that ran to its end: the carrier was still trailing the cutter, let it reach the last cell
            }

            if (over && (!s.Finishing || s.Trail.Count == 0))
            {
                return Hold(vehicle, s); // stopped, blocked or undone: hold the vehicle where it is (it would roll down any slope)
            }

            var rb = vehicle.vehicleRB;
            if (rb == null)
            {
                return false;
            }

            vehicle.RBActive = true;
            if (!rb.isKinematic)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
            }

            var c = s.Job.ConsolePos;
            if (c != s.Last)
            {
                s.Last = c;
                s.Trail.Add(Point(c, s.OffsetY));
            }

            // Glide behind the cutter like a follower with a rope: the speed is proportional to how far the carrier trails the newest dug cell,
            // so it settles at the rate the machine drills (cells per second follow the throttle) and never reaches the cell and waits for the next.
            var gap = 0f;
            var from = rb.position;
            foreach (var tpoint in s.Trail)
            {
                var to = tpoint - Origin.position;
                gap += Vector3.Distance(from, to);
                from = to;
            }

            var pace = CellsPerSecond * BoringJobs.SpeedPercent(s.Job.CarrierId) / 100f;
            // The gap grows by a whole cell each time the cutter digs one, so a plain proportional speed pulses with every step. Hold the throttle
            // pace while the gap stays in a comfortable band (one cell either side of the follow distance) and only slow down or speed up outside it,
            // then low-pass the factor so even that changes gently.
            var want = gap < FollowGap - 0.5f ? Mathf.Max(0f, gap / (FollowGap - 0.5f))
                : gap > FollowGap + 1f ? Mathf.Min(3f, 1f + (gap - FollowGap - 1f) / 1.5f)
                : 1f;
            if (s.Finishing)
            {
                want = 1f; // no waiting for a gap to build up: head for the last cell at the throttle pace
            }

            s.Pace = s.Pace < 0f ? want : Mathf.Lerp(s.Pace, want, 1f - Mathf.Exp(-Time.fixedDeltaTime / 0.8f));
            var budget = pace * s.Pace * Time.fixedDeltaTime;
            // A carrier that is not facing the way the trail leads (a program that starts east of a south-facing carrier) turns on the spot first,
            // instead of crabbing sideways through the terrain. Backing up a little (heading opposite) keeps its facing, but a carrier that has backed
            // more than BackLimit metres is facing the wrong way for the whole route, so it turns round.
            if (s.Trail.Count > 0)
            {
                var toward = s.Trail[0] - Origin.position - rb.position;
                toward.y = 0f;
                if (toward.sqrMagnitude > 0.25f)
                {
                    var wanted = toward.normalized;
                    if ((Vector3.Dot(wanted, s.Dir) > -0.3f || s.Backed > BackLimit) && Vector3.Angle(s.Dir, wanted) > 25f)
                    {
                        s.Dir = Vector3.RotateTowards(s.Dir, wanted, 120f * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f).normalized;
                        budget = 0f;
                    }
                }
            }

            // Chase the trail by horizontal distance: the height follows separately (and the floor lift below can raise the carrier above the trail
            // on a ramp), so a vertical gap must not use up the movement budget and leave the carrier standing while the cutter digs on.
            var step = rb.position;
            var wantY = step.y;
            while (budget > 0f && s.Trail.Count > 0)
            {
                var tp = s.Trail[0] - Origin.position;
                var level = new Vector3(tp.x, step.y, tp.z);
                var dist = Vector3.Distance(step, level);
                wantY = tp.y;
                if (dist <= budget)
                {
                    step = level;
                    budget -= dist;
                    if (s.Trail.Count > 1)
                    {
                        s.Trail.RemoveAt(0);
                    }
                    else
                    {
                        break;
                    }
                }
                else
                {
                    step = Vector3.MoveTowards(step, level, budget);
                    budget = 0f;
                }
            }

            step.y = Mathf.MoveTowards(step.y, wantY, 0.15f);

            // Never ride inside the floor: floor ramps are built behind the machine and rise above the bore bottom, so lift the carrier onto them.
            float floorY;
            Vector3 floorN;
            if (CarrierSpike.GroundAt(vehicle, step, out floorY, out floorN) && floorY + s.OffsetY > step.y && floorY + s.OffsetY - step.y < 1.5f)
            {
                step.y = floorY + s.OffsetY;
            }

            var delta = step - rb.position;
            var flat = new Vector3(delta.x, 0f, delta.z);
            if (flat.sqrMagnitude > 1e-8f)
            {
                // A carrier that starts a bit ahead of the first cell backs up to it: reversing keeps its heading instead of spinning round and back.
                if (Vector3.Dot(flat.normalized, s.Dir) > -0.3f)
                {
                    s.Dir = Vector3.Slerp(s.Dir, flat.normalized, 0.08f).normalized;
                    s.Backed = 0f;
                }
                else
                {
                    s.Backed += flat.magnitude;
                }

                var slope = Mathf.Clamp(delta.y / flat.magnitude, -0.6f, 0.6f);
                s.Slope = Mathf.Lerp(s.Slope, slope, 0.05f);
            }

            rb.MovePosition(step);
            rb.MoveRotation(Quaternion.LookRotation(new Vector3(s.Dir.x, s.Slope, s.Dir.z).normalized, Vector3.up));
            if (s.Finishing && s.Trail.Count == 1)
            {
                var last = s.Trail[0] - Origin.position;
                if (new Vector3(last.x - step.x, 0f, last.z - step.z).sqrMagnitude < 0.0025f)
                {
                    return Hold(vehicle, s); // arrived: the glide is over
                }
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), "PhysicsFixedUpdate")]
    public static class CarrierDrivePatch
    {
        public static void Postfix(EntityVehicle __instance)
        {
            if (!__instance.isEntityRemote)
            {
                CarrierDrive.Tick(__instance);
            }
        }
    }
}

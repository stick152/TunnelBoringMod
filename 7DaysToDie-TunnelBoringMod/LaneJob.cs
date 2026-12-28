using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A drone flies one straight lane by itself (was the statics of DroneLane). The drone is put on Sentry (order Stay) and its sentry point is moved along the lane a few metres ahead of
    /// it every frame; the drone's own sentry state does the flying (steering and obstacle checks), at the speed we set.
    /// </summary>
    public sealed class LaneJob : DroneJob
    {
        private const float Lead = 14f;         // the drone is steered at the line this far ahead of it
        private const float Reach = 3.5f;       // but the sentry point is never more than this from the drone: beyond 5 m its own state plans a path instead of flying straight at it
        private const float Speed = 12f;        // flying speed (the drone's limit is 15)
        private const int ViewDim = 6;          // chunks kept loaded round the drone

        private readonly float metres;
        private ChunkManager.ChunkObserver observer;
        private Vector3 origin, dir;
        private float length, startedAt, nextLog, maxSide, maxPlayer, stalled, boost, checkAt;
        private Vector3 checkedFrom;
        private DroneAvoid avoid;
        private Cruise cruise;
        private float bias;                     // the sideways offset the drone has settled at, taken out of the line it is steered at
        private int lastCx = int.MinValue, lastCz = int.MinValue;
        private float along, closest = float.MaxValue;

        public LaneJob(EntityPlayerLocal who, EntityDrone drone, float metres)
        {
            Owner = who;
            Drone = drone;
            this.metres = metres;
        }

        public override string Kind { get { return "lane"; } }

        public override string Status { get { return "lane " + along.ToString("0") + " of " + length.ToString("0") + " m"; } }

        public override string Start()
        {
            // along the way the player faces, to the nearest of the four directions
            var h = Mathf.RoundToInt(Owner.rotation.y / 90f) & 3;
            dir = h == 0 ? Vector3.forward : h == 1 ? Vector3.right : h == 2 ? Vector3.back : Vector3.left;
            origin = Drone.position;
            length = Mathf.Max(50f, metres);
            Drone.SentryMode();
            Drone.SpeedFlying = Speed;
            observer = GameManager.Instance.AddChunkObserver(Drone.position, false, ViewDim, -1);
            startedAt = Time.time;
            nextLog = Time.time + 5f;
            avoid = new DroneAvoid();
            cruise = new Cruise();
            maxSide = maxPlayer = stalled = boost = bias = 0f;
            closest = float.MaxValue;
            checkedFrom = Drone.position;
            checkAt = Time.time + 1f;
            Link.Reset();
            Tbm.Log.Out($"Drone lane: drone {Drone.entityId} sets off from {origin} heading {dir}, {length:0} m");
            return null;
        }

        protected override void OnStop(string why)
        {
            if (observer != null)
            {
                GameManager.Instance.RemoveChunkObserver(observer);
                observer = null;
            }

            if (Drone != null && !Drone.IsDead())
            {
                Drone.SentryPos = Drone.position; // stay where it is
            }

            var done = Drone != null ? Vector3.Dot(Drone.position - origin, dir) : 0f;
            Tbm.Log.Out($"Drone lane ended ({why}): drone {(Drone != null ? Drone.entityId : 0)}, {done:0} of {length:0} m in {Time.time - startedAt:0} s, furthest off the line {maxSide:0.0} m, held up {stalled:0} s, furthest from the player {maxPlayer:0} m, closest other drone {(closest > 1e6f ? "none" : closest.ToString("0.0") + " m")}");
        }

        public override void Tick()
        {
            var world = GameManager.Instance.World;
            if (world == null || Drone == null || Drone.IsDead() || Drone.GetState() == EntityDrone.State.Shutdown)
            {
                Stop("the drone is gone or shut down");
                return;
            }

            if (TbmKey.BackspacePressed())
            {
                Stop("stopped");
                return;
            }

            var drone = Drone;
            var player = Owner;
            var pos = drone.position;
            var rel = pos - origin;
            along = Vector3.Dot(rel, dir);
            // sideways of the line, on the ground plane (the height is not drift: the lane follows the hills)
            var across = new Vector3(-dir.z, 0f, dir.x);
            var side = Vector3.Dot(rel, across);
            maxSide = Mathf.Max(maxSide, Mathf.Abs(side));
            maxPlayer = Mathf.Max(maxPlayer, (pos - player.position).magnitude);
            observer.SetPosition(pos);
            DroneLane.Reveal((EntityPlayerLocal)Owner, world, pos, ref lastCx, ref lastCz);

            if (along >= length)
            {
                Stop("arrived");
                DroneLane.Release(drone); // while its chunks are still loaded: the game then brings a following drone to its owner from beyond 32 m
                drone.FollowMode();
                return;
            }

            if (Link.Lost(pos))
            {
                drone.SentryPos = pos; // no radio link: it hovers where it is
                checkedFrom = pos;
                checkAt = Time.time + 1f;
                return;
            }

            // the line a way ahead, at a height over the ground there; the sentry point is a short step from the drone towards it
            bias = Mathf.Clamp(bias + side * 0.4f * Time.deltaTime, -40f, 40f); // a steady offset the steering does not take out is aimed against
            var ahead = origin + dir * (along + Lead) - across * bias;
            var y = pos.y;
            var loaded = world.GetChunkFromWorldPos(new Vector3i((int)ahead.x, 64, (int)ahead.z)) != null;
            if (loaded)
            {
                var required = -1f;
                if (cruise.Due())
                {
                    var top = DroneAvoid.Top(world, pos.x, pos.z);
                    for (var k = -Cruise.Behind; k <= Cruise.Ahead; k += Cruise.Step)
                    {
                        var at = origin + dir * (along + k) - across * bias;
                        top = Mathf.Max(top, DroneAvoid.Top(world, at.x, at.z));
                    }

                    required = top;
                }

                y = cruise.Update(required, DroneLane.Clearance) + boost;
            }
            else
            {
                stalled += Time.deltaTime; // the drone's sentry state waits where it is until the ground ahead is loaded
            }

            // a drone that has hardly moved in a second (a tree or a wall in the way: it does not fly into things) is lifted, and eased down again once it is moving
            if (Time.time >= checkAt)
            {
                var moved = (pos - checkedFrom).magnitude;
                boost = moved < Speed * 0.25f && loaded ? Mathf.Min(boost + 6f, 40f) : Mathf.Max(0f, boost - 2f);
                checkedFrom = pos;
                checkAt = Time.time + 1f;
            }

            var step = new Vector3(ahead.x, y, ahead.z) - pos;
            if (step.magnitude > Reach)
            {
                step = step.normalized * Reach;
            }

            if (along > 15f)
            {
                closest = Mathf.Min(closest, Fleet.ClosestOther(drone)); // not counted at take-off, when the drones start together
            }

            drone.SentryPos = avoid.Steer(drone, Fleet.Apart(drone, pos + step), loaded);
            drone.currentSpeedFlying = Speed;
            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 5f;
                Tbm.Log.Out($"Drone lane: drone {drone.entityId} {along:0} of {length:0} m, {side:0.0} m {(side < 0 ? "right" : "left")} of the line (aiming {-bias:0.0}), lift {boost:0}, height {pos.y:0} (ground {world.GetHeightAt(pos.x, pos.z):0}), {(pos - player.position).magnitude:0} m from the player, state {drone.GetState()}, ground ahead {(loaded ? "loaded" : "NOT loaded")}");
            }
        }
    }
}

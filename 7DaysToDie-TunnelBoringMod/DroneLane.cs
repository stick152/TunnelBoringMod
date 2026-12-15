using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Prototype: the game's own drone (EntityDrone) flies one straight lane by itself, with the player staying where they are. Nothing of the survey yet; this is to see whether the drone
    /// keeps the line, holds its height over the ground, is left alone by the game's own rules (it is pulled back to its owner beyond 32 m unless it is on Stay), and whether chunks load and the map
    /// is revealed along the way (a drone loads nothing: a chunk observer of ours travels with it, and the map is revealed by hand as the player's own is).
    /// How it steers: the drone is put on Sentry (order Stay), and its sentry point is moved along the lane a few metres ahead of it every frame. The drone's own sentry state does the flying
    /// (steering and obstacle checks), at the speed we set.
    /// </summary>
    public static class DroneLane
    {
        public static bool Active { get; private set; }

        private const float Lead = 14f;         // the drone is steered at the line this far ahead of it
        private const float Reach = 3.5f;       // but the sentry point is never more than this from the drone: beyond 5 m its own state plans a path instead of flying straight at it
        /// <summary>Metres the drones cruise above the highest ground and building they find ahead (the Drone altitude setting). Trees are not in the heightmap, so this has to clear them.</summary>
        public static float Clearance = 50f;
        private const float Speed = 12f;        // flying speed (the drone's limit is 15)
        private const int ViewDim = 6;          // chunks kept loaded round the drone

        private static EntityDrone drone;
        private static EntityPlayerLocal player;
        private static ChunkManager.ChunkObserver observer;
        private static Vector3 origin, dir;
        private static float length, startedAt, nextLog, maxSide, maxPlayer, stalled, boost, checkAt;
        private static Vector3 checkedFrom;
        private static DroneAvoid avoid;
        private static Cruise cruise;
        private static float bias;              // the sideways offset the drone has settled at, taken out of the line it is steered at
        private static int lastCx = int.MinValue, lastCz = int.MinValue;

        public static string Start(EntityPlayerLocal who, float metres)
        {
            if (Active)
            {
                return "A drone lane is already being flown (tbm drone stop).";
            }

            var found = Fleet.Drone(who);
            if (found == null)
            {
                return "No drone of yours in the world. Deploy one (the junk drone) near you first.";
            }

            // along the way the player faces, to the nearest of the four directions
            var yaw = who.rotation.y;
            var h = Mathf.RoundToInt(yaw / 90f) & 3;
            dir = h == 0 ? Vector3.forward : h == 1 ? Vector3.right : h == 2 ? Vector3.back : Vector3.left;
            drone = found;
            player = who;
            origin = drone.position;
            length = Mathf.Max(50f, metres);
            drone.SentryMode();
            drone.SpeedFlying = Speed;
            observer = GameManager.Instance.AddChunkObserver(drone.position, false, ViewDim, -1);
            startedAt = Time.time;
            nextLog = Time.time + 5f;
            avoid = new DroneAvoid();
            cruise = new Cruise();
            maxSide = maxPlayer = stalled = boost = bias = 0f;
            checkedFrom = drone.position;
            checkAt = Time.time + 1f;
            lastCx = lastCz = int.MinValue;
            Active = true;
            LinkHold.Reset();
            Tbm.Log.Out($"Drone lane: drone {drone.entityId} sets off from {origin} heading {dir}, {length:0} m");
            return null;
        }

        internal static EntityDrone Nearest(EntityPlayerLocal who)
        {
            EntityDrone found = null;
            foreach (var e in GameManager.Instance.World.Entities.list)
            {
                var d = e as EntityDrone;
                if (d != null && !d.IsDead() && d.belongsToPlayerId(who.entityId) && (found == null || (d.position - who.position).sqrMagnitude < (found.position - who.position).sqrMagnitude))
                {
                    found = d;
                }
            }

            return found;
        }

        /// <summary>The player's drone when it is not loaded (left too far away, the game keeps its last position), or null.</summary>
        internal static EntityCreationData Unloaded(EntityPlayerLocal who)
        {
            var dm = DroneManager.Instance;
            if (dm == null || who == null)
            {
                return null;
            }

            foreach (var u in dm.dronesUnloaded)
            {
                if (u.belongsPlayerId == who.entityId && u.pos != Vector3.zero)
                {
                    return u;
                }
            }

            return null;
        }

        /// <summary>Every one of the player's drones that is not loaded (last known positions).</summary>
        internal static List<EntityCreationData> UnloadedAll(EntityPlayerLocal who)
        {
            var list = new List<EntityCreationData>();
            var dm = DroneManager.Instance;
            if (dm == null || who == null)
            {
                return list;
            }

            foreach (var u in dm.dronesUnloaded)
            {
                if (u.belongsPlayerId == who.entityId && u.pos != Vector3.zero)
                {
                    list.Add(u);
                }
            }

            return list;
        }

        /// <summary>Gives the drone the Follow order. Beyond 32 m the game's DroneManager then brings it to its owner (TeleportOutOfRange), as it does when the order is given at the drone itself.</summary>
        public static string Home(EntityPlayerLocal who)
        {
            Stop("called home");
            var d = Fleet.Drone(who);
            if (d == null)
            {
                // a drone left where nothing keeps its chunks loaded is saved by the DroneManager as an unloaded one; the game's own recovery makes it again, beside the player
                d = DroneManager.Instance != null ? DroneManager.Instance.RecoverDroneForPlayer(who) : null;
                if (d == null)
                {
                    return "No drone of yours was found, loaded or not.";
                }

                Release(d);
                d.FollowMode();
                return "Your drone was out of the loaded world and has been recovered beside you.";
            }

            var far = (d.position - who.position).magnitude;
            Release(d);
            d.FollowMode();
            return "Your drone, " + far.ToString("0") + " m away, is told to follow.";
        }

        /// <summary>Puts back what a flight changed before the drone follows again: its flying speed (the game's own is 3, and its follow state's steering and path planning are tuned to it; ours was 12 to 14) and the path left from the sentry steering.</summary>
        internal static void Release(EntityDrone d)
        {
            d.SpeedFlying = 3f;
            d.currentSpeedFlying = 3f;
            d.clearCurrentPath();
        }

        public static void Stop(string why)
        {
            if (!Active)
            {
                return;
            }

            Active = false;
            if (observer != null)
            {
                GameManager.Instance.RemoveChunkObserver(observer);
                observer = null;
            }

            if (drone != null && !drone.IsDead())
            {
                drone.SentryPos = drone.position; // stay where it is
            }

            var along = drone != null ? Vector3.Dot(drone.position - origin, dir) : 0f;
            Tbm.Log.Out($"Drone lane ended ({why}): {along:0} of {length:0} m in {Time.time - startedAt:0} s, furthest off the line {maxSide:0.0} m, held up {stalled:0} s, furthest from the player {maxPlayer:0} m");
        }

        public static void Tick()
        {
            if (!Active)
            {
                return;
            }

            var world = GameManager.Instance.World;
            if (world == null || drone == null || drone.IsDead() || drone.GetState() == EntityDrone.State.Shutdown)
            {
                Stop("the drone is gone or shut down");
                return;
            }

            if (TbmKey.BackspacePressed())
            {
                Stop("stopped");
                return;
            }

            var pos = drone.position;
            var rel = pos - origin;
            var along = Vector3.Dot(rel, dir);
            // sideways of the line, on the ground plane (the height is not drift: the lane follows the hills)
            var across = new Vector3(-dir.z, 0f, dir.x);
            var side = Vector3.Dot(rel, across);
            maxSide = Mathf.Max(maxSide, Mathf.Abs(side));
            maxPlayer = Mathf.Max(maxPlayer, (pos - player.position).magnitude);
            observer.SetPosition(pos);
            Reveal(world, pos);

            if (along >= length)
            {
                Stop("arrived");
                Home(player); // while its chunks are still loaded: the game then brings a following drone to its owner from beyond 32 m
                return;
            }

            if (LinkHold.Lost(pos))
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

                y = cruise.Update(required, Clearance) + boost;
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

            drone.SentryPos = avoid.Steer(drone, pos + step, loaded);
            drone.currentSpeedFlying = Speed;
            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 5f;
                Tbm.Log.Out($"Drone lane: {along:0} of {length:0} m, {side:0.0} m {(side < 0 ? "right" : "left")} of the line (aiming {-bias:0.0}), lift {boost:0}, height {pos.y:0} (ground {world.GetHeightAt(pos.x, pos.z):0}), {(pos - player.position).magnitude:0} m from the player, state {drone.GetState()}, ground ahead {(loaded ? "loaded" : "NOT loaded")}");
            }
        }

        /// <summary>The same reveal for another flight: the map shows what is within four chunks of the drone.</summary>
        internal static void RevealFor(EntityPlayerLocal who, World world, Vector3 pos)
        {
            player = who;
            Reveal(world, pos);
        }

        /// <summary>The map reveals the chunks within four of the one the drone is over, as it does for the player.</summary>
        private static void Reveal(World world, Vector3 pos)
        {
            var db = player.ChunkObserver != null ? player.ChunkObserver.mapDatabase : null;
            if (db == null)
            {
                return;
            }

            int cx = World.toChunkXZ((int)pos.x), cz = World.toChunkXZ((int)pos.z);
            if (cx == lastCx && cz == lastCz)
            {
                return;
            }

            lastCx = cx;
            lastCz = cz;
            for (var i = -4; i <= 4; i++)
            {
                for (var j = -4; j <= 4; j++)
                {
                    var chunk = world.GetChunkSync(cx + i, cz + j) as Chunk;
                    if (chunk != null && !chunk.NeedsDecoration)
                    {
                        db.Add(cx + i, cz + j, chunk.GetMapColors());
                    }
                }
            }
        }
    }
}

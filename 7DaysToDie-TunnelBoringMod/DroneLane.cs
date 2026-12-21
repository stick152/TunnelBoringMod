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
        /// <summary>True while any drone is flying a lane.</summary>
        public static bool Active { get { return Fleet.Any<LaneJob>(); } }

        /// <summary>Metres the drones cruise above the highest ground and building they find ahead (the Drone altitude setting). Trees are not in the heightmap, so this has to clear them.</summary>
        public static float Clearance = 50f;

        private static int revealCx = int.MinValue, revealCz = int.MinValue;

        /// <summary>Starts a lane on the picked (or nearest) drone, or on the drone with this entity id.</summary>
        public static string Start(EntityPlayerLocal who, float metres, int droneId = 0)
        {
            EntityDrone found = null;
            if (droneId != 0)
            {
                foreach (var f in Fleet.List(who))
                {
                    if (f.Id == droneId && !f.IsGyro)
                    {
                        found = f.Entity as EntityDrone;
                    }
                }

                if (found == null)
                {
                    return "No drone of yours with the id " + droneId + " (tbm drone fleet lists them).";
                }
            }
            else
            {
                found = Fleet.Drone(who);
            }

            if (found == null)
            {
                return "No drone of yours in the world. Deploy one (the junk drone) near you first.";
            }

            return Fleet.Assign(new LaneJob(who, found, metres));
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

        /// <summary>Gives the picked (or nearest) drone the Follow order. Beyond 32 m the game's DroneManager then brings it to its owner (TeleportOutOfRange), as it does when the order is given at the drone itself.</summary>
        public static string Home(EntityPlayerLocal who)
        {
            return Home(who, 0);
        }

        /// <summary>Calls one drone home: ends its job, then the Follow order (loaded), or makes it again beside the player (not loaded). <paramref name="id"/> 0 is the picked or nearest drone.</summary>
        public static string Home(EntityPlayerLocal who, int id)
        {
            EntityDrone d = null;
            if (id != 0)
            {
                foreach (var f in Fleet.List(who))
                {
                    if (!f.IsGyro && f.Id == id)
                    {
                        d = f.Entity as EntityDrone;
                    }
                }
            }
            else
            {
                d = Fleet.Drone(who);
            }

            if (d != null)
            {
                var job = Fleet.JobOf(d.entityId);
                if (job != null)
                {
                    job.Stop("called home");
                }
            }
            else if (id == 0)
            {
                Stop("called home");
            }

            if (d == null)
            {
                // a drone left where nothing keeps its chunks loaded is saved by the DroneManager as an unloaded one; the game's own recovery makes it again, beside the player
                var dm = DroneManager.Instance;
                if (dm == null || who == null)
                {
                    return "No drone of yours was found, loaded or not.";
                }

                if (id == 0)
                {
                    d = dm.RecoverDroneForPlayer(who);
                }
                else
                {
                    var data = dm.dronesUnloaded.Find(u => u.id == id && u.belongsPlayerId == who.entityId);
                    if (data != null)
                    {
                        d = dm.CreateDroneEntity(data, GameManager.Instance.World);
                        if (d != null)
                        {
                            d.DebugTeleportTo(who.getHeadPosition() - who.GetForwardVector());
                            dm.dronesUnloaded.Remove(data);
                        }
                    }
                }

                if (d == null)
                {
                    return id == 0 ? "No drone of yours was found, loaded or not." : "Drone " + id + " was not found, loaded or not.";
                }

                Release(d);
                d.FollowMode();
                return "Drone " + d.entityId + " was out of the loaded world and has been recovered beside you.";
            }

            var far = (d.position - who.position).magnitude;
            Release(d);
            d.FollowMode();
            return "Drone " + d.entityId + ", " + far.ToString("0") + " m away, is told to follow.";
        }

        /// <summary>Calls every drone of the player's home, loaded or not.</summary>
        public static string HomeAll(EntityPlayerLocal who)
        {
            var ids = new List<int>();
            foreach (var f in Fleet.List(who))
            {
                if (!f.IsGyro)
                {
                    ids.Add(f.Id);
                }
            }

            foreach (var u in UnloadedAll(who))
            {
                ids.Add(u.id);
            }

            if (ids.Count == 0)
            {
                return "No drone of yours was found, loaded or not.";
            }

            foreach (var i in ids)
            {
                Home(who, i);
            }

            return ids.Count + (ids.Count == 1 ? " drone is" : " drones are") + " coming home.";
        }

        /// <summary>Puts back what a flight changed before the drone follows again: its flying speed (the game's own is 3, and its follow state's steering and path planning are tuned to it; ours was 12 to 14) and the path left from the sentry steering.</summary>
        internal static void Release(EntityDrone d)
        {
            d.SpeedFlying = 3f;
            d.currentSpeedFlying = 3f;
            d.clearCurrentPath();
        }

        /// <summary>Ends every lane flight.</summary>
        public static void Stop(string why)
        {
            Fleet.StopAll<LaneJob>(why);
        }

        public static void Tick()
        {
            Fleet.Tick();
        }

        /// <summary>The same reveal for another flight: the map shows what is within four chunks of the drone.</summary>
        internal static void RevealFor(EntityPlayerLocal who, World world, Vector3 pos)
        {
            Reveal(who, world, pos, ref revealCx, ref revealCz);
        }

        /// <summary>The map reveals the chunks within four of the one the drone is over, as it does for the player.</summary>
        internal static void Reveal(EntityPlayerLocal player, World world, Vector3 pos, ref int lastCx, ref int lastCz)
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

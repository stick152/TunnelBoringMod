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

        internal static EntityDrone Nearest(EntityPlayer who)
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
        internal static EntityCreationData Unloaded(EntityPlayer who)
        {
            var all = UnloadedAll(who);
            return all.Count > 0 ? all[0] : null;
        }

        /// <summary>
        /// Every one of the player's drones that is not loaded (last known positions). Only the server has the DroneManager; a joined game
        /// knows them from the markers the server sends for the game's own map, so only their id and position are filled in there.
        /// </summary>
        internal static List<EntityCreationData> UnloadedAll(EntityPlayer who)
        {
            var list = new List<EntityCreationData>();
            if (who == null)
            {
                return list;
            }

            if (Tbm.Joined)
            {
                var local = who as EntityPlayerLocal;
                if (local == null || local.Waypoints == null)
                {
                    return list;
                }

                foreach (var w in local.Waypoints.Collection.list.ToArray()) // a copy: looking a drone up can spawn it, which changes the list
                {
                    var id = w.lastKnownPositionEntityId;
                    if (w.lastKnownPositionEntityType == eLastKnownPositionEntityType.Drone && id != -1 && GameManager.Instance.World.GetEntity(id) == null &&
                        !RemoteDrone.Flies(id) && !list.Exists(u => u.id == id))
                    {
                        list.Add(new EntityCreationData { id = id, pos = w.pos.ToVector3(), belongsPlayerId = who.entityId });
                    }
                }

                return list;
            }

            var dm = DroneManager.Instance;
            if (dm == null)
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

        /// <summary>Calls one drone home. <paramref name="id"/> 0 is the picked or nearest drone. A joined game asks the server, which holds the drones.</summary>
        public static string Home(EntityPlayerLocal who, int id)
        {
            if (who == null)
            {
                return "No drone of yours was found, loaded or not.";
            }

            if (id == 0)
            {
                var picked = Fleet.Drone(who);
                id = picked != null ? picked.entityId : 0;
            }

            return Tbm.Joined ? DroneHome.Ask(id, false) : CallHome(who, id);
        }

        /// <summary>Calls every drone of the player's home, loaded or not.</summary>
        public static string HomeAll(EntityPlayerLocal who)
        {
            return Tbm.Joined ? DroneHome.Ask(0, true) : CallAllHome(who);
        }

        /// <summary>A drone that stopped moving on a survey is brought straight back to its player.</summary>
        internal static void Fetch(EntityPlayerLocal who, int id)
        {
            if (Tbm.Joined)
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmDroneHome>().Setup(id, false, true));
            }
            else
            {
                Tbm.Log.Out(CallHome(who, id, true));
            }
        }

        /// <summary>On the host or server: ends the drone's job, then the Follow order (loaded), or makes it again beside the player (not loaded). <paramref name="id"/> 0 is the nearest drone.</summary>
        /// <param name="fetch">Put it beside the player instead of leaving it to fly: for a drone that has stopped moving.</param>
        internal static string CallHome(EntityPlayer who, int id, bool fetch = false)
        {
            var world = GameManager.Instance.World;
            var d = id != 0 ? world.GetEntity(id) as EntityDrone : Nearest(who);
            if (d != null && (d.IsDead() || !d.belongsToPlayerId(who.entityId)))
            {
                d = null;
            }

            if (d != null)
            {
                var job = Fleet.JobOf(d.entityId);
                if (job != null)
                {
                    job.Stop("called home");
                }

                RemoteDrone.Recall(d.entityId, who.entityId);
                var far = (d.position - who.position).magnitude;
                Release(d);
                d.FollowMode();
                if (fetch)
                {
                    d.TeleportToPosition(who.getHeadPosition() - who.GetForwardVector());
                    return "Drone " + d.entityId + " stopped " + far.ToString("0") + " m away and has been brought back beside you.";
                }

                return "Drone " + d.entityId + ", " + far.ToString("0") + " m away, is told to follow.";
            }

            // a drone left where nothing keeps its chunks loaded is saved by the DroneManager as an unloaded one; make it again, beside the player
            var missing = id == 0 ? "No drone of yours was found, loaded or not." : "Drone " + id + " was not found, loaded or not.";
            var dm = DroneManager.Instance;
            if (dm == null)
            {
                return missing;
            }

            var owned = new HashSet<int>();
            foreach (var o in who.ownedEntities)
            {
                if (o.ClassId == EntityClass.junkDroneClass)
                {
                    owned.Add(o.Id);
                }
            }

            // the game can lose track of who an unloaded drone belongs to, so the player's own record of what they own counts too
            var list = dm.dronesUnloaded;
            var data = list.Find(u => (id == 0 || u.id == id) && (u.belongsPlayerId == who.entityId || owned.Contains(u.id)));
            if (data == null)
            {
                list = dm.dronesWithoutOwner;
                data = list.Find(u => (id == 0 || u.id == id) && owned.Contains(u.id));
            }

            if (data == null)
            {
                return missing;
            }

            data.belongsPlayerId = who.entityId;
            data.pos = who.getHeadPosition() - who.GetForwardVector();
            d = dm.CreateDroneEntity(data, world);
            if (d == null)
            {
                return missing;
            }

            list.Remove(data);
            dm.TriggerSave();
            Release(d);
            d.FollowMode();
            return "Drone " + d.entityId + " was out of the loaded world and has been recovered beside you.";
        }

        /// <summary>On the host or server: <see cref="CallHome"/> for every drone the player owns.</summary>
        internal static string CallAllHome(EntityPlayer who)
        {
            var ids = new HashSet<int>();
            foreach (var f in Fleet.List(who))
            {
                if (!f.IsGyro)
                {
                    ids.Add(f.Id);
                }
            }

            foreach (var o in who.ownedEntities)
            {
                if (o.ClassId == EntityClass.junkDroneClass)
                {
                    ids.Add(o.Id);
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

            var lost = new List<int>();
            foreach (var i in ids)
            {
                if (CallHome(who, i).Contains("was not found"))
                {
                    lost.Add(i);
                }
            }

            var coming = ids.Count - lost.Count;
            var text = coming + (coming == 1 ? " drone is" : " drones are") + " coming home.";
            return lost.Count == 0 ? text : text + " Not found: " + string.Join(", ", lost) + ".";
        }

        /// <summary>Puts back what a flight changed before the drone follows again: its flying speed (the game's own is 3, and its follow state's steering and path planning are tuned to it; ours was 12 to 14) and the path left from the sentry steering.</summary>
        internal static void Release(EntityDrone d)
        {
            d.SpeedFlying = 3f;
            d.currentSpeedFlying = 3f;
            if (!d.isEntityRemote)
            {
                d.clearCurrentPath(); // a drone this game does not simulate has no path, and asking it to drop one throws
            }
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

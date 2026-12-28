using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>One thing the player owns that can fly: a drone (any of their <see cref="EntityDrone"/>s) or their gyrocopter. A record made fresh by <see cref="Fleet.List"/>; nothing holds on to it.</summary>
    public sealed class Flier
    {
        public int Id;                 // the entity id (drone or gyrocopter)
        public bool IsGyro;
        public EntityAlive Entity;     // the drone, or the gyrocopter the player sits in; null when it is not in the world
        public SurveyDrone Loadout;    // what it reads with and how it flies
        public string Name;            // "drone 12", "gyrocopter"
        public string Unavailable;     // null when a survey could be flown with it now, else what is missing

        public bool Available => Unavailable == null;
    }

    /// <summary>
    /// The player's fliers and which one is picked. Step 1 of the multi-drone plan (Roadmap/Drones.md): it only lists and picks; nothing calls it yet but the console
    /// (tbm drone fleet), so with a single drone everything behaves as before. <see cref="Current"/> is what callers will use in place of <c>DroneLane.Nearest</c>.
    /// </summary>
    public static class Fleet
    {
        /// <summary>How many drones one player may own (vanilla allows 1). Saved with the settings. The game's own rule is lifted by <see cref="DroneLimitPatch"/>.</summary>
        public static int MaxDrones = 3;

        /// <summary>The entity id of the flier the player picked (0 = none: the nearest drone is used). Saved with the settings.</summary>
        public static int Selected;

        /// <summary>Every loaded drone of the player's, then the gyrocopter they sit in (if any). The drones' loadout is <see cref="SurveyDrone.Current"/> until drone items carry modules.</summary>
        public static List<Flier> List(EntityPlayer who)
        {
            var list = new List<Flier>();
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || who == null)
            {
                return list;
            }

            foreach (var e in world.Entities.list)
            {
                var d = e as EntityDrone;
                if (d != null && !d.IsDead() && d.belongsToPlayerId(who.entityId))
                {
                    list.Add(new Flier { Id = d.entityId, Entity = d, Loadout = SurveyDrone.Current, Name = "drone " + d.entityId });
                }
            }

            EntityVGyroCopter gyro = null;
            var missing = who is EntityPlayerLocal local ? GyroAuto.SurveyCheck(local, out gyro) : null;
            if (gyro != null)
            {
                list.Add(new Flier { Id = gyro.entityId, IsGyro = true, Entity = gyro, Loadout = SurveyDrone.Current, Name = "gyrocopter", Unavailable = missing });
            }

            return list;
        }

        /// <summary>The picked flier when it is still there, else the nearest drone (as before), else null.</summary>
        public static Flier Current(EntityPlayerLocal who)
        {
            var all = List(who);
            if (Selected != 0)
            {
                foreach (var f in all)
                {
                    if (f.Id == Selected)
                    {
                        return f;
                    }
                }
            }

            var near = DroneLane.Nearest(who);
            foreach (var f in all)
            {
                if (near != null && f.Id == near.entityId)
                {
                    return f;
                }
            }

            return null;
        }

        private static readonly Dictionary<int, DroneJob> jobs = new Dictionary<int, DroneJob>();

        /// <summary>The job a drone is flying, or null.</summary>
        public static DroneJob JobOf(int droneId)
        {
            DroneJob j;
            return jobs.TryGetValue(droneId, out j) && !j.Finished ? j : null;
        }

        /// <summary>Every running job.</summary>
        public static List<DroneJob> Jobs()
        {
            var list = new List<DroneJob>();
            foreach (var j in jobs.Values)
            {
                if (!j.Finished)
                {
                    list.Add(j);
                }
            }

            return list;
        }

        /// <summary>Keep drones with jobs apart (tbm drone apart on|off). The 8-drone spike put two drones 0.6 m apart.</summary>
        public static bool Separate = true;
        private const float ApartNear = 5f;     // horizontal distance within which another drone counts
        private const float ApartBand = 4.5f;   // how far above the other the higher-numbered drone keeps

        /// <summary>The point to steer a job drone at, moved up when another job drone is close beside it: of two drones near each other the one with the higher entity id keeps clear above, so the pair does not dither.</summary>
        internal static Vector3 Apart(EntityDrone d, Vector3 want)
        {
            if (!Separate)
            {
                return want;
            }

            var pos = d.position;
            var y = want.y;
            foreach (var j in jobs.Values)
            {
                if (j.Finished || j.Drone == null || j.Drone == d || d.entityId < j.Drone.entityId)
                {
                    continue;
                }

                var o = j.Drone.position;
                var dx = o.x - pos.x;
                var dz = o.z - pos.z;
                if (dx * dx + dz * dz > ApartNear * ApartNear || o.y - pos.y > 10f)
                {
                    continue;
                }

                y = Mathf.Max(y, o.y + ApartBand);
            }

            if (y > want.y)
            {
                want.y = Mathf.Min(y, Mathf.Max(want.y, pos.y + 3f)); // rise at a pace the sentry point can lead: it is never more than a few metres from the drone
            }

            return want;
        }

        /// <summary>The distance from this drone to the nearest other drone that has a job (metres; large when it is alone).</summary>
        internal static float ClosestOther(EntityDrone d)
        {
            var best = float.MaxValue;
            foreach (var j in jobs.Values)
            {
                if (!j.Finished && j.Drone != null && j.Drone != d)
                {
                    best = Mathf.Min(best, (j.Drone.position - d.position).magnitude);
                }
            }

            return best;
        }

        public static bool Any<T>() where T : DroneJob
        {
            foreach (var j in jobs.Values)
            {
                if (!j.Finished && j is T)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Starts a job on its drone. Returns null, or why not (the drone already has a job, or the job could not start).</summary>
        public static string Assign(DroneJob job)
        {
            var id = job.Drone.entityId;
            var have = JobOf(id);
            if (have != null)
            {
                return "Drone " + id + " is already busy with a " + have.Kind + " job (tbm drone stop).";
            }

            var why = job.Start();
            if (why != null)
            {
                return why;
            }

            // drones that start together from one spot leave a second apart, so that they are not on top of each other for the first stretch (climbing at the same rate never parts them)
            job.StartAt = Time.time;
            if (Separate)
            {
                var near = 0;
                foreach (var other in jobs.Values)
                {
                    if (!other.Finished && other.Drone != null)
                    {
                        var dx = other.Drone.position.x - job.Drone.position.x;
                        var dz = other.Drone.position.z - job.Drone.position.z;
                        if (dx * dx + dz * dz < 8f * 8f && Mathf.Abs(other.Drone.position.y - job.Drone.position.y) < 10f)
                        {
                            near++;
                        }
                    }
                }

                job.StartAt = Time.time + near * 1f;
            }

            jobs[id] = job;
            return null;
        }

        public static void StopAll<T>(string why) where T : DroneJob
        {
            foreach (var j in Jobs())
            {
                if (j is T)
                {
                    j.Stop(why);
                }
            }
        }

        /// <summary>Ticks every job once a frame and forgets the finished ones.</summary>
        public static void Tick()
        {
            SurveySwarm.Tick();
            if (jobs.Count == 0)
            {
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            foreach (var j in new List<DroneJob>(jobs.Values))
            {
                // a player who has left takes their drones with them; a worksite drone is remembered and goes back to work when they return
                if (!j.Finished && world != null && !ReferenceEquals(j.Owner, null) && !ReferenceEquals(world.GetEntity(j.Owner.entityId), j.Owner))
                {
                    Worksites.OwnerLeft(j);
                    j.Stop("its owner left");
                }

                if (!j.Finished && Time.time >= j.StartAt)
                {
                    j.KeepOnStation();
                    j.Tick();
                }
            }

            var done = new List<int>();
            foreach (var kv in jobs)
            {
                if (kv.Value.Finished)
                {
                    done.Add(kv.Key);
                }
            }

            foreach (var id in done)
            {
                jobs.Remove(id);
            }
        }

        /// <summary>The picked drone entity (or the nearest one): the drop-in for <c>DroneLane.Nearest</c> at the call sites.</summary>
        public static EntityDrone Drone(EntityPlayerLocal who)
        {
            var f = Current(who);
            return f != null && !f.IsGyro ? f.Entity as EntityDrone : DroneLane.Nearest(who);
        }
    }

    /// <summary>
    /// The game lets a player own one junk drone: <c>EntityDrone.isValidForPlayer(EntityAlive)</c> is false once they own the vanilla drone class. Both the placing client
    /// (<c>ItemActionSpawnTurret</c>) and the server (<c>NetPackageTurretSpawn</c>) ask it, so a dedicated server needs the mod too. This lets it through while the player
    /// owns fewer than <see cref="Fleet.MaxDrones"/>.
    /// </summary>
    [HarmonyPatch(typeof(EntityDrone), "isValidForPlayer", typeof(EntityAlive))]
    internal static class DroneLimitPatch
    {
        private static void Postfix(EntityAlive entityAlive, ref bool __result)
        {
            if (__result || entityAlive == null)
            {
                return;
            }

            GlobalSettings.EnsureLoaded();
            var owned = 0;
            foreach (var o in entityAlive.ownedEntities)
            {
                if (o.ClassId == EntityClass.junkDroneClass)
                {
                    owned++;
                }
            }

            __result = owned < Fleet.MaxDrones;
        }
    }
}

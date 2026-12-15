using System.Collections.Generic;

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
        /// <summary>The entity id of the flier the player picked (0 = none: the nearest drone is used). Saved with the settings.</summary>
        public static int Selected;

        /// <summary>Every loaded drone of the player's, then the gyrocopter they sit in (if any). The drones' loadout is <see cref="SurveyDrone.Current"/> until drone items carry modules.</summary>
        public static List<Flier> List(EntityPlayerLocal who)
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

            EntityVGyroCopter gyro;
            var missing = GyroAuto.SurveyCheck(who, out gyro);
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

        /// <summary>The picked drone entity (or the nearest one): the drop-in for <c>DroneLane.Nearest</c> at the call sites.</summary>
        public static EntityDrone Drone(EntityPlayerLocal who)
        {
            var f = Current(who);
            return f != null && !f.IsGyro ? f.Entity as EntityDrone : DroneLane.Nearest(who);
        }
    }
}

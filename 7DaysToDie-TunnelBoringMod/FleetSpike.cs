using Platform;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Spike c of the worksite plan (Documentation/Worksites.md): do several vanilla drones of one owner coexist, follow, persist and survive being left behind?
    /// <c>tbm fleetspike spawn [n]</c> places drones the way the game does (the same fields <c>ItemActionSpawnTurret</c> sets), stopping where the owner limit
    /// (<c>EntityDrone.IsValidForLocalPlayer</c>, patched by <see cref="DroneLimitPatch"/>) says no. <c>tbm fleetspike status</c> lists every drone of the player's:
    /// id, state, distance from the owner, loaded or not, health. A throwaway helper.
    /// </summary>
    internal static class FleetSpike
    {
        public static string Command(List<string> p)
        {
            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return "No player.";
            }

            var verb = p.Count > 1 ? p[1].ToLowerInvariant() : "status";
            if (verb == "spawn")
            {
                var n = 1;
                if (p.Count > 2)
                {
                    int.TryParse(p[2], out n);
                }

                var made = 0;
                var why = "";
                for (var i = 0; i < n; i++)
                {
                    if (!EntityDrone.IsValidForLocalPlayer())
                    {
                        why = "the owner limit says no after " + made + " (limit " + Fleet.MaxDrones + ")";
                        break;
                    }

                    var ang = i * 2f * Mathf.PI / Mathf.Max(1, n);
                    var pos = me.position + new Vector3(Mathf.Cos(ang) * 2f, 1.5f, Mathf.Sin(ang) * 2f);
                    var iv = ItemClass.GetItem("gunBotT3JunkDrone");
                    var e = EntityFactory.CreateEntity(EntityClass.junkDroneClass, pos, new Vector3(0f, me.rotation.y, 0f));
                    e.SetSpawnerSource(EnumSpawnerSource.StaticSpawner);
                    var d = e as EntityDrone;
                    if (d == null)
                    {
                        why = "entity is not a drone";
                        break;
                    }

                    d.factionId = me.factionId;
                    d.belongsPlayerId = me.entityId;
                    d.factionRank = (byte)(me.factionRank - 1);
                    d.OriginalItemValue = iv.Clone();
                    d.SetItemValueToLoad(d.OriginalItemValue);
                    d.OwnerID = PlatformManager.InternalLocalUserIdentifier;
                    d.PrepareToSpawn();
                    me.AddOwnedEntity(d);
                    world.SpawnEntityInWorld(d);
                    made++;
                }

                return "Spawned " + made + " drone(s)." + (why != "" ? " " + why + "." : "") + "\n" + Status(me);
            }

            if (verb == "goto")
            {
                float metres = 300f;
                if (p.Count > 2)
                {
                    float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out metres);
                }

                return FleetSquad.Goto((EntityPlayerLocal)me, metres);
            }

            if (verb == "stop")
            {
                return FleetSquad.Stop("stopped by command");
            }

            return Status(me);
        }

        private static string Status(EntityPlayer me)
        {
            var world = GameManager.Instance.World;
            var text = "Drones of yours in the world:";
            var count = 0;
            foreach (var e in world.Entities.list)
            {
                var d = e as EntityDrone;
                if (d != null && d.belongsToPlayerId(me.entityId))
                {
                    count++;
                    text += "\n  " + d.entityId + " " + d.state + " " + (d.position - me.position).magnitude.ToString("0") + " m, health " + d.Health + (d.IsDead() ? " DEAD" : "");
                }
            }

            var owned = 0;
            foreach (var o in me.ownedEntities)
            {
                if (o.ClassId == EntityClass.junkDroneClass)
                {
                    owned++;
                }
            }

            return count + " loaded, " + owned + " in the owner's list (limit " + Fleet.MaxDrones + ")." + (count > 0 ? text : "");
        }
    }
}

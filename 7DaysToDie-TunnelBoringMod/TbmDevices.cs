using System.Collections.Generic;
using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>Tells the laptop shell which carriers, shaft diggers and drones exist, for its status tray (link strength, device icons).</summary>
    internal static class TbmDevices
    {
        public static void Register()
        {
            LaptopDevices.Register(List);
        }

        private static IEnumerable<LaptopDevice> List()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                yield break;
            }

            foreach (var v in CarriersApp.Carriers())
            {
                var fuel = v.GetVehicle() != null ? v.GetVehicle().GetFuelPercent() : 1f;
                yield return new LaptopDevice { Kind = "carrier", Id = v.entityId, Name = "Carrier " + v.entityId, Position = v.position, Detail = "fuel " + Mathf.RoundToInt(fuel * 100f) + "%", Warn = fuel <= 0.1f ? 2 : fuel <= 0.25f ? 1 : 0 };
            }

            foreach (var d in ShaftDiggers.List)
            {
                yield return new LaptopDevice { Kind = "digger", Id = d.Id, Name = "Digger " + d.Id, Position = d.Pos.ToVector3() };
            }

            foreach (var e in world.Entities.list)
            {
                var drone = e as EntityDrone;
                if (drone != null && !drone.IsDead() && drone.belongsToPlayerId(me.entityId))
                {
                    yield return new LaptopDevice { Kind = "drone", Id = drone.entityId, Name = "Drone " + drone.entityId, Position = drone.position, Detail = "health " + Mathf.RoundToInt(100f * drone.Health / Mathf.Max(1, drone.GetMaxHealth())) + "%" };
                }
            }
        }
    }
}

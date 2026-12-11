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

        /// <summary>A job line cut to fit a flyout row (a longer line makes the game shrink the whole row's text).</summary>
        private static string Short(string text, int max = 30)
        {
            return text.Length <= max ? text : text.Substring(0, max - 3).TrimEnd() + "...";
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
                int attention;
                var job = BoringJobs.DescribeCarrier(v.entityId, out attention);
                var warn = Mathf.Max(attention, fuel <= 0.1f ? 2 : fuel <= 0.25f ? 1 : 0);
                yield return new LaptopDevice { Kind = "carrier", Id = v.entityId, Name = "Carrier " + v.entityId, Position = v.position, Detail = Short(job) + ", fuel " + Mathf.RoundToInt(fuel * 100f) + "%", Warn = warn };
            }

            foreach (var d in ShaftDiggers.List)
            {
                float progress;
                var what = BoringJobs.DescribeShaft(d.Pos, out progress);
                yield return new LaptopDevice { Kind = "digger", Id = d.Id, Name = "Digger " + d.Id, Position = d.Pos.ToVector3(), Detail = Short(what.ToLowerInvariant()), Warn = what.StartsWith("Blocked") ? 1 : 0 };
            }

            foreach (var e in world.Entities.list)
            {
                var gyro = e as EntityVGyroCopter;
                if (gyro != null && !gyro.IsDead() && GyroAuto.RadioTier(gyro) > 0)
                {
                    // a gyrocopter shows on the laptop only with a radio module fitted; it is listed with the drones
                    var gv = gyro.GetVehicle();
                    var gfuel = gv != null ? gv.GetFuelPercent() : 1f;
                    var tier = GyroAuto.RadioTier(gyro);
                    yield return new LaptopDevice { Kind = "drone", Id = gyro.entityId, Name = "Gyrocopter " + gyro.entityId, Position = gyro.position, Tier = tier, Detail = "fuel " + Mathf.RoundToInt(gfuel * 100f) + "%, radio tier " + tier + (GyroAuto.Active && gyro.entityId == GyroAuto.VehicleId ? ", autopilot on" : ""), Warn = gfuel <= 0.1f ? 2 : gfuel <= 0.25f ? 1 : 0 };
                    continue;
                }

                var drone = e as EntityDrone;
                if (drone != null && !drone.IsDead() && drone.belongsToPlayerId(me.entityId))
                {
                    yield return new LaptopDevice { Kind = "drone", Id = drone.entityId, Name = "Drone " + drone.entityId, Position = drone.position, Detail = "health " + Mathf.RoundToInt(100f * drone.Health / Mathf.Max(1, drone.GetMaxHealth())) + "%" };
                }
            }
        }
    }
}

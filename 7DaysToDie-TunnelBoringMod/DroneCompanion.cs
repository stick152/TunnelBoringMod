using System.Collections.Generic;
using FieldbookCore;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A drone ordered to follow stays out of its owner's way. The game's drone AI runs on the host or server only, so the movement is here (patched over
    /// <c>idleState</c> / <c>followState</c>); each player's own game reports that they are mining or aiming (<see cref="NetPackageTbmBusy"/> when they joined someone else).
    /// The game's own following still does the long way back (pathfinding, teleport, vehicles, water), and healing and stunning are untouched.
    /// </summary>
    public static class DroneCompanion
    {
        public static bool Enabled = true;

        private const int BlockMask = 1073807360;
        private const float TakeOverRange = 9f, BusyHold = 3f, HurtHold = 5f, ThreatRange = 22f, ReportEvery = 0.5f;

        private sealed class Owner_
        {
            public float BusyUntil, HurtUntil, NextThreatLook, LastSeen;
            public bool Targeted;
            public int Health;
            public Vector3 Position;
            public bool Walking;
        }

        private sealed class Drone_
        {
            public bool Moving;
            public CompanionMood Mood;
        }

        private static readonly Dictionary<int, Owner_> Owners = new Dictionary<int, Owner_>();
        private static readonly Dictionary<int, Drone_> Drones = new Dictionary<int, Drone_>();
        private static readonly List<Entity> Near = new List<Entity>();
        private static readonly AccessTools.FieldRef<EntityDrone, bool> OnVehicle = AccessTools.FieldRefAccess<EntityDrone, bool>("ownerIsOnVehicle");
        private static readonly System.Func<EntityDrone, bool> LookedAt = AccessTools.MethodDelegate<System.Func<EntityDrone, bool>>(AccessTools.Method(typeof(EntityDrone), "isInteractionFocusOwner"));
        private static float nextReport;
        private static bool reported;

        public static void Clear()
        {
            Owners.Clear();
            Drones.Clear();
        }

        /// <summary>Every frame on each player's game: note that the local player is mining, fighting or aiming.</summary>
        public static void Tick()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            if (player == null || Time.time < nextReport || !IsBusy(player))
            {
                return;
            }

            nextReport = Time.time + ReportEvery;
            var net = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (net.IsServer)
            {
                MarkBusy(player.entityId);
            }
            else if (OwnsADrone(world, player))
            {
                if (!reported)
                {
                    reported = true;
                    Tbm.Log.Out("Companion drone: telling the server when you are busy.");
                }

                net.SendToServer(NetPackageManager.GetPackage<NetPackageTbmBusy>());
            }
        }

        public static void MarkBusy(int playerId)
        {
            Of(playerId).BusyUntil = Time.time + BusyHold;
        }

        private static bool IsBusy(EntityPlayerLocal player)
        {
            if (player.PlayerUI == null || player.PlayerUI.windowManager.IsModalWindowOpen() || player.AttachedToEntity != null)
            {
                return false;
            }

            var input = player.playerInput;
            return input.Primary.IsPressed || input.Secondary.IsPressed || player.AimingGun || player.IsReloading();
        }

        private static bool OwnsADrone(World world, EntityPlayerLocal player)
        {
            foreach (var e in world.Entities.list)
            {
                if (e is EntityDrone d && (d.belongsPlayerId == player.entityId || d.Owner == player))
                {
                    return true;
                }
            }

            return false;
        }

        private static Owner_ Of(int playerId)
        {
            if (!Owners.TryGetValue(playerId, out var o))
            {
                Owners[playerId] = o = new Owner_();
            }

            return o;
        }

        /// <summary>Server side: threats, damage and whether the owner is walking, worked out once per tick however many drones they have.</summary>
        private static Owner_ Watch(EntityAlive owner)
        {
            var o = Of(owner.entityId);
            var now = Time.time;
            var gap = now - o.LastSeen;
            if (gap < 0.04f)
            {
                return o;
            }

            var moved = owner.position - o.Position;
            moved.y = 0f;
            o.Walking = gap < 0.5f && moved.magnitude / gap > 0.6f;
            if (o.LastSeen > 0f && owner.Health <= o.Health - 3)
            {
                o.HurtUntil = now + HurtHold;
            }

            o.Position = owner.position;
            o.Health = owner.Health;
            o.LastSeen = now;

            if (now >= o.NextThreatLook)
            {
                o.NextThreatLook = now + 0.5f;
                o.Targeted = false;
                Near.Clear();
                GameManager.Instance.World.GetEntitiesAround(EntityFlags.AIHearing, owner.position, ThreatRange, Near);
                foreach (var e in Near)
                {
                    if (e is EntityEnemy enemy && !enemy.IsDead() && enemy.GetAttackTarget() == owner)
                    {
                        o.Targeted = true;
                        break;
                    }
                }
            }

            return o;
        }

        private static bool Ours(EntityDrone drone)
        {
            var owner = drone.Owner as EntityPlayer;
            if (!Enabled || owner == null || owner.IsDead() || drone.isShutdown || drone.OrderState != EntityDrone.Orders.Follow || owner.AttachedToEntity != null || OnVehicle(drone))
            {
                return false;
            }

            var head = GameManager.Instance.World.GetBlock(World.worldToBlockPos(owner.getChestPosition()));
            return head.type != 240 && Fleet.JobOf(drone.entityId) == null; // water and jobs are left to the game and to the job
        }

        private static bool Close(EntityDrone drone)
        {
            var chest = drone.Owner.getChestPosition();
            return (drone.position - chest).sqrMagnitude <= TakeOverRange * TakeOverRange && !EntityDrone.IsPositionBlocked(chest, drone.position, BlockMask);
        }

        private static void Fly(EntityDrone drone)
        {
            var owner = drone.Owner;
            var watch = Watch(owner);
            if (!Drones.TryGetValue(drone.entityId, out var me))
            {
                Drones[drone.entityId] = me = new Drone_();
            }

            var now = Time.time;
            var mood = CompanionMath.Mood(now < watch.BusyUntil, watch.Targeted || now < watch.HurtUntil);
            if (mood != me.Mood)
            {
                if (GlobalSettings.DetailedLog)
                {
                    Tbm.Log.Out($"Companion drone {drone.entityId}: {me.Mood} -> {mood}");
                }

                me.Mood = mood;
                me.Moving = false;
            }

            var chest = owner.getChestPosition();
            var ahead = owner.GetLookVector();
            ahead.y = 0f;
            ahead = ahead.sqrMagnitude < 0.01f ? Vector3.forward : ahead.normalized;
            var right = new Vector3(ahead.z, 0f, -ahead.x);

            var rel = drone.position - chest;
            var here = new CompanionSpot(Vector3.Dot(rel, right), Vector3.Dot(rel, ahead), rel.y);
            var side = here.Side < 0f ? -1 : 1;

            var found = false;
            var station = here;
            foreach (var s in CompanionMath.Stations(mood, side))
            {
                if (!EntityDrone.IsPositionBlocked(chest, World_(chest, right, ahead, s), BlockMask))
                {
                    station = s;
                    found = true;
                    break;
                }
            }

            var look = owner.GetLookRay().direction;
            var looked = mood == CompanionMood.Calm && (Vector3.Angle(look, drone.position - owner.getHeadPosition()) < 25f || LookedAt(drone));
            me.Moving = found && CompanionMath.ShouldMove(mood, here, station, me.Moving, watch.Walking, looked,
                now < watch.BusyUntil - BusyHold + CompanionMath.InputGap); // a report arrived just now: the button is still down

            if (me.Moving)
            {
                var target = World_(chest, right, ahead, station);
                if (CompanionMath.CrossesOwner(here, station))
                {
                    target = Round(drone, chest, right, ahead, side, station.Up, target);
                }

                drone.MoveTo(Fleet.Apart(drone, target), 1f);
            }

            var face = chest - drone.position;
            face.y = 0f;
            if (face.sqrMagnitude > 0.04f)
            {
                drone.RotateTo(face.normalized);
            }
        }

        /// <summary>A waypoint beside the owner (its own side first, then the other, then over the head), or the straight way if the walls leave none.</summary>
        private static Vector3 Round(EntityDrone drone, Vector3 chest, Vector3 right, Vector3 ahead, int side, float up, Vector3 direct)
        {
            var ways = new[]
            {
                new CompanionSpot(side * 2.2f, 0f, up), new CompanionSpot(-side * 2.2f, 0f, up), new CompanionSpot(side * 0.8f, 0f, 1.4f)
            };
            foreach (var w in ways)
            {
                var p = World_(chest, right, ahead, w);
                if (!EntityDrone.IsPositionBlocked(chest, p, BlockMask) && !EntityDrone.IsPositionBlocked(drone.position, p, BlockMask))
                {
                    return p;
                }
            }

            return direct;
        }

        private static Vector3 World_(Vector3 chest, Vector3 right, Vector3 ahead, CompanionSpot s)
        {
            return chest + right * s.Side + ahead * s.Ahead + Vector3.up * s.Up;
        }

        [HarmonyPatch(typeof(EntityDrone), "idleState")]
        private static class IdlePatch
        {
            private static bool Prefix(EntityDrone __instance)
            {
                if (!Ours(__instance))
                {
                    return true;
                }

                if (Close(__instance))
                {
                    Fly(__instance);
                }
                else
                {
                    __instance.SetState(EntityDrone.State.Follow); // too far or out of sight: the game's own way back
                }

                return false;
            }
        }

        [HarmonyPatch(typeof(EntityDrone), "followState")]
        private static class FollowPatch
        {
            private static bool Prefix(EntityDrone __instance)
            {
                if (!Ours(__instance) || !Close(__instance))
                {
                    return true;
                }

                __instance.SetState(EntityDrone.State.Idle);
                Fly(__instance);
                return false;
            }
        }
    }
}

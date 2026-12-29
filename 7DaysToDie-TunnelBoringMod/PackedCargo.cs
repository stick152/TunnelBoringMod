using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// A vehicle, drone or shaft digger keeps its storage when it is picked up: the contents are written into the item (ItemValue metadata) and go back into the storage
    /// when it is placed again. The server's storage is the real one, so the item is made from what the server holds: a joined player is sent it just before their game
    /// makes the item (in the lock answer for a vehicle, ahead of the collect package for a drone or digger). Until the server removes the machine nothing is taken
    /// out of it, so a pick-up that fails loses nothing.
    /// </summary>
    internal static class PackedCargo
    {
        private const string Key = "tbmCargo";

        private static readonly Dictionary<int, string> sent = new Dictionary<int, string>(); // joined player: entity id -> what the server says it holds
        internal static Bag PretendEmpty; // the storage the game's "empty it first" check is to pass over, while that check runs

        internal static void Received(int entityId, string cargo)
        {
            if (string.IsNullOrEmpty(cargo))
            {
                sent.Remove(entityId);
            }
            else
            {
                sent[entityId] = cargo;
            }
        }

        /// <summary>The storage as text (slot by slot), or "" when it is empty.</summary>
        internal static string Pack(Bag bag)
        {
            if (bag == null)
            {
                return "";
            }

            var used = new List<int>();
            for (var i = 0; i < bag.SlotCount; i++)
            {
                if (!bag.ItemGrid[i].IsEmpty())
                {
                    used.Add(i);
                }
            }

            if (used.Count == 0)
            {
                return "";
            }

            using (var stream = new MemoryStream())
            using (var writer = MemoryPools.poolBinaryWriter.AllocSync(_bReset: false))
            {
                writer.SetBaseStream(stream);
                ((BinaryWriter)writer).Write((ushort)used.Count);
                foreach (var i in used)
                {
                    ((BinaryWriter)writer).Write((ushort)i);
                    bag.ItemGrid[i].Write(writer);
                }

                writer.Flush();
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        private static List<KeyValuePair<int, ItemStack>> Unpack(string text)
        {
            var list = new List<KeyValuePair<int, ItemStack>>();
            using (var stream = new MemoryStream(Convert.FromBase64String(text)))
            using (var reader = MemoryPools.poolBinaryReader.AllocSync(_bReset: false))
            {
                reader.SetBaseStream(stream);
                var n = reader.ReadUInt16();
                for (var i = 0; i < n; i++)
                {
                    var slot = (int)reader.ReadUInt16();
                    list.Add(new KeyValuePair<int, ItemStack>(slot, new ItemStack().Read(reader)));
                }
            }

            return list;
        }

        /// <summary>The item about to be given for this machine takes its storage along.</summary>
        private static void Stow(Entity machine, ItemValue item)
        {
            string cargo;
            if (!sent.TryGetValue(machine.entityId, out cargo))
            {
                cargo = SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer ? Pack(machine.bag) : "";
            }

            sent.Remove(machine.entityId);
            if (item != null && cargo.Length > 0)
            {
                item.SetMetadata(Key, cargo);
                Tbm.Log.Out($"Picked up {machine.entityId} with its storage inside ({cargo.Length} characters)");
            }
        }

        /// <summary>A machine placed from an item that holds storage gets it back.</summary>
        private static void Restore(Entity machine, ItemValue item)
        {
            string cargo;
            (machine as EntityShaftDigger)?.EnsureBag(); // the digger makes its storage only when first asked for
            if (item == null || machine.bag == null || !item.TryGetMetadata(Key, out cargo) || string.IsNullOrEmpty(cargo))
            {
                return;
            }

            try
            {
                var spill = new List<ItemStack>();
                var held = Unpack(cargo);
                foreach (var kv in held)
                {
                    if (kv.Key < machine.bag.SlotCount && machine.bag.ItemGrid[kv.Key].IsEmpty())
                    {
                        machine.bag.SetSlot(kv.Key, kv.Value);
                    }
                    else if (!machine.bag.AddItem(kv.Value))
                    {
                        spill.Add(kv.Value);
                    }
                }

                item.Metadata.Remove(Key);
                if (spill.Count > 0)
                {
                    GameManager.Instance.DropContentInLootContainerServer(-1, "DroppedVehicleContainer", machine.position + Vector3.up, spill.ToArray(), _skipIfEmpty: true, new Vector3(0f, 1f, 0f));
                }

                Tbm.Log.Out($"Placed {machine.entityId}: {held.Count} stacks back in its storage, {spill.Count} dropped beside it");
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Storage of a placed machine not read, it stays in the item's data: {e.Message}");
            }
        }

        /// <summary>Server: why this digger may not be picked up now, or null. A stopped job goes first, so that its pipe is in the storage that travels.</summary>
        internal static string RigRefusal(EntityShaftDigger rig)
        {
            if (BoringJobs.EntityJobActive(rig.entityId))
            {
                return "Stop the boring program before picking up the digger.";
            }

            BoringJobs.DiscardHaltedForRig(rig.entityId);
            return null;
        }

        private static void Tell(int playerId, string text)
        {
            var client = SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(playerId);
            client?.SendPackage(NetPackageManager.GetPackage<NetPackageTbmSay>().Setup(text, true));
        }

        // ---- the game's "empty it first" checks ----

        [HarmonyPatch(typeof(Bag), nameof(Bag.IsEmpty))]
        private static class EmptyPatch
        {
            private static void Postfix(Bag __instance, ref bool __result)
            {
                __result |= PretendEmpty != null && __instance == PretendEmpty;
            }
        }

        [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.OnLockRequestServer))]
        private static class VehicleLockPatch
        {
            private static bool Prefix(EntityVehicle __instance, int _lockingPlayerID, ushort _channel, ref bool __result)
            {
                if (_channel != 1)
                {
                    return true;
                }

                if (CarrierInfo.IsCarrier(__instance) && BoringJobs.CarrierBusy(__instance.entityId))
                {
                    Tell(_lockingPlayerID, "Stop the boring program before picking up the carrier.");
                    __result = false;
                    return false;
                }

                PretendEmpty = __instance.bag;
                return true;
            }

            private static void Finalizer()
            {
                PretendEmpty = null;
            }
        }

        [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.OnLockResponseServer))]
        private static class VehicleAnswerPatch
        {
            private static void Prefix(EntityVehicle __instance, PooledBinaryWriter _bwServerContext, ushort _channel)
            {
                if (_channel == 1)
                {
                    ((BinaryWriter)_bwServerContext).Write(Pack(__instance.bag));
                }
            }
        }

        [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.OnLockResponseLocal))]
        private static class VehicleAnsweredPatch
        {
            private static void Prefix(EntityVehicle __instance, bool _success, PooledBinaryReader _brServerContext, ushort _channel)
            {
                if (_channel == 1 && _success)
                {
                    Received(__instance.entityId, _brServerContext.ReadString());
                }
            }
        }

        [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.OnUnlockedServer))]
        private static class VehicleGonePatch
        {
            private static void Prefix(EntityVehicle __instance, ushort _channel)
            {
                if (_channel == 1 && CarrierInfo.IsCarrier(__instance))
                {
                    MachineSettings.MarkPickedUp(__instance.entityId); // the carrier placed next takes over its machine settings
                }
            }
        }

        [HarmonyPatch(typeof(EntityDrone), "pickup")]
        private static class DronePickupPatch
        {
            private static void Prefix(EntityDrone __instance)
            {
                PretendEmpty = __instance.bag;
            }

            private static void Finalizer()
            {
                PretendEmpty = null;
            }
        }

        [HarmonyPatch(typeof(NetPackageEntityCollect), nameof(NetPackageEntityCollect.ProcessPackage))]
        private static class CollectAskedPatch
        {
            private static bool Prefix(NetPackageEntityCollect __instance, World _world, int ___entityId, int ___playerId)
            {
                if (_world == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer || !__instance.ValidEntityIdForSender(___playerId))
                {
                    return true;
                }

                var machine = _world.GetEntity(___entityId);
                var rig = machine as EntityShaftDigger;
                var why = rig != null ? RigRefusal(rig) : null;
                if (why != null)
                {
                    Tell(___playerId, why);
                    return false;
                }

                if (rig != null || machine is EntityDrone)
                {
                    var client = SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(___playerId);
                    client?.SendPackage(NetPackageManager.GetPackage<NetPackageTbmCargo>().Setup(___entityId, Pack(machine.bag))); // ahead of the game's own answer
                }

                return true;
            }
        }

        // ---- into the item on pick-up, out of it on placing ----

        [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.OnCollectLocal))]
        private static class VehicleCollectPatch
        {
            private static void Prefix(EntityVehicle __instance)
            {
                Stow(__instance, __instance.GetVehicle().GetUpdatedItemValue());
            }
        }

        [HarmonyPatch(typeof(EntityDrone), nameof(EntityDrone.OnCollectLocal))]
        private static class DroneCollectPatch
        {
            private static void Prefix(EntityDrone __instance)
            {
                Stow(__instance, __instance.OriginalItemValue);
            }
        }

        [HarmonyPatch(typeof(EntityTurret), nameof(EntityTurret.OnCollectLocal))]
        private static class TurretCollectPatch
        {
            private static void Prefix(EntityTurret __instance)
            {
                Stow(__instance, __instance.OriginalItemValue);
            }
        }

        // The server's last step of a spawn, before the machine is first sent to anyone. Later than this and a joined player gets it empty, and their game
        // writes that empty storage back over the server's (a vehicle sends its storage when it arrives).
        [HarmonyPatch(typeof(NetEntityDistribution), nameof(NetEntityDistribution.Add), typeof(Entity))]
        private static class SpawnedPatch
        {
            private static void Prefix(Entity _e)
            {
                var item = _e is EntityVehicle vehicle ? vehicle.GetVehicle().GetUpdatedItemValue()
                    : _e is EntityDrone drone ? drone.OriginalItemValue
                    : _e is EntityTurret turret ? turret.OriginalItemValue : null;
                Restore(_e, item);
            }
        }
    }

    /// <summary>Server -> client: what the drone or digger being picked up holds.</summary>
    [Preserve]
    public class NetPackageTbmCargo : NetPackage
    {
        private int entityId;
        private string cargo = "";

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmCargo Setup(int _entityId, string _cargo)
        {
            entityId = _entityId;
            cargo = _cargo ?? "";
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            entityId = _reader.ReadInt32();
            cargo = _reader.ReadString();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write(entityId);
            w.Write(cargo);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null)
            {
                PackedCargo.Received(entityId, cargo);
            }
        }
    }
}

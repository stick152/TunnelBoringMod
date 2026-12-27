using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>Marks which vehicles are TBM carriers and gives them the "TBM Program" interaction that opens our window.</summary>
    public static class CarrierInfo
    {
        public const string EntityName = "vehicleTbmCarrier";
        public const string Command = "tbm";

        public static bool IsCarrier(EntityVehicle v)
        {
            if (v == null)
            {
                return false;
            }

            EntityClass ec;
            return EntityClass.list.TryGetValue(v.entityClass, out ec) && ec.entityClassName == EntityName;
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), "InitLocalActivationCommands")]
    public static class CarrierCommandsPatch
    {
        public static void Postfix(EntityVehicle __instance, Action<EntityActivationCommand> _addCallback)
        {
            if (CarrierInfo.IsCarrier(__instance))
            {
                _addCallback(new EntityActivationCommand(CarrierInfo.Command, "electric_switch"));
            }
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), "OnEntityActivated")]
    public static class CarrierActivatedPatch
    {
        public static bool Prefix(EntityVehicle __instance, EntityActivationCommand _command, EntityPlayerLocal _playerFocusing)
        {
            if (CarrierInfo.IsCarrier(__instance) && _command.commandId == "take")
            {
                return CarrierPickup.Prepare(__instance, _playerFocusing); // false = refused (the message is shown), true = vanilla takes the emptied carrier
            }

            if (_command.commandId != CarrierInfo.Command || !CarrierInfo.IsCarrier(__instance))
            {
                return true;
            }

            LaptopLink.OpenCarrierPanel(_playerFocusing, __instance.entityId);
            return false;
        }
    }

    /// <summary>
    /// Picking up a carrier that still holds supplies: the vanilla pick-up refuses a vehicle with anything in its storage. Before the game's own
    /// pick-up runs, the contents move into the player's backpack, but only if the backpack has room for all of them and for the carrier item,
    /// otherwise nothing moves and the pick-up is refused. A joined player first asks the server what the machine holds (NetPackageTbmPickup).
    /// </summary>
    public static class CarrierPickup
    {
        public static bool Prepare(EntityVehicle carrier, EntityPlayerLocal player)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return carrier.entityId == emptied || Ask(carrier);
            }

            var busy = SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer && BoringJobs.CarrierBusy(carrier.entityId);
            var ok = PrepareContents(carrier, carrier.GetVehicle().GetUpdatedItemValue, busy, "carrier", player);
            if (ok && SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                MachineSettings.MarkPickedUp(carrier.entityId); // the carrier placed next takes over its machine settings
            }

            return ok;
        }

        /// <summary>The same for a deployable shaft digger: its storage moves into the player's backpack first, or the pick-up is refused.</summary>
        public static bool PrepareRig(EntityShaftDigger rig, EntityPlayerLocal player)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return rig.entityId == emptied || Ask(rig);
            }

            var busy = BoringJobs.EntityJobActive(rig.entityId);
            if (!busy)
            {
                BoringJobs.DiscardHaltedForRig(rig.entityId); // a stopped job goes: its pipe comes up into the storage first, so it travels with the rest
            }

            return PrepareContents(rig, () => rig.OriginalItemValue, busy, "digger", player);
        }

        private static int emptied = -1; // the machine a joined player has just emptied, let through to the game's own pick-up

        private static bool Ask(Entity machine)
        {
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmPickup>().Setup(machine.entityId, false));
            return false; // the pick-up goes on when the server answers (ContentsArrived)
        }

        /// <summary>The server's side of a joined player's pick-up: lists the contents, or removes them once the player has taken them. Returns why not, or "".</summary>
        public static string ServerTake(Entity machine, bool taken, List<ItemStack> contents)
        {
            var vehicle = machine as EntityVehicle;
            var rig = machine as EntityShaftDigger;
            if (rig == null && (vehicle == null || !CarrierInfo.IsCarrier(vehicle)))
            {
                return "That cannot be picked up.";
            }

            if (rig != null ? BoringJobs.EntityJobActive(rig.entityId) : BoringJobs.CarrierBusy(vehicle.entityId))
            {
                return "Stop the boring program before picking up the " + (rig != null ? "digger." : "carrier.");
            }

            if (vehicle != null && (vehicle.hasDriver || LockManager.Instance.IsLockedServer(vehicle, 0)))
            {
                return "Someone is using the carrier.";
            }

            if (rig != null)
            {
                BoringJobs.DiscardHaltedForRig(rig.entityId); // as on the host: its pipe comes up into the storage first
            }

            for (var i = 0; machine.bag != null && i < machine.bag.SlotCount; i++)
            {
                if (!machine.bag.ItemGrid[i].IsEmpty())
                {
                    contents.Add(machine.bag.ItemGrid[i].Clone());
                    if (taken)
                    {
                        machine.bag.ItemGrid[i].Clear();
                    }
                }
            }

            if (taken && vehicle != null)
            {
                vehicle.SetBagModified();
                MachineSettings.MarkPickedUp(vehicle.entityId);
            }

            return "";
        }

        /// <summary>A joined player's game has the server's answer: move the contents into the backpack if it all fits, then let the game pick the machine up.</summary>
        public static void ContentsArrived(World world, int entityId, string refusal, IList<ItemStack> contents)
        {
            var player = world.GetPrimaryPlayer();
            var machine = world.GetEntity(entityId);
            if (player == null || machine == null)
            {
                return;
            }

            if (refusal.Length > 0)
            {
                Refuse(player, refusal);
                return;
            }

            var rig = machine as EntityShaftDigger;
            var carrier = machine as EntityVehicle;
            if (rig == null && carrier == null)
            {
                return;
            }

            var what = rig != null ? "digger" : "carrier";
            var item = rig != null ? rig.OriginalItemValue : carrier.GetVehicle().GetUpdatedItemValue();
            var stacks = new List<ItemStack> { new ItemStack(item, 1) };
            foreach (var s in contents)
            {
                if (!s.IsEmpty())
                {
                    stacks.Add(s);
                }
            }

            if (!CheckRoom(player, stacks, what))
            {
                return;
            }

            // the server empties its storage before it sees the pick-up request: the packages arrive in order
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmPickup>().Setup(entityId, true));
            var xui = LocalPlayerUI.GetUIForPlayer(player)?.xui;
            for (var i = 1; i < stacks.Count; i++) // 0 is the machine itself
            {
                Give(player, xui, stacks[i].Clone());
            }

            for (var i = 0; machine.bag != null && i < machine.bag.SlotCount; i++)
            {
                machine.bag.ItemGrid[i].Clear();
            }

            emptied = entityId; // the prefix lets this one through to the game's own "take"
            var take = new EntityActivationCommand("take", "hand");
            if (carrier != null)
            {
                carrier.OnEntityActivated(take, player);
            }
            else
            {
                rig.OnEntityActivated(take, player);
            }

            emptied = -1;
        }

        private static bool CheckRoom(EntityPlayerLocal player, List<ItemStack> stacks, string what)
        {
            if (Fits(player.bag, stacks, out var slotsNeeded))
            {
                return true;
            }

            var freeNow = 0;
            for (var i = 0; i < player.bag.SlotCount; i++) { if (player.bag.ItemGrid[i].IsEmpty()) { freeNow++; } }
            Tbm.Log.Out("Pick-up of the " + what + " refused: " + stacks.Count + " stacks to move, " + slotsNeeded + " slots needed, " + freeNow + " of " + player.bag.SlotCount + " backpack slots empty.");
            Refuse(player, "Not enough room in your backpack for the " + what + " and what it holds (about " + slotsNeeded + " free slots needed).");
            return false;
        }

        private static void Give(EntityPlayerLocal player, XUi xui, ItemStack moving)
        {
            if (xui == null || !xui.PlayerInventory.AddItemNoPartial(moving, false))
            {
                GameManager.Instance.ItemDropServer(moving, player.GetPosition(), Vector3.zero, player.entityId); // the room was checked: this is only a safety net
            }
        }

        private static bool PrepareContents(Entity carrier, System.Func<ItemValue> itemOf, bool busy, string what, EntityPlayerLocal player)
        {
            if (carrier.bag == null || carrier.bag.IsEmpty())
            {
                return true; // nothing to move: the game's own pick-up decides
            }

            if (busy)
            {
                Refuse(player, "Stop the boring program before picking up the " + what + ".");
                return false;
            }

            var stacks = new List<ItemStack> { new ItemStack(itemOf(), 1) };
            for (var i = 0; i < carrier.bag.SlotCount; i++)
            {
                var s = carrier.bag.ItemGrid[i];
                if (!s.IsEmpty())
                {
                    stacks.Add(s.Clone());
                }
            }

            if (!CheckRoom(player, stacks, what))
            {
                return false;
            }

            var xui = LocalPlayerUI.GetUIForPlayer(player)?.xui;
            for (var i = 0; i < carrier.bag.SlotCount; i++)
            {
                var s = carrier.bag.ItemGrid[i];
                if (s.IsEmpty())
                {
                    continue;
                }

                Give(player, xui, s.Clone());
                carrier.bag.ItemGrid[i].Clear();
            }

            (carrier as EntityVehicle)?.SetBagModified();
            return true;
        }

        private static void Refuse(EntityPlayerLocal player, string text)
        {
            GameManager.ShowTooltip(player, text, string.Empty, "ui_denied");
        }

        /// <summary>Whether the stacks fit into the backpack alone (the toolbelt is not counted: a deliberately cautious check).</summary>
        private static bool Fits(Bag bag, List<ItemStack> stacks, out int slotsNeeded)
        {
            var n = bag.SlotCount;
            var type = new int[n];
            var count = new int[n];
            var empty = new bool[n];
            for (var i = 0; i < n; i++)
            {
                var s = bag.ItemGrid[i];
                empty[i] = s.IsEmpty() || s.count <= 0;
                type[i] = empty[i] ? -1 : s.itemValue.type;
                count[i] = empty[i] ? 0 : s.count;
            }

            slotsNeeded = 0;
            var ok = true;
            foreach (var st in stacks)
            {
                var max = Math.Max(1, st.itemValue.ItemClass != null ? st.itemValue.ItemClass.MaxCount : 1);
                var left = st.count;
                for (var i = 0; i < n && left > 0; i++)
                {
                    if (!empty[i] && type[i] == st.itemValue.type && max > 1 && count[i] < max && !st.itemValue.HasQuality)
                    {
                        var put = Math.Min(left, max - count[i]);
                        count[i] += put;
                        left -= put;
                    }
                }

                for (var i = 0; i < n && left > 0; i++)
                {
                    if (empty[i])
                    {
                        var put = Math.Min(left, max);
                        empty[i] = false;
                        type[i] = st.itemValue.type;
                        count[i] = put;
                        left -= put;
                        slotsNeeded++;
                    }
                }

                if (left > 0)
                {
                    ok = false;
                    slotsNeeded += (left + max - 1) / max;
                }
            }

            return ok;
        }
    }
}

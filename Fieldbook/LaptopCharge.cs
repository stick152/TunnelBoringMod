using System.Collections.Generic;
using HarmonyLib;

namespace Fieldbook
{
    /// <summary>
    /// Charging the laptop's battery from a battery bank: with a laptop in hand, a bank offers "Charge laptop". The charge moves one for one out of the car batteries in the
    /// bank (what has not been used of each: <c>MaxUseTimes - UseTimes</c>) into the laptop's battery (its <c>UseTimes</c> goes down), both on the same numbers. The bank's
    /// slots are written back the way the bank's own window does (<c>ItemSlots</c> then <c>SetSendSlots</c>), so it also reaches the server. A mod item cannot sit in the
    /// bank's slots (they take only the <c>carBattery</c> class), which is why this is an action and not a slot.
    /// </summary>
    internal static class LaptopCharge
    {
        public const string Command = "fbcharge";

        /// <summary>The bank's tile entity for a block position (a child block of a multi-block resolves to its parent), or null when it is not a battery bank.</summary>
        private static TileEntityPowerSource Bank(WorldBase world, Vector3i pos, BlockValue value)
        {
            if (value.ischild)
            {
                pos = value.Block.multiBlockPos.GetParentPos(pos, value);
            }

            var te = world.GetTileEntity(pos) as TileEntityPowerSource;
            return te != null && te.PowerItemType == PowerItem.PowerItemTypes.BatteryBank ? te : null;
        }

        private static float Stored(TileEntityPowerSource bank)
        {
            var total = 0f;
            foreach (var s in bank.ItemSlots)
            {
                if (s != null && !s.IsEmpty())
                {
                    total += System.Math.Max(0f, s.itemValue.MaxUseTimes - s.itemValue.UseTimes);
                }
            }

            return total;
        }

        public static BlockActivationCommand[] Offer(BlockActivationCommand[] cmds, WorldBase world, Vector3i pos, BlockValue value)
        {
            var battery = LaptopPower.FindBattery(LaptopPower.HeldLaptop());
            var bank = battery != null ? Bank(world, pos, value) : null;
            if (bank == null)
            {
                return cmds;
            }

            var list = new List<BlockActivationCommand>(cmds);
            list.Add(new BlockActivationCommand(Command, "electric_switch", true)); // always enabled: the radial hides a disabled command, and a click now says why nothing happened
            return list.ToArray();
        }

        /// <summary>
        /// Moves charge out of the bank's car batteries into the laptop's battery, as much as it has used and the bank still holds. Returns how much moved. Writes the
        /// bank's slots back the way the bank's own window does (<c>ItemSlots</c>, then <c>SetSendSlots</c>).
        /// </summary>
        public static float Transfer(ItemValue battery, TileEntityPowerSource bank)
        {
            var slots = bank.ItemSlots;
            var remaining = new float[slots.Length];
            for (var i = 0; i < slots.Length; i++)
            {
                remaining[i] = slots[i] == null || slots[i].IsEmpty() ? 0f : slots[i].itemValue.MaxUseTimes - slots[i].itemValue.UseTimes;
            }

            var held = (float[])remaining.Clone();
            var moved = BatteryMath.Draw(battery.UseTimes, remaining);
            for (var i = 0; i < slots.Length; i++)
            {
                if (held[i] > remaining[i])
                {
                    slots[i].itemValue.UseTimes += held[i] - remaining[i];
                }
            }

            if (moved > 0f)
            {
                battery.UseTimes -= moved;
                bank.ItemSlots = slots;
                bank.SetSendSlots();
            }

            return moved;
        }

        public static void Do(WorldBase world, Vector3i pos, BlockValue value, EntityPlayerLocal player)
        {
            var battery = LaptopPower.FindBattery(LaptopPower.HeldLaptop());
            var bank = Bank(world, pos, value);
            if (battery == null || bank == null)
            {
                return;
            }

            if (battery.UseTimes <= 1f)
            {
                Audio.Manager.PlayInsidePlayerHead("ui_denied");
                GameManager.ShowTooltip(player, "The laptop battery is already full.");
                return;
            }

            var moved = Transfer(battery, bank);
            if (moved <= 0f)
            {
                Audio.Manager.PlayInsidePlayerHead("ui_denied");
                GameManager.ShowTooltip(player, "The battery bank has no charge to give.");
                return;
            }

            LaptopPower.Save();
            GameManager.ShowTooltip(player, "Laptop battery charged to " + UnityEngine.Mathf.RoundToInt(LaptopPower.Level() * 100f) + "%.");
        }
    }

    /// <summary>Adds "Charge laptop" to the commands a battery bank offers a player who is holding a laptop.</summary>
    [HarmonyPatch(typeof(BlockPowerSource), nameof(BlockPowerSource.GetBlockActivationCommands))]
    internal static class BankCommandsPatch
    {
        private static void Postfix(ref BlockActivationCommand[] __result, WorldBase _world, BlockValue _blockValue, Vector3i _blockPos)
        {
            __result = LaptopCharge.Offer(__result, _world, _blockPos, _blockValue);
        }
    }

    /// <summary>Handles the "Charge laptop" command; every other command is the bank's own.</summary>
    [HarmonyPatch(typeof(BlockPowerSource), nameof(BlockPowerSource.OnBlockActivated), new[] { typeof(string), typeof(WorldBase), typeof(Vector3i), typeof(BlockValue), typeof(EntityPlayerLocal) })]
    internal static class BankActivatedPatch
    {
        private static bool Prefix(string _commandName, WorldBase _world, Vector3i _blockPos, BlockValue _blockValue, EntityPlayerLocal _player, ref bool __result)
        {
            if (_commandName != LaptopCharge.Command)
            {
                return true;
            }

            LaptopCharge.Do(_world, _blockPos, _blockValue, _player);
            __result = true;
            return false;
        }
    }
}

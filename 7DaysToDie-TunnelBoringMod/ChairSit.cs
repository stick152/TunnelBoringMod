using HarmonyLib;

namespace TunnelBoringMod
{
    /// <summary>
    /// "Sit" in the menu a held activate key (or pad button) opens on a wooden chair. It comes after the game's own "take", so a tap does what
    /// it did before. Only for the host or in single player, as <see cref="ChairSpike"/> is.
    /// </summary>
    internal static class ChairSit
    {
        private const string Command = "tbmSit";

        [HarmonyPatch(typeof(Block), nameof(Block.GetBlockActivationCommands))]
        private static class Offer
        {
            private static void Postfix(BlockValue _blockValue, EntityAlive _entityFocusing, ref BlockActivationCommand[] __result)
            {
                if (!ChairSpike.IsChair(_blockValue) || !(_entityFocusing is EntityPlayerLocal)) return;
                if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer) return;

                var with = new BlockActivationCommand[__result.Length + 1]; // a copy: the block's own array is shared
                __result.CopyTo(with, 0);
                with[__result.Length] = new BlockActivationCommand(Command, "chair", _enabled: true);
                __result = with;
            }
        }

        [HarmonyPatch(typeof(Block), nameof(Block.OnBlockActivated), typeof(string), typeof(WorldBase), typeof(Vector3i), typeof(BlockValue), typeof(EntityPlayerLocal))]
        private static class Chosen
        {
            private static bool Prefix(string _commandName, Vector3i _blockPos, EntityPlayerLocal _player, ref bool __result)
            {
                if (_commandName != Command) return true;
                var said = ChairSpike.SitOn(_player, _blockPos);
                if (_player.AttachedToEntity == null) GameManager.ShowTooltip(_player, said);
                __result = true;
                return false;
            }
        }
    }
}

using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The survey station block (a stand-in model for now). Activating it starts a timed read of the ground round it (see SurveyStations); it registers itself as it is placed or loaded.
    /// XML: &lt;property name="Class" value="TunnelBoringMod.SurveyStation, TunnelBoringMod"/&gt;
    /// </summary>
    [Preserve]
    public class BlockSurveyStation : Block
    {
        private const string CmdRead = "tbmRead";
        private const string CmdTake = "tbmTake";

        private readonly BlockActivationCommand[] tbmCmds =
        {
            new BlockActivationCommand(CmdRead, "electric_switch", true),
            new BlockActivationCommand(CmdTake, "hand", true),
        };

        public override void OnBlockAdded(WorldBase _world, Chunk _chunk, Vector3i _blockPos, BlockValue _blockValue, PlatformUserIdentifierAbs _addedByPlayer)
        {
            base.OnBlockAdded(_world, _chunk, _blockPos, _blockValue, _addedByPlayer);
            if (!_blockValue.ischild && SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                SurveyStations.Register(_blockPos);
            }
        }

        public override void OnBlockLoaded(WorldBase _world, Vector3i _blockPos, BlockValue _blockValue)
        {
            base.OnBlockLoaded(_world, _blockPos, _blockValue);
            if (!_blockValue.ischild && SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                SurveyStations.Register(_blockPos);
            }
        }

        public override void OnBlockRemoved(WorldBase _world, Chunk _chunk, Vector3i _blockPos, BlockValue _blockValue)
        {
            base.OnBlockRemoved(_world, _chunk, _blockPos, _blockValue);
            if (!_blockValue.ischild && SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                SurveyStations.Unregister(_blockPos);
            }
        }

        public override bool HasBlockActivationCommands(WorldBase _world, BlockValue _blockValue, Vector3i _blockPos, EntityAlive _entityFocusing)
        {
            return true;
        }

        public override string GetActivationText(WorldBase _world, BlockValue _blockValue, Vector3i _blockPos, EntityAlive _entityFocusing)
        {
            var input = ((EntityPlayerLocal)_entityFocusing).playerInput;
            var binding = input.Activate.GetBindingXuiMarkupString() + input.PermanentActions.Activate.GetBindingXuiMarkupString();
            return string.Format(Localization.Get("tbmSurveyStationPrompt"), binding, _blockValue.Block.GetLocalizedBlockName());
        }

        public override BlockActivationCommand[] GetBlockActivationCommands(WorldBase _world, BlockValue _blockValue, Vector3i _blockPos, EntityAlive _entityFocusing)
        {
            return tbmCmds;
        }

        public override bool OnBlockActivated(string _commandName, WorldBase _world, Vector3i _blockPos, BlockValue _blockValue, EntityPlayerLocal _player)
        {
            switch (_commandName)
            {
                case CmdRead:
                    GameManager.ShowTooltip(_player, SurveyStations.Start(_blockPos, _player));
                    return true;
                case CmdTake:
                    // The game's own pick-up (CanPickup in blocks.xml): checks land claims, damage and bag space, then returns the item.
                    return OnBlockActivated(_world, _blockPos, _blockValue, _player);
                default:
                    return false;
            }
        }
    }
}

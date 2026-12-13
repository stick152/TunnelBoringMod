using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The survey station block (a stand-in model for now). A powered block like the game's own (wire it to a generator or battery bank with the wire tool): activating it starts a timed read of
    /// the ground round it (see SurveyStations), which is cancelled if the power fails. It registers itself as it is placed or loaded.
    /// XML: &lt;property name="Class" value="TunnelBoringMod.SurveyStation, TunnelBoringMod"/&gt; and &lt;property name="RequiredPower" value="15"/&gt;
    /// </summary>
    [Preserve]
    public class BlockSurveyStation : BlockPowered
    {
        private const string CmdRead = "tbmRead";
        private const string CmdTake = "tbmTake";

        private readonly BlockActivationCommand[] tbmCmds =
        {
            new BlockActivationCommand(CmdRead, "electric_switch", true),
            new BlockActivationCommand(CmdTake, "hand", false),
        };

        public override void OnBlockAdded(WorldBase _world, Chunk _chunk, Vector3i _blockPos, BlockValue _blockValue, PlatformUserIdentifierAbs _addedByPlayer)
        {
            base.OnBlockAdded(_world, _chunk, _blockPos, _blockValue, _addedByPlayer);
            if (_blockValue.ischild)
            {
                return;
            }

            // The tile entity carries the power node (what the wire tool connects); the same steps the game's own powered blocks take.
            if (!(_world.GetTileEntity(_blockPos) is TileEntityPowered))
            {
                var te = CreateTileEntity(_chunk);
                te.SetDisableModifiedCheck(true);
                te.localChunkPos = World.toBlock(_blockPos);
                te.InitializePowerData();
                _chunk.AddTileEntity(te);
                te.SetDisableModifiedCheck(false);
                if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                {
                    te.SetModified();
                }
            }

            if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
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

        public override string GetActivationText(WorldBase _world, BlockValue _blockValue, Vector3i _blockPos, EntityAlive _entityFocusing)
        {
            var input = ((EntityPlayerLocal)_entityFocusing).playerInput;
            var binding = input.Activate.GetBindingXuiMarkupString() + input.PermanentActions.Activate.GetBindingXuiMarkupString();
            return string.Format(Localization.Get("tbmSurveyStationPrompt"), binding, _blockValue.Block.GetLocalizedBlockName());
        }

        public override BlockActivationCommand[] GetBlockActivationCommands(WorldBase _world, BlockValue _blockValue, Vector3i _blockPos, EntityAlive _entityFocusing)
        {
            // Pick-up only on your own land claim or unclaimed ground, as for the game's powered blocks.
            tbmCmds[1].enabled = _world.IsMyLandProtectedBlock(_blockPos, _world.GetGameManager().GetPersistentLocalPlayer()) && TakeDelay > 0f;
            return tbmCmds;
        }

        public override bool OnBlockActivated(string _commandName, WorldBase _world, Vector3i _blockPos, BlockValue _blockValue, EntityPlayerLocal _player)
        {
            if (_blockValue.ischild)
            {
                var parentPos = _blockValue.Block.multiBlockPos.GetParentPos(_blockPos, _blockValue);
                return OnBlockActivated(_commandName, _world, parentPos, _world.GetBlock(parentPos), _player);
            }

            switch (_commandName)
            {
                case CmdRead:
                    GameManager.ShowTooltip(_player, SurveyStations.Start(_blockPos, _player));
                    return true;
                case CmdTake:
                    // The game's timed pick-up for powered blocks: checks damage, bag space and land claims, and removes its wires through OnBlockRemoved.
                    takeItemWithTimer(_blockPos, _blockValue, _player, TakeDelay);
                    return true;
                default:
                    return false;
            }
        }
    }
}

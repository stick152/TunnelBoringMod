using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// Console block. Interaction runs on the client that used it; the request is forwarded to the
    /// server (or handled directly when this process is the server / single-player).
    /// XML: &lt;property name="Class" value="TunnelBoringMod.TunnelBoringConsole, TunnelBoringMod"/&gt;
    /// </summary>
    [Preserve]
    public class BlockTunnelBoringConsole : Block
    {
        private const string CmdStart = "tbmStart";
        private const string CmdStop = "tbmStop";
        private const string CmdProgram = "tbmProgram";
        private const string CmdTake = "tbmTake";

        private readonly BlockActivationCommand[] tbmCmds =
        {
            new BlockActivationCommand(CmdStart, "electric_switch", true),
            new BlockActivationCommand(CmdStop, "electric_switch", true),
            new BlockActivationCommand(CmdProgram, "electric_switch", true),
            new BlockActivationCommand(CmdTake, "hand", true),
        };

        public override bool HasBlockActivationCommands(WorldBase _world, BlockValue _blockValue, Vector3i _blockPos, EntityAlive _entityFocusing)
        {
            return true;
        }

        public override string GetActivationText(WorldBase _world, BlockValue _blockValue, Vector3i _blockPos, EntityAlive _entityFocusing)
        {
            var input = ((EntityPlayerLocal)_entityFocusing).playerInput;
            var binding = input.Activate.GetBindingXuiMarkupString() + input.PermanentActions.Activate.GetBindingXuiMarkupString();
            return string.Format(Localization.Get("tbmConsolePrompt"), binding, _blockValue.Block.GetLocalizedBlockName());
        }

        public override BlockActivationCommand[] GetBlockActivationCommands(WorldBase _world, BlockValue _blockValue, Vector3i _blockPos, EntityAlive _entityFocusing)
        {
            return tbmCmds;
        }

        public override bool OnBlockActivated(string _commandName, WorldBase _world, Vector3i _blockPos, BlockValue _blockValue, EntityPlayerLocal _player)
        {
            switch (_commandName)
            {
                case CmdStart:
                    if (!BoringService.ProgramChosen)
                    {
                        GameManager.ShowTooltip(_player, "Set up a boring program first.");
                        XUiC_TbmWindow.Open(_player, _blockPos);
                        return true;
                    }

                    BoringService.RequestStart(_blockPos, _player);
                    return true;
                case CmdStop:
                    BoringService.RequestStop(_blockPos);
                    return true;
                case CmdProgram:
                    XUiC_TbmWindow.Open(_player, _blockPos);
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

using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The shaft digger block (a stand-in model for now; every one registers itself in ShaftDiggers). Interaction runs on the client that used it; the request is forwarded to the
    /// server (or handled directly when this process is the server / single-player).
    /// XML: &lt;property name="Class" value="TunnelBoringMod.ShaftDigger, TunnelBoringMod"/&gt;
    /// </summary>
    [Preserve]
    public class BlockShaftDigger : Block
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

        // The registry of shaft diggers (the laptop lists them): placed or loaded adds, removed removes, unloading a chunk does nothing. Server only.
        public override void OnBlockAdded(WorldBase _world, Chunk _chunk, Vector3i _blockPos, BlockValue _blockValue, PlatformUserIdentifierAbs _addedByPlayer)
        {
            base.OnBlockAdded(_world, _chunk, _blockPos, _blockValue, _addedByPlayer);
            if (!_blockValue.ischild && SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                ShaftDiggers.Register(_blockPos, _addedByPlayer != null ? _addedByPlayer.CombinedString : "");
            }
        }

        public override void OnBlockLoaded(WorldBase _world, Vector3i _blockPos, BlockValue _blockValue)
        {
            base.OnBlockLoaded(_world, _blockPos, _blockValue);
            if (!_blockValue.ischild && SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                ShaftDiggers.Register(_blockPos);
            }
        }

        public override void OnBlockRemoved(WorldBase _world, Chunk _chunk, Vector3i _blockPos, BlockValue _blockValue)
        {
            base.OnBlockRemoved(_world, _chunk, _blockPos, _blockValue);
            if (!_blockValue.ischild && SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                // Diagnostic: a digger that disappears in the first steps of its job (an up shaft aborted with "the console was removed"): who removed it?
                var running = BoringJobs.JobAtConsole(_blockPos);
                if (running != null && running.Steps <= 3)
                {
                    var frames = new System.Diagnostics.StackTrace(1, false).ToString().Split('\n');
                    Log.Out($"[{TunnelBoringModApi.ModId}] Digger block at {_blockPos} removed during step {running.Steps} of job {running.Id}; from: {string.Join(" < ", frames, 0, System.Math.Min(10, frames.Length)).Replace("\r", "").Replace("   at ", "")}");
                }

                ShaftDiggers.Unregister(_blockPos);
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
            return string.Format(Localization.Get("tbmShaftDiggerPrompt"), binding, _blockValue.Block.GetLocalizedBlockName());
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
                    var digger = ShaftDiggers.At(_blockPos);
                    if (digger != null && !digger.Spawned)
                    {
                        // the digger runs the program set up in the SHAFTS app, so the console and the app never disagree
                        var lining = System.Math.Max(0, System.Math.Min(MachineSettings.ForDigger(digger.Id)[3], 2));
                        BoringService.RequestStart(_blockPos, _player, ShaftDiggers.ProgramFor(digger), 0, 0, 0, lining);
                        GameManager.ShowTooltip(_player, "Digger " + digger.Id + ": " + ShaftDiggers.ProgramFor(digger));
                        return true;
                    }

                    if (!BoringService.ProgramChosen)
                    {
                        GameManager.ShowTooltip(_player, "Set up a boring program first.");
                        return true;
                    }

                    BoringService.RequestStart(_blockPos, _player);
                    return true;
                case CmdStop:
                    BoringService.RequestStop(_blockPos);
                    return true;
                case CmdProgram:
                    var known = ShaftDiggers.At(_blockPos);
                    if (known != null && !known.Spawned)
                    {
                        XUiC_TbmLaptop.OpenDiggerPanel(_player, known.Id); // the digger's own panel (or the laptop when one is held)
                        return true;
                    }

                    GameManager.ShowTooltip(_player, "This digger is not known here yet."); // every console on the host is registered as a digger; a client has no registry yet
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

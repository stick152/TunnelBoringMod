using System.Collections.Generic;

namespace Fieldbook
{
    /// <summary>The <c>fb</c> console command: the held laptop's placement while it is being tuned.</summary>
    public class ConsoleCmdFb : ConsoleCmdAbstract
    {
        public override string[] getCommands()
        {
            return new[] { "fb", "fieldbook" }; // vanilla has an "fb" (falling blocks) that wins the name, so "fieldbook" is the one that always works
        }

        public override string getDescription()
        {
            return "Fieldbook laptop tools.";
        }

        public override string getHelp()
        {
            return "fieldbook open               open the laptop without holding it\n" +
                   "fieldbook battery [percent]  show or set the held laptop's battery\n" +
                   "fieldbook signal             link strength to every carrier, digger and drone\n" +
                   "fieldbook laptop ...         held model placement: pos|rot|hand <x> <y> <z>, scale <n>, hand off, reset, dump\n" +
                   "All TunnelBoringMod commands: tbm help";
        }

        public override void Execute(List<string> _params, CommandSenderInfo _senderInfo)
        {
            if (_params.Count > 1 && _params[0].ToLowerInvariant() == "laptop" && _params[1].ToLowerInvariant() == "dump")
            {
                var text = LaptopLayout.Dump();
                Fb.Log.Out(text); // the in-game console cannot be copied from: the line is in the log too
                SdtdConsole.Instance.Output(text);
                return;
            }

            if (_params.Count > 0 && _params[0].ToLowerInvariant() == "open")
            {
                // opens the laptop window without the held item (for testing and for driving the game from outside)
                var me = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() as EntityPlayerLocal : null;
                SdtdConsole.Instance.Output(me != null && FieldbookCore.Laptop.OpenWindow(me.PlayerUI) ? "Laptop opened." : "Could not open the laptop.");
                return;
            }

            if (_params.Count > 0 && _params[0].ToLowerInvariant() == "battery")
            {
                SdtdConsole.Instance.Output(LaptopPower.Console(_params.ToArray()));
                return;
            }

            if (_params.Count > 0 && _params[0].ToLowerInvariant() == "signal")
            {
                var text = LaptopSignal.Console();
                Fb.Log.Out(text);
                SdtdConsole.Instance.Output(text);
                return;
            }

            if (_params.Count > 0 && _params[0].ToLowerInvariant() == "laptop")
            {
                SdtdConsole.Instance.Output(HeldLaptop.Set(_params));
                return;
            }

            SdtdConsole.Instance.Output(getHelp());
        }
    }
}

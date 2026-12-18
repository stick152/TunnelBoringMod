using FieldbookCore;

namespace FieldbookSample
{
    /// <summary>A tiny app: a line of text and a button that counts presses.</summary>
    internal sealed class SampleApp : LaptopAppUi
    {
        public static readonly LaptopApp Desc = new LaptopApp("sample", "NOTES", "SAMPLE NOTES", 720f, 544f, false) { CanMaximize = false, Icon = "ui_game_symbol_book", WindowName = "windowSampleNotes", GroupName = "sampleNotes" };

        private int presses;

        public override LaptopApp App => Desc;

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            host.Press("btnSamplePing", () =>
            {
                presses++;
                host.RefreshBindings();
            });
        }

        public override string Text()
        {
            return "This app comes from the FieldbookSample mod, not from Fieldbook or TunnelBoringMod.\n\nPressed " + presses + " time(s).";
        }
    }
}

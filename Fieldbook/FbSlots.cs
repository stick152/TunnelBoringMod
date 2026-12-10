namespace Fieldbook
{
    /// <summary>How many apps the shell's XML has places for: desktop icons, start menu rows and taskbar buttons (apps beyond this are registered but not reachable from the shell).</summary>
    internal static class FbSlots
    {
        public const int Max = 12;

        /// <summary>Taskbar buttons from this slot on would sit under the status tray (its three device slots start at x 468 of the 774 wide bar; the buttons are 34 wide from x 44, so all twelve fit).</summary>
        public const int TrayStart = 12;
    }
}

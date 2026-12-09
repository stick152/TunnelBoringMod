namespace Fieldbook
{
    /// <summary>
    /// The game's own HUD pieces the laptop hides while its window is open. The toolbelt goes (the slots are of no use with a laptop in hand, and the laptop window is
    /// modal, so the game's input code returns before it reads the slot keys or the wheel anyway). The compass and the day/time line close through
    /// <c>close_compass_on_open</c> on the laptop's window group.
    /// </summary>
    internal static class LaptopHud
    {
        private const string VanillaBelt = "windowToolbelt";

        /// <summary>Hides (or shows again) the game's toolbelt window. Called every frame the laptop is open, since the game may show it again.</summary>
        public static void HideBelt(XUi xui, bool hide)
        {
            var w = xui != null ? xui.GetWindow(VanillaBelt) : null;
            if (w != null && w.IsVisible == hide)
            {
                w.IsVisible = !hide;
            }
        }
    }
}

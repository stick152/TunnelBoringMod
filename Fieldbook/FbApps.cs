using FieldbookCore;

namespace Fieldbook
{
    /// <summary>The two apps the laptop shell itself provides: the desktop's own settings, and the list of everything the other apps have.</summary>
    internal static class FbApps
    {
        public static readonly LaptopApp Settings = new LaptopApp("settings", "SETTINGS", "SYSTEM SETTINGS", 720f, 740f, false) { Icon = "ui_game_symbol_tool", WindowName = "windowFbSettings", GroupName = "fbSettings" };
        public static readonly LaptopApp Everything = new LaptopApp("everything", "EVERYTHING", "EVERYTHING DEPLOYED", 720f, 544f, false) { Icon = "ui_game_symbol_bundle", WindowName = "windowFbEverything", GroupName = "fbEverything" };

        public static void Register()
        {
            Settings.CanMaximize = false;
            Settings.Accent = new byte[] { 170, 170, 160 };
            Settings.AccentSlot = 6;
            Everything.Accent = new byte[] { 120, 140, 150 };
            Everything.AccentSlot = 7;
            Everything.CanMaximize = false;
            Laptop.Register(Settings, Everything);
        }
    }
}

using System;

namespace FieldbookCore
{
    /// <summary>
    /// One app on the laptop: its id, the caption under its desktop icon, its window title and native size, and what is special about it. A mod registers its
    /// apps with <see cref="Laptop.Register"/> from its InitMod; the laptop shell shows them. The saved layout is keyed by <see cref="Id"/>, so apps can be
    /// added, moved to another mod or reordered without renumbering anything. Apps with no window of their own (a launcher such as the game map) have
    /// <see cref="HasWindow"/> false; they sort after the windowed ones.
    /// </summary>
    public sealed class LaptopApp
    {
        public LaptopApp(string id, string caption, string title, float nativeW, float nativeH, bool bigScale, bool hasWindow = true)
        {
            Id = id;
            Caption = caption;
            Title = title;
            NativeW = nativeW;
            NativeH = nativeH;
            BigScale = bigScale;
            HasWindow = hasWindow;
        }

        public string Id { get; }

        /// <summary>The text under the desktop icon and in the start menu.</summary>
        public string Caption { get; }

        /// <summary>The window's title bar text.</summary>
        public string Title { get; }

        /// <summary>The window as laid out in its XML.</summary>
        public float NativeW { get; }

        public float NativeH { get; }

        /// <summary>Opens at the larger window scale (the apps that show a map or a panel).</summary>
        public bool BigScale { get; }

        public bool HasWindow { get; }

        /// <summary>
        /// A window scale to use right now instead of the usual one, or 0 (or no function) for the usual: an app with nothing to show (no carrier, no digger) asks for a small window.
        /// Read every frame while the window is open, so it must be cheap.
        /// </summary>
        public Func<float> ScaleHint { get; set; }

        /// <summary>The name of the app's own top-level window (in the XUi windows file), or null when the app is drawn inside the laptop window. An app window holds its own frame and body.</summary>
        /// <summary>The sprite on the desktop icon, the start menu and the taskbar button (a game UI atlas sprite name).</summary>
        public string Icon { get; set; } = "ui_game_symbol_computer";

        /// <summary>The name of the item modifier (software disk) a laptop needs installed to offer this app; null means every laptop has it.</summary>
        public string Software { get; set; }

        /// <summary>False: the maximize button is drawn dimmed and does nothing (a fixed-size window).</summary>
        public bool CanMaximize { get; set; } = true;

        /// <summary>
        /// True: maximizing keeps the window's scale (same magnification) and gives it a larger native size, and the app lays itself out at that size
        /// (<see cref="Relayout"/>). False: maximizing just scales the window up to the screen.
        /// </summary>
        public bool RealMax { get; set; }

        /// <summary>Called with the window's native width and height whenever they change (opened, maximized, restored): the app moves and sizes its own controls.</summary>
        public Action<float, float> Relayout { get; set; }

        /// <summary>The app's accent colour (r, g, b), shown as a stripe on the title bar and under its taskbar button; null for none.</summary>
        public byte[] Accent { get; set; }

        /// <summary>Which of the palette's eight app colours this app takes when the colour blind setting is on (see <see cref="Palette.App"/>); -1 keeps <see cref="Accent"/>.</summary>
        public int AccentSlot { get; set; } = -1;

        /// <summary>The accent in use right now: the colour blind palette's when it is on, else <see cref="Accent"/>; null for none.</summary>
        public byte[] AccentNow()
        {
            var p = Palette.App(AccentSlot);
            return p != null ? new[] { (byte)p[0], (byte)p[1], (byte)p[2] } : Accent;
        }

        public string WindowName { get; set; }

        /// <summary>The window group that opens <see cref="WindowName"/>; the laptop opens it with the laptop and closes it with it.</summary>
        public string GroupName { get; set; }

        /// <summary>Slot in the laptop's arrays, set once when the registry is closed.</summary>
        public int Index { get; internal set; }

        /// <summary>Runs when the app's window is closed.</summary>
        public Action OnClose { get; set; }

        /// <summary>Runs when something asks the laptop to open this app with a payload (<see cref="Laptop.Open"/>); the app decides what the payload means (a carrier id, a place on the map).</summary>
        public Action<object> OnOpen { get; set; }
    }
}

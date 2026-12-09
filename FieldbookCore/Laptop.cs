using System;
using System.Collections.Generic;

namespace FieldbookCore
{
    /// <summary>What the laptop shell offers the rest of the game: bringing an app to the front, and whether the player holds a laptop.</summary>
    public interface ILaptopShell
    {
        /// <summary>Bring the app's window to the front; when a player is given and the laptop is not open, open it for them.</summary>
        void Show(LaptopApp app, EntityPlayerLocal player);

        /// <summary>True when the player is holding a laptop (any player, so a server can check a remote player's command).</summary>
        bool Holds(EntityPlayer player);

        /// <summary>The window group of the laptop, for opening, closing and asking whether it is open.</summary>
        string Group { get; }

        /// <summary>The shell as the host of its apps (what the apps in their own windows reach it through), null until it is built.</summary>
        ILaptopHost Host { get; }

        /// <summary>The shell redraws its own bindings (desktop, taskbar) and the apps' windows.</summary>
        void RefreshAll();

        /// <summary>An app's window is being dragged by its title bar; the shell moves it with the mouse until <see cref="EndDrag"/>.</summary>
        void BeginDrag(int app);

        void EndDrag();
    }

    /// <summary>
    /// The laptop's registry and front door. Mods register their apps from InitMod (every InitMod runs before any window is built, verified in the spike);
    /// the shell reads <see cref="All"/> when its window is built, which closes the registry. Anything else asks the laptop to open an app by id with
    /// <see cref="Open"/>, and gets false when no laptop shell is installed, so a mod can fall back to something of its own.
    /// </summary>
    public static class Laptop
    {
        private static readonly Logger Log = Logger.For("FieldbookCore");
        private static readonly List<LaptopApp> pending = new List<LaptopApp>();
        private static List<LaptopApp> all;

        private static readonly List<LaptopAppUi> uis = new List<LaptopAppUi>();

        /// <summary>The window side of every app that has its own window and has been built, in the order the windows were built. An app window adds its own when it starts.</summary>
        public static IReadOnlyList<LaptopAppUi> Uis => uis;

        /// <summary>Drops the apps of a destroyed XUi. An app window calls it before it starts, since the shell's Everything list walks every app while it initialises.</summary>
        internal static void DropStale()
        {
            uis.RemoveAll(u => u.Stale);
        }

        /// <summary>Called by an app window once its controls are wired.</summary>
        public static void RegisterUi(LaptopAppUi ui)
        {
            // a relog builds the windows again: the old window of the same app belongs to a destroyed XUi and has to go
            uis.RemoveAll(u => u != ui && u.App == ui.App);
            if (!uis.Contains(ui))
            {
                uis.Add(ui);
            }
        }

        /// <summary>The installed laptop shell, set by the shell mod; null when there is none.</summary>
        public static ILaptopShell Shell { get; set; }

        /// <summary>Adds apps to the laptop. Ignored (with a warning) when the id is taken or the registry has been closed.</summary>
        public static void Register(params LaptopApp[] apps)
        {
            foreach (var app in apps)
            {
                if (all != null)
                {
                    Log.Warning("Laptop app '" + app.Id + "' registered after the laptop was built; ignored.");
                }
                else if (pending.Exists(a => a.Id == app.Id))
                {
                    Log.Warning("Laptop app '" + app.Id + "' is already registered; ignored.");
                }
                else
                {
                    pending.Add(app);
                }
            }
        }

        /// <summary>Every app, windowed ones first (their index is the window's slot), then the window-less ones, each group in registration order. Reading this closes the registry.</summary>
        public static IReadOnlyList<LaptopApp> All
        {
            get
            {
                if (all == null)
                {
                    all = new List<LaptopApp>();
                    all.AddRange(pending.FindAll(a => a.HasWindow));
                    all.AddRange(pending.FindAll(a => !a.HasWindow));
                    for (var i = 0; i < all.Count; i++)
                    {
                        all[i].Index = i;
                    }
                }

                return all;
            }
        }

        public static int Count => All.Count;

        /// <summary>How many apps have a window.</summary>
        public static int WindowCount => pending.FindAll(a => a.HasWindow).Count;

        /// <summary>The app with this id, or null.</summary>
        public static LaptopApp ById(string id)
        {
            foreach (var a in All)
            {
                if (a.Id == id)
                {
                    return a;
                }
            }

            return null;
        }

        /// <summary>Opens the app with a payload for it (see <see cref="LaptopApp.OnOpen"/>) and brings it to the front. False when there is no laptop shell or no such app.</summary>
        public static bool Open(string appId, object payload, EntityPlayerLocal player = null)
        {
            var app = ById(appId);
            if (Shell == null || app == null)
            {
                return false;
            }

            app.OnOpen?.Invoke(payload);
            Shell.Show(app, player);
            return true;
        }

        /// <summary>True when a laptop shell is installed and the player is holding a laptop.</summary>
        public static bool Holds(EntityPlayer player)
        {
            return Shell != null && Shell.Holds(player);
        }

        /// <summary>The laptop's window is open for this player.</summary>
        public static bool IsOpen(LocalPlayerUI ui)
        {
            return Shell != null && ui != null && ui.windowManager.IsWindowOpen(Shell.Group);
        }

        /// <summary>Opens the laptop's window (modal, as the item does). False when no shell is installed.</summary>
        public static bool OpenWindow(LocalPlayerUI ui)
        {
            if (Shell == null || ui == null)
            {
                return false;
            }

            ui.windowManager.Open(Shell.Group, true);
            return true;
        }

        public static void CloseWindow(LocalPlayerUI ui)
        {
            if (Shell != null && ui != null && ui.windowManager.IsWindowOpen(Shell.Group))
            {
                ui.windowManager.Close(Shell.Group);
            }
        }

        /// <summary>An app sets this while the pointer is over something that zooms itself with the mouse wheel (the terminal map), so the shell leaves the wheel to it.</summary>
        public static bool ZoomBlocked { get; set; }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FieldbookCore
{
    /// <summary>
    /// The host an app gets when it lives in its own window (slice 4b): widgets are looked up in the app's own window, and what only the shell can do
    /// (the tooltip, the press-twice confirmation, the list of every app, closing the laptop) is passed on to it. 
    /// </summary>
    public sealed class AppWindowHost : ILaptopHost
    {
        /// <summary>Every app window that has started, so the shell can redraw their bindings with its own.</summary>
        public static readonly List<XUiController> Windows = new List<XUiController>();

        private readonly XUiController window;
        private readonly List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>> boxes = new List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>>();
        private bool loading;

        public AppWindowHost(XUiController window)
        {
            this.window = window;
            Windows.RemoveAll(w => w == null || w.xui == null || !w.xui);
            Windows.Add(window);
        }

        private static ILaptopHost Shell => Laptop.Shell != null ? Laptop.Shell.Host : null;

        public static void RefreshAll()
        {
            foreach (var w in Windows)
            {
                w.RefreshBindings();
            }
        }

        public XUiController Controller => window;

        internal bool Alive => window != null && window.xui != null && window.xui;

        public XUi Xui => window.xui;

        public EntityPlayerLocal Player => window.xui.playerUI.entityPlayer as EntityPlayerLocal;

        public IEnumerable<LaptopAppUi> Apps
        {
            get
            {
                var shell = Shell;
                return shell != null ? shell.Apps : new LaptopAppUi[0];
            }
        }

        public void Press(string name, Action action)
        {
            ((XUiC_SimpleButton)window.GetChildById(name)).OnPressed += (_, _2) =>
            {
                action();
                Captions();
                RefreshBindings();
            };
        }

        public void Say(string text)
        {
            if (!string.IsNullOrEmpty(text) && Player != null)
            {
                GameManager.ShowTooltip(Player, text);
            }
        }

        public bool Confirmed(string key, string what)
        {
            var shell = Shell;
            return shell != null && shell.Confirmed(key, what);
        }

        public void Captions()
        {
            var shell = Shell;
            if (shell != null)
            {
                shell.Captions();
            }
        }

        public void RefreshBindings()
        {
            var shell = Shell;
            if (shell != null)
            {
                shell.RefreshBindings();
            }

            RefreshAll();
        }

        public void CloseLaptop()
        {
            var shell = Shell;
            if (shell != null)
            {
                shell.CloseLaptop();
            }
        }

        public void Setting(string name, Func<long, string> text, Func<int> get, Action<int> set)
        {
            var box = (XUiC_ComboBoxInt)window.GetChildById(name);
            box.CustomValueFormatter = v => text(v);
            box.Value = get();
            box.OnValueChanged += (_, o, n) =>
            {
                if (!loading)
                {
                    set((int)box.Value);
                }
            };
            boxes.Add(new KeyValuePair<XUiC_ComboBoxInt, Func<int>>(box, get));
        }

        /// <summary>The window has been opened: every settings box shows the current value again.</summary>
        public void ReloadSettings()
        {
            loading = true;
            foreach (var kv in boxes)
            {
                kv.Key.Value = kv.Value();
            }

            loading = false;
        }
    }

    /// <summary>
    /// The frame of an app window (the <c>tbmLaptopChrome</c> template): the minimise, maximise and close buttons, the drag area, and the bindings for its
    /// title and visibility. The state it shows is the laptop's own (<see cref="LaptopWindows"/>); the shell places and layers the window.
    /// </summary>
    public sealed class LaptopChrome
    {
        private XUiController window;
        private readonly LaptopApp app;
        private int sig = -1;

        /// <summary>Made with the window controller itself, because the game asks for bindings while it parses the XML, before the controller's Init.</summary>
        public LaptopChrome(LaptopApp app)
        {
            this.app = app;
        }

        /// <summary>The window has been built: wire the frame's buttons and drag area.</summary>
        public void Attach(XUiController window)
        {
            this.window = window;
            Wire("btnAppMin", () => LaptopWindows.Min[app.Index] = true);
            Wire("btnAppMax", () =>
            {
                LaptopWindows.Max[app.Index] = !LaptopWindows.Max[app.Index];
                LaptopWindows.Front(app.Index);
            });
            Wire("btnAppClose", () => LaptopWindows.Close(app.Index));
            Wire("btnAppSet", () => LaptopWindows.Settings[app.Index] = !LaptopWindows.Settings[app.Index]);
            var cog = window.GetChildById("icoSet");
            var cogView = cog != null ? cog.ViewComponent as XUiV_Texture : null;
            if (cogView != null)
            {
                cogView.Texture = PanelIcons.Cog();
            }

            var hit = window.GetChildById("hitWin");
            Log.Out("[TunnelBoringMod] App window " + app.Id + ": frame buttons " + (window.GetChildById("btnAppMin") != null) + "/" + (window.GetChildById("btnAppMax") != null) + "/" + (window.GetChildById("btnAppClose") != null) + ", drag area " + (hit != null));
            if (hit != null)
            {
                hit.OnPress += (_, b) => LaptopWindows.Front(app.Index);
                hit.OnDrag += (_, type, delta) =>
                {
                    var shell = Laptop.Shell;
                    if (shell == null)
                    {
                        return;
                    }

                    if (type == EDragType.DragStart && Input.GetMouseButton(0) && !LaptopWindows.Max[app.Index])
                    {
                        shell.BeginDrag(app.Index);
                    }
                    else if (type == EDragType.DragEnd)
                    {
                        shell.EndDrag();
                    }
                };
            }

            FrontOnPress(window);
        }

        private void Wire(string name, Action action)
        {
            var b = window.GetChildById(name) as XUiC_SimpleButton;
            if (b != null)
            {
                b.OnPressed += (_, _2) =>
                {
                    action();
                    window.RefreshBindings();
                    if (Laptop.Shell != null)
                    {
                        Laptop.Shell.RefreshAll();
                    }
                };
            }
        }

        /// <summary>A press anywhere in the window brings it to the front.</summary>
        private void FrontOnPress(XUiController c)
        {
            c.OnPress += (_, b) => LaptopWindows.Front(app.Index);
            foreach (var child in c.Children)
            {
                FrontOnPress(child);
            }
        }

        /// <summary>The app is open and not put away.</summary>
        public bool Showing => !LaptopDesktop.Off && LaptopWindows.Open[app.Index] && !LaptopWindows.Min[app.Index];

        public bool Binding(string name, ref string value)
        {
            switch (name)
            {
                case "tbmwin":
                    value = Showing ? "true" : "false";
                    return true;
                case "tbmpage":
                    value = LaptopWindows.Open[app.Index] && !LaptopWindows.Settings[app.Index] ? "true" : "false";
                    return true;
                case "tbmset":
                    value = LaptopWindows.Open[app.Index] && LaptopWindows.Settings[app.Index] ? "true" : "false";
                    return true;
                case "tbmtitle":
                    value = LaptopWindows.Titles[app.Index] + (LaptopWindows.Settings[app.Index] ? " SETTINGS" : "");
                    return true;
            }

            return false;
        }

        /// <summary>Every frame: when the laptop's state for this app changed (opened, put away, closed, settings page), the window redraws.</summary>
        public void Update()
        {
            if (window == null)
            {
                return;
            }

            var i = app.Index;
            var now = (LaptopWindows.Open[i] ? 1 : 0) | (LaptopWindows.Min[i] ? 2 : 0) | (LaptopWindows.Settings[i] ? 4 : 0);
            if (now != sig)
            {
                sig = now;
                window.RefreshBindings();
            }
        }
    }
}

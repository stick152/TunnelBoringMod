using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Scripting;
using FieldbookCore;

namespace Fieldbook
{
    /// <summary>
    /// The handheld laptop's window: the home of everything the player has planned or deployed, in tabs (Plans, Carriers, Drones, Surveys, Settings).
    /// Opened by the laptop item; its OPEN MAP button opens the game's map in TBM mode, as the item did before. First slice: lists as text, the drone
    /// and survey actions as buttons, and the settings that were only in the console. XML: Config/XUi_InGame (window group "fbLaptop").
    /// Layout and the plan for the rest: Design.md, "UI arrangement".
    /// </summary>
    [Preserve]
    public class XUiC_FbLaptop : XUiController, ILaptopHost
    {
        public const string Group = "fbLaptop";
        private LaptopDesktopUi desk;           // the desktop: icons, start menu, context menus
        /// <summary>The laptop window as the host of its apps, null until it is built.</summary>
        internal static ILaptopHost CurrentHost { get { return current; } }

        private static XUiC_FbLaptop current;  // the laptop window, for the carrier panel's MAP button

        // The laptop as the host of its apps (see LaptopAppUi).
        XUiController ILaptopHost.Controller => this;

        XUi ILaptopHost.Xui => xui;

        EntityPlayerLocal ILaptopHost.Player => Player;

        void ILaptopHost.CloseLaptop()
        {
            xui.playerUI.windowManager.Close(WindowGroup);
        }

        void ILaptopHost.Press(string name, Action action)
        {
            Press(name, action);
        }

        void ILaptopHost.Say(string text)
        {
            Say(text);
        }

        bool ILaptopHost.Confirmed(string key, string what)
        {
            return Confirmed(key, what);
        }

        void ILaptopHost.Captions()
        {
            Captions();
        }

        void ILaptopHost.RefreshBindings()
        {
            RefreshBindings();
        }

        void ILaptopHost.Setting(string name, Func<long, string> text, Func<int> get, Action<int> set)
        {
            throw new NotSupportedException("The shell has no settings boxes; an app's window hosts its own (AppWindowHost).");
        }

        IEnumerable<LaptopAppUi> ILaptopHost.Apps
        {
            get
            {
                var all = new List<LaptopAppUi>(Laptop.Uis);
                return all;
            }
        }

        /// <summary>The laptop window, if built, redraws its bindings.</summary>
        internal static void RefreshAll()
        {
            if (current != null)
            {
                current.RefreshBindings();
            }
        }



        private LaptopWindowsUi wins;           // the app windows: placing, dragging, front


        private float refreshAt;
        private string armedKey = "";
        private float armedUntil;

        private EntityPlayerLocal Player { get { return xui.playerUI.entityPlayer as EntityPlayerLocal; } }

        /// <summary>Right-click on a control or anything inside it (a button's click target may be a child).</summary>
        private static void RightPressAll(XUiController c, Action action)
        {
            if (c == null)
            {
                return;
            }

            c.OnRightPress += (_, b) => action();
            foreach (var child in c.Children)
            {
                RightPressAll(child, action);
            }
        }

        /// <summary>Redraws the shell's bindings: the desktop panel and the top panel.</summary>
        private new void RefreshBindings()
        {
            base.RefreshBindings();
            var top = LaptopFind.Top(xui);
            if (top != null)
            {
                top.RefreshBindings();
            }
        }

        private void Press(string name, Action action)
        {
            ((XUiC_SimpleButton)LaptopFind.Get(this, name)).OnPressed += (_, _2) =>
            {
                action();
                Captions();
                RefreshBindings();
            };
        }

        private void Captions()
        {
            foreach (var ui in Laptop.Uis)
            {
                ui.Captions();
            }
        }

        private void Say(string text)
        {
            if (!string.IsNullOrEmpty(text) && Player != null)
            {
                GameManager.ShowTooltip(Player, text);
            }
        }

        /// <summary>Press twice within 5 seconds to confirm (unless the player turned confirmations off).</summary>
        private bool Confirmed(string key, string what)
        {
            ShellSettings.EnsureLoaded();
            if (!ShellSettings.Confirm)
            {
                return true;
            }

            if (armedKey == key && Time.time < armedUntil)
            {
                armedKey = "";
                return true;
            }

            armedKey = key;
            armedUntil = Time.time + 5f;
            Say("Press again within 5 s to confirm: " + what + ".");
            return false;
        }

        public override void Init()
        {
            base.Init();
            ShellSettings.EnsureLoaded();
            if (Laptop.Count > FbSlots.Max)
            {
                Fb.Log.Warning("There are " + Laptop.Count + " laptop apps but the shell has places for " + FbSlots.Max + "; the rest cannot be opened from the desktop.");
            }

            if (LaptopWindows.Count > FbSlots.TrayStart)
            {
                Fb.Log.Warning("There are " + LaptopWindows.Count + " app windows but the status tray starts at taskbar slot " + FbSlots.TrayStart + "; the extra buttons would sit under it.");
            }

            for (var i = 0; i < Math.Min(LaptopWindows.Count, FbSlots.Max); i++)
            {
                var a = i;
                Press("btnBar" + i, () => LaptopWindows.Taskbar(a));
                RightPressAll(LaptopFind.Get(this, "btnBar" + i), () => { if (desk != null) { desk.ShowBarCtx(a); RefreshBindings(); } });
            }

            var clockHit = LaptopFind.Get(this, "btnClockHit"); // a sprite, not a button
            if (clockHit != null)
            {
                clockHit.OnPress += (_, b) =>
                {
                    LaptopWindows.CalendarOpen = !LaptopWindows.CalendarOpen;
                    LaptopTray.OpenKind = "";
                    RefreshBindings();
                };
            }

            var bell = LaptopFind.Get(this, "trayBellHit");
            if (bell != null)
            {
                bell.OnPress += (_, b) => { LaptopTray.ToggleAlerts(); RefreshBindings(); };
            }

            for (var i = 0; i < LaptopTray.Categories; i++)
            {
                var cat = i;
                var hit = LaptopFind.Get(this, "trayHit" + i);
                if (hit != null)
                {
                    hit.OnPress += (_, b) => { LaptopTray.Toggle(cat); RefreshBindings(); };
                }
            }

            for (var i = 0; i < LaptopTray.Rows; i++)
            {
                var row = i;
                var hit = LaptopFind.Get(this, "flyHit" + i);
                if (hit != null)
                {
                    hit.OnPress += (_, b) => { LaptopTray.Choose(row); RefreshBindings(); };
                }
            }

            Press("btnOs", () =>
            {
                var wasOpen = LaptopDesktop.StartOpen;
                desk.CloseMenus();
                LaptopDesktop.StartOpen = !wasOpen;
            });
            desk = new LaptopDesktopUi(this, xui, app =>
            {
                if (app < LaptopWindows.Count)
                {
                    LaptopWindows.Show(app);
                }
                else
                {
                    Laptop.All[app].OnOpen?.Invoke(null); // an app with no window does its own thing (TBM's game map icon)
                }
            }, () =>
            {
                LaptopDesktop.Off = true; // shut down: the screen goes dark, the laptop stays in hand and open
                LaptopWindows.CalendarOpen = false;
                LaptopTray.OpenKind = "";
            }, () =>
            {
                Captions();
                RefreshBindings();
            });
            LaptopWindows.MenusToClose = () => { if (desk != null) { desk.CloseMenus(); } };
            wins = new LaptopWindowsUi(this, xui, desk);
            current = this;
        }

        public override void OnOpen()
        {
            base.OnOpen();
            LaptopHud.HideBelt(xui, true);
            LaptopDesktop.StartOpen = false;
            LaptopTray.OpenKind = "";
            LaptopDesktop.CtxKind = 0;
            LaptopAlerts.Reset();
            LaptopDesktop.Off = LaptopPower.BootFault() != null || LaptopPower.ShutDown; // no battery (or a flat one): it opens dark, with the reason on the screen
            var wm = xui.playerUI.windowManager;
            foreach (var app in Laptop.All)
            {
                if (app.GroupName != null && !wm.IsWindowOpen(app.GroupName))
                {
                    wm.Open(app.GroupName, false); // the app's own window opens with the laptop
                }
            }

            Captions();
            RefreshBindings();
        }

        public override void OnClose()
        {
            base.OnClose();
            LaptopHud.HideBelt(xui, false);
            LaptopPower.Save();
            var wm = xui.playerUI.windowManager;
            foreach (var app in Laptop.All)
            {
                if (app.GroupName != null && wm.IsWindowOpen(app.GroupName))
                {
                    wm.Close(app.GroupName); // and closes with it, or it would keep the mouse locked
                }
            }
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            if (desk != null)
            {
                desk.Update();
            }

            if (wins != null)
            {
                wins.Update();
            }

            LaptopHud.HideBelt(xui, true);
            LaptopPower.Tick(_dt);
            LaptopZoom.Tick(xui, Laptop.ZoomBlocked);
            Laptop.ZoomBlocked = false;
            HoldRepeater.Tick(xui, _dt); // click-and-hold on the number steppers of every app

            foreach (var ui in Laptop.Uis)
            {
                ui.Update();
            }

            if (Time.time - refreshAt > 0.5f)
            {
                refreshAt = Time.time;
                Captions();
                foreach (var ui in Laptop.Uis)
                {
                    ui.Refresh();
                }


                RefreshBindings(); // distances and states follow the world
                AppWindowHost.RefreshAll();
            }
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            return LaptopBindings.Answer(ref value, bindingName) || base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

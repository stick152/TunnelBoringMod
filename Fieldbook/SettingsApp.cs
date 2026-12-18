using FieldbookCore;

namespace Fieldbook
{
    /// <summary>The System settings app of the laptop: the desktop's own settings (icon grid, window solidity).</summary>
    internal sealed class SettingsApp : LaptopAppUi
    {
        public override LaptopApp App => FbApps.Settings;

        private const int Pages = 4; // Desktop, Safety, Screen, Held laptop: the tab rail on the left
        private int page;

        /// <summary>The segmented choices (id letter, how many segments, the current segment): a row of buttons with the chosen one lit.</summary>
        private readonly System.Collections.Generic.Dictionary<char, System.Func<int>> segments = new System.Collections.Generic.Dictionary<char, System.Func<int>>();

        private void Segmented(string key, char id, int count, System.Func<int> get, System.Action<int> set)
        {
            setters[key] = set;
            getters[key] = get;
            segments[id] = get;
            for (var i = 0; i < count; i++)
            {
                var v = i;
                host.Press("btnSg" + id + i, () => set(v));
            }
        }

        /// <summary>Every setting by its <see cref="SettingDefaults"/> key, so a page or everything can be put back to the factory value.</summary>
        private readonly System.Collections.Generic.Dictionary<string, System.Action<int>> setters = new System.Collections.Generic.Dictionary<string, System.Action<int>>();

        private readonly System.Collections.Generic.Dictionary<string, System.Func<int>> getters = new System.Collections.Generic.Dictionary<string, System.Func<int>>();

        /// <summary>Is the setting at its factory value (the per-row reset button shows only when it is not).</summary>
        private bool Changed(int index)
        {
            var d = SettingDefaults.All[index];
            System.Func<int> get;
            return getters.TryGetValue(d.Key, out get) && get() != d.Value;
        }

        private void ResetOne(int index)
        {
            var d = SettingDefaults.All[index];
            System.Action<int> set;
            if (setters.TryGetValue(d.Key, out set))
            {
                set(d.Value);
            }

            var win = host as AppWindowHost;
            if (win != null)
            {
                win.ReloadSettings();
            }
        }

        private void Num(string key, string name, string unit, System.Func<int> get, System.Action<int> set)
        {
            setters[key] = set;
            getters[key] = get;
            host.Setting(name, v => v + unit, get, set);
        }

        private void ResetPage(int p, string keyPrefix = null)
        {
            foreach (var d in SettingDefaults.On(p))
            {
                if (keyPrefix != null && !d.Key.StartsWith(keyPrefix))
                {
                    continue;
                }

                System.Action<int> set;
                if (setters.TryGetValue(d.Key, out set))
                {
                    set(d.Value);
                }
            }

            var win = host as AppWindowHost;
            if (win != null)
            {
                win.ReloadSettings(); // the steppers show the new numbers
            }
        }

        public override void Captions()
        {
            var reset = host != null ? host.Controller.GetChildById("btnResetWin") as XUiC_SimpleButton : null;
            if (reset != null)
            {
                var any = false;
                for (var i = 0; i < LaptopWindows.Count; i++)
                {
                    any |= LaptopWindows.Remembered[i];
                }

                reset.Text = any ? "Reset window positions" : "All windows open in the default places";
            }
        }

        private const int DgX = 0, DgY = -208, DgW = 490, DgH = 140; // the picture's place in the Screen group, as in the window XML
        private int diagramSig = int.MinValue;
        private bool previewClosed;

        /// <summary>The Screen tab's picture: the laptop screen, the desktop and the taskbar, drawn to scale from the numbers.</summary>
        public override void Update()
        {
            if (host != null && page == 3 && previewClosed && LaptopWindows.Open[App.Index] && !LaptopWindows.Settings[App.Index])
            {
                HeldLaptop.PreviewClosed(); // the held laptop is shown closed while its closed pose is being tuned
            }

            if (host == null || page != 2 || !LaptopWindows.Open[App.Index] || LaptopWindows.Settings[App.Index])
            {
                return;
            }

            var sig = ((((((LaptopLayout.DeskX * 31 + LaptopLayout.DeskY) * 31 + LaptopLayout.DeskW) * 31 + LaptopLayout.DeskH) * 31 + LaptopLayout.BarX) * 31 + LaptopLayout.BarY) * 31 + LaptopLayout.BarW) * 31 + LaptopLayout.BarH;
            if (sig == diagramSig)
            {
                return;
            }

            var boxes = ScreenDiagram.Fit(DgW, DgH, new[]
            {
                new ScreenDiagram.Box(-26, 20, 774, 658), // the glass of the laptop (fitRef in the laptop window)
                new ScreenDiagram.Box(LaptopLayout.DeskX, LaptopLayout.DeskY, LaptopLayout.DeskW, LaptopLayout.DeskH),
                new ScreenDiagram.Box(LaptopLayout.BarX, LaptopLayout.BarY, LaptopLayout.BarW, LaptopLayout.BarH),
            });
            var names = new[] { "dgRef", "dgDesk", "dgBar" };
            for (var i = 0; i < names.Length; i++)
            {
                var c = host.Controller.GetChildById(names[i]);
                var v = c != null ? c.ViewComponent : null;
                if (v == null)
                {
                    return;
                }

                v.Position = new Vector2i(DgX + boxes[i].X, DgY - boxes[i].Y);
                v.Size = new Vector2i(boxes[i].W, boxes[i].H);
            }

            diagramSig = sig;
        }

        public override bool Binding(string name, ref string value)
        {
            if (name.Length == 7 && name.StartsWith("tbmsr"))
            {
                int index;
                value = int.TryParse(name.Substring(5), out index) && index < SettingDefaults.All.Length && Changed(index) ? "true" : "false";
                return true;
            }

            if (name.Length == 7 && name.StartsWith("tbmsg"))
            {
                System.Func<int> get;
                value = segments.TryGetValue(name[5], out get) && get() == name[6] - '0' ? "true" : "false";
                return true;
            }

            if (name.Length == 6 && name.StartsWith("tbmsp"))
            {
                var on = LaptopWindows.Open[App.Index] && !LaptopWindows.Settings[App.Index] && name[5] - '0' == page;
                value = on ? "true" : "false";
                return true;
            }

            return false;
        }

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            Segmented("snap", 'A', 2, () => LaptopDesktop.Snap ? 1 : 0, v =>
            {
                LaptopDesktop.Snap = v != 0;
                if (LaptopDesktop.Snap)
                {
                    LaptopDesktop.SnapAll();
                }
            });
            Segmented("confirm", 'B', 2, () => ShellSettings.Confirm ? 1 : 0, v => ShellSettings.Confirm = v != 0);
            Segmented("grid", 'C', 2, () => LaptopLayout.Grid ? 1 : 0, v => LaptopLayout.Grid = v != 0);
            Segmented("attack", 'D', 4, () => ShellSettings.Attack, v => ShellSettings.Attack = v);
            for (var t = 0; t < Pages; t++)
            {
                if (t == SettingDefaults.PageSafety)
                {
                    continue; // folded into Desktop: no tab of its own
                }

                var tab = t;
                host.Press("btnTab" + t, () => page = tab);
            }

            setters["attackAt"] = v => ShellSettings.AttackAt = v;
            getters["attackAt"] = () => ShellSettings.AttackAt;
            host.Setting("cbxAttackAt", v => v >= 100 ? "any damage" : "health at " + v + "% or lower", () => ShellSettings.AttackAt, v => ShellSettings.AttackAt = v);
            host.Press("btnResetWin", LaptopWindows.ForgetAll);
            host.Press("btnSnapBar", () =>
            {
                int x, y, w;
                ScreenDiagram.SnapBarToBottom(LaptopLayout.DeskX, LaptopLayout.DeskY, LaptopLayout.DeskW, LaptopLayout.DeskH, LaptopLayout.BarH, out x, out y, out w);
                LaptopLayout.BarX = LaptopLayout.Clamp(x, -200, 200);
                LaptopLayout.BarY = LaptopLayout.Clamp(y, -1000, 0);
                LaptopLayout.BarW = LaptopLayout.Clamp(w, 300, 1000);
                var win = host as AppWindowHost;
                if (win != null)
                {
                    win.ReloadSettings();
                }
            });
            Segmented("winSize", 'W', 3, () => LaptopWindows.SizeStep, v => { LaptopWindows.SizeStep = v; LaptopWindows.RefitAll(); });
            Segmented("tipTime", 'T', 5, () => LaptopDesktop.TipMode, v => LaptopDesktop.TipMode = v);
            Segmented("colourMode", 'K', 3, () => Palette.Mode, v => Palette.Mode = v);
            Segmented("preview", 'P', 2, () => previewClosed ? 1 : 0, v => previewClosed = v != 0);
            setters.Remove("preview"); // a view choice, not a setting: Reset leaves it alone
            getters.Remove("preview");
            for (var i = 0; i < SettingDefaults.All.Length; i++)
            {
                var row = i;
                host.Press("btnRs" + i.ToString("00"), () => ResetOne(row));
            }

            host.Press("btnResetOpen", () => ResetPage(SettingDefaults.PageHeld, "op"));
            host.Press("btnResetClosed", () => ResetPage(SettingDefaults.PageHeld, "cl"));
            host.Press("btnResetPage", () => ResetPage(page));
            host.Press("btnResetAll", () =>
            {
                if (host.Confirmed("resetall", "put every System setting back to its factory value"))
                {
                    ResetPage(-1);
                    host.Say("All System settings are back to their factory values.");
                }
            });
            Num("deskX", "cbxDeskX", " units", () => LaptopLayout.DeskX, v => LaptopLayout.DeskX = v);
            Num("deskY", "cbxDeskY", " units", () => LaptopLayout.DeskY, v => LaptopLayout.DeskY = v);
            Num("deskW", "cbxDeskW", " units", () => LaptopLayout.DeskW, v => LaptopLayout.DeskW = v);
            Num("deskH", "cbxDeskH", " units", () => LaptopLayout.DeskH, v => LaptopLayout.DeskH = v);
            Num("barX", "cbxBarX", " units", () => LaptopLayout.BarX, v => LaptopLayout.BarX = v);
            Num("barY", "cbxBarY", " units", () => LaptopLayout.BarY, v => LaptopLayout.BarY = v);
            Num("barW", "cbxBarW", " units", () => LaptopLayout.BarW, v => LaptopLayout.BarW = v);
            Num("barH", "cbxBarH", " units", () => LaptopLayout.BarH, v => LaptopLayout.BarH = v);
            Num("opX", "cbxOpX", " cm", () => LaptopLayout.OpX, v => LaptopLayout.OpX = v);
            Num("opY", "cbxOpY", " cm", () => LaptopLayout.OpY, v => LaptopLayout.OpY = v);
            Num("opZ", "cbxOpZ", " cm", () => LaptopLayout.OpZ, v => LaptopLayout.OpZ = v);
            Num("opPitch", "cbxOpPitch", " deg", () => LaptopLayout.OpPitch, v => LaptopLayout.OpPitch = v);
            Num("opYaw", "cbxOpYaw", " deg", () => LaptopLayout.OpYaw, v => LaptopLayout.OpYaw = v);
            Num("opRoll", "cbxOpRoll", " deg", () => LaptopLayout.OpRoll, v => LaptopLayout.OpRoll = v);
            Num("opTrim", "cbxOpTrim", " %", () => LaptopLayout.OpTrim, v => LaptopLayout.OpTrim = v);
            Num("clX", "cbxClX", " cm", () => LaptopLayout.ClX, v => LaptopLayout.ClX = v);
            Num("clY", "cbxClY", " cm", () => LaptopLayout.ClY, v => LaptopLayout.ClY = v);
            Num("clZ", "cbxClZ", " cm", () => LaptopLayout.ClZ, v => LaptopLayout.ClZ = v);
            Num("clPitch", "cbxClPitch", " deg", () => LaptopLayout.ClPitch, v => LaptopLayout.ClPitch = v);
            Num("clYaw", "cbxClYaw", " deg", () => LaptopLayout.ClYaw, v => LaptopLayout.ClYaw = v);
            Num("clRoll", "cbxClRoll", " deg", () => LaptopLayout.ClRoll, v => LaptopLayout.ClRoll = v);
            Num("clScale", "cbxClScale", " %", () => LaptopLayout.ClScale, v => LaptopLayout.ClScale = v);
            setters["winAlpha"] = v => LaptopDesktop.WinAlpha = v;
            getters["winAlpha"] = () => LaptopDesktop.WinAlpha;
            host.Setting("cbxTrans", v => v >= 10 ? "solid" : (v * 10) + "% solid (" + (100 - v * 10) + "% see-through)", () => LaptopDesktop.WinAlpha, v => LaptopDesktop.WinAlpha = v);
        }
    }
}

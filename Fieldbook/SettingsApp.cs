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
            segments[id] = get;
            for (var i = 0; i < count; i++)
            {
                var v = i;
                host.Press("btnSg" + id + i, () => set(v));
            }
        }

        /// <summary>Every setting by its <see cref="SettingDefaults"/> key, so a page or everything can be put back to the factory value.</summary>
        private readonly System.Collections.Generic.Dictionary<string, System.Action<int>> setters = new System.Collections.Generic.Dictionary<string, System.Action<int>>();

        private void Num(string key, string name, string unit, System.Func<int> get, System.Action<int> set)
        {
            setters[key] = set;
            host.Setting(name, v => v + unit, get, set);
        }

        private void ResetPage(int p)
        {
            foreach (var d in SettingDefaults.On(p))
            {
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

        public override bool Binding(string name, ref string value)
        {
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
                var tab = t;
                host.Press("btnTab" + t, () => page = tab);
            }

            setters["attackAt"] = v => ShellSettings.AttackAt = v;
            host.Setting("cbxAttackAt", v => v >= 100 ? "any damage" : "health at " + v + "% or lower", () => ShellSettings.AttackAt, v => ShellSettings.AttackAt = v);
            host.Press("btnResetWin", LaptopWindows.ForgetAll);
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
            host.Setting("cbxTrans", v => v >= 10 ? "solid" : (v * 10) + "% solid (" + (100 - v * 10) + "% see-through)", () => LaptopDesktop.WinAlpha, v => LaptopDesktop.WinAlpha = v);
        }
    }
}

using FieldbookCore;

namespace Fieldbook
{
    /// <summary>The System settings app of the laptop: the desktop's own settings (icon grid, window solidity).</summary>
    internal sealed class SettingsApp : LaptopAppUi
    {
        public override LaptopApp App => FbApps.Settings;

        private static readonly string[] PageNames = { "System", "Screen layout", "Held laptop" };
        private int page;

        private void Num(string name, string unit, System.Func<int> get, System.Action<int> set)
        {
            host.Setting(name, v => v + unit, get, set);
        }

        public override void Captions()
        {
            var b = host != null ? host.Controller.GetChildById("btnSetPage") as XUiC_SimpleButton : null;
            if (b != null)
            {
                b.Text = "Page: " + PageNames[page];
            }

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
            host.Setting("cbxSnap", OnOff, () => LaptopDesktop.Snap ? 1 : 0, v =>
            {
                LaptopDesktop.Snap = v != 0;
                if (LaptopDesktop.Snap)
                {
                    LaptopDesktop.SnapAll();
                }
            });
            host.Setting("cbxConfirm", OnOff, () => ShellSettings.Confirm ? 1 : 0, v => ShellSettings.Confirm = v != 0);
            host.Setting("cbxAttack", v => AttackRule.Name((int)v), () => ShellSettings.Attack, v => ShellSettings.Attack = v);
            host.Setting("cbxAttackAt", v => v >= 100 ? "any damage" : "health at " + v + "% or lower", () => ShellSettings.AttackAt, v => ShellSettings.AttackAt = v);
            host.Press("btnSetPage", () => page = (page + 1) % 3);
            host.Press("btnResetWin", LaptopWindows.ForgetAll);
            Num("cbxDeskX", " units", () => LaptopLayout.DeskX, v => LaptopLayout.DeskX = v);
            Num("cbxDeskY", " units", () => LaptopLayout.DeskY, v => LaptopLayout.DeskY = v);
            Num("cbxDeskW", " units", () => LaptopLayout.DeskW, v => LaptopLayout.DeskW = v);
            Num("cbxDeskH", " units", () => LaptopLayout.DeskH, v => LaptopLayout.DeskH = v);
            Num("cbxBarX", " units", () => LaptopLayout.BarX, v => LaptopLayout.BarX = v);
            Num("cbxBarY", " units", () => LaptopLayout.BarY, v => LaptopLayout.BarY = v);
            Num("cbxBarW", " units", () => LaptopLayout.BarW, v => LaptopLayout.BarW = v);
            Num("cbxBarH", " units", () => LaptopLayout.BarH, v => LaptopLayout.BarH = v);
            Num("cbxOpX", " cm", () => LaptopLayout.OpX, v => LaptopLayout.OpX = v);
            Num("cbxOpY", " cm", () => LaptopLayout.OpY, v => LaptopLayout.OpY = v);
            Num("cbxOpPitch", " deg", () => LaptopLayout.OpPitch, v => LaptopLayout.OpPitch = v);
            Num("cbxOpYaw", " deg", () => LaptopLayout.OpYaw, v => LaptopLayout.OpYaw = v);
            Num("cbxOpRoll", " deg", () => LaptopLayout.OpRoll, v => LaptopLayout.OpRoll = v);
            Num("cbxOpTrim", " %", () => LaptopLayout.OpTrim, v => LaptopLayout.OpTrim = v);
            Num("cbxClX", " cm", () => LaptopLayout.ClX, v => LaptopLayout.ClX = v);
            Num("cbxClY", " cm", () => LaptopLayout.ClY, v => LaptopLayout.ClY = v);
            Num("cbxClZ", " cm", () => LaptopLayout.ClZ, v => LaptopLayout.ClZ = v);
            Num("cbxClPitch", " deg", () => LaptopLayout.ClPitch, v => LaptopLayout.ClPitch = v);
            Num("cbxClYaw", " deg", () => LaptopLayout.ClYaw, v => LaptopLayout.ClYaw = v);
            Num("cbxClRoll", " deg", () => LaptopLayout.ClRoll, v => LaptopLayout.ClRoll = v);
            Num("cbxClScale", " %", () => LaptopLayout.ClScale, v => LaptopLayout.ClScale = v);
            host.Setting("cbxGrid", OnOff, () => LaptopLayout.Grid ? 1 : 0, v => LaptopLayout.Grid = v != 0);
            host.Setting("cbxTrans", v => v >= 10 ? "solid" : (v * 10) + "% solid (" + (100 - v * 10) + "% see-through)", () => LaptopDesktop.WinAlpha, v => LaptopDesktop.WinAlpha = v);
        }
    }
}

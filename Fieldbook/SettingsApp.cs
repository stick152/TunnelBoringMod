using FieldbookCore;

namespace Fieldbook
{
    /// <summary>The System settings app of the laptop: the desktop's own settings (icon grid, window solidity).</summary>
    internal sealed class SettingsApp : LaptopAppUi
    {
        public override LaptopApp App => FbApps.Settings;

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
            host.Setting("cbxTrans", v => v >= 10 ? "solid" : (v * 10) + "% solid (" + (100 - v * 10) + "% see-through)", () => LaptopDesktop.WinAlpha, v => LaptopDesktop.WinAlpha = v);
        }
    }
}

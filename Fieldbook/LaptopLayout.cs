using System;
using System.Text;
using FieldbookCore;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>
    /// The laptop screen's layout, set from the Settings app and saved: where the desktop and the taskbar sit on the window (in the window's own units), the dashed icon grid,
    /// and where the held laptop sits and how it is turned, open and closed. The held values live in <see cref="HeldLaptop"/>; the numbers here are their whole-number forms.
    /// </summary>
    internal static class LaptopLayout
    {
        public static int DeskX = SettingDefaults.DeskX, DeskY = SettingDefaults.DeskY, DeskW = SettingDefaults.DeskW, DeskH = SettingDefaults.DeskH;
        public static int BarX = SettingDefaults.BarX, BarY = SettingDefaults.BarY, BarW = SettingDefaults.BarW, BarH = SettingDefaults.BarH;
        public static bool Grid;

        private const int OriginDeskX = -26, OriginDeskY = 20;
        private static Texture2D gridTex;
        private static int sig = int.MinValue;

        /// <summary>How far the desktop has moved from where the icon grid was laid out.</summary>
        public static int ShiftX => DeskX - OriginDeskX;

        public static int ShiftY => DeskY - OriginDeskY;

        private static int Cm(float m) { return Mathf.RoundToInt(m * 100f); }

        public static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(v, hi)); }

        // held, open: shift right/up in cm, pitch/turn/roll in degrees, size in per cent
        public static int OpX { get { return Cm(HeldLaptop.OpenShift.x); } set { HeldLaptop.OpenShift = new Vector2(Clamp(value, -50, 50) / 100f, HeldLaptop.OpenShift.y); } }
        public static int OpY { get { return Cm(HeldLaptop.OpenShift.y); } set { HeldLaptop.OpenShift = new Vector2(HeldLaptop.OpenShift.x, Clamp(value, -50, 50) / 100f); } }
        public static int OpZ { get { return Cm(HeldLaptop.OpenForward); } set { HeldLaptop.OpenForward = Clamp(value, -50, 100) / 100f; } }
        public static int OpPitch { get { return Mathf.RoundToInt(HeldLaptop.OpenRot.x); } set { HeldLaptop.OpenRot = new Vector3(Clamp(value, -90, 90), HeldLaptop.OpenRot.y, HeldLaptop.OpenRot.z); } }
        public static int OpYaw { get { return Mathf.RoundToInt(HeldLaptop.OpenRot.y); } set { HeldLaptop.OpenRot = new Vector3(HeldLaptop.OpenRot.x, Clamp(value, -90, 90), HeldLaptop.OpenRot.z); } }
        public static int OpRoll { get { return Mathf.RoundToInt(HeldLaptop.OpenRot.z); } set { HeldLaptop.OpenRot = new Vector3(HeldLaptop.OpenRot.x, HeldLaptop.OpenRot.y, Clamp(value, -90, 90)); } }
        public static int OpTrim { get { return Mathf.RoundToInt(HeldLaptop.OpenTrim * 100f); } set { HeldLaptop.OpenTrim = Clamp(value, 50, 200) / 100f; } }

        // held, closed: position from the hand in cm, turn in degrees, size in per cent
        public static int ClX { get { return Cm(HeldLaptop.Hand.x); } set { HeldLaptop.Hand = new Vector3(Clamp(value, -50, 50) / 100f, HeldLaptop.Hand.y, HeldLaptop.Hand.z); } }
        public static int ClY { get { return Cm(HeldLaptop.Hand.y); } set { HeldLaptop.Hand = new Vector3(HeldLaptop.Hand.x, Clamp(value, -50, 50) / 100f, HeldLaptop.Hand.z); } }
        public static int ClZ { get { return Cm(HeldLaptop.Hand.z); } set { HeldLaptop.Hand = new Vector3(HeldLaptop.Hand.x, HeldLaptop.Hand.y, Clamp(value, -50, 100) / 100f); } }
        public static int ClPitch { get { return Mathf.RoundToInt(HeldLaptop.Rot.x); } set { HeldLaptop.Rot = new Vector3(Clamp(value, -180, 180), HeldLaptop.Rot.y, HeldLaptop.Rot.z); } }
        public static int ClYaw { get { return Mathf.RoundToInt(HeldLaptop.Rot.y); } set { HeldLaptop.Rot = new Vector3(HeldLaptop.Rot.x, Clamp(value, -180, 180), HeldLaptop.Rot.z); } }
        public static int ClRoll { get { return Mathf.RoundToInt(HeldLaptop.Rot.z); } set { HeldLaptop.Rot = new Vector3(HeldLaptop.Rot.x, HeldLaptop.Rot.y, Clamp(value, -180, 180)); } }
        public static int ClScale { get { return Mathf.RoundToInt(HeldLaptop.Scale * 100f); } set { HeldLaptop.Scale = Clamp(value, 10, 200) / 100f; } }

        public static void Register(SettingsFile f)
        {
            f.Add("deskLeft", () => DeskX, v => DeskX = Clamp(v, -200, 200));
            f.Add("deskTop", () => DeskY, v => DeskY = Clamp(v, -200, 200));
            f.Add("deskWidth", () => DeskW, v => DeskW = Clamp(v, 300, 1000));
            f.Add("deskHeight", () => DeskH, v => DeskH = Clamp(v, 300, 1000));
            f.Add("barLeft", () => BarX, v => BarX = Clamp(v, -200, 200));
            f.Add("barTop", () => BarY, v => BarY = Clamp(v, -1000, 0));
            f.Add("barWidth", () => BarW, v => BarW = Clamp(v, 300, 1000));
            f.Add("barHeight", () => BarH, v => BarH = Clamp(v, 12, 80));
            f.Add("deskGrid", () => Grid, v => Grid = v);
            f.Add("openRight", () => OpX, v => OpX = v);
            f.Add("openUp", () => OpY, v => OpY = v);
            f.Add("openForward", () => OpZ, v => OpZ = v);
            f.Add("openPitch", () => OpPitch, v => OpPitch = v);
            f.Add("openTurn", () => OpYaw, v => OpYaw = v);
            f.Add("openRoll", () => OpRoll, v => OpRoll = v);
            f.Add("openSize", () => OpTrim, v => OpTrim = v);
            f.Add("closedRight", () => ClX, v => ClX = v);
            f.Add("closedUp", () => ClY, v => ClY = v);
            f.Add("closedForward", () => ClZ, v => ClZ = v);
            f.Add("closedPitch", () => ClPitch, v => ClPitch = v);
            f.Add("closedTurn", () => ClYaw, v => ClYaw = v);
            f.Add("closedRoll", () => ClRoll, v => ClRoll = v);
            f.Add("closedSize", () => ClScale, v => ClScale = v);
        }

        public static string Dump()
        {
            var sb = new StringBuilder("Laptop layout: desk ").Append(DeskX).Append(',').Append(DeskY).Append(' ').Append(DeskW).Append('x').Append(DeskH)
                .Append(", bar ").Append(BarX).Append(',').Append(BarY).Append(' ').Append(BarW).Append('x').Append(BarH)
                .Append(", grid ").Append(Grid ? "on" : "off")
                .Append("; open: right ").Append(OpX).Append(" up ").Append(OpY).Append(" forward ").Append(OpZ).Append(" pitch ").Append(OpPitch).Append(" turn ").Append(OpYaw).Append(" roll ").Append(OpRoll).Append(" size ").Append(OpTrim)
                .Append("; closed: right ").Append(ClX).Append(" up ").Append(ClY).Append(" forward ").Append(ClZ).Append(" pitch ").Append(ClPitch).Append(" turn ").Append(ClYaw).Append(" roll ").Append(ClRoll).Append(" size ").Append(ClScale);
            return sb.ToString();
        }

        /// <summary>Puts the desktop, taskbar, menus and grid where the settings say; cheap when nothing has changed.</summary>
        public static void Apply(XUiController root)
        {
            ApplyStartMenu(root);
            var s = ((((((DeskX * 31 + DeskY) * 31 + DeskW) * 31 + DeskH) * 31 + BarX) * 31 + BarY) * 31 + BarW) * 31 + BarH;
            if (s == sig)
            {
                return;
            }

            sig = s;
            Place(root, "deskBack", DeskX, DeskY, DeskW, DeskH);
            Place(root, "offLabel", DeskX, DeskY - DeskH / 2, DeskW, 30);
            Place(root, "grpBar", BarX, BarY, BarW, BarH);
            Place(root, "barBg", 0, 0, BarW, BarH);
            Place(root, "barLine", 0, 0, BarW, 1);
            // The status area packs against the right edge, sections set off by a thin bar: apps | device tray (slot 0 is the right-most) | head, bell, signal, battery | clock.
            var o = BarW - 774;
            var tray = -(BarH - 29) / 2;
            Place(root, "sepClock", o + 711, -6 + tray, 1, 17);
            Place(root, "sepTray", o + 552, -6 + tray, 1, 17);
            Place(root, "barClockT", o + 714, -3 + tray, 60, 13);
            Place(root, "barClockD", o + 714, -15 + tray, 60, 11);
            Place(root, "btnClockHit", o + 710, 0, 64, BarH);
            Place(root, "barBatPct", o + 682, -10 + tray, 26, 14);
            Place(root, "trayBat", o + 662, -4 + tray, 18, 22);
            Place(root, "traySig", o + 642, -4 + tray, 14, 22);
            Place(root, "trayBell", o + 612, -4 + tray, 24, 22);
            Place(root, "barHead", o + 556, -9 + tray, 52, 18);
            for (var i = 0; i < 3; i++)
            {
                Place(root, "trayItem" + i, o + 522 - i * 27, -4 + tray, 24, 22);
            }

            Place(root, "grpDev", BarX + BarW - 380, BarY + 204, 380, 204);
            Place(root, "grpCal", BarX + BarW - 254, BarY + 232, 254, 232);
            Place(root, "gridTex", LaptopDesktop.OriginX + ShiftX, LaptopDesktop.OriginY + ShiftY, LaptopDesktop.Cols * LaptopDesktop.CellW, LaptopDesktop.Rows * LaptopDesktop.CellH);
            var grid = LaptopFind.Get(root, "gridTex");
            var view = grid != null ? grid.ViewComponent as XUiV_Texture : null;
            if (view != null && view.Texture == null)
            {
                view.Texture = GridTexture();
            }
        }


        /// <summary>The start menu rows: the app each row opens, packed from the top (an app this laptop lacks takes no row).</summary>
        public static readonly int[] StartRows = new int[FbSlots.Max];
        public static int StartRowCount;
        private static int startSig = int.MinValue;

        /// <summary>Packs the start menu: one row per app on this laptop, then a rule and SHUT DOWN; rows, text and panel scale with the Window size setting; the panel follows the window solidity.</summary>
        private static void ApplyStartMenu(XUiController root)
        {
            var sg = (BarX * 31 + BarY) * 31 + LaptopWindows.SizeStep;
            sg = (sg * 31 + LaptopDesktop.WinAlpha) * 31 + LaptopDesktop.Count;
            sg = sg * 31 + (GamePrefs.GetBool(EnumGamePrefs.DebugMenuEnabled) ? 1 : 0); // dev mode adds a row to the power menu
            for (var i = 0; i < Math.Min(LaptopDesktop.Count, FbSlots.Max); i++)
            {
                sg = sg * 31 + (FbSoftware.Has(Laptop.All[i]) ? 1 : 0);
            }

            if (sg == startSig)
            {
                return;
            }

            startSig = sg;
            StartRowCount = 0;
            for (var i = 0; i < Math.Min(LaptopDesktop.Count, FbSlots.Max); i++)
            {
                if (FbSoftware.Has(Laptop.All[i]))
                {
                    StartRows[StartRowCount++] = i;
                }
            }

            var k = LaptopWindows.SizeMult[Math.Max(0, Math.Min(LaptopWindows.SizeStep, LaptopWindows.SizeMult.Length - 1))];
            int pitch = Mathf.RoundToInt(30 * k), font = Mathf.RoundToInt(20 * k), w = Mathf.RoundToInt(240 * k), pad = Mathf.RoundToInt(6 * k);
            var h = pad + StartRowCount * pitch + pad + 2 + pad + pitch + pad;
            Place(root, "grpStart", BarX, BarY + h, w, h);
            var bg = LaptopFind.Get(root, "bgSm");
            var bgSp = bg != null ? bg.ViewComponent as XUiV_Sprite : null;
            if (bgSp != null)
            {
                bgSp.Position = new Vector2i(0, 0);
                bgSp.Size = new Vector2i(w, h);
                bgSp.Color = new Color(10 / 255f, 35 / 255f, 80 / 255f, LaptopDesktop.WinAlpha / 10f);
            }

            for (var r = 0; r < FbSlots.Max + 1; r++)
            {
                var off = r == FbSlots.Max;
                var y = off ? pad + StartRowCount * pitch + pad + 2 + pad : pad + r * pitch;
                var lbl = LaptopFind.Get(root, off ? "lblSmOff" : "lblSm" + r);
                var hit = LaptopFind.Get(root, off ? "hitSmOff" : "hitSm" + r);
                var show = off || r < StartRowCount;
                var lv = lbl != null ? lbl.ViewComponent as XUiV_Label : null;
                if (lv != null)
                {
                    lv.IsVisible = show;
                    lv.Position = new Vector2i(pad * 2, -(y + 2));
                    lv.Size = new Vector2i(w - pad * 4, pitch - 4);
                    lv.FontSize = font;
                    var text = off ? "SHUT DOWN" : r < StartRowCount ? Laptop.All[StartRows[r]].Caption : " ";
                    if (lv.Text != text)
                    {
                        lv.Text = text;
                    }
                }

                var hv = hit != null ? hit.ViewComponent : null;
                if (hv != null)
                {
                    hv.IsVisible = show;
                    hv.Position = new Vector2i(pad, -y);
                    hv.Size = new Vector2i(w - pad * 2, pitch - 2);
                }
            }

            // the power menu beside the SHUT DOWN row, its bottom level with that row: RESTART, SHUT DOWN and, in dev mode, SHUT DOWN GAME
            var rowsP = GamePrefs.GetBool(EnumGamePrefs.DebugMenuEnabled) ? 3 : 2;
            var offTop = pad + StartRowCount * pitch + pad + 2 + pad;
            var pw = Mathf.RoundToInt(w * 1.05f);
            var ph = pad * 2 + rowsP * pitch;
            Place(root, "grpPwr", w, -(offTop + pitch - ph), pw, ph);
            var pbg = LaptopFind.Get(root, "bgPw");
            var pbgSp = pbg != null ? pbg.ViewComponent as XUiV_Sprite : null;
            if (pbgSp != null)
            {
                pbgSp.Position = new Vector2i(0, 0);
                pbgSp.Size = new Vector2i(pw, ph);
                pbgSp.Color = new Color(10 / 255f, 35 / 255f, 80 / 255f, LaptopDesktop.WinAlpha / 10f);
            }

            var pwText = new[] { "RESTART", "SHUT DOWN", "SHUT DOWN GAME" };
            for (var r = 0; r < 3; r++)
            {
                var plbl = LaptopFind.Get(root, "lblPw" + r);
                var phit = LaptopFind.Get(root, "hitPw" + r);
                var plv = plbl != null ? plbl.ViewComponent as XUiV_Label : null;
                if (plv != null)
                {
                    plv.IsVisible = r < rowsP;
                    plv.Position = new Vector2i(pad * 2, -(pad + r * pitch + 2));
                    plv.Size = new Vector2i(pw - pad * 4, pitch - 4);
                    plv.FontSize = font;
                    if (plv.Text != pwText[r])
                    {
                        plv.Text = pwText[r];
                    }
                }

                var phv = phit != null ? phit.ViewComponent : null;
                if (phv != null)
                {
                    phv.IsVisible = r < rowsP;
                    phv.Position = new Vector2i(pad, -(pad + r * pitch));
                    phv.Size = new Vector2i(pw - pad * 2, pitch - 2);
                }
            }

            var div = LaptopFind.Get(root, "divSm");
            if (div != null && div.ViewComponent != null)
            {
                div.ViewComponent.Position = new Vector2i(pad, -(pad + StartRowCount * pitch + pad));
                div.ViewComponent.Size = new Vector2i(w - pad * 2, 2);
            }
        }

        private static void Place(XUiController root, string id, int x, int y, int w, int h)
        {
            var c = LaptopFind.Get(root, id);
            var v = c != null ? c.ViewComponent : null;
            if (v == null)
            {
                return;
            }

            v.Position = new Vector2i(x, y);
            v.Size = new Vector2i(w, h);
        }

        /// <summary>One dashed outline per icon cell, the size an icon takes (84 x 64), one pixel to the unit.</summary>
        private static Texture2D GridTexture()
        {
            if (gridTex != null)
            {
                return gridTex;
            }

            int w = LaptopDesktop.Cols * LaptopDesktop.CellW, h = LaptopDesktop.Rows * LaptopDesktop.CellH;
            var px = new Color32[w * h];
            var dash = new Color32(255, 255, 255, 150);
            Action<int, int> dot = (x, y) => { if (x >= 0 && x < w && y >= 0 && y < h) { px[y * w + x] = dash; } };
            for (var c = 0; c < LaptopDesktop.Cols; c++)
            {
                for (var r = 0; r < LaptopDesktop.Rows; r++)
                {
                    int x0 = c * LaptopDesktop.CellW, top = h - 1 - r * LaptopDesktop.CellH, x1 = x0 + 83, y1 = top - 63;
                    for (var i = 0; i < 84; i++)
                    {
                        if (i % 7 < 4) { dot(x0 + i, top); dot(x0 + i, y1); }
                    }

                    for (var j = 0; j < 64; j++)
                    {
                        if (j % 7 < 4) { dot(x0, top - j); dot(x1, top - j); }
                    }
                }
            }

            gridTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Fieldbook.Grid" };
            gridTex.SetPixels32(px);
            gridTex.Apply(false);
            return gridTex;
        }
    }
}

using FieldbookCore;
using System;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>
    /// The laptop desktop's behaviour: drag icons, the start menu and the context menus (right-click). The widgets are in windows.xml
    /// (grpIc0..11 with hitIc0..11, grpStart with hitSm0..11 plus hitSmSnap and hitSmOff, grpCtx with hitCtx0..2, deskBack behind everything); this moves and shows them.
    /// </summary>
    internal sealed class LaptopDesktopUi
    {
        private static float DeskW { get { return LaptopLayout.DeskW; } }
        private static float DeskH { get { return LaptopLayout.DeskH; } }
        private static float DeskLeft { get { return LaptopLayout.DeskX; } }
        private static float DeskTop { get { return LaptopLayout.DeskY; } } // the desktop backdrop in window units
        private static readonly Color32 Clear = new Color32(0, 0, 0, 2), Lit = new Color32(255, 255, 255, 60);

        private readonly XUiController root;
        private readonly XUi xui;
        private readonly Action<int> open;
        private const float RestartSeconds = 2f;   // the screen stays dark this long on a restart
        private readonly Action shutdown;
        private readonly Action refresh;
        private readonly XUiController back;
        private int lastAvail = -1;
        private readonly XUiView[] icon = new XUiView[LaptopDesktop.Count];
        private readonly XUiV_Label[] ctxLabel = new XUiV_Label[3];
        private readonly XUiView[] ctxHit = new XUiView[3];
        private readonly XUiView[] ctxLabelView = new XUiView[3];
        private XUiView ctxRect, ctxBg;
        private int dragApp = -1;
        private Vector2 dragMouse;
        private int dragX, dragY;
        private float ignoreClicksUntil;
        private string[] ctxText = new string[0];

        public LaptopDesktopUi(XUiController root, XUi xui, Action<int> open, Action shutdown, Action refresh)
        {
            this.root = root;
            this.xui = xui;
            // set here, not at mod start: touching LaptopDesktop closes the app registry, and other mods have not registered yet then
            LaptopDesktop.Available = i => FbSoftware.Has(Laptop.All[i]);
            this.open = a => { if (FbSoftware.Has(Laptop.All[a])) { open(a); } };
            this.shutdown = shutdown;
            this.refresh = refresh;

            back = LaptopFind.Get(root, "deskBack");
            if (back != null)
            {
                back.OnPress += (_, b) =>
                {
                    if (LaptopDesktop.Off)
                    {
                        if (LaptopPower.BootFault() != null)
                        {
                            refresh(); // it will not boot: the screen says why
                            return;
                        }

                        LaptopPower.ShutDown = false;
                        LaptopDesktop.Off = false; // a click on the dark screen switches the laptop on
                        refresh();
                        return;
                    }

                    CloseMenus();
                };
                back.OnRightPress += (_, b) => { if (!LaptopDesktop.Off) { ShowCtx(2, -1); } };
            }

            for (var i = 0; i < Math.Min(LaptopDesktop.Count, FbSlots.Max); i++)
            {
                var app = i;
                var group = LaptopFind.Get(root, "grpIc" + i);
                icon[i] = group != null ? group.ViewComponent : null;
                var hit = LaptopFind.Get(root, "hitIc" + i);
                if (hit == null)
                {
                    continue;
                }

                Highlight(hit);
                hit.OnPress += (_, b) =>
                {
                    if (Time.unscaledTime < ignoreClicksUntil)
                    {
                        return; // the button came up after a drag: it was a move, not a click
                    }

                    CloseMenus();
                    open(app);
                };
                hit.OnRightPress += (_, b) => ShowCtx(1, app);
                hit.OnDrag += (_, type, delta) =>
                {
                    if (type == EDragType.DragStart && Input.GetMouseButton(0))
                    {
                        CloseMenus();
                        dragApp = app;
                        dragMouse = Input.mousePosition;
                        dragX = LaptopDesktop.X[app];
                        dragY = LaptopDesktop.Y[app];
                    }
                    else if (type == EDragType.DragEnd)
                    {
                        EndDrag();
                    }
                };
            }

            for (var i = LaptopDesktop.Count; i < FbSlots.Max; i++)
            {
                // a slot with no app behind it draws as a blank square: put it away
                var spare = LaptopFind.Get(root, "grpIc" + i);
                if (spare != null && spare.ViewComponent != null)
                {
                    spare.ViewComponent.IsVisible = false;
                }
            }

            // the power menu beside the start menu's SHUT DOWN row: 0 RESTART, 1 SHUT DOWN, 2 SHUT DOWN GAME (dev mode only)
            for (var k = 0; k < 3; k++)
            {
                var pick = k;
                var hit = LaptopFind.Get(root, "hitPw" + k);
                if (hit == null)
                {
                    continue;
                }

                Highlight(hit);
                hit.OnPress += (_, b) =>
                {
                    if (pick == 2 && !GamePrefs.GetBool(EnumGamePrefs.DebugMenuEnabled))
                    {
                        return; // the row is hidden outside dev mode
                    }

                    CloseMenus();
                    if (pick == 2)
                    {
                        Log.Out("Shut down game chosen on the laptop (dev mode).");
                        Application.Quit();
                        return;
                    }

                    shutdown();
                    if (pick == 0)
                    {
                        LaptopDesktop.RestartAt = Time.unscaledTime + RestartSeconds;
                    }

                    refresh();
                };
            }

            for (var k = 0; k < FbSlots.Max + 1; k++)
            {
                var row = k;
                var hit = LaptopFind.Get(root, k < FbSlots.Max ? "hitSm" + k : "hitSmOff");
                if (hit == null)
                {
                    continue;
                }

                Highlight(hit);
                hit.OnPress += (_, b) =>
                {
                    if (row < FbSlots.Max)
                    {
                        if (row < LaptopLayout.StartRowCount)
                        {
                            CloseMenus();
                            open(LaptopLayout.StartRows[row]);
                        }
                    }
                    else
                    {
                        LaptopDesktop.PowerOpen = !LaptopDesktop.PowerOpen; // SHUT DOWN opens the power menu beside it
                    }

                    refresh();
                };
                if (row < FbSlots.Max)
                {
                    hit.OnRightPress += (_, b) =>
                    {
                        if (row < LaptopLayout.StartRowCount)
                        {
                            ShowCtx(3, LaptopLayout.StartRows[row]);
                        }
                    };
                }
            }

            var ctx = LaptopFind.Get(root, "grpCtx");
            ctxRect = ctx != null ? ctx.ViewComponent : null;
            var bg = LaptopFind.Get(root, "ctxBg");
            ctxBg = bg != null ? bg.ViewComponent : null;
            for (var k = 0; k < 3; k++)
            {
                var row = k;
                var lbl = LaptopFind.Get(root, "lblCtx" + k);
                ctxLabelView[k] = lbl != null ? lbl.ViewComponent : null;
                ctxLabel[k] = ctxLabelView[k] as XUiV_Label;
                var hit = LaptopFind.Get(root, "hitCtx" + k);
                ctxHit[k] = hit != null ? hit.ViewComponent : null;
                if (hit != null)
                {
                    Highlight(hit);
                    hit.OnPress += (_, b) => ChooseCtx(row);
                }
            }
        }

        private static void Highlight(XUiController hit)
        {
            hit.OnHover += (_, over) =>
            {
                var sprite = hit.ViewComponent as XUiV_Sprite;
                if (sprite != null)
                {
                    sprite.Color = over ? Lit : Clear;
                }
            };
        }

        public void CloseMenus()
        {
            LaptopDesktop.StartOpen = false;
            LaptopDesktop.PowerOpen = false;
            LaptopDesktop.CtxKind = 0;
        }

        private void EndDrag()
        {
            if (dragApp < 0)
            {
                return;
            }

            if (LaptopDesktop.Snap)
            {
                LaptopDesktop.SnapIcon(dragApp);
            }

            dragApp = -1;
            ignoreClicksUntil = Time.unscaledTime + 0.3f;
            refresh();
        }

        /// <summary>The backdrop's rectangle on the screen, in pixels (min is the bottom left).</summary>
        private bool BackRect(out Vector2 min, out Vector2 size)
        {
            min = size = Vector2.zero;
            if (back == null || back.ViewComponent == null || back.ViewComponent.UiTransform == null)
            {
                return false;
            }

            var b = xui.GetXUiWindowScreenBounds(back.ViewComponent.UiTransform);
            min = new Vector2(b.min.x, b.min.y);
            size = new Vector2(b.max.x - b.min.x, b.max.y - b.min.y);
            return size.x > 1f && size.y > 1f;
        }

        /// <summary>How many desktop units one screen pixel is, across and up.</summary>
        public bool UnitsPerPixel(out float kx, out float ky)
        {
            kx = ky = 0f;
            Vector2 min, size;
            if (!BackRect(out min, out size))
            {
                return false;
            }

            kx = DeskW / size.x;
            ky = DeskH / size.y;
            return true;
        }

        /// <summary>The mouse in desktop units (left to right, y going down as negative).</summary>
        private bool MouseInDesk(out float x, out float y)
        {
            x = y = 0f;
            Vector2 min, size;
            if (!BackRect(out min, out size))
            {
                return false;
            }

            var m = (Vector2)Input.mousePosition;
            x = DeskLeft + (m.x - min.x) / size.x * DeskW;
            y = DeskTop - (1f - (m.y - min.y) / size.y) * DeskH;
            return true;
        }

        /// <summary>Right-click on an app's taskbar button.</summary>
        public void ShowBarCtx(int app)
        {
            ShowCtx(4, app);
        }

        private void ShowCtx(int kind, int app)
        {
            float mx, my;
            if (!MouseInDesk(out mx, out my))
            {
                return;
            }

            var keepStart = kind == 3;
            CloseMenus();
            LaptopDesktop.StartOpen = keepStart;
            LaptopDesktop.CtxKind = kind;
            LaptopDesktop.CtxApp = app;
            switch (kind)
            {
                case 1:
                    ctxText = app < LaptopWindows.Count ? new[] { "Open", "Hide from desktop", PinText(app) } : new[] { "Open", "Hide from desktop" };
                    break;
                case 4: // a taskbar app button
                    var state = !LaptopWindows.Open[app] ? "Open" : LaptopWindows.Min[app] ? "Restore" : LaptopWindows.TopVisible() == app ? "Minimize" : "Bring to front";
                    ctxText = LaptopWindows.Open[app] ? new[] { state, PinText(app), "Close window" } : new[] { state, PinText(app) };
                    break;
                case 2:
                    ctxText = new[] { "Arrange icons", "Sort by name", "Snap to grid: " + (LaptopDesktop.Snap ? "ON" : "OFF") };
                    break;
                default:
                    ctxText = app < LaptopWindows.Count ? new[] { "Open", LaptopDesktop.Shown[app] ? "Hide from desktop" : "Show on desktop", PinText(app) } : new[] { "Open", LaptopDesktop.Shown[app] ? "Hide from desktop" : "Show on desktop" };
                    break;
            }

            var h = 8 + 30 * ctxText.Length;
            var x = Mathf.Clamp(mx, DeskLeft, DeskLeft + DeskW - 190f);
            var y = kind == 4 ? LaptopLayout.BarY + h : Mathf.Clamp(my, DeskTop - DeskH + h, DeskTop); // a taskbar menu opens upward from the bar (its top edge is at y = -619)
            if (kind == 4)
            {
                x = Mathf.Clamp(mx - 10f, DeskLeft, DeskLeft + DeskW - 190f);
            }

            if (ctxRect != null)
            {
                ctxRect.Position = new Vector2i(Mathf.RoundToInt(x), Mathf.RoundToInt(y));
            }

            if (ctxBg != null)
            {
                ctxBg.Size = new Vector2i(190, h);
            }

            for (var k = 0; k < 3; k++)
            {
                var on = k < ctxText.Length;
                if (ctxLabel[k] != null)
                {
                    ctxLabel[k].Text = on ? ctxText[k] : "";
                }

                if (ctxLabelView[k] != null) { ctxLabelView[k].IsVisible = on; }
                if (ctxHit[k] != null) { ctxHit[k].IsVisible = on; }
            }

            refresh();
        }

        private static string PinText(int app)
        {
            return LaptopDesktop.Pinned[app] ? "Unpin from taskbar" : "Pin to taskbar";
        }

        private void ChooseCtx(int k)
        {
            var kind = LaptopDesktop.CtxKind;
            var app = LaptopDesktop.CtxApp;
            CloseMenus();
            if (kind == 2)
            {
                if (k == 0) { LaptopDesktop.Arrange(false); }
                else if (k == 1) { LaptopDesktop.Arrange(true); }
                else
                {
                    LaptopDesktop.Snap = !LaptopDesktop.Snap;
                    if (LaptopDesktop.Snap)
                    {
                        LaptopDesktop.SnapAll();
                    }
                }
            }
            else if (kind == 4)
            {
                if (k == 0)
                {
                    if (LaptopWindows.Open[app]) { LaptopWindows.Taskbar(app); } else { LaptopWindows.Show(app); }
                }
                else if (k == 1)
                {
                    LaptopDesktop.Pinned[app] = !LaptopDesktop.Pinned[app];
                }
                else
                {
                    LaptopWindows.Close(app);
                }
            }
            else if (k == 0)
            {
                open(app);
            }
            else if (k == 2 && app < LaptopWindows.Count)
            {
                LaptopDesktop.Pinned[app] = !LaptopDesktop.Pinned[app];
            }
            else if (kind == 1 || LaptopDesktop.Shown[app])
            {
                LaptopDesktop.Hide(app);
            }
            else
            {
                LaptopDesktop.Show(app);
                if (LaptopDesktop.Snap)
                {
                    LaptopDesktop.SnapIcon(app);
                }
            }

            refresh();
        }

        /// <summary>Every frame while the desktop shows: carry a dragged icon, keep the icons where they belong.</summary>
        public void Update()
        {
            if (LaptopDesktop.RestartAt > 0f && Time.unscaledTime >= LaptopDesktop.RestartAt)
            {
                LaptopDesktop.RestartAt = 0f;
                if (LaptopDesktop.Off && LaptopPower.BootFault() == null)
                {
                    LaptopPower.ShutDown = false;
                    LaptopDesktop.Off = false; // the restart is done: back on
                    refresh();
                }
            }

            LaptopLayout.Apply(root);
            var deskSprite = back != null ? back.ViewComponent as XUiV_Sprite : null;
            if (deskSprite != null)
            {
                deskSprite.Color = LaptopDesktop.Off ? new Color32(0, 0, 0, 255) : new Color32(0, 160, 255, HeldLaptop.PreviewingClosed ? (byte)30 : (byte)255);
            }
            if (dragApp >= 0)
            {
                Vector2 min, size;
                if (!Input.GetMouseButton(0))
                {
                    EndDrag();
                }
                else if (BackRect(out min, out size))
                {
                    var m = (Vector2)Input.mousePosition - dragMouse;
                    LaptopDesktop.X[dragApp] = Mathf.Clamp(dragX + Mathf.RoundToInt(m.x / size.x * DeskW), LaptopDesktop.MinX, LaptopDesktop.MaxX);
                    LaptopDesktop.Y[dragApp] = Mathf.Clamp(dragY + Mathf.RoundToInt(m.y / size.y * DeskH), LaptopDesktop.MinY, LaptopDesktop.MaxY);
                }
            }

            var avail = 0;
            for (var i = 0; i < LaptopDesktop.Count; i++)
            {
                avail = avail * 31 + (LaptopDesktop.Shown[i] && FbSoftware.Has(Laptop.All[i]) ? 1 : 0) + i;
            }

            if (avail != lastAvail)
            {
                lastAvail = avail;
                if (LaptopDesktop.Snap) { LaptopDesktop.SnapAll(); } // icons saved against the old origin move onto the new grid
                LaptopDesktop.Settle(); // software was installed or removed: icons that appeared must not sit on top of others
            }

            for (var i = 0; i < LaptopDesktop.Count; i++)
            {
                if (icon[i] == null)
                {
                    continue;
                }

                icon[i].IsVisible = !LaptopDesktop.Off && LaptopDesktop.Shown[i] && FbSoftware.Has(Laptop.All[i]);
                icon[i].Position = new Vector2i(LaptopDesktop.X[i] + LaptopLayout.ShiftX, LaptopDesktop.Y[i] + LaptopLayout.ShiftY);
            }
        }
    }
}

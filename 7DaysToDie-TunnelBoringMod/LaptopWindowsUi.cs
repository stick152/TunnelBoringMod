using FieldbookCore;
using System;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The behaviour of the laptop's app windows (win0..5 in windows.xml): placing and scaling them, dragging by the title bar, bringing the one clicked to
    /// the front (the widgets' depth is changed to match), maximize and close. State is in <see cref="LaptopWindows"/>.
    /// </summary>
    internal sealed class LaptopWindowsUi
    {
        private readonly XUi xui;
        private readonly LaptopDesktopUi desk;
        private readonly XUiController[] win = new XUiController[LaptopWindows.Count];
        private readonly XUiController[] bg = new XUiController[LaptopWindows.Count];
        private readonly XUiController[] pan = new XUiController[LaptopWindows.Count];
        private readonly XUiController[] barItem = new XUiController[LaptopWindows.Count];
        private readonly int[] barSlot = { -1, -1, -1, -1, -1, -1, -1, -1 };
        private readonly int[] depthNow = new int[LaptopWindows.Count];
        /// <summary>The laptop's window UI, for the app windows (they ask it to start and end a drag).</summary>
        internal static LaptopWindowsUi Active;

        private readonly Transform shellTr;
        private readonly UIPanel shellPanel;
        private readonly XUiController[] ownBg = new XUiController[LaptopWindows.Count];
        private readonly XUiController[] ownPan = new XUiController[LaptopWindows.Count];
        private int dragWin = -1;
        private int logged;
        private Vector2 dragMouse;
        private float dragX, dragY;

        public LaptopWindowsUi(XUiController root, XUi xui, LaptopDesktopUi desk)
        {
            this.xui = xui;
            this.desk = desk;
            Active = this;
            shellTr = root.ViewComponent != null ? root.ViewComponent.UiTransform : null;
            shellPanel = shellTr != null ? shellTr.GetComponent<UIPanel>() : null;
            for (var i = 0; i < LaptopWindows.Count; i++)
            {
                var a = i;
                win[i] = LaptopFind.Get(root, "win" + i);
                bg[i] = LaptopFind.Get(root, "bgWin" + i);
                pan[i] = LaptopFind.Get(root, "panWin" + i);
                barItem[i] = LaptopFind.Get(root, "barItem" + i);
                depthNow[i] = LaptopWindows.BaseDepth + LaptopWindows.DepthStep * i;
                FrontOnPress(win[i], a);
                var hit = LaptopFind.Get(root, "hitWin" + i);
                if (hit == null)
                {
                    continue;
                }

                hit.OnPress += (_, b) => LaptopWindows.Front(a);
                hit.OnDrag += (_, type, delta) =>
                {
                    if (type == EDragType.DragStart && Input.GetMouseButton(0) && !LaptopWindows.Max[a])
                    {
                        BeginDrag(a);
                    }
                    else if (type == EDragType.DragEnd)
                    {
                        EndDrag();
                    }
                };
            }
        }

        /// <summary>The app's window is being dragged by its title bar (the position follows the mouse in <see cref="Update"/>).</summary>
        public void BeginDrag(int a)
        {
            float x, y;
            LaptopWindows.Place(a, out x, out y);
            LaptopWindows.Front(a);
            dragWin = a;
            dragMouse = Input.mousePosition;
            dragX = x;
            dragY = y;
        }

        public void EndDrag()
        {
            dragWin = -1;
        }

        /// <summary>Apps with a window of their own: that window is moved under the laptop's, placed, scaled and layered like a frame would be. The game puts a window back at its anchor whenever it opens, so this runs every frame.</summary>
        private void PlaceOwnWindows()
        {
            if (shellTr == null)
            {
                return;
            }

            for (var a = 0; a < LaptopWindows.Count; a++)
            {
                var name = Laptop.All[a].WindowName;
                if (name == null)
                {
                    continue;
                }

                var w = xui.GetWindow(name);
                if (w == null || w.UiTransform == null)
                {
                    continue;
                }

                if (ownBg[a] == null && w.Controller != null)
                {
                    ownBg[a] = w.Controller.GetChildById("bgWin");
                    ownPan[a] = w.Controller.GetChildById("panWin");
                    bg[a] = ownBg[a];
                }

                if (!LaptopWindows.Open[a] || LaptopWindows.Min[a])
                {
                    continue;
                }

                var tr = w.UiTransform;
                if (tr.parent != shellTr)
                {
                    tr.SetParent(shellTr, false);
                }

                float x, y;
                LaptopWindows.Place(a, out x, out y);
                var want = new Vector3(x, y, 0f);
                if ((tr.localPosition - want).sqrMagnitude > 0.01f)
                {
                    tr.localPosition = want;
                }

                var sx = LaptopWindows.ScaleX(a);
                var sy = LaptopWindows.ScaleY(a);
                if (Mathf.Abs(tr.localScale.x - sx) > 0.001f || Mathf.Abs(tr.localScale.y - sy) > 0.001f)
                {
                    tr.localScale = new Vector3(sx, sy, 1f);
                }

                SetAlpha(ownBg[a]);
                SetAlpha(ownPan[a]);
                var panel = tr.GetComponent<UIPanel>();
                if (panel != null)
                {
                    ClipToScreen(panel, tr, sx, sy);
                }

                if (panel != null && shellPanel != null)
                {
                    var depth = shellPanel.depth + 1 + LaptopWindows.Order.IndexOf(a);
                    if (panel.depth != depth)
                    {
                        panel.depth = depth;
                    }
                }
            }
        }

        /// <summary>The part of the window that hangs over the laptop's screen is cut off: the panel clips to the screen's rectangle (worked out in the window's own units).</summary>
        private static void ClipToScreen(UIPanel panel, Transform tr, float sx, float sy)
        {
            var left = LaptopWindows.ScreenLeft;
            var right = LaptopWindows.ScreenRight;
            var top = LaptopWindows.BarBottom;
            var bottom = LaptopWindows.BarBottom - LaptopWindows.ScreenHeight;
            var p = tr.localPosition;
            var want = new Vector4(((left + right) / 2f - p.x) / sx, ((top + bottom) / 2f - p.y) / sy, (right - left) / sx, (top - bottom) / sy);
            if (panel.clipping != UIDrawCall.Clipping.SoftClip)
            {
                panel.clipping = UIDrawCall.Clipping.SoftClip;
                panel.clipSoftness = Vector2.zero;
            }

            var have = panel.baseClipRegion;
            if (Mathf.Abs(have.x - want.x) > 0.01f || Mathf.Abs(have.y - want.y) > 0.01f || Mathf.Abs(have.z - want.z) > 0.01f || Mathf.Abs(have.w - want.w) > 0.01f)
            {
                panel.baseClipRegion = want;
            }
        }

        /// <summary>The top panel (taskbar, menus, calendar) is always above every app window.</summary>
        private void RaiseTop()
        {
            var top = xui.GetWindow(LaptopFind.TopWindow);
            var panel = top != null && top.UiTransform != null ? top.UiTransform.GetComponent<UIPanel>() : null;
            if (top != null && top.UiTransform != null && top.UiTransform.parent != shellTr)
            {
                // under the shell's transform, so the top panel gets the same fit and scale as the desktop panel
                top.UiTransform.SetParent(shellTr, false);
                top.UiTransform.localPosition = Vector3.zero;
                top.UiTransform.localScale = Vector3.one;
            }

            if (panel != null && shellPanel != null && panel.depth != shellPanel.depth + 30)
            {
                panel.depth = shellPanel.depth + 30;
            }
        }

        /// <summary>The window's body and panel take the transparency setting.</summary>
        private static void SetAlpha(XUiController c)
        {
            var sp = c != null ? c.ViewComponent as XUiV_Sprite : null;
            if (sp == null)
            {
                return;
            }

            var col = sp.Color;
            var a = LaptopDesktop.WinAlpha / 10f;
            if (Mathf.Abs(col.a - a) > 0.001f)
            {
                sp.Color = new Color(col.r, col.g, col.b, a);
            }
        }

        /// <summary>A press anywhere in the window (its body or any control in it) brings it to the front.</summary>
        private static void FrontOnPress(XUiController c, int a)
        {
            if (c == null)
            {
                return;
            }

            c.OnPress += (_, b) => LaptopWindows.Front(a);
            foreach (var child in c.Children)
            {
                FrontOnPress(child, a);
            }
        }

        private bool ScreenRect(XUiController c, out Rect r)
        {
            r = new Rect();
            if (c == null || c.ViewComponent == null || c.ViewComponent.UiTransform == null)
            {
                return false;
            }

            var b = xui.GetXUiWindowScreenBounds(c.ViewComponent.UiTransform);
            r = new Rect(b.min.x, b.min.y, b.max.x - b.min.x, b.max.y - b.min.y);
            return r.width > 1f && r.height > 1f;
        }

        private static void AddDepth(XUiController c, int delta)
        {
            if (c.ViewComponent != null)
            {
                c.ViewComponent.Depth += delta;
                // the view only copies its depth to the widget when it is built, so the widget gets it here
                var tr = c.ViewComponent.UiTransform;
                var w = tr != null ? tr.GetComponent<UIWidget>() : null;
                if (w != null)
                {
                    w.depth = c.ViewComponent.Depth;
                }
            }

            foreach (var child in c.Children)
            {
                AddDepth(child, delta);
            }
        }

        /// <summary>Every frame while the laptop is open.</summary>
        public void Update()
        {
            float kx, ky;
            var haveUnits = desk.UnitsPerPixel(out kx, out ky);
            if (LaptopWindows.LaterApp >= 0 && Time.frameCount >= LaptopWindows.LaterFrame)
            {
                if (LaptopWindows.Open[LaptopWindows.LaterApp] && !LaptopWindows.Min[LaptopWindows.LaterApp])
                {
                    LaptopWindows.Front(LaptopWindows.LaterApp);
                }

                LaptopWindows.LaterApp = -1;
            }

            if (Input.GetMouseButtonDown(0))
            {
                // a click inside a window brings it to the front (the topmost one under the cursor)
                for (var n = LaptopWindows.Order.Count - 1; n >= 0; n--)
                {
                    Rect r;
                    var a = LaptopWindows.Order[n];
                    if (!LaptopWindows.Open[a] || LaptopWindows.Min[a])
                    {
                        continue;
                    }

                    var got = ScreenRect(bg[a], out r);
                    if (logged < 8)
                    {
                        logged++;
                        Log.Out("[TunnelBoringMod] Laptop click at " + Input.mousePosition + ": window " + a + " rect " + (got ? r.ToString() : "none"));
                    }

                    if (got && r.Contains(Input.mousePosition))
                    {
                        LaptopWindows.Front(a);
                        break;
                    }
                }
            }

            if (dragWin >= 0)
            {
                if (!Input.GetMouseButton(0) || !LaptopWindows.Open[dragWin])
                {
                    dragWin = -1;
                }
                else if (haveUnits)
                {
                    var m = (Vector2)Input.mousePosition - dragMouse;
                    LaptopWindows.X[dragWin] = dragX + m.x * kx;
                    LaptopWindows.Y[dragWin] = dragY + m.y * ky;
                    float x, y;
                    LaptopWindows.Place(dragWin, out x, out y); // kept on the screen
                    LaptopWindows.X[dragWin] = x;
                    LaptopWindows.Y[dragWin] = y;
                }
            }

            PlaceOwnWindows();
            RaiseTop();

            // the app section of the taskbar: the apps that are open or pinned, in the apps' own order, packed from the left
            var slot = 0;
            for (var i = 0; i < LaptopWindows.Count; i++)
            {
                if (!LaptopWindows.Open[i] && !LaptopDesktop.Pinned[i])
                {
                    continue;
                }

                if (barSlot[i] != slot && barItem[i] != null && barItem[i].ViewComponent != null)
                {
                    barItem[i].ViewComponent.Position = new Vector2i(LaptopWindows.BarFirst + LaptopWindows.BarStep * slot, -7);
                    barSlot[i] = slot;
                }

                slot++;
            }

            for (var i = 0; i < LaptopWindows.Count; i++)
            {
                var c = win[i];
                if (c == null || c.ViewComponent == null || !LaptopWindows.Open[i] || LaptopWindows.Min[i])
                {
                    continue;
                }

                float x, y;
                LaptopWindows.Place(i, out x, out y);
                c.ViewComponent.Position = new Vector2i(Mathf.RoundToInt(x), Mathf.RoundToInt(y));
                var tr = c.ViewComponent.UiTransform;
                if (tr != null)
                {
                    var sx = LaptopWindows.ScaleX(i);
                    var sy = LaptopWindows.ScaleY(i);
                    if (Mathf.Abs(tr.localScale.x - sx) > 0.001f || Mathf.Abs(tr.localScale.y - sy) > 0.001f)
                    {
                        tr.localScale = new Vector3(sx, sy, 1f);
                    }
                }

                SetAlpha(bg[i]);
                SetAlpha(pan[i]);
                var want = LaptopWindows.BaseDepth + LaptopWindows.DepthStep * LaptopWindows.Order.IndexOf(i);
                if (want != depthNow[i])
                {
                    AddDepth(c, want - depthNow[i]);
                    depthNow[i] = want;
                }
            }
        }
    }
}

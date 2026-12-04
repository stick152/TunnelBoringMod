using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Brings the laptop closer to the player's eye and back: the mouse wheel on the desktop (anywhere but the terminal map, which zooms itself) scales the whole laptop
    /// window about its middle, and the held laptop model, which is fitted to that window, follows. 1 is the furthest (the size the laptop opened at); the closest is where
    /// the window fills the screen.
    /// </summary>
    internal static class LaptopZoom
    {
        /// <summary>1 = as far as the laptop goes; larger is closer.</summary>
        public static float Factor = 1f;

        private const float Step = 1.1f;
        private const float WindowW = 720f, WindowH = 606f; // the window's own size (windows.xml), for scaling it about its middle
        private static Transform seen;
        private static Vector3 basePos;

        public static void Tick(XUi xui, bool overMap)
        {
            var win = xui != null ? xui.GetWindow("windowTbmLaptop") : null;
            var tr = win != null ? win.UiTransform : null;
            if (tr == null)
            {
                return;
            }

            if (tr != seen)
            {
                seen = tr;
                basePos = tr.localPosition;
                tr.localScale = Vector3.one;
                Factor = Mathf.Max(1f, Factor);
            }

            var wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f && !overMap)
            {
                Factor *= wheel > 0f ? Step : 1f / Step;
            }

            // the closest: the window (with its frame) still fits the screen
            var max = 1f;
            var refT = Find(tr, "fitRef");
            if (refT != null)
            {
                var b = xui.GetXUiWindowScreenBounds(refT);
                var now = Mathf.Max(0.01f, tr.localScale.x);
                if (b.size.x > 20f && b.size.y > 20f)
                {
                    max = Mathf.Max(1f, Mathf.Min(0.97f * Screen.height / (b.size.y / now), 0.97f * Screen.width / (b.size.x / now)));
                }
            }

            Factor = Mathf.Clamp(Factor, 1f, max);
            if (Mathf.Abs(tr.localScale.x - Factor) > 0.001f)
            {
                tr.localScale = new Vector3(Factor, Factor, 1f);
            }

            // scaled about the window's top left corner, so move it to keep the middle where it was
            var pos = basePos + new Vector3(-WindowW * 0.5f * (Factor - 1f), WindowH * 0.5f * (Factor - 1f), 0f);
            if ((tr.localPosition - pos).sqrMagnitude > 0.01f)
            {
                tr.localPosition = pos;
            }
        }

        private static Transform Find(Transform t, string name)
        {
            if (t.name == name)
            {
                return t;
            }

            for (var i = 0; i < t.childCount; i++)
            {
                var r = Find(t.GetChild(i), name);
                if (r != null)
                {
                    return r;
                }
            }

            return null;
        }
    }
}

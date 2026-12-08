using HarmonyLib;
using UnityEngine;

namespace FieldbookCore
{
    /// <summary>
    /// The game works out a view's rectangle (<c>XUiView.GetXUiRect</c>) by adding up the local positions of its parents, which is only right while no
    /// parent is scaled. The laptop's app windows are scaled (fitted to the screen, or maximized), so a combo box inside one read the mouse against a
    /// rectangle in the wrong place and its value jumped. For views with a scaled parent the rectangle is worked out from the real transform instead.
    /// </summary>
    [HarmonyPatch(typeof(XUiView), nameof(XUiView.GetXUiRect), new[] { typeof(Vector2) })]
    public static class ScaledWindowRectPatch
    {
        private static bool InAppWindow(XUiView v)
        {
            for (var c = v.controller; c != null; c = c.Parent)
            {
                var tr = c.ViewComponent != null ? c.ViewComponent.UiTransform : null;
                if (tr != null && (Mathf.Abs(tr.localScale.x - 1f) > 0.001f || Mathf.Abs(tr.localScale.y - 1f) > 0.001f))
                {
                    return true;
                }
            }

            return false;
        }

        public static void Postfix(XUiView __instance, Vector2 _padding, ref Rect __result)
        {
            try
            {
                var tr = __instance.UiTransform;
                var cam = __instance.xui != null && __instance.xui.playerUI != null ? __instance.xui.playerUI.camera : null;
                if (tr == null || cam == null || !InAppWindow(__instance))
                {
                    return;
                }

                var size = __instance.Size.AsVector2() + 2f * _padding;
                var topLeft = tr.TransformPoint(new Vector3(-_padding.x, _padding.y, 0f));
                var bottomRight = tr.TransformPoint(new Vector3(-_padding.x + size.x, _padding.y - size.y, 0f));
                var a = cam.WorldToScreenPoint(topLeft);
                var b = cam.WorldToScreenPoint(bottomRight);
                var xa = __instance.xui.TranslateScreenVectorToXuiVector(new Vector2(a.x, a.y));
                var xb = __instance.xui.TranslateScreenVectorToXuiVector(new Vector2(b.x, b.y));
                __result = new Rect(xa.x, xb.y, xb.x - xa.x, xa.y - xb.y);
            }
            catch (System.Exception)
            {
                // keep the game's own rectangle
            }
        }
    }
}

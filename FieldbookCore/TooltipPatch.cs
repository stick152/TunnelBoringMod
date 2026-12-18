using HarmonyLib;
using UnityEngine;

namespace FieldbookCore
{
    /// <summary>
    /// The game's hover tooltip is one shared window that stays up while the pointer rests on a control. For controls of the laptop apps (window groups that
    /// start with "tbm", "fb" or "sample"; no vanilla group does) the Settings choice <see cref="LaptopDesktop.TipMode"/> applies: off, or gone after a few seconds.
    /// The game only fires OnHover when the hover state changes, so a tooltip cleared here does not return until the pointer leaves the control and comes back.
    /// </summary>
    internal static class TooltipRules
    {
        /// <summary>Seconds a tooltip stays for each <see cref="LaptopDesktop.TipMode"/>: 0 = off (never shown), 1 to 3 = timeout, 4 = stays (the game's own behaviour).</summary>
        public static readonly float[] Seconds = { 0f, 3f, 6f, 10f, 0f };

        public static bool Armed;
        public static bool OursShown;   // the pointer rests on a control of the laptop apps: the tooltip window is scaled with the Window size setting
        public static float ShownAt;

        public static bool Ours(XUiView v)
        {
            var group = v != null && v.controller != null && v.controller.WindowGroup != null ? v.controller.WindowGroup.Id : null;
            return group != null && (group.StartsWith("tbm") || group.StartsWith("fb") || group.StartsWith("sample"));
        }
    }

    [HarmonyPatch(typeof(XUiView), nameof(XUiView.OnHover))]
    public static class TooltipHoverPatch
    {
        public static void Postfix(XUiView __instance, bool _isOver)
        {
            try
            {
                TooltipRules.Armed = false;
                TooltipRules.OursShown = false;
                if (!_isOver || !TooltipRules.Ours(__instance))
                {
                    return;
                }

                var tip = __instance.xui != null ? __instance.xui.ToolTipWindow : null;
                if (tip == null)
                {
                    return;
                }

                TooltipRules.OursShown = true;
                var mode = LaptopDesktop.TipMode;
                TooltipRules.Armed = mode < 4;   // off (0) clears at the next update, the others once their time is up
                TooltipRules.ShownAt = Time.unscaledTime;
            }
            catch (System.Exception e)
            {
                Log.Out("Tooltip hover patch: " + e.Message);
            }
        }
    }

    [HarmonyPatch(typeof(XUiC_ToolTip), nameof(XUiC_ToolTip.Update))]
    public static class TooltipTimeoutPatch
    {
        // the game creates more than one tooltip window (the log showed two, updated in turn, one holding the text), so every one seen is cleared together
        private static readonly System.Collections.Generic.List<XUiC_ToolTip> Seen = new System.Collections.Generic.List<XUiC_ToolTip>();

        public static void Postfix(XUiC_ToolTip __instance)
        {
            if (!Seen.Contains(__instance))
            {
                Seen.Add(__instance);
            }

            // the window grows or shrinks about its top-left corner (where the game puts it at the pointer); other tooltips keep the game's size
            var tr = __instance.ViewComponent != null ? __instance.ViewComponent.UiTransform : null;
            if (tr != null)
            {
                var s = TooltipRules.OursShown ? LaptopWindows.SizeMult[LaptopWindows.SizeStep] : 1f;
                if (Mathf.Abs(tr.localScale.x - s) > 0.001f)
                {
                    tr.localScale = new Vector3(s, s, 1f);
                }

                // the game's edge check works with the unscaled width: pull a bigger tooltip back in from the right edge
                if (s > 1f && __instance.ToolTip != "")
                {
                    var border = __instance.GetChildById("sprBackgroundBorder");
                    var half = __instance.xui.GetXUiScreenSize() / 2;
                    if (border != null && border.ViewComponent != null)
                    {
                        var over = __instance.ViewComponent.Position.x + (int)(border.ViewComponent.Size.x * s) - half.x;
                        if (over > 0)
                        {
                            __instance.ViewComponent.Position -= new Vector2i(over, 0);
                        }
                    }
                }
            }

            if (!TooltipRules.Armed)
            {
                return;
            }

            var mode = LaptopDesktop.TipMode;
            if (mode > 3 || Time.unscaledTime - TooltipRules.ShownAt < TooltipRules.Seconds[mode])
            {
                return;
            }

            TooltipRules.Armed = false;
            foreach (var tip in Seen)
            {
                if (tip != null)
                {
                    tip.ToolTip = "";
                }
            }
        }
    }
}

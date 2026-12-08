using System;
using System.Reflection;
using UnityEngine;

namespace FieldbookCore
{
    /// <summary>
    /// Click-and-hold on the arrows of the mod's number steppers, for every window and app that has them (the carrier panel, the diggers panel, the laptop's
    /// own pages, the settings page). The game's arrows report one press only, so this polls the cursor each frame: mouse (or controller cursor) left button held
    /// on an arrow, or the controller's right stick held left or right while a stepper is selected. It repeats faster the longer it is held. Any window that
    /// has steppers calls <see cref="Tick"/> from its Update; more than one call in a frame does nothing extra. It only acts on steppers inside our own
    /// windows, never on the game's.
    /// </summary>
    public static class HoldRepeater
    {
        private static bool holdLogged;
        private static XUiC_ComboBoxInt heldBox;
        private static bool heldForward;
        private static bool holding;
        private static float heldTime;
        private static float heldNext;
        private static int lastFrame = -1;
        private static float missLoggedAt = -10f;

        private static MethodInfo FindMethod(Type type, string name)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (m != null)
                {
                    return m;
                }
            }

            return null;
        }

        private static readonly System.Collections.Generic.List<Func<XUiController, bool>> owners = new System.Collections.Generic.List<Func<XUiController, bool>>();

        /// <summary>
        /// A child mod says which of its controllers are its own windows (the laptop, the carrier window, the help window...). Hold-repeat only acts on
        /// steppers inside one of these, never on the game's own.
        /// </summary>
        public static void RegisterOwner(Func<XUiController, bool> isOurs)
        {
            if (isOurs != null && !owners.Contains(isOurs))
            {
                owners.Add(isOurs);
            }
        }

        /// <summary>Is the stepper inside a window that a child registered as its own.</summary>
        private static bool Ours(XUiController box)
        {
            for (var c = box; c != null; c = c.Parent)
            {
                for (var i = 0; i < owners.Count; i++)
                {
                    if (owners[i](c))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool Under(XUiController part, GameObject hovered)
        {
            if (part == null || part.ViewComponent == null || part.ViewComponent.UiTransform == null || hovered == null)
            {
                return false;
            }

            var root = part.ViewComponent.UiTransform;
            for (var t = hovered.transform; t != null; t = t.parent)
            {
                if (t == root)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The number stepper under the mouse (and which arrow). The cursor controller's target goes stale while the mouse is used, so this asks NGUI what is hovered.</summary>
        private static XUiC_ComboBoxInt StepperUnderCursor(XUi xui, out int arrow)
        {
            arrow = 0;
            var hovered = UICamera.hoveredObject;
            if (hovered != null)
            {
                foreach (var box in xui.GetChildrenByType<XUiC_ComboBoxInt>())
                {
                    if (!Ours(box))
                    {
                        continue;
                    }

                    if (Under(box.GetChildById("forward"), hovered))
                    {
                        arrow = 1;
                        return box;
                    }

                    if (Under(box.GetChildById("back"), hovered))
                    {
                        arrow = -1;
                        return box;
                    }

                    if (Under(box, hovered))
                    {
                        return box;
                    }
                }
            }

            var target = xui.playerUI.CursorController.CurrentTarget;
            var c = target != null ? target.Controller : null;
            for (var depth = 0; c != null && depth < 8; depth++, c = c.Parent)
            {
                var candidate = c as XUiC_ComboBoxInt;
                if (candidate != null && Ours(candidate) && hovered == null)
                {
                    return candidate; // controller cursor
                }
            }

            LogMiss(xui, arrow, "no stepper under the mouse; hovered " + (hovered == null ? "none" : hovered.name));
            return null;
        }

        /// <summary>While the left button is held on something that looks like an arrow, say why no stepper was found (at most every 3 seconds).</summary>
        private static void LogMiss(XUi xui, int arrow, string why)
        {
            if (Time.time - missLoggedAt < 3f || !(Input.GetMouseButton(0) || xui.playerUI.CursorController.GetMouseButton(UICamera.MouseButton.LeftButton)))
            {
                return;
            }

            missLoggedAt = Time.time;
            Log.Out("[" + Kernel.ModId + "] Hold-repeat: " + why);
        }

        /// <summary>Call from a window's Update while it is on show.</summary>
        public static void Tick(XUi xui, float dt)
        {
            if (Time.frameCount == lastFrame)
            {
                return;
            }

            lastFrame = Time.frameCount;
            var cursor = xui.playerUI.CursorController;
            int arrow;
            var box = StepperUnderCursor(xui, out arrow);
            var dir = 0;
            if (box != null)
            {
                if (arrow != 0 && (Input.GetMouseButton(0) || cursor.GetMouseButton(UICamera.MouseButton.LeftButton)))
                {
                    dir = arrow;
                }
                else
                {
                    var gui = xui.playerUI.playerInput.GUIActions;
                    if (gui.CameraRight.IsPressed && !gui.CameraLeft.IsPressed)
                    {
                        dir = 1;
                    }
                    else if (gui.CameraLeft.IsPressed && !gui.CameraRight.IsPressed)
                    {
                        dir = -1;
                    }
                }
            }

            if (dir == 0)
            {
                holding = false;
                heldBox = null;
                return;
            }

            var forward = dir > 0;
            if (!holding || heldBox != box || heldForward != forward)
            {
                holding = true;
                heldBox = box;
                heldForward = forward;
                heldTime = 0f;
                heldNext = 0f;
                return;
            }

            heldTime += dt;
            if (heldTime < 0.4f)
            {
                return;
            }

            heldNext -= dt;
            if (heldNext > 0f)
            {
                return;
            }

            heldNext = 0.08f;
            var calls = heldTime < 1.5f ? 1 : heldTime < 3f ? 3 : 10;
            var method = FindMethod(box.GetType(), forward ? "TryPageUp" : "TryPageDown");
            if (!holdLogged)
            {
                holdLogged = true;
                Log.Out("[" + Kernel.ModId + "] Hold-repeat on " + box.GetType().Name + ", method " + (method == null ? "NOT FOUND" : method.DeclaringType.Name + "." + method.Name));
            }

            try
            {
                for (var i = 0; method != null && i < calls; i++)
                {
                    method.Invoke(box, null);
                }

                box.UpdateLabel(); // a held repeat skips the normal press path, so redraw the number ourselves
                box.IsDirty = true;
            }
            catch (Exception ex)
            {
                Log.Warning("[" + Kernel.ModId + "] Hold-repeat failed: " + ex.Message);
            }
        }
    }
}

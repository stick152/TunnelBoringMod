using System;
using System.Reflection;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the machine panels share (the carrier panel and the shaft digger panel): finding combo boxes and buttons by id, the press-again-to-confirm
    /// rule, a status line, and hold-repeat on the number steppers (mouse hold on an arrow, or the controller's right stick).
    /// </summary>
    public abstract class TbmPanelBase : XUiController
    {
        /// <summary>The line the panel shows under its buttons.</summary>
        protected string status = "";

        private string armedKey = "";
        private float armedUntil;

        /// <summary>With "confirm" on, the first press only arms the action (and says so); a second press within five seconds does it.</summary>
        protected bool Confirmed(string key, string what)
        {
            GlobalSettings.EnsureLoaded();
            if (!GlobalSettings.Confirm)
            {
                return true;
            }

            if (armedKey == key && Time.time < armedUntil)
            {
                armedKey = "";
                return true;
            }

            armedKey = key;
            armedUntil = Time.time + 5f;
            status = "Press again within 5 s to confirm: " + what + ".";
            RefreshBindings();
            return false;
        }

        protected XUiC_ComboBoxList<string> List(string name)
        {
            return (XUiC_ComboBoxList<string>)GetChildById(name);
        }

        protected XUiC_ComboBoxInt Int(string name)
        {
            return (XUiC_ComboBoxInt)GetChildById(name);
        }

        protected void Hook(string name, Action action)
        {
            var b = GetChildById(name) as XUiC_SimpleButton;
            if (b != null) // the panel inside the laptop has no CLOSE button
            {
                b.OnPressed += (_, _2) => action();
            }
        }

        // ---- hold repeat on the number steppers ----

        /// <summary>The ids of the number steppers that repeat while an arrow is held.</summary>
        protected abstract string[] HoldBoxIds { get; }

        private bool holdLogged;
        private XUiC_ComboBoxInt heldBox;
        private bool heldForward;
        private bool holding;
        private float heldTime;
        private float heldNext;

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

        /// <summary>The number stepper under the cursor (and which arrow, if the cursor is on one), found by walking up from the hovered view.</summary>
        private XUiC_ComboBoxInt StepperUnderCursor(out int arrow)
        {
            arrow = 0;
            var target = xui.playerUI.CursorController.CurrentTarget;
            var c = target != null ? target.Controller : null;
            for (var depth = 0; c != null && depth < 8; depth++, c = c.Parent)
            {
                var id = c.ViewComponent != null ? c.ViewComponent.ID : "";
                if (id == "forward")
                {
                    arrow = 1;
                }
                else if (id == "back")
                {
                    arrow = -1;
                }

                var candidate = c as XUiC_ComboBoxInt;
                if (candidate != null)
                {
                    foreach (var name in HoldBoxIds)
                    {
                        if (GetChildById(name) == candidate)
                        {
                            return candidate;
                        }
                    }

                    return null;
                }
            }

            return null;
        }

        /// <summary>
        /// Hold repeat for the number steppers. Mouse (or controller cursor): hold the left button on an arrow. Controller
        /// navigation: hold the right stick left/right while the stepper is selected. Faster the longer it is held.
        /// </summary>
        protected void HoldRepeat(float dt)
        {
            var cursor = xui.playerUI.CursorController;
            int arrow;
            var box = StepperUnderCursor(out arrow);
            var dir = 0;
            if (box != null)
            {
                if (arrow != 0 && cursor.GetMouseButton(UICamera.MouseButton.LeftButton))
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
                Log.Out("[" + TunnelBoringModApi.ModId + "] Hold-repeat on " + box.GetType().Name + ", method " + (method == null ? "NOT FOUND" : method.DeclaringType.Name + "." + method.Name));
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
                Log.Warning("[" + TunnelBoringModApi.ModId + "] Hold-repeat failed: " + ex.Message);
            }
        }
    }
}

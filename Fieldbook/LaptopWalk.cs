using HarmonyLib;
using FieldbookCore;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>
    /// Slow walking and turning while the laptop is open. The open laptop is a modal window, so the game's PlayerMoveController zeroes the movement every frame;
    /// this runs after it and feeds the player's own movement input instead. Keyboard: W/S walk, A/D turn (no strafe).
    /// Controller: the right stick, up/down walks, left/right turns. Walking only, never sprinting. Not while a text field has the keyboard.
    /// </summary>
    [HarmonyPatch(typeof(PlayerMoveController), nameof(PlayerMoveController.Update))]
    internal static class LaptopWalk
    {
        private const float WalkSpeed = 0.35f;   // fraction of full walking input
        private const float TurnRate = 90f;      // degrees per second at full key or stick

        private static void Postfix(PlayerMoveController __instance)
        {
            var me = __instance.entityPlayerLocal;
            if (me == null || me.IsDead() || me.AttachedToEntity != null || !Laptop.IsOpen(me.PlayerUI) || !Laptop.Holds(me))
            {
                return;
            }

            // The game does not read the sprint key while a modal window is open, so a sprint that was on when the laptop opened would stay on: walking only.
            me.movementInput.running = false;
            float fwd = 0f, turn = 0f, yaw = 0f;
            if (!LaptopZoom.TextActive())
            {
                fwd += (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
                turn += (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
            }

            var pad = InControl.InputManager.ActiveDevice;
            if (pad != null && !LaptopZoom.OverMap && !RowList.PointerOver)
            {
                var y = pad.RightStickY.Value;
                var x = pad.RightStickX.Value;
                fwd += Mathf.Abs(y) > 0.2f ? y : 0f;
                turn += Mathf.Abs(x) > 0.2f ? x : 0f;
            }

            fwd = Mathf.Clamp(fwd, -1f, 1f);
            turn = Mathf.Clamp(turn, -1f, 1f);
            yaw += turn * TurnRate * Time.unscaledDeltaTime;
            if (fwd == 0f && yaw == 0f)
            {
                return;
            }

            var mi = me.movementInput;
            mi.moveForward = fwd * WalkSpeed;
            mi.rotation.y += yaw;
            me.MoveByInput();
        }
    }
}

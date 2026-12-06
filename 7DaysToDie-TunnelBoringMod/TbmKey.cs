using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// While riding a carrier, one key opens (and closes) the TBM window, so the program can be checked and changed without getting off. The key is
    /// P by default (the X button on a controller) (<c>tbm key &lt;name&gt;</c> changes it for the session).
    /// </summary>
    public static class TbmKey
    {
        public static KeyCode Key = KeyCode.P;

        /// <summary>Backspace as a cancel key (survey flight, drone lane, plan placement): not while a text field has the keyboard, where it only deletes a letter (the laptop's search box).</summary>
        public static bool BackspacePressed()
        {
            if (!Input.GetKeyDown(KeyCode.Backspace))
            {
                return false;
            }

            var me = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() as EntityPlayerLocal : null;
            var ui = me != null ? LocalPlayerUI.GetUIForPlayer(me) : null;
            return ui == null || !ui.windowManager.IsInputActive();
        }
    }

    [HarmonyPatch(typeof(EntityPlayerLocal), "Update")]
    public static class TbmKeyPatch
    {
        public static void Postfix(EntityPlayerLocal __instance)
        {
            if (!Input.GetKeyDown(TbmKey.Key) && !InControl.InputManager.ActiveDevice.Action3.WasPressed)
            {
                return;
            }

            var vehicle = __instance.AttachedToEntity as EntityVehicle;
            var remote = (EntityVehicle)null; // the map opens a carrier's window itself (CarrierMarks.Tick), as this update does not see the keys there

            if (!CarrierInfo.IsCarrier(vehicle))
            {
                return;
            }

            var ui = LocalPlayerUI.GetUIForPlayer(__instance);
            if (ui == null || ui.windowManager.IsInputActive())
            {
                return; // typing in a text field
            }

            if (ui.windowManager.IsWindowOpen(XUiC_TbmUnit.Group))
            {
                ui.windowManager.Close(XUiC_TbmUnit.Group);
                return;
            }

            if (ui.windowManager.IsWindowOpen(XUiC_TbmLaptop.Group))
            {
                ui.windowManager.Close(XUiC_TbmLaptop.Group); // the key toggles the laptop it opened
                return;
            }

            if (remote == null && ui.windowManager.IsModalWindowOpen())
            {
                return; // the map is itself a modal window, which must not stop the remote window
            }

            XUiC_TbmLaptop.OpenCarrierPanel(__instance, vehicle.entityId);
        }
    }
}

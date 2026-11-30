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
            if (!CarrierInfo.IsCarrier(vehicle))
            {
                return;
            }

            var ui = LocalPlayerUI.GetUIForPlayer(__instance);
            if (ui == null || ui.windowManager.IsInputActive())
            {
                return; // typing in a text field
            }

            if (ui.windowManager.IsWindowOpen("tbmWindow"))
            {
                ui.windowManager.Close("tbmWindow");
                return;
            }

            if (ui.windowManager.IsModalWindowOpen())
            {
                return;
            }

            XUiC_TbmWindow.OpenCarrier(__instance, vehicle);
        }
    }
}

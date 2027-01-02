using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Experiment: a first-person-looking camera in the vanilla vehicles, with the player staying in the third-person
    /// state (so the model sits on the vehicle and animates as usual). The game's own zoom (the mouse wheel while
    /// driving, EntityVehicle.cameraDistScale, 0.3 to 1.2) pulls the third-person camera in toward the vehicle; with
    /// this on, zooming fully in slides the camera on to the player's head, just in front of the eyes. Off by default:
    /// "tbm vehiclefp on".
    /// </summary>
    public static class VehicleView
    {
        public static bool Enabled;
        /// <summary>Metres from the head bone to the camera: up, and forward along the view direction.</summary>
        public static float Up = 0.08f;
        public static float Forward = 0.2f;

        public const float FullyIn = 0.3f;   // the game's smallest zoom scale
        public const float BlendFrom = 0.5f; // from this scale in, the camera slides toward the eyes

        /// <summary>How far toward the eye point the camera is (0 = the game's third person, 1 = at the eyes) for a zoom scale.</summary>
        public static float Blend(float zoomScale)
        {
            return Mathf.Clamp01((BlendFrom - zoomScale) / (BlendFrom - FullyIn));
        }

        public static string Command(System.Collections.Generic.List<string> p)
        {
            var arg = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            float v;
            if (arg == "on") Enabled = true;
            else if (arg == "off") Enabled = false;
            else if ((arg == "up" || arg == "down" || arg == "fwd" || arg == "back") && p.Count > 2 &&
                     float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                if (arg == "up") Up = v;
                else if (arg == "down") Up = -v;
                else if (arg == "fwd") Forward = v;
                else Forward = -v;
            }
            else if (arg == "reset") { Up = 0.08f; Forward = 0.2f; }

            return "Vehicle eye camera: " + (Enabled ? "on" : "off") + ", camera " + Up.ToString("0.00") + " m above and " + Forward.ToString("0.00") +
                   " m in front of the head bone. While driving, scroll the mouse wheel to zoom fully in (zoom scale now " + EntityVehicle.cameraDistScale.ToString("0.00") +
                   ", fully in is 0.30). Usage: tbm vehiclefp <on|off|up <m>|down <m>|fwd <m>|back <m>|reset>";
        }
    }

    /// <summary>
    /// After the third-person camera has placed itself (vp_FPCamera.LateUpdate), slide it onto the player's head
    /// by how far the vehicle zoom is in. Position only: the rotation (look at the player) is the game's own.
    /// </summary>
    [HarmonyPatch(typeof(vp_FPCamera), "LateUpdate")]
    public static class VehicleViewCameraPatch
    {
        public static void Postfix(vp_FPCamera __instance)
        {
            var world = GameManager.Instance.World;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            if (player == null || player.vp_FPCamera != __instance || player.bFirstPersonView)
            {
                return;
            }

            float blend;
            if (player.AttachedToEntity is ChairSeat)
            {
                blend = Mathf.Clamp01((ChairSpike.EyeFrom - ChairSpike.CameraBack) / (ChairSpike.EyeFrom - ChairSpike.CameraNear)); // a chair has it without the setting
            }
            else if (VehicleView.Enabled && player.AttachedToEntity is EntityVehicle)
            {
                blend = VehicleView.Blend(EntityVehicle.cameraDistScale);
            }
            else
            {
                return;
            }

            if (blend <= 0f || player.emodel == null)
            {
                return;
            }

            var eye = player.emodel.GetHeadPosition() - Origin.position; // the head bone's Unity position
            var camera = __instance.Transform;
            var target = eye + camera.forward * VehicleView.Forward + Vector3.up * VehicleView.Up;
            camera.position = Vector3.Lerp(camera.position, target, blend);
        }
    }
}

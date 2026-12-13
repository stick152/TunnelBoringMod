using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Experiment: first-person view while driving the vanilla vehicles. Off by default; "tbm vehiclefp on".
    /// The game forces third person on every mount (EntityPlayerLocal.AttachToEntity) and ignores the camera key while
    /// attached; vp_FPCamera does have a first-person branch for Driving.Active, which uses DrivingPosition (vehicle
    /// origin + 1.8 m up, set in EntityVehicle.GetCameraOffset). We switch to first person after the mount, let the
    /// camera key toggle the view while driving, and nudge DrivingPosition by an adjustable offset.
    /// </summary>
    public static class VehicleView
    {
        public static bool Enabled;
        /// <summary>Metres added to the default eye point (vehicle origin + 1.8 up): up, and forward along the vehicle.</summary>
        public static float Up;
        public static float Forward;

        public static string Command(System.Collections.Generic.List<string> p)
        {
            var arg = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            float v;
            if (arg == "on") Enabled = true;
            else if (arg == "off") Enabled = false;
            else if ((arg == "up" || arg == "fwd") && p.Count > 2 &&
                     float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                if (arg == "up") Up = v; else Forward = v;
            }
            else if (arg == "reset") { Up = 0f; Forward = 0f; }
            else if (arg == "now" || arg == "toggle")
            {
                var me = GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
                if (me == null) return "No player.";
                var wasFp = me.bFirstPersonView;
                me.SetFirstPersonView(!wasFp, true);
                return "Forced view: first person " + wasFp + " -> " + me.bFirstPersonView + " (attached to " + (me.AttachedToEntity != null ? me.AttachedToEntity.GetType().Name : "nothing") + ").";
            }

            return "Vehicle first person: " + (Enabled ? "on" : "off") + ", eye offset up " + Up.ToString("0.00") + " m, forward " +
                   Forward.ToString("0.00") + " m (from vehicle origin + 1.8 m). Applies on the next mount; the camera key toggles the view while driving. " +
                   "Usage: tbm vehiclefp <on|off|up <m>|fwd <m>|reset>";
        }
    }

    [HarmonyPatch(typeof(EntityPlayerLocal), nameof(EntityPlayerLocal.AttachToEntity))]
    public static class VehicleViewAttachPatch
    {
        public static void Postfix(EntityPlayerLocal __instance, Entity _other, int __result)
        {
            Tbm.Log.Out("VehicleView: AttachToEntity " + _other.GetType().Name + " slot " + __result + ", enabled " + VehicleView.Enabled);
            if (VehicleView.Enabled && __result >= 0 && _other is EntityVehicle)
            {
                __instance.SetFirstPersonView(true, false);
                Tbm.Log.Out("VehicleView: switched to first person, bFirstPersonView=" + __instance.bFirstPersonView);
            }
        }
    }

    [HarmonyPatch(typeof(EntityPlayerLocal), nameof(EntityPlayerLocal.Detach))]
    public static class VehicleViewDetachLogPatch
    {
        public static void Prefix(EntityPlayerLocal __instance)
        {
            if (VehicleView.Enabled && __instance.AttachedToEntity != null)
            {
                Tbm.Log.Out("VehicleView: Detach from " + __instance.AttachedToEntity.GetType().Name + ", first person " + __instance.bFirstPersonView + "\n" + System.Environment.StackTrace);
            }
        }
    }

    [HarmonyPatch(typeof(EntityPlayerLocal), nameof(EntityPlayerLocal.SwitchFirstPersonViewFromInput))]
    public static class VehicleViewToggleKeyPatch
    {
        public static bool Prefix(EntityPlayerLocal __instance)
        {
            if (!VehicleView.Enabled || !(__instance.AttachedToEntity is EntityVehicle))
            {
                return true;
            }

            __instance.SetFirstPersonView(!__instance.bFirstPersonView, true);
            Tbm.Log.Out("VehicleView: camera key while driving, first person now " + __instance.bFirstPersonView);
            return false;
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.GetCameraOffset))]
    public static class VehicleViewEyePatch
    {
        public static void Postfix(EntityVehicle __instance)
        {
            if (!VehicleView.Enabled)
            {
                return;
            }

            var player = __instance.GetAttachedPlayerLocal();
            if (player == null || !player.bFirstPersonView || player.vp_FPCamera == null)
            {
                return;
            }

            var fwd = __instance.transform.forward;
            fwd.y = 0f;
            player.vp_FPCamera.DrivingPosition += Vector3.up * VehicleView.Up + fwd.normalized * VehicleView.Forward;
        }
    }
}

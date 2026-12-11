using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Spike: the gyrocopter flies itself while the player sits in the driver's seat. The vanilla vehicle reads its flight from <c>EntityVehicle.movementInput</c> (forward, strafe,
    /// jump = nose up, down = nose down); the game fills that from the player's controls in <c>MoveByAttachedEntity</c> and we overwrite it right after. Why the player must be in
    /// seat 0: the rotor motors only spin while <c>hasDriver</c> is set, and <c>movementInput</c> only exists while a local player is attached.
    /// Controls: holds a heading (or steers at a point) and a height above the ground (looking ahead along the heading so it climbs before a hill). No obstacle avoidance.
    /// Console: <c>tbm gyro auto [metres above ground]</c>, <c>tbm gyro to X Z [metres]</c>, <c>tbm gyro off</c>. Backspace also ends it.
    /// </summary>
    internal static class GyroAuto
    {
        private static int vehicleId = -1;
        private static float heading;        // degrees, 0 = +Z
        private static bool hasPoint;
        private static float pointX, pointZ;
        private static float agl = 40f;      // metres above the highest ground met ahead
        private static float nextLog;
        private const int Mask = 1073807360; // the layers the game's drone movement test uses (terrain, blocks, trees)
        private static float ground, cruiseTop, boost, nextSample; // highest top ahead (cached, sampled four times a second), the held cruise level, the climb added by the nose ray
        private static float trim;       // slow correction of the climb rate, so a steady sag or rise is leaned out

        public static bool Active => vehicleId >= 0;

        public static int VehicleId => vehicleId;

        public const string ModName = "modTbmGyroAutopilot";

        /// <summary>The autopilot mod is installed in this vehicle (its item value holds the installed mods).</summary>
        public static bool Fitted(EntityVehicle v)
        {
            var mods = v != null && v.vehicle != null && v.vehicle.itemValue != null ? v.vehicle.itemValue.modifications : null;
            if (mods == null)
            {
                return false;
            }

            foreach (var m in mods)
            {
                if (m != null && !m.IsEmpty() && m.ItemClass != null && m.ItemClass.GetItemName() == ModName)
                {
                    return true;
                }
            }

            return false;
        }

        public const string RadioName = "modFbRadio"; // the laptop's radio module, which also fits the gyrocopter

        /// <summary>The quality (tier 1 to 6) of the radio module installed in this vehicle, or 0 when there is none.</summary>
        public static int RadioTier(EntityVehicle v)
        {
            var mods = v != null && v.vehicle != null && v.vehicle.itemValue != null ? v.vehicle.itemValue.modifications : null;
            if (mods != null)
            {
                foreach (var m in mods)
                {
                    if (m != null && !m.IsEmpty() && m.ItemClass != null && m.ItemClass.GetItemName() == RadioName)
                    {
                        return Mathf.Clamp((int)m.Quality, 1, 6);
                    }
                }
            }

            return 0;
        }

        /// <summary>P in the driver's seat: engage (holding the heading it has) or switch off. Returns the line to show.</summary>
        public static string Toggle(EntityPlayerLocal player)
        {
            if (Active)
            {
                Stop("switched off");
                return "Autopilot off.";
            }

            return Command(new List<string> { "gyro", "auto" });
        }

        public static string Command(List<string> p)
        {
            var verb = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (verb == "off")
            {
                Stop("switched off");
                return "Autopilot off.";
            }

            var player = GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
            var gyro = player != null ? player.AttachedToEntity as EntityVGyroCopter : null;
            if (gyro == null || gyro.AttachedMainEntity != player)
            {
                return "Sit in the driver's seat of a gyrocopter first (the rotors only run with a driver), get airborne, then tbm gyro auto.";
            }

            if (!Fitted(gyro))
            {
                return "This gyrocopter has no autopilot fitted: craft a Gyrocopter Autopilot and install it in a mod slot.";
            }

            if (verb == "auto")
            {
                if (p.Count > 2 && Num(p[2], out var m))
                {
                    agl = Mathf.Clamp(m, 8f, 200f);
                }

                hasPoint = false;
                heading = gyro.transform.eulerAngles.y;
            }
            else if (verb == "to" && p.Count > 3 && Num(p[2], out pointX) && Num(p[3], out pointZ))
            {
                if (p.Count > 4 && Num(p[4], out var m))
                {
                    agl = Mathf.Clamp(m, 8f, 200f);
                }

                hasPoint = true;
            }
            else
            {
                return "Usage: tbm gyro auto [metres above ground] (holds your heading), tbm gyro to X Z [metres] (flies at the point), tbm gyro off.";
            }

            vehicleId = gyro.entityId;
            trim = 0f;
            cruiseTop = -1f;
            boost = 0f;
            nextSample = 0f;
            return "Autopilot on: " + (hasPoint ? "to " + pointX + " " + pointZ : "heading " + heading.ToString("0") + " deg") + ", " + agl + " m above the ground. Backspace or tbm gyro off ends it.";
        }

        private static bool Num(string s, out float v)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        public static void Stop(string why)
        {
            if (vehicleId >= 0)
            {
                Tbm.Log.Out("Gyro autopilot off: " + why);
            }

            vehicleId = -1;
        }

        /// <summary>Called right after the game has copied the player's controls into the vehicle: replace them with ours.</summary>
        public static void Tick(EntityVehicle v, EntityPlayerLocal player)
        {
            var input = v.movementInput;
            if (vehicleId < 0 || v.entityId != vehicleId || input == null)
            {
                return;
            }

            if (v.AttachedMainEntity != player)
            {
                Stop("player left the driver's seat");
                return;
            }

            if (!Fitted(v))
            {
                Stop("autopilot removed");
                return;
            }

            if (TbmKey.BackspacePressed())
            {
                Stop("Backspace");
                return;
            }

            var world = GameManager.Instance.World;
            var pos = v.position;
            var fwd = v.transform.forward;
            var rb = v.vehicleRB;
            var vel = rb.velocity;
            var yaw = v.transform.eulerAngles.y;
            if (hasPoint)
            {
                var dx = pointX - pos.x;
                var dz = pointZ - pos.z;
                if (dx * dx + dz * dz < 30f * 30f)
                {
                    Stop("arrived");
                    return;
                }

                heading = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            }

            // the highest ground under the machine and ahead along the heading (a hill is met before it is under the nose)
            var hr = heading * Mathf.Deg2Rad;
            var ahead = new Vector2(Mathf.Sin(hr), Mathf.Cos(hr));
            // the highest top (terrain, trees, buildings) in a stretch from a little behind to 140 m ahead (a climb of 4 m/s at 17 m/s needs the room); it is taken up at once and let down slowly,
            // so the gap between two trees does not dip the machine into the next one
            if (Time.time >= nextSample)
            {
                nextSample = Time.time + 0.25f;
                var top = 0f;
                for (var d = -10; d <= 140; d += 15)
                {
                    top = Mathf.Max(top, DroneAvoid.Top(world, pos.x + ahead.x * d, pos.z + ahead.y * d));
                }

                cruiseTop = cruiseTop < 0f || top > cruiseTop ? top : Mathf.Max(top, cruiseTop - 1.5f * 0.25f);
            }

            ground = cruiseTop;

            // the nose ray: something in the way ahead that the heights do not show (an overhang, a wire) raises the level until the way is clear
            var dtime = Time.deltaTime;
            var blocked = Physics.Raycast(pos - Origin.position, fwd, 45f, Mask);
            boost = Mathf.Clamp(boost + (blocked ? 12f : -4f) * dtime, 0f, 40f);

            var here = world.GetHeightAt(pos.x, pos.z);
            var height = pos.y - here;
            var speed = v.vehicle.CurrentForwardVelocity;
            var grounded = height < 2.5f && speed < 0.5f * v.vehicle.VelocityMaxForward;

            // pitch: the height error sets a climb rate, the climb rate error a pitch, and the pitch is reached with the nose up / nose down pulses
            var heightErr = ground + agl + boost - pos.y;
            if (!grounded && Mathf.Abs(heightErr) < 6f && Mathf.Abs(vel.y) < 1.5f)
            {
                trim = Mathf.Clamp(trim + heightErr * 0.02f * dtime, -1.5f, 1.5f); // only while near the level and steady: a big error would wind it up
            }
            else
            {
                trim -= trim * 0.3f * dtime; // otherwise it bleeds away
            }

            var climbWanted = Mathf.Clamp(heightErr * 0.25f + trim, -4f, 4f);
            var pitch = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
            var pitchRate = -v.transform.InverseTransformDirection(rb.angularVelocity).x * Mathf.Rad2Deg; // nose up is positive
            var pitchWanted = Mathf.Clamp((climbWanted - vel.y) * 4f, -12f, 18f);
            var pitchErr = pitchWanted - pitch - 0.25f * pitchRate;

            input.moveForward = 1f;
            input.running = v.vehicle.CanTurbo; // true for the gyrocopter (only the pedals of a minibike switch it off): the vanilla turbo speed cap of 15 m/s, and a speed mod adds to that
            input.moveStrafe = Mathf.Clamp(Mathf.DeltaAngle(yaw, heading) / 25f, -1f, 1f);
            input.jump = !grounded && pitchErr > 1f;
            input.down = !grounded && pitchErr < -1f;

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 1f;
                Tbm.Log.Out($"Gyro auto: y {pos.y:0.0} top-ahead {ground:0.0} boost {boost:0.0} blocked {blocked} agl {height:0.0} climb {vel.y:0.0}/{climbWanted:0.0} trim {trim:0.00} turbo {input.running} pitch {pitch:0.0}/{pitchWanted:0.0} yaw {yaw:0}/{heading:0} fwdSpeed {speed:0.0} grounded {grounded}");
            }
        }
    }

    /// <summary>The key (P, or the controller's D-pad right) in a gyrocopter's driver seat toggles the autopilot. Not X: in the vehicle controls X is pitch up, A is pitch down, Y gets out, B is the inventory, the rest of the D-pad and the bumpers are taken too.</summary>
    [HarmonyPatch(typeof(EntityPlayerLocal), "Update")]
    public static class GyroAutoKeyPatch
    {
        public static void Postfix(EntityPlayerLocal __instance)
        {
            if (!Input.GetKeyDown(TbmKey.Key) && !InControl.InputManager.ActiveDevice.GetControl(InControl.InputControlType.DPadRight).WasPressed)
            {
                return;
            }

            var gyro = __instance.AttachedToEntity as EntityVGyroCopter;
            if (gyro == null || gyro.AttachedMainEntity != __instance)
            {
                return;
            }

            var ui = LocalPlayerUI.GetUIForPlayer(__instance);
            if (ui == null || ui.windowManager.IsInputActive() || ui.windowManager.IsModalWindowOpen())
            {
                return;
            }

            if (!GyroAuto.Fitted(gyro))
            {
                return; // nothing to say to a plain gyrocopter
            }

            GameManager.ShowTooltip(__instance, GyroAuto.Toggle(__instance));
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.MoveByAttachedEntity))]
    public static class GyroAutoPatch
    {
        public static void Postfix(EntityVehicle __instance, EntityPlayerLocal _player)
        {
            if (GyroAuto.Active)
            {
                GyroAuto.Tick(__instance, _player);
            }
        }
    }
}

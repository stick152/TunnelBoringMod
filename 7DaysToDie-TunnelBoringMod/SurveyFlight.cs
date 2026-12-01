using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The survey as a flight: the player is lifted above the corner of the region nearest START and carried along its lanes (one way, then back the other), waiting
    /// where the ground ahead has not loaded yet (which the player's presence also makes the game load) or where the reading has not caught up. The region is read
    /// behind. Backspace cancels: the player goes back to where they were and the survey keeps what was read so far.
    /// </summary>
    public static class SurveyFlight
    {
        private const float PatientFor = 4f;  // seconds the ground ahead may take before the flight goes on regardless
        private const double Budget = 6;      // milliseconds a frame spent reading columns
        private const float LogEvery = 60f;  // seconds between progress lines in the log
        private const double Lag = 24;        // the flight waits when the reading is further behind than this

        public static bool Flying;
        public static bool Enabled = true; // tbm survey flight off: read what is loaded, at once

        private static Plan plan;
        private static EntityPlayerLocal player;
        private static Vector3 homePos, homeRot;
        private static Vector2 savedLimit;
        private static bool limited;
        public static double Along { get { return along; } }
        private static double along;
        private static float altitude, waiting;
        private static bool wasGod;
        private static float aimedYaw;
        private static bool turning;
        private static Vector3 shown, shownVelocity; // where the drone is drawn: the path point, eased so its corners are rounded
        private static float nextLog, started, waitedTotal;

        public static string Start(EntityPlayerLocal who, Plan p, int tier)
        {
            if (Flying)
            {
                return "A survey flight is already under way.";
            }

            var failed = Survey.Begin(p, tier);
            if (failed != null)
            {
                return failed;
            }

            plan = p;
            player = who;
            homePos = who.position;
            homeRot = who.rotation;
            along = 0;
            waiting = 0f;
            altitude = homePos.y + SurveyDrone.Current.Above;
            wasGod = who.IsGodMode.Value;
            who.IsGodMode.Value = true;   // nothing can hurt the player while the flight lasts
            Flying = true;
            started = Time.time;
            nextLog = Time.time + LogEvery;
            waitedTotal = 0f;
            Place(true);
            Remember(wasGod);
            Log.Out($"[{TunnelBoringModApi.ModId}] Survey flight of {p.Name} begins from {homePos}: {Survey.Columns} columns, path {Survey.PathLength:0} m");
            return null;
        }

        public static void Cancel(string why)
        {
            if (Flying)
            {
                Land(why, false);
            }
        }

        /// <summary>Every frame, from the game's update.</summary>
        public static void Tick()
        {
            if (!Flying)
            {
                Recover();
                return;
            }

            if (player == null || player.IsDead() || GameManager.Instance.World == null)
            {
                Flying = false;
                return;
            }

            if (Input.GetKeyDown(KeyCode.Backspace))
            {
                Land("Survey flight cancelled", false);
                return;
            }

            var world = GameManager.Instance.World;

            // ground already surveyed is not flown again: carry on from the next chunk still to read (or to the end when there is none)
            var front = Survey.ReadFront;
            if (front == double.MaxValue)
            {
                along = Mathf.Max((float)along, (float)Survey.PathLength);
            }
            else if (front - along > 100)
            {
                along = front - 30;
                waiting = 0f;
            }

            double x, z;
            var drone = SurveyDrone.Current;
            Survey.PathPoint(along + drone.LookAhead, out x, out z);
            var loaded = along + drone.LookAhead >= Survey.PathLength || world.GetChunkFromWorldPos(new Vector3i((int)x, 64, (int)z)) != null;
            var caughtUp = along - Survey.ReadFront < Lag;
            if ((loaded || waiting > PatientFor) && caughtUp)
            {
                along += drone.Speed * Time.deltaTime;
                waiting = 0f;
            }
            else
            {
                waiting += Time.deltaTime;
                waitedTotal += Time.deltaTime;
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + LogEvery;
                Survey.Checkpoint();
                int left, missing;
                Survey.Progress(out left, out missing);
                Log.Out($"[{TunnelBoringModApi.ModId}] Survey flight: {100 * along / Survey.PathLength:0}% of {Survey.PathLength:0} m flown in {(Time.time - started) / 60f:0.0} min, " +
                    $"{left} chunks to read ({missing} waiting to load), held up {waitedTotal:0} s, altitude {altitude:0} m");
            }

            Survey.ReadUpTo(along + 8, Budget);
            Survey.PathPoint(along, out x, out z);
            if (world.GetChunkFromWorldPos(new Vector3i((int)x, 64, (int)z)) != null)
            {
                altitude = Mathf.Max(altitude, world.GetHeightAt((float)x, (float)z) + drone.Above);
            }

            Place(false);
            Aim();
            if (along >= Survey.PathLength && Survey.ReadFront > Survey.PathLength)
            {
                Land("Survey flight complete", true);
            }
        }

        private static void Place(bool first)
        {
            double x, z, x2, z2;
            Survey.PathPoint(along, out x, out z);
            Survey.PathPoint(along + 4, out x2, out z2);
            var spot = new Vector3((float)x, altitude, (float)z);
            var yaw = Mathf.Atan2((float)(x2 - x), (float)(z2 - z)) * Mathf.Rad2Deg;
            if (first)
            {
                shown = spot;
                shownVelocity = Vector3.zero;
                turning = false;
                aimedYaw = yaw;
                player.TeleportToPosition(spot, false, new Vector3(SurveyDrone.Current.Pitch, yaw, 0f)); // forward along the lane and down
            }
            else
            {
                shown = (spot - shown).sqrMagnitude > 150f * 150f ? spot : Vector3.SmoothDamp(shown, spot, ref shownVelocity, SurveyDrone.Current.Smoothing);
                player.SetPosition(shown);
                player.motion = Vector3.zero;
            }
        }

        /// <summary>Gives the game's own camera the pitch limit, so it stops at the horizon by itself (clamping after the mouse had moved it jittered).
        /// From vp_FPCamera: the view is AngleAxis(-m_Pitch, Vector3.left), a turn of +m_Pitch about +x, so on the camera down is positive (the player's rotation.x has the other sign),
        /// and m_Pitch is clamped to [-Limit.x, -Limit.y]. The camera may look from the horizon (0) down to 90, so Limit.x = PitchUp (0) and Limit.y = PitchDown (-90).</summary>
        private static void LimitCamera(SurveyDrone d)
        {
            var cam = player.vp_FPCamera;
            if (limited || cam == null)
            {
                return;
            }

            savedLimit = cam.RotationPitchLimit;
            cam.RotationPitchLimit = new Vector2(d.PitchUp, d.PitchDown);
            limited = true;
        }

        private static float loggedAt = -100f;

        /// <summary>For finding the camera's own pitch convention: what the camera and the player report, every few seconds.</summary>
        private static void LogCamera(float rotationPitch)
        {
            var cam = player.vp_FPCamera;
            if (cam == null || Time.time - loggedAt < 5f)
            {
                return;
            }

            loggedAt = Time.time;
            Log.Out($"[{TunnelBoringModApi.ModId}] camera pitch {cam.Pitch:F1}, player rotation.x {rotationPitch:F1}, limit {cam.RotationPitchLimit}");
        }

        private static void UnlimitCamera()
        {
            if (limited && player != null && player.vp_FPCamera != null)
            {
                player.vp_FPCamera.RotationPitchLimit = savedLimit;
            }

            limited = false;
        }

        /// <summary>The camera is turned the way the drone travels when it starts and each time the lane turns; between those the viewer looks where they like (setting the view every frame fought the mouse).</summary>
        private static void Aim()
        {
            // the camera is on the drone's underside: it can look anywhere from the horizon down to straight below, and all the way round, but not above the horizon
            var d = SurveyDrone.Current;
            var now = player.rotation;
            LimitCamera(d);
            var pitch = Mathf.Clamp(now.x, d.PitchDown, d.PitchUp);
            if (!Mathf.Approximately(pitch, now.x))
            {
                player.SetRotation(new Vector3(pitch, now.y, now.z));
            }

            double x, z, x2, z2;
            Survey.PathPoint(along, out x, out z);
            Survey.PathPoint(along + 8, out x2, out z2);
            if (Mathf.Abs((float)(x2 - x)) + Mathf.Abs((float)(z2 - z)) < 0.01f)
            {
                return;
            }

            var yaw = Mathf.Atan2((float)(x2 - x), (float)(z2 - z)) * Mathf.Rad2Deg;
            var off = Mathf.Abs(Mathf.DeltaAngle(aimedYaw, yaw));
            if (!turning && off < 30f)
            {
                return;
            }

            // swing round to the new heading at the drone's turn rate, over a second or so, and then leave the view to the viewer again.
            // The camera keeps its own yaw (the mouse adds to it, and the player's rotation follows it), so that is what is turned: teleporting with a rotation each frame
            // set the player's and then the camera put its own back, and the view flashed between the two.
            var cam = player.vp_FPCamera;
            if (!turning && cam != null)
            {
                aimedYaw = cam.Yaw; // begin from where the viewer is looking
            }

            turning = Mathf.Abs(Mathf.DeltaAngle(aimedYaw, yaw)) > 1f;
            aimedYaw = turning ? Mathf.MoveTowardsAngle(aimedYaw, yaw, d.TurnRate * Time.deltaTime) : yaw;
            if (cam != null)
            {
                cam.Yaw = aimedYaw;
            }
            else
            {
                player.TeleportToPosition(shown, false, new Vector3(pitch, aimedYaw, 0f));
            }
        }

        // ---- the way home when the game ends mid-flight: where the flight began is written down, and put back at the next load ----

        private static bool recovered;
        private static float seen = -1f;

        private static string HomeFile()
        {
            return Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.flight.txt");
        }

        private static void Remember(bool god)
        {
            try
            {
                File.WriteAllText(HomeFile(), string.Join(" ", new[]
                {
                    homePos.x.ToString("R", CultureInfo.InvariantCulture), homePos.y.ToString("R", CultureInfo.InvariantCulture), homePos.z.ToString("R", CultureInfo.InvariantCulture),
                    homeRot.x.ToString("R", CultureInfo.InvariantCulture), homeRot.y.ToString("R", CultureInfo.InvariantCulture), homeRot.z.ToString("R", CultureInfo.InvariantCulture),
                    god ? "1" : "0"
                }));
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Survey flight home not written down: {e.Message}");
            }
        }

        private static void Forget()
        {
            try
            {
                File.Delete(HomeFile());
            }
            catch (Exception)
            {
            }
        }

        /// <summary>The world is going away mid-flight (quit to menu or desktop): keep the survey so far; the way home stays on file for the next load.</summary>
        public static void Abandon()
        {
            if (!Flying)
            {
                return;
            }

            Flying = false;
            limited = false;
            try
            {
                Survey.ReadUpTo(along + 8, 500);
                Survey.Finish(plan);
                Log.Out($"[{TunnelBoringModApi.ModId}] Survey flight ended with the world; the survey so far is kept and the player will be sent home at the next load");
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Survey flight not closed: {e.Message}");
            }
        }

        public static void WorldGone()
        {
            recovered = false;
            seen = -1f;
        }

        /// <summary>After a load: if a flight was cut short, send the player back to where it began.</summary>
        private static void Recover()
        {
            if (recovered)
            {
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                seen = -1f;
                return;
            }

            if (seen < 0f)
            {
                seen = Time.time;
                return;
            }

            if (Time.time - seen < 4f)
            {
                return; // let the player settle in first
            }

            recovered = true;
            try
            {
                var path = HomeFile();
                if (!File.Exists(path))
                {
                    return;
                }

                var f = File.ReadAllText(path).Trim().Split(' ');
                File.Delete(path);
                var c = CultureInfo.InvariantCulture;
                me.IsGodMode.Value = f[6] == "1";
                me.TeleportToPosition(new Vector3(float.Parse(f[0], c), float.Parse(f[1], c), float.Parse(f[2], c)), false, new Vector3(float.Parse(f[3], c), float.Parse(f[4], c), float.Parse(f[5], c)));
                GameManager.ShowTooltip(me, "The survey flight was cut short: you are back where it began.");
                Log.Out($"[{TunnelBoringModApi.ModId}] Survey flight cut short: the player is sent back to where it began");
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not send the player home after a survey flight: {e.Message}");
            }
        }

        private static void Land(string why, bool complete)
        {
            Flying = false;
            UnlimitCamera();
            Survey.ReadUpTo(along + 8, 1e9); // what the reading was behind with, before it is counted
            var text = Survey.Finish(plan);
            if (complete)
            {
                Survey.DropEarlier(plan.Id);
            }
            else if (Survey.RestoreEarlier(plan))
            {
                text = "The survey on file before this flight is kept.";
            }

            player.IsGodMode.Value = wasGod;
            player.TeleportToPosition(homePos, false, homeRot);
            Forget();
            GameManager.ShowTooltip(player, why + ". " + text);
            Log.Out($"[{TunnelBoringModApi.ModId}] {why}");
            RouteMap.Invalidate();
        }
    }
}

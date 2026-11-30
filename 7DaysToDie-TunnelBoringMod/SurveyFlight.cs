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
        private const float Speed = 30f;      // metres a second along the path
        private const float Above = 45f;      // metres above the highest ground met so far
        private const float LookAhead = 40f;  // the ground this far ahead must be loaded before the player moves on
        private const float PatientFor = 4f;  // seconds the ground ahead may take before the flight goes on regardless
        private const double Budget = 6;      // milliseconds a frame spent reading columns
        private const double Lag = 24;        // the flight waits when the reading is further behind than this

        public static bool Flying;
        public static bool Enabled = true; // tbm survey flight off: read what is loaded, at once

        private static Plan plan;
        private static EntityPlayerLocal player;
        private static Vector3 homePos, homeRot;
        public static double Along { get { return along; } }
        private static double along;
        private static float altitude, waiting;
        private static bool wasGod;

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
            altitude = homePos.y + Above;
            wasGod = who.IsGodMode.Value;
            who.IsGodMode.Value = true;   // nothing can hurt the player while the flight lasts
            Flying = true;
            Place(true);
            Log.Out($"[{TunnelBoringModApi.ModId}] Survey flight of {p.Name} begins from {homePos}: {Survey.Columns} columns, path {Survey.PathLength:0} m");
            return null;
        }

        public static void Cancel(string why)
        {
            if (Flying)
            {
                Land(why);
            }
        }

        /// <summary>Every frame, from the game's update.</summary>
        public static void Tick()
        {
            if (!Flying)
            {
                return;
            }

            if (player == null || player.IsDead() || GameManager.Instance.World == null)
            {
                Flying = false;
                return;
            }

            if (Input.GetKeyDown(KeyCode.Backspace))
            {
                Land("Survey flight cancelled");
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
            Survey.PathPoint(along + LookAhead, out x, out z);
            var loaded = along + LookAhead >= Survey.PathLength || world.GetChunkFromWorldPos(new Vector3i((int)x, 64, (int)z)) != null;
            var caughtUp = along - Survey.ReadFront < Lag;
            if ((loaded || waiting > PatientFor) && caughtUp)
            {
                along += Speed * Time.deltaTime;
                waiting = 0f;
            }
            else
            {
                waiting += Time.deltaTime;
            }

            Survey.ReadUpTo(along + 8, Budget);
            Survey.PathPoint(along, out x, out z);
            if (world.GetChunkFromWorldPos(new Vector3i((int)x, 64, (int)z)) != null)
            {
                altitude = Mathf.Max(altitude, world.GetHeightAt((float)x, (float)z) + Above);
            }

            Place(false);
            if (along >= Survey.PathLength && Survey.ReadFront > Survey.PathLength)
            {
                Land("Survey flight complete");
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
                player.TeleportToPosition(spot, false, new Vector3(-75f, yaw, 0f)); // looking steeply down, along the lane
            }
            else
            {
                player.SetPosition(spot);
                player.motion = Vector3.zero;
            }
        }

        private static void Land(string why)
        {
            Flying = false;
            Survey.ReadUpTo(along + 8, 1e9); // what the reading was behind with, before it is counted
            var text = Survey.Finish(plan);
            player.IsGodMode.Value = wasGod;
            player.TeleportToPosition(homePos, false, homeRot);
            GameManager.ShowTooltip(player, why + ". " + text);
            Log.Out($"[{TunnelBoringModApi.ModId}] {why}");
            RouteMap.Invalidate();
        }
    }
}

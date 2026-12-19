using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A ground survey can draw zombies (the buried-supplies idea): when a station's read finishes there is a percent chance, the player is warned, and some seconds later the game event
    /// "tbm_survey_ambush" (Mod/Config/gameevents.xml: game-stage scaled sleeper zombies, a wandering horde) is run at the player. Ground only (stations); drones and the gyrocopter do not roll.
    /// Host and single player. A second roll is not taken while one is pending or cooling down.
    /// </summary>
    internal static class SurveyAmbush
    {
        /// <summary>Chance, in percent, that a finished station read draws zombies. 0 turns it off.</summary>
        public static int Percent = 15;

        /// <summary>Seconds between the warning and the zombies.</summary>
        public const float Warning = 15f;

        /// <summary>Seconds after one ambush before the next roll counts.</summary>
        public const float Cooldown = 120f;

        private static float fireAt = -1f;
        private static float quietUntil;

        /// <summary>A station read has finished: roll, and warn when it comes up.</summary>
        public static void Roll(EntityPlayer player, string why)
        {
            if (player == null || Percent <= 0 || fireAt >= 0f || Time.time < quietUntil || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            var roll = Random.Range(0, 100);
            if (roll >= Percent)
            {
                return;
            }

            fireAt = Time.time + Warning;
            Tbm.Log.Out($"Survey ambush: rolled {roll} under {Percent}% after {why}; zombies in {Warning:0} s");
            GameManager.ShowTooltip(player as EntityPlayerLocal, "The survey's noise is drawing attention. Something is coming: get ready (about " + Warning.ToString("0") + " s).");
        }

        public static void Tick()
        {
            if (fireAt < 0f || Time.time < fireAt)
            {
                return;
            }

            fireAt = -1f;
            quietUntil = Time.time + Cooldown;
            var player = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
            if (player == null || player.IsDead())
            {
                return;
            }

            var ok = GameEventManager.Current.HandleAction("tbm_survey_ambush", player, player, false);
            Tbm.Log.Out("Survey ambush: event run " + (ok ? "accepted" : "refused"));
        }
    }
}

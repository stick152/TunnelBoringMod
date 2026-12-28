using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A ground survey can draw enemies (the buried-supplies idea). A station read takes four tries at it: one when the read starts and one each at 25, 50 and 75% of it, none when it
    /// finishes (a player who gets through four tries unnoticed gets away). A try that comes up warns the player, and a few seconds later the game event "tbm_survey_ambush" is run at them
    /// (Mod/Config/gameevents.xml: game-stage scaled sleeper zombies, a wandering horde). The chance of each try depends on the instrument: seismic charges are loud, ground radar is quiet.
    /// Bandits are to come along with the zombies, not instead of them: when a game event named in <see cref="BanditEvent"/> exists (it is only defined once the game's own spawner has bandits)
    /// it is run too, with the chance <see cref="BanditPercent"/> (0 until then). Ground only (stations); drones and the gyrocopter do not try. Host and single player.
    /// </summary>
    internal static class SurveyAmbush
    {
        public const string ZombieEvent = "tbm_survey_ambush";
        public const string BanditEvent = "tbm_survey_ambush_bandits";

        /// <summary>Tries in a read: at its start and at each of these shares of it.</summary>
        public static readonly float[] Tries = { 0f, 0.25f, 0.5f, 0.75f };

        /// <summary>Chance, in percent, of each try with a seismic station (charges, loud). 0 turns it off.</summary>
        public static int SeismicPercent = 10;

        /// <summary>Chance, in percent, of each try with ground radar (quiet).</summary>
        public static int GprPercent = 4;

        /// <summary>Chance, in percent, that an ambush brings bandits as well, when the game event for them exists.</summary>
        public static int BanditPercent;

        /// <summary>Warning before the enemies come: a random time between these, in seconds.</summary>
        public const float WarningMin = 5f, WarningMax = 10f;

        private static float fireAt = -1f;
        private static int targetId;

        /// <summary>The chance of one try for the instruments a station reads with.</summary>
        public static int PercentFor(Instrument instruments)
        {
            return (instruments & Instrument.Seismic) != 0 ? SeismicPercent : GprPercent;
        }

        /// <summary>One try of a read: roll, and warn when it comes up. True when it did.</summary>
        public static bool Try(EntityPlayer player, Instrument instruments, string why)
        {
            var percent = PercentFor(instruments);
            if (player == null || percent <= 0 || fireAt >= 0f || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return false;
            }

            var roll = Random.Range(0, 100);
            if (roll >= percent)
            {
                return false;
            }

            var wait = Random.Range(WarningMin, WarningMax);
            fireAt = Time.time + wait;
            targetId = player.entityId;
            Tbm.Log.Out($"Survey ambush: rolled {roll} under {percent}% ({why}); enemies in {wait:0.0} s");
            const string warning = "The survey's noise is drawing attention. Something is coming: get ready!";
            if (player is EntityPlayerLocal local)
            {
                GameManager.ShowTooltip(local, warning);
            }
            else
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(player.entityId)?.SendPackage(NetPackageManager.GetPackage<NetPackageTbmSay>().Setup(warning, true));
            }
            return true;
        }

        public static void Tick()
        {
            if (fireAt < 0f || Time.time < fireAt)
            {
                return;
            }

            fireAt = -1f;
            var player = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetEntity(targetId) as EntityPlayer : null;
            if (player == null || player.IsDead())
            {
                return;
            }

            var ok = GameEventManager.Current.HandleAction(ZombieEvent, player, player, false);
            var bandits = false;
            if (BanditPercent > 0 && GameEventManager.GameEventSequences.ContainsKey(BanditEvent) && Random.Range(0, 100) < BanditPercent)
            {
                bandits = GameEventManager.Current.HandleAction(BanditEvent, player, player, false);
            }

            Tbm.Log.Out("Survey ambush: zombies " + (ok ? "accepted" : "refused") + (BanditPercent > 0 ? ", bandits " + (bandits ? "accepted" : "not run") : ""));
        }
    }
}

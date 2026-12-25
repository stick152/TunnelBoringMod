using UnityEngine;
using UnityEngine.Audio;

namespace TunnelBoringMod
{
    /// <summary>
    /// The clap of our own lightning strikes: heard after the sound's travel time, with the game's rolling thunder under it. The game's own
    /// thunder waits a random few seconds, whatever the distance.
    /// </summary>
    internal static class Thunder
    {
        private static AudioClip crack;

        public static void Clap(Vector3 at, EntityPlayerLocal listener)
        {
            SkyManager.TriggerLightning(at);
            if (listener == null)
            {
                return;
            }

            if (!crack)
            {
                var samples = ThunderMath.Crack(7);
                crack = AudioClip.Create("TbmCrack", samples.Length, 1, ThunderMath.Rate, false);
                crack.SetData(samples, 0);
            }

            AudioClip rumble = null;
            AudioMixerGroup mixer = null;
            var thunder = EnvironmentAudioManager.Instance?.toBiomeLoops?.triggers[(int)AudioObject.Trigger.Thunder].sound;
            if (thunder != null && thunder.Count > 0 && thunder[0].runtimeAudioSrcs.Count > 0)
            {
                var sources = thunder[0].runtimeAudioSrcs;
                rumble = sources[Random.Range(0, sources.Count)].clip;
                mixer = thunder[0].audioMixerGroup;
            }

            var delay = ThunderMath.Delay(Vector3.Distance(listener.position, at));
            var root = new GameObject("TbmThunder");
            root.transform.position = at - Origin.position;
            Play(root, mixer, crack, delay);
            Play(root, mixer, crack, delay + 0.012f);   // doubled: one source stops at full volume, and this is meant to be louder
            if (rumble)
            {
                Play(root, mixer, rumble, delay);
            }

            Object.Destroy(root, delay + (float)ThunderMath.Seconds + (rumble ? rumble.length : 0));
        }

        private static void Play(GameObject root, AudioMixerGroup mixer, AudioClip clip, float delay)
        {
            var source = root.AddComponent<AudioSource>();
            source.outputAudioMixerGroup = mixer;
            source.clip = clip;
            source.priority = 0;
            source.spatialBlend = 0.6f;       // some sense of where it was, without losing the punch
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 200f;
            source.maxDistance = 2000f;
            source.volume = 1f;
            source.PlayDelayed(delay);
        }
    }
}

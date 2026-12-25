using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The smoke something gives off while radiated heat brings it toward lighting, thickening as it gets nearer. Whoever does the heating
    /// reports here each pass; a spot no longer reported stops smoking.
    /// </summary>
    internal static class PreSmoke
    {
        private class Spot
        {
            public Vector3 At;
            public float Amount, Spread, Until, Due;
            public ParticleSystem Smoke;
        }

        private const float Starts = 0.25f;     // of the way to lighting
        private const float Lasts = 2.5f;       // seconds after the last report
        private const int Most = 24;
        private const float SeenFrom = 90f;

        private static readonly Dictionary<Vector3i, Spot> Spots = new Dictionary<Vector3i, Spot>();
        private static float sort;

        public static int Count => Spots.Count;

        /// <summary>This spot is so far (0 to 1) toward lighting; spread is how wide, in blocks, the thing smoking is.</summary>
        public static void Report(Vector3 at, double progress, float spread)
        {
            if (progress < Starts)
            {
                return;
            }

            var key = World.worldToBlockPos(at);
            if (!Spots.TryGetValue(key, out var spot))
            {
                Spots[key] = spot = new Spot();
            }

            spot.At = at;
            spot.Spread = spread;
            spot.Amount = Mathf.Clamp01(((float)progress - Starts) / (1f - Starts));
            spot.Until = Time.time + Lasts;
        }

        public static void Clear()
        {
            foreach (var spot in Spots.Values)
            {
                Stop(spot, 0f);
            }

            Spots.Clear();
        }

        public static void Tick(Vector3 wind)
        {
            if (Spots.Count == 0 || GameManager.IsDedicatedServer)
            {
                return;
            }

            foreach (var old in Spots.Where(s => Time.time > s.Value.Until).ToList())
            {
                Stop(old.Value, 5f);
                Spots.Remove(old.Key);
            }

            sort -= Time.deltaTime;
            if (sort <= 0)
            {
                sort = 0.5f;
                Assign();
            }

            foreach (var spot in Spots.Values)
            {
                if (!spot.Smoke)
                {
                    continue;
                }

                spot.Due += Mathf.Lerp(1.5f, 6f, spot.Amount) * Time.deltaTime;
                for (; spot.Due >= 1f; spot.Due -= 1f)
                {
                    var around = Random.insideUnitCircle * spot.Spread * 0.5f;
                    var grey = Mathf.Lerp(0.8f, 0.55f, spot.Amount);
                    var p = new ParticleSystem.EmitParams
                    {
                        position = new Vector3(around.x, Random.Range(-0.2f, 0.3f), around.y),
                        velocity = new Vector3(Random.Range(-0.2f, 0.2f), Random.Range(0.5f, 1.3f), Random.Range(-0.2f, 0.2f)) + wind * 2f,
                        startSize = (0.3f + spot.Spread * 0.5f) * Mathf.Lerp(0.8f, 1.7f, spot.Amount) * Random.Range(0.8f, 1.2f),
                        startLifetime = Random.Range(2.5f, 4.5f),
                        startColor = new Color(grey, grey, grey, Mathf.Lerp(0.25f, 0.65f, spot.Amount)),
                        rotation = Random.Range(0f, 360f),
                    };
                    spot.Smoke.Emit(p, 1);
                }
            }
        }

        /// <summary>Gives emitters to the spots nearest the player, up to the cap.</summary>
        private static void Assign()
        {
            var player = GameManager.Instance.World?.GetPrimaryPlayer();
            var root = GameObject.Find("/Particles");
            if (player == null || root == null)
            {
                return;
            }

            var at = player.position;
            var shown = 0;
            foreach (var spot in Spots.Values.OrderBy(s => (s.At - at).sqrMagnitude))
            {
                if (shown >= Most || FirePerf.Hidden.Contains("smoke") || (spot.At - at).sqrMagnitude > SeenFrom * SeenFrom)
                {
                    Stop(spot, 5f);
                    continue;
                }

                if (!spot.Smoke)
                {
                    spot.Smoke = FireEffects.Torch.Wisp(root.transform, spot.At);
                }

                shown++;
            }
        }

        private static void Stop(Spot spot, float linger)
        {
            if (spot.Smoke)
            {
                Object.Destroy(spot.Smoke.gameObject, linger);
                spot.Smoke = null;
            }
        }
    }
}

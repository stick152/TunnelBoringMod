using System.Linq;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;

namespace TunnelBoringMod
{
    /// <summary>
    /// The look and sound of a tree torching: our own particle emitter, placing every flame up the trunk, through the crown and out of the top.
    /// Only the pictures (flame, smoke, ember) and the sound clips are the game's.
    /// </summary>
    internal static class FireEffects
    {
        private class Look
        {
            public Material Material;
            public int TilesX = 1, TilesY = 1;
            public System.Collections.Generic.List<ParticleSystemVertexStream> Streams = new System.Collections.Generic.List<ParticleSystemVertexStream>();
        }

        private static Look flame;
        private static Look smoke;
        private static Look ember;
        private static AudioClip roarHigh;
        private static AudioClip roarLow;
        private static AudioClip whoosh;
        private static AudioClip crackle;
        private static AudioMixerGroup mixer;

        private static bool Ready()
        {
            if (flame?.Material && smoke?.Material && ember?.Material)
            {
                return true;
            }

            flame = Borrow("flame_hazard", "large_flames");
            smoke = Borrow("fire_small", "pipe_smoke");
            if (smoke != null)
            {
                smoke.TilesX = smoke.TilesY = 6;   // a sheet of 36 puffs, which that effect does not say
            }
            ember = Borrow("campfire", "Embers");
            roarHigh = DataLoader.LoadAsset<AudioClip>("@:Sounds/Hazards/Flame/flametrap_lp.wav");
            roarLow = DataLoader.LoadAsset<AudioClip>("@:Sounds/Vehicles/Common/engine_fire_lrg1_lp.wav");
            whoosh = DataLoader.LoadAsset<AudioClip>("@:Sounds/Hazards/Flame/flametrap_start.wav");
            crackle = DataLoader.LoadAsset<AudioClip>("@:Sounds/Ambient_Loops/a_fire_med_lp.wav");
            if (!crackle)
            {
                Tbm.Log.Out("Fire: the game's crackle sound did not load.");
            }

            var prefab = DataLoader.LoadAsset<GameObject>("@:Sounds/Prefabs/AudioSource_Hazard.prefab");
            mixer = prefab ? prefab.GetComponent<AudioSource>()?.outputAudioMixerGroup : null;
            return flame != null && smoke != null && ember != null;
        }

        private static Look Borrow(string effect, string system)
        {
            var prefab = ParticleEffect.GetDynamicTransform(ParticleEffect.ToId(effect));
            var source = prefab ? prefab.GetComponentsInChildren<ParticleSystem>(true).FirstOrDefault(s => s.name == system) : null;
            if (source == null)
            {
                Tbm.Log.Out($"Fire: the game has no {effect}/{system} effect to take a picture from.");
                return null;
            }

            var renderer = source.GetComponent<ParticleSystemRenderer>();
            var look = new Look { Material = renderer.sharedMaterial };
            var sheet = source.textureSheetAnimation;
            if (sheet.enabled)
            {
                look.TilesX = sheet.numTilesX;
                look.TilesY = sheet.numTilesY;
            }

            renderer.GetActiveVertexStreams(look.Streams);
            return look;
        }

        /// <summary>Lets the sounds of a burnt-out tree die away instead of stopping dead.</summary>
        private class FadeOut : MonoBehaviour
        {
            private const float Seconds = 4f;

            private void Update()
            {
                foreach (var source in GetComponents<AudioSource>())
                {
                    source.volume = Mathf.MoveTowards(source.volume, 0f, Time.deltaTime / Seconds);
                }
            }
        }

        /// <summary>One burning tree's fire.</summary>
        public class Torch
        {
            private GameObject root;
            private ParticleSystem flames, smokes, embers;
            private Light light;
            private AudioSource high, low, snap, puff;
            private GameObject speaker;
            private bool big;
            private float roarWanted, snapWanted;
            public float Flames = 1f;               // how big and tall they are and how many; a tree is 1
            public float Loudness = 1f;             // of the crackle and the whoosh; a tree is 1, a block of a building much less
            public float Glow = 1f;                 // how strongly it lights what is round it
            private float metres, radius, crownFrom, crownTo;
            private bool conical;
            private float flameDue, smokeDue, emberDue, flicker;

            /// <param name="shape">Height in blocks, crown width, where the branches start and whether they narrow to a point.</param>
            public static Torch Create(Transform parent, Vector3 foot, float metres, float radius, float crownFrom, bool conical, bool big)
            {
                if (!Ready())
                {
                    return null;
                }

                var t = new Torch { big = big, metres = metres, radius = radius, crownFrom = metres * crownFrom, crownTo = metres * 0.95f, conical = conical, flicker = Random.value * 100f };
                t.root = new GameObject("tbmTreeFire");
                t.root.transform.SetParent(parent, false);
                t.root.transform.position = foot - Origin.position;
                t.flames = System(t.root.transform, "flames", flame, big ? 1500 : 800, true, 0f);
                t.smokes = System(t.root.transform, "smoke", smoke, 80, false, -1f);
                t.embers = System(t.root.transform, "embers", ember, 120, false, 1f);

                var lamp = new GameObject("light");
                lamp.transform.SetParent(t.root.transform, false);
                lamp.transform.localPosition = new Vector3(0f, metres * 0.5f, 0f);
                t.light = lamp.AddComponent<Light>();
                t.light.type = LightType.Point;
                t.light.color = new Color(1f, 0.55f, 0.18f);
                t.light.range = 12f + metres * 0.5f;
                t.light.shadows = LightShadows.None;

                t.speaker = new GameObject("sound");
                t.speaker.transform.SetParent(t.root.transform, false);
                t.speaker.transform.localPosition = lamp.transform.localPosition;
                return t;
            }

            /// <summary>A lone puff of smoke emitter at a spot in the world, for what has not caught yet.</summary>
            public static ParticleSystem Wisp(Transform parent, Vector3 at)
            {
                if (!Ready())
                {
                    return null;
                }

                var system = System(parent, "tbmPreSmoke", smoke, 60, false, -1f);
                system.transform.position = at - Origin.position;
                return system;
            }

            private static ParticleSystem System(Transform parent, string name, Look look, int most, bool grows, float order)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                var system = go.AddComponent<ParticleSystem>();
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                var main = system.main;
                main.loop = true;
                main.playOnAwake = false;
                main.maxParticles = most;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startSpeed = 0f;
                var emission = system.emission;
                emission.enabled = false;
                var form = system.shape;
                form.enabled = false;

                var sheet = system.textureSheetAnimation;
                sheet.enabled = look.TilesX * look.TilesY > 1;
                sheet.numTilesX = look.TilesX;
                sheet.numTilesY = look.TilesY;
                sheet.cycleCount = 1;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));

                var fade = system.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;

                var swell = system.sizeOverLifetime;
                swell.enabled = true;
                swell.size = new ParticleSystem.MinMaxCurve(1f, grows ? AnimationCurve.EaseInOut(0f, 0.75f, 1f, 1.15f) : AnimationCurve.Linear(0f, 0.5f, 1f, 1.8f));

                if (name == "embers")
                {
                    var noise = system.noise;
                    noise.enabled = true;
                    noise.strength = 2.5f;
                    noise.frequency = 0.4f;
                }

                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = look.Material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.maxParticleSize = 4f;
                renderer.sortingFudge = -order * 10f;
                if (look.Streams.Count > 0)
                {
                    renderer.SetActiveVertexStreams(look.Streams);
                }

                system.Play(false);
                return system;
            }

            /// <summary>How far out the branches reach at a part of the crown (0 bottom, 1 top).</summary>
            private float Spread(float up)
            {
                return conical ? radius * (1f - 0.85f * up) : radius * Mathf.Sqrt(Mathf.Max(0.1f, 1f - (2f * up - 1f) * (2f * up - 1f)));
            }

            private Vector3 lean;

            private void Tongue(float size, Vector3 at, float rise, float life)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = (new Vector3(Random.Range(-0.4f, 0.4f), rise, Random.Range(-0.4f, 0.4f)) + lean * 3f) * Flames,
                    startSize3D = new Vector3(size, size * 1.5f, size) * Flames,
                    startLifetime = life,
                    // Deep orange and thinned out: many of these add together, and at full colour they burn out to white.
                    // A big tree has some yellow-hot hearts among them.
                    startColor = big && Random.value < 0.12f ? new Color(1f, 0.78f, 0.3f, 0.7f)
                        : Color.Lerp(new Color(0.75f, 0.2f, 0.03f, 0.55f), new Color(0.95f, 0.5f, 0.12f, 0.6f), Random.value),
                    rotation = Random.Range(-18f, 18f),
                };
                flames.Emit(p, 1);
            }

            private void Flame(float strength, float scale)
            {
                var pick = Random.value;
                if (big && strength > 0.6f && Random.value < 0.12f)
                {
                    // Sheets of flame torn off the crown, standing as high again above it.
                    var around = Random.insideUnitCircle * radius * 0.5f;
                    var at = new Vector3(around.x, metres * Random.Range(0.65f, 0.95f), around.y);
                    Tongue(Random.Range(1f, 1.6f) * (1f + radius * 0.8f) * scale * strength, at, Random.Range(7f, 13f), Random.Range(0.8f, 1.5f));
                }
                else if (pick < 0.2f)
                {
                    // Licking up the trunk.
                    var around = Random.insideUnitCircle * 0.6f;
                    var y = Random.Range(0f, Mathf.Max(1f, metres * 0.7f));
                    Tongue(Random.Range(0.9f, 1.7f) * (0.8f + metres * 0.025f) * scale, new Vector3(around.x, y, around.y), Random.Range(2f, 4f), Random.Range(0.5f, 0.9f));
                }
                else if (pick < 0.85f)
                {
                    // Through and round the outside of the crown, so the needles do not hide it.
                    var up = Mathf.Pow(Random.value, 1.3f);
                    var out_ = Spread(up) * Mathf.Lerp(0.35f, 1.05f, Mathf.Sqrt(Random.value));
                    var angle = Random.value * Mathf.PI * 2f;
                    var at = new Vector3(Mathf.Cos(angle) * out_, Mathf.Lerp(crownFrom, crownTo, up), Mathf.Sin(angle) * out_);
                    Tongue(Random.Range(0.8f, 1.5f) * (0.5f + radius * 0.65f) * (1f - 0.35f * up) * scale, at, Random.Range(1.5f, 3.5f), Random.Range(0.6f, 1.1f));
                }
                else
                {
                    // Out of the top.
                    var around = Random.insideUnitCircle * radius * 0.35f;
                    var at = new Vector3(around.x, metres * Random.Range(0.85f, 1.05f), around.y);
                    Tongue(Random.Range(0.8f, 1.4f) * (0.6f + radius * 0.6f) * scale * strength, at, Random.Range(4f, 8f), Random.Range(0.5f, 1f));
                }
            }

            /// <summary>A frame's worth of fire. Strength runs 0 to 1; storm is 1 alone and more in the middle of others burning.</summary>
            public void Step(float dt, float strength, float storm, float detail, bool withSmoke, bool withLight, Vector3 wind)
            {
                if (!root)
                {
                    return;
                }

                lean = wind;
                Volumes(dt, strength);
                var rate = (big ? Mathf.Clamp(60f + metres * 10f, 200f, 380f) : Mathf.Clamp(35f + metres * 6f, 45f, 230f)) * strength * detail * Flames;
                var scale = storm * (detail < 1f ? 1.35f : 1f) * Mathf.Lerp(0.55f, 1f, strength) * (big ? 1.25f : 1f);
                flameDue += rate * dt;
                for (var i = 0; flameDue >= 1f && i < 60; i++, flameDue -= 1f)
                {
                    Flame(strength, scale);
                }

                emberDue += Mathf.Clamp(metres * 0.6f, 4f, 20f) * strength * storm * detail * Flames * dt;
                for (; emberDue >= 1f; emberDue -= 1f)
                {
                    var around = Random.insideUnitCircle * radius;
                    var p = new ParticleSystem.EmitParams
                    {
                        position = new Vector3(around.x, Random.Range(crownFrom, metres), around.y),
                        velocity = new Vector3(Random.Range(-1.5f, 1.5f), Random.Range(3f, 9f), Random.Range(-1.5f, 1.5f)) + wind * 5f,
                        startSize = Random.Range(0.06f, 0.18f),
                        startLifetime = Random.Range(1.5f, 4f),
                        startColor = new Color(1f, 0.6f, 0.2f),
                    };
                    embers.Emit(p, 1);
                }

                if (withSmoke)
                {
                    smokeDue += 3.5f * strength * dt;
                    for (; smokeDue >= 1f; smokeDue -= 1f)
                    {
                        var around = Random.insideUnitCircle * radius * 0.5f;
                        var p = new ParticleSystem.EmitParams
                        {
                            position = new Vector3(around.x, metres * Random.Range(0.8f, 1.1f), around.y),
                            velocity = new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(3f, 5f), Random.Range(-0.5f, 0.5f)) + wind * 6f,
                            startSize = (2f + radius * 1.2f) * Flames * storm * Random.Range(0.8f, 1.3f),
                            startLifetime = Random.Range(5f, 8f),
                            startColor = new Color(0.22f, 0.19f, 0.17f, 0.85f),
                            rotation = Random.Range(0f, 360f),
                        };
                        smokes.Emit(p, 1);
                    }
                }

                light.enabled = withLight;
                flicker += dt * 9f;
                // Many of these overlap: much brighter and the ground round a fire washes out.
                light.intensity = (1.1f + Mathf.PerlinNoise(flicker, 0f) * 1.1f) * Glow * strength * storm * (big ? 1.3f : 1f);
            }

            /// <summary>A shower of burning pieces flung out from this height, arcing down.</summary>
            public void Burst(float height)
            {
                if (!root)
                {
                    return;
                }

                var sparks = System(root.transform, "sparks", ember, 350, false, 1f);
                var main = sparks.main;
                main.gravityModifier = 0.6f;
                for (var i = 0; i < 350; i++)
                {
                    var way = Random.insideUnitCircle.normalized * Random.Range(2f, 10f);
                    var p = new ParticleSystem.EmitParams
                    {
                        position = new Vector3(0f, height + Random.Range(-2f, 2f), 0f),
                        velocity = new Vector3(way.x, Random.Range(-1f, 10f), way.y) + lean * 4f,
                        startSize = Random.Range(0.12f, 0.45f),
                        startLifetime = Random.Range(2f, 4.5f),
                        startColor = Color.Lerp(new Color(1f, 0.35f, 0.05f), new Color(1f, 0.75f, 0.25f), Random.value),
                    };
                    sparks.Emit(p, 1);
                }
            }

            /// <summary>The whoomph as the crown goes up.</summary>
            public void Flare(float storm)
            {
                if (!root)
                {
                    return;
                }

                for (var i = 0; i < (int)(50 * Flames); i++)
                {
                    Flame(1f, storm * 1.5f);
                }

                if (whoosh && puff)
                {
                    puff.PlayOneShot(whoosh, (big ? 1f : 0.4f) * Loudness);
                }
            }

            /// <summary>Really being played: not stopped, silent or dropped by the engine for lack of voices.</summary>
            public bool Roaring => high && high.isPlaying && !high.isVirtual && high.volume > 0.01f;

            /// <summary>
            /// Whether this tree is one of the few heard. Big trees roar and crackle; young ones only whoosh as they go up, and crackle.
            /// </summary>
            public void Sound(bool heard, float volume)
            {
                if (!root)
                {
                    return;
                }

                roarWanted = heard && big ? Mathf.Clamp01(volume) : 0f;
                snapWanted = heard ? Loudness : 0f;
                if (!heard)
                {
                    return;
                }

                if (!snap)
                {
                    // A small tree spits and pops higher than a big one.
                    snap = Source(crackle, Random.Range(0.95f, 1.1f) + Mathf.Clamp01((20f - metres) / 20f) * 0.25f);
                    puff = Source(null, 1f);
                    puff.volume = 1f;
                }

                if (big && !high)
                {
                    high = Source(roarHigh, Random.Range(0.65f, 0.8f));
                    low = Source(roarLow, Random.Range(0.75f, 0.95f));
                }
            }

            /// <summary>Eases the sounds toward what is wanted: they swell as the fire takes hold and sink as it dies.</summary>
            private void Volumes(float dt, float strength)
            {
                if (high)
                {
                    high.volume = low.volume = Mathf.MoveTowards(high.volume, roarWanted * strength, dt * 0.2f);
                }

                if (snap)
                {
                    snap.volume = Mathf.MoveTowards(snap.volume, snapWanted * Mathf.Lerp(0.5f, 1f, strength), dt * 0.35f);
                }
            }

            private AudioSource Source(AudioClip clip, float pitch)
            {
                var source = speaker.AddComponent<AudioSource>();
                source.outputAudioMixerGroup = mixer;
                source.clip = clip;
                source.loop = true;
                source.priority = 32;   // ahead of the many small sounds, so the engine does not drop it
                source.pitch = pitch;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = Loudness < 1f ? 3f : 10f;
                source.maxDistance = 120f;
                source.volume = 0f;
                if (clip)
                {
                    source.time = Random.value * clip.length * 0.9f;
                    source.Play();
                }

                return source;
            }

            /// <summary>Stops the fire. Smoke already in the air is left to drift off unless it has to go at once.</summary>
            public void Remove(bool atOnce)
            {
                if (!root)
                {
                    return;
                }

                if (light)
                {
                    Object.Destroy(light.gameObject);
                }

                if (!atOnce && speaker)
                {
                    speaker.AddComponent<FadeOut>();
                }

                Object.Destroy(root, atOnce ? 0f : 8f);
                root = null;
            }
        }
    }
}

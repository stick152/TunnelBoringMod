using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// What an exploding conifer leaves behind: a shower of embers that sets off what stands round it as it comes down, spot fires further
    /// downwind, and pieces of its broken wood burning where they were flung. Runs on the host; not saved.
    /// </summary>
    public static partial class TreeFire
    {
        private class Ember
        {
            public Vector3i Pos;
            public float At;            // game time it comes down
            public bool Building;
            public Burning Far;         // one carried off downwind, from this tree
        }

        private class Wreckage
        {
            public float Age;
            public readonly List<(Vector3i Pos, FireEffects.Torch Torch)> Heaps = new List<(Vector3i, FireEffects.Torch)>();
            public float Strength => Mathf.Clamp01(3f * (1f - Age / WreckageBurns));
        }

        private const float WreckageBurns = 90f;    // seconds (a choice for play)
        private const double HeapKw = 1200;         // assumed: one heap of broken limbs
        private const float CatchBeside = 0.12f;    // the chance each second that a plant right by a burning heap catches (assumed)
        private static float besideWait;
        private const int FarEmbers = 8;
        private const float ScatterFrom = 3f;       // blocks from the stump the nearest piece lands (the rest of these are choices for play)
        private const int ScatterApart = 3;         // the least between two pieces
        private const double LandsIn = 0.95;        // the chance the plant a piece lands in catches
        private const double LandsBeside = 0.45;    // and each plant next to it

        private static readonly List<Ember> Embers = new List<Ember>();
        private static readonly List<Wreckage> Wrecks = new List<Wreckage>();

        private static bool Aftermath => Embers.Count > 0 || Wrecks.Count > 0;

        /// <summary>A tall conifer going off: a blast that hurts what is near, the tree felled, and burning pieces thrown.</summary>
        private static void Explode(World world, Burning b)
        {
            var bv = world.GetBlock(b.Pos);
            var data = new ExplosionData(new DynamicProperties());
            data.ParticleIndex = 30;     // the game's car blast
            data.EntityRadius = 6;
            data.EntityDamage = 80f;
            var crown = Mathf.Min(14f, FireMath.Metres(b.Name, b.Height) * 0.5f);
            GameManager.Instance.ExplosionServer(Foot(b) + new Vector3(0, 3f, 0), b.Pos, Quaternion.identity, data, -1, 0.1f, false);
            bv.Block.OnBlockDamaged(world, b.Pos, bv, bv.Block.MaxDamage, -1, null, false, false);

            var thrown = Throw(world, b);
            // The burst of sparks has no fire of its own left standing: the tree has gone.
            var root = GameObject.Find("/Particles");
            if (root != null && !GameManager.IsDedicatedServer)
            {
                var burst = FireEffects.Torch.Create(root.transform, Foot(b), 2f, 1f, 0.1f, false, false);
                burst?.Burst(crown);
                burst?.Remove(false);
            }

            var wreck = Heap(world, b, root);
            if (wreck.Heaps.Count > 0)
            {
                Wrecks.Add(wreck);
            }

            Tbm.Log.Out($"Fire: {b.Name} explodes at {b.Pos.x}, {b.Pos.y}, {b.Pos.z}; embers coming down on {thrown} things, {wreck.Heaps.Count} heaps scattered and burning");
        }

        /// <summary>
        /// Flings the broken wood all round the stump like shrapnel, further downwind, each piece a small burning heap well apart from the rest.
        /// What a piece comes down on or beside is likely to catch.
        /// </summary>
        private static Wreckage Heap(World world, Burning from, GameObject root)
        {
            var wreck = new Wreckage();
            var metres = FireMath.Metres(from.Name, from.Height);
            var pieces = Mathf.Clamp(Mathf.RoundToInt(metres * 0.5f), 10, 18);
            var reach = Mathf.Clamp(metres * 0.6f, 10f, 18f);
            var turn = Roll.NextDouble() * 2 * Math.PI;
            var landed = new List<Vector2Int>();
            for (var i = 0; i < pieces; i++)
            {
                for (var go = 0; go < 4; go++)
                {
                    // One slice of the circle each, so they do not all go the same way.
                    var angle = turn + 2 * Math.PI * (i + Roll.NextDouble()) / pieces;
                    double cos = Math.Cos(angle), sin = Math.Sin(angle);
                    var far = (ScatterFrom + (reach - ScatterFrom) * Math.Sqrt(Roll.NextDouble()))
                        * FireMath.WindStretch(windStrength, cos * wind.x + sin * wind.y);
                    var x = from.Pos.x + Mathf.RoundToInt((float)(cos * far));
                    var z = from.Pos.z + Mathf.RoundToInt((float)(sin * far));
                    if (landed.Exists(l => (l.x - x) * (l.x - x) + (l.y - z) * (l.y - z) < ScatterApart * ScatterApart))
                    {
                        continue;
                    }

                    var heaped = ForestRecovery.PileAt(world, x, z, out var pos);
                    var sparked = Spark(world, x, z, far);
                    if (!heaped)
                    {
                        if (sparked > 0)
                        {
                            landed.Add(new Vector2Int(x, z));     // it went into a bush or the like
                            break;
                        }

                        continue;     // nowhere to lie: throw it somewhere else
                    }

                    landed.Add(new Vector2Int(x, z));
                    piles++;
                    FireEffects.Torch torch = null;
                    if (root != null && !GameManager.IsDedicatedServer)
                    {
                        torch = FireEffects.Torch.Create(root.transform, pos.ToVector3() + new Vector3(0.5f, 0.1f, 0.5f), 0.8f, 0.5f, 0.1f, false, false);
                        if (torch != null)
                        {
                            torch.Flames = 0.45f;
                            torch.Glow = 0.6f;
                            torch.Loudness = 0.2f;
                            torch.Sound(wreck.Heaps.Count < 2, 0.5f);
                        }
                    }

                    wreck.Heaps.Add((pos, torch));
                    break;
                }
            }

            return wreck;
        }

        /// <summary>Sets embers into the plants where a piece comes down and right beside it; returns how many will catch.</summary>
        private static int Spark(World world, int x, int z, double far)
        {
            var found = 0;
            var at = Time.time + 0.5f + (float)far * 0.05f;
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dz = -1; dz <= 1; dz++)
                {
                    if (!FindOnce(world, x + dx, z + dz, out var pos, out var name, out _) || Alight.ContainsKey(pos))
                    {
                        continue;
                    }

                    var tall = Tall(world, pos);
                    var chance = (dx == 0 && dz == 0 ? LandsIn : LandsBeside) * FireMath.Damp(name) * FireMath.RainFactor(RainOn(world, pos, tall));
                    if (!FireMath.NeedsHeat(name, tall) && Roll.NextDouble() < chance)
                    {
                        Embers.Add(new Ember { Pos = pos, At = at + (float)Roll.NextDouble() });
                        found++;
                    }
                }
            }

            return found;
        }

        /// <summary>The grass, bushes and saplings right round a burning heap.</summary>
        internal static void CatchRound(World world, Vector3i heap)
        {
            for (var x = -2; x <= 2; x++)
            {
                for (var z = -2; z <= 2; z++)
                {
                    if (FindOnce(world, heap.x + x, heap.z + z, out var pos, out var name, out _) && !Alight.ContainsKey(pos))
                    {
                        var tall = Tall(world, pos);
                        if (!FireMath.NeedsHeat(name, tall) && Roll.NextDouble() < CatchBeside * FireMath.Damp(name) * FireMath.RainFactor(RainOn(world, pos, tall)))
                        {
                            Light(world, pos);
                        }
                    }
                }
            }
        }

        /// <summary>Works out what the embers will set alight, and when each gets there.</summary>
        private static int Throw(World world, Burning from)
        {
            var found = 0;
            var cells = (int)Math.Ceiling(FireRealism.EmberReach * FireMath.WindStretch(windStrength, 1));
            for (var x = -cells; x <= cells; x++)
            {
                for (var z = -cells; z <= cells; z++)
                {
                    var flat = Math.Sqrt(x * x + z * z);
                    var cosine = flat < 0.5 ? 0 : (x * wind.x + z * wind.y) / flat;
                    var chance = FireRealism.EmberChance(flat / FireMath.WindStretch(windStrength, cosine));
                    if (chance <= 0 || (x == 0 && z == 0))
                    {
                        continue;
                    }

                    var at = Time.time + 1.5f + (float)flat * 0.12f + (float)Roll.NextDouble() * 2.5f;
                    if (FindOnce(world, from.Pos.x + x, from.Pos.z + z, out var pos, out var name, out var fuel))
                    {
                        // Embers come down on needles and dry things: not green grass, nor the high crowns of grown oaks and the like.
                        var takes = fuel != FireMath.Fuel.GreenGrass && !(fuel == FireMath.Fuel.Broadleaf && FireMath.NeedsHeat(name, Tall(world, pos)));
                        if (takes && Roll.NextDouble() < chance * FireMath.Damp(name) * FireMath.RainFactor(RainOn(world, pos, Tall(world, pos))))
                        {
                            Embers.Add(new Ember { Pos = pos, At = at });
                            found++;
                        }
                    }

                    // Roofs and whatever else of a building lies open to what falls.
                    if (flat <= 8)
                    {
                        var ground = world.GetTerrainHeight(from.Pos.x + x, from.Pos.z + z);
                        for (var y = ground + 8; y > ground; y--)
                        {
                            var top = new Vector3i(from.Pos.x + x, y, from.Pos.z + z);
                            if (world.GetBlock(top).isair)
                            {
                                continue;
                            }

                            if (BuildingFire.Burnable(world, top, out _) && Roll.NextDouble() < 0.08 * FireMath.RainFactor(RainOn(world, top)))
                            {
                                Embers.Add(new Ember { Pos = top, At = at, Building = true });
                                found++;
                            }

                            break;
                        }
                    }
                }
            }

            for (var i = 0; i < FarEmbers; i++)
            {
                Embers.Add(new Ember { Pos = from.Pos, At = Time.time + 2f + (float)Roll.NextDouble() * 6f, Far = from });
            }

            return found;
        }

        /// <summary>Each frame: embers land, the wreckage burns down.</summary>
        private static void Blasts(World world, float dt)
        {
            for (var i = Embers.Count - 1; i >= 0; i--)
            {
                var e = Embers[i];
                if (Time.time < e.At || FirePerf.Frozen)
                {
                    continue;
                }

                Embers.RemoveAt(i);
                if (e.Far != null)
                {
                    Spot(world, e.Far);
                }
                else if (world.GetChunkFromWorldPos(e.Pos) == null)
                {
                    continue;
                }
                else if (e.Building)
                {
                    BuildingFire.Take(world, e.Pos, 1.0);
                }
                else
                {
                    Light(world, e.Pos);
                }
            }

            besideWait -= dt;
            var beside = besideWait <= 0 && !FirePerf.Frozen;
            if (beside)
            {
                besideWait = 1f;
            }

            var breeze = new Vector3(wind.x, 0, wind.y) * (float)windStrength;
            for (var i = Wrecks.Count - 1; i >= 0; i--)
            {
                var w = Wrecks[i];
                if (!FirePerf.Frozen)
                {
                    w.Age += dt;
                }

                for (var h = w.Heaps.Count - 1; h >= 0; h--)
                {
                    var (pos, torch) = w.Heaps[h];
                    var loaded = world.GetChunkFromWorldPos(pos) != null;
                    if (w.Age >= WreckageBurns || !loaded || !world.GetBlock(pos).Block.GetBlockName().StartsWith("emberPile", StringComparison.Ordinal))
                    {
                        torch?.Remove(false);     // burnt down, mined away or left behind
                        w.Heaps.RemoveAt(h);
                        continue;
                    }

                    torch?.Step(dt, w.Strength, 1f, FireRealism.Detail, h % 3 == 0, h % 4 == 0, breeze);
                    if (beside)
                    {
                        CatchRound(world, pos);
                    }
                }

                if (w.Heaps.Count == 0)
                {
                    Wrecks.RemoveAt(i);
                }
            }
        }

        private static void ClearBlasts()
        {
            foreach (var w in Wrecks)
            {
                foreach (var heap in w.Heaps)
                {
                    heap.Torch?.Remove(true);
                }
            }

            Wrecks.Clear();
            Embers.Clear();
        }
    }
}

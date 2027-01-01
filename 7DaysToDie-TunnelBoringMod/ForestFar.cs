using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The forest on land that has never been built: the same growing, dying, falling and seeding, done to the game's tree list, so the distant view
    /// changes and the chunk is built that way when someone gets there. No brush (it is not in the list) and no fire yet (burning needs the ground too).
    /// </summary>
    public static partial class ForestRecovery
    {
        /// <summary>
        /// Chunks past a player's view distance that are still left alone. The game builds chunks out to one past the view distance, on other
        /// threads, reading the list; the rest is room for a player who is moving.
        /// </summary>
        private const int FarMargin = 4;

        private const int SkipReach = 60;   // chunks round the player that a skip does first: about a kilometre

        private static int farCursor;
        private static int farSown;
        private static int farDied;
        private static readonly HashSet<long> NoForest = new HashSet<long>();
        private static readonly Queue<Vector2Int> Nearest = new Queue<Vector2Int>();

        /// <summary>Goes round the whole map a millisecond a frame, bringing unbuilt chunks to their step. After a skip the land round the player
        /// goes first, with more of each frame.</summary>
        private static void TickFar(World world, double days)
        {
            if (!world.GetWorldExtent(out var min, out var max) || !(world.ChunkCache.ChunkProvider is ChunkProviderGenerateWorld provider))
            {
                return;   // a made map (not random generation) has no tree list to work on
            }

            var forest = world.Biomes.GetBiome("pine_forest");
            var biomes = provider.GetBiomeProvider();
            var ground = provider.GetTerrainGenerator();
            int x0 = World.toChunkXZ(min.x), z0 = World.toChunkXZ(min.z);
            int wide = World.toChunkXZ(max.x) - x0 + 1, deep = World.toChunkXZ(max.z) - z0 + 1;
            if (forest == null || biomes == null || ground == null || wide <= 0 || deep <= 0)
            {
                return;
            }

            var clock = Stopwatch.StartNew();
            var budget = Nearest.Count > 0 ? 4 : 1;
            for (var looked = 0; looked < 2000 && clock.ElapsedMilliseconds < budget; looked++)
            {
                Vector2Int at;
                var near = Nearest.Count > 0;
                if (near)
                {
                    at = Nearest.Dequeue();
                }
                else
                {
                    farCursor = (farCursor + 1) % (wide * deep);
                    at = new Vector2Int(x0 + farCursor % wide, z0 + farCursor / wide);
                }

                if (FarChunk(world, provider, biomes, ground, forest.m_Id, at.x, at.y, ForestMath.StepAt(days, at.x, at.y)) && near)
                {
                    Nearest.Enqueue(at);    // more to play back: round again once the others have had a turn
                }
            }
        }

        /// <summary>Brings one unbuilt chunk up to as many steps on as a turn allows. True when it still has some to go.</summary>
        private static bool FarChunk(World world, ChunkProviderGenerateWorld provider, IBiomeProvider biomes, ITerrainGenerator ground, byte forest,
            int cx, int cz, int target)
        {
            var key = Key(cx, cz);
            Patches.TryGetValue(key, out var patch);
            if ((patch != null && patch.Step >= target) || NoForest.Contains(key) || !Unbuilt(world, provider, cx, cz))
            {
                return false;
            }

            if (patch == null)
            {
                if (!AnyForest(biomes, forest, cx, cz))
                {
                    NoForest.Add(key);
                    return false;
                }

                // From now on, as for land first walked into: nothing is played back but what a skip asked for.
                Patches[key] = patch = new Patch { Step = target - skipped, Far = true };
            }

            patch.Step = Math.Max(patch.Step, target - ForestMath.MaxCatchUp - skipped);
            for (var i = 0; i < ForestMath.MaxCatchUp && patch.Step < target; i++)
            {
                patch.Step++;
                dirty = true;
                FarStep(world, biomes, ground, forest, cx, cz, patch);
            }

            return patch.Step < target;
        }

        /// <summary>Lines up the chunks round the player for a skip, nearest first.</summary>
        private static void QueueNearest()
        {
            Nearest.Clear();
            var world = GameManager.Instance.World;
            if (world == null)
            {
                return;
            }

            var spots = new List<Vector2Int>();
            for (var x = -SkipReach; x <= SkipReach; x++)
            {
                for (var z = -SkipReach; z <= SkipReach; z++)
                {
                    if (x * x + z * z <= SkipReach * SkipReach)
                    {
                        spots.Add(new Vector2Int(x, z));
                    }
                }
            }

            spots = spots.OrderBy(s => s.sqrMagnitude).ToList();
            foreach (var player in world.Players.list) // every player's surroundings: a dedicated server has no player of its own
            {
                var at = player.GetBlockPosition();
                foreach (var spot in spots)
                {
                    Nearest.Enqueue(new Vector2Int(World.toChunkXZ(at.x) + spot.x, World.toChunkXZ(at.z) + spot.y));
                }
            }
        }

        private static bool Unbuilt(World world, ChunkProviderGenerateWorld provider, int cx, int cz)
        {
            foreach (var player in world.Players.list)
            {
                var at = player.GetBlockPosition();
                var margin = (player.ChunkObserver?.viewDim ?? 12) + FarMargin;
                if (Math.Abs(World.toChunkXZ(at.x) - cx) <= margin && Math.Abs(World.toChunkXZ(at.z) - cz) <= margin)
                {
                    return false;
                }
            }

            return world.GetChunkSync(cx, cz) == null && provider.m_RegionFileManager != null && !provider.m_RegionFileManager.ContainsChunkSync(WorldChunkCache.MakeChunkKey(cx, cz));
        }

        private static bool AnyForest(IBiomeProvider biomes, byte forest, int cx, int cz)
        {
            for (var x = 2; x < 16; x += 6)
            {
                for (var z = 2; z < 16; z += 6)
                {
                    if (biomes.GetBiomeAt(cx * 16 + x, cz * 16 + z)?.m_Id == forest)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void FarStep(World world, IBiomeProvider biomes, ITerrainGenerator ground, byte forest, int cx, int cz, Patch patch)
        {
            // Trunks come down (no stump: the game does not show stumps at a distance).
            for (var i = patch.Dead.Count - 1; i >= 0; i--)
            {
                var d = patch.Dead[i];
                if (d.Due > patch.Step)
                {
                    continue;
                }

                patch.Dead.RemoveAt(i);
                var entry = TreeRecord.At(d.Pos);
                if (entry != null && IsTrunk(entry.bv.Block.GetBlockName()))
                {
                    TreeRecord.Remove(d.Pos);
                }
            }

            for (var i = patch.Saplings.Count - 1; i >= 0; i--)
            {
                var s = patch.Saplings[i];
                var chain = s.Oak ? Oak : Pine;
                var entry = TreeRecord.At(s.Pos);
                var size = entry == null ? -1 : Array.IndexOf(chain, entry.bv.Block.GetBlockName());
                var want = ForestMath.SizeAt(s.Oak, (patch.Step - s.Born) * ForestMath.StepDays);
                if (size >= 0 && want > size)
                {
                    TreeRecord.Change(entry, chain[want]);
                    size = want;
                }

                if (size < 0 || size >= ForestMath.LastSize(s.Oak))
                {
                    patch.Saplings.RemoveAt(i);
                }
            }

            foreach (var entry in new List<DecoObject>(TreeRecord.InChunk(cx, cz)))
            {
                var p = entry.pos;
                var block = entry.bv.Block;
                if (!IsGrownKind(block) || biomes.GetBiomeAt(p.x, p.z)?.m_Id != forest || !ForestMath.Chance(p.x, p.z, patch.Step, 91, ForestMath.CrowdedDeathChance))
                {
                    continue;
                }

                if (!(Crowded(p) || ForestMath.Chance(p.x, p.z, patch.Step, 91, ForestMath.DeathChance)) || Protected(world, p, 4))
                {
                    continue;
                }

                var tall = KindOf(block) == Kind.Pine && Height(block) >= 15;
                TreeRecord.Change(entry, tall ? "treeMountainPineDry21m" : "treeDeadTree01");
                Stand(patch, p);
                farDied++;
            }

            for (var i = 0; i < ForestMath.AttemptsPerStep; i++)
            {
                ForestMath.Attempt(cx, cz, patch.Step, i, out var x, out var z, out var turn);
                int wx = cx * 16 + x, wz = cz * 16 + z;
                if (ForestMath.IsClearing(wx, wz) || biomes.GetBiomeAt(wx, wz)?.m_Id != forest || !TreeRecord.OpenGround(wx, wz) || !FarParent(wx, wz, out var oak))
                {
                    continue;
                }

                var height = ground.GetTerrainHeightAt(wx, wz) + 1f;
                var pos = new Vector3i(wx, (int)(height + 0.5f), wz);
                if (pos.y < 2 || pos.y > 225 || Protected(world, pos, 4) || Worksites.Covers(pos))
                {
                    continue;
                }

                var bv = Block.GetBlockValue(oak ? Oak[0] : Pine[0]);
                bv.rotation = (byte)turn;
                if (TreeRecord.Plant(pos, height, bv))
                {
                    patch.Saplings.Add(new Sapling { Pos = pos, Oak = oak, Born = patch.Step });
                    farSown++;
                }
            }
        }

        private static bool IsTrunk(string name)
        {
            return IsBurntTrunk(name) || name == "treeDeadTree01" || name == "treeMountainPineDry21m";
        }

        /// <summary>The listed entries within a square reach of a spot, across chunk edges.</summary>
        private static IEnumerable<DecoObject> Near(int wx, int wz, int reach)
        {
            for (var cx = World.toChunkXZ(wx - reach); cx <= World.toChunkXZ(wx + reach); cx++)
            {
                for (var cz = World.toChunkXZ(wz - reach); cz <= World.toChunkXZ(wz + reach); cz++)
                {
                    foreach (var d in TreeRecord.InChunk(cx, cz))
                    {
                        if (Math.Abs(d.pos.x - wx) <= reach && Math.Abs(d.pos.z - wz) <= reach)
                        {
                            yield return d;
                        }
                    }
                }
            }
        }

        private static bool Crowded(Vector3i p)
        {
            foreach (var d in Near(p.x, p.z, 3))
            {
                if ((d.pos.x != p.x || d.pos.z != p.z) && IsGrownKind(d.bv.Block))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The same room and parent rules as on built land, read from the list.</summary>
        private static bool FarParent(int wx, int wz, out bool oak)
        {
            oak = false;
            if (Full(wx, wz))
            {
                return false;
            }

            int oakFar = int.MaxValue, pineFar = int.MaxValue;
            foreach (var d in Near(wx, wz, ForestMath.SeedRange))
            {
                var kind = KindOf(d.bv.Block);
                if (kind == Kind.None)
                {
                    continue;
                }

                int x = d.pos.x - wx, z = d.pos.z - wz, far = x * x + z * z;
                if (Math.Abs(x) <= ForestMath.Spacing && Math.Abs(z) <= ForestMath.Spacing)
                {
                    return false;
                }

                if (far <= ForestMath.SeedRange * ForestMath.SeedRange)
                {
                    if (kind == Kind.Oak)
                    {
                        oakFar = Math.Min(oakFar, far);
                    }
                    else if (kind == Kind.Pine)
                    {
                        pineFar = Math.Min(pineFar, far);
                    }
                }
            }

            return ForestMath.Parent(wx, wz, oakFar, pineFar, out oak);
        }
    }
}

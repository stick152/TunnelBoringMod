using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Pine forest slowly takes back its meadows. Saplings seed within reach of a grown tree, grow by age, and become parents in turn; some patches
    /// stay open for good. The rest of the cycle (trees dying, underbrush and burnt ground recovering) is in ForestCycle.cs. The record is our own and is saved with the game: a chunk that was not loaded
    /// is brought up to date one step at a time when it next is. Server side only. The rules are in <see cref="ForestMath"/>.
    /// Nothing seeds on land claims or near a bedroll, inside a POI or trader area, on anything but forest ground, or beside built blocks.
    /// </summary>
    public static partial class ForestRecovery
    {
        public static bool Enabled = true;

        private static readonly string[] Oak = { "tbmSownOak1m", "tbmSownOak8m", "treeOakSml01", "treeOakMed01", "treeOakLrg01" };
        private static readonly string[] Pine = { "tbmSownPine1m", "treeMountainPine12m", "treeMountainPine19m", "treeMountainPine27m" };

        private class Sapling
        {
            public Vector3i Pos;
            public bool Oak;
            public int Born;
        }

        private class Patch
        {
            public int Step;
            public List<Sapling> Saplings = new List<Sapling>();
            public List<Dead> Dead = new List<Dead>();
            public int[] Heal;   // per column: the step recovery started, minus the step it burned, or 0
            public bool Far;     // only ever run on the tree list; not worth saving while it holds nothing
        }

        private static readonly Dictionary<long, Patch> Patches = new Dictionary<long, Patch>();
        private static bool loaded;
        private static ulong anchorTime;
        private static double anchorDays;
        private static double speed = ForestMath.DefaultSpeed;
        private static bool dirty;
        private static float nextSave;
        private static float nextScan;
        private static int sown;
        private static readonly List<Chunk> Pending = new List<Chunk>();

        private static string FilePath { get { return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.forest.txt"); } }

        private static long Key(int cx, int cz)
        {
            return ((long)cx << 32) | (uint)cz;
        }

        /// <summary>From the game update: brings loaded chunks up to the current step, a couple of milliseconds a frame.</summary>
        public static void Tick()
        {
            var world = GameManager.Instance.World;
            GlobalSettings.EnsureLoaded();
            if (world == null || world.IsRemote() || !loaded)
            {
                return;
            }

            if (dirty && Time.time >= nextSave)
            {
                Save();
            }

            ScorchTick(world);
            if (!Enabled)
            {
                return;
            }

            var days = Days(world);
            TickFar(world, days);
            if (Pending.Count == 0)
            {
                if (Time.time < nextScan)
                {
                    return;
                }

                nextScan = Time.time + 1f;
                // Furthest behind last in the list, so it is taken first: neighbours move on more or less together.
                Pending.AddRange(world.ChunkCache.GetChunkArrayCopySync().Where(c => StepOf(c) < Target(c, days)).OrderByDescending(StepOf));
            }

            var clock = Stopwatch.StartNew();
            while (Pending.Count > 0 && clock.ElapsedMilliseconds < 2)
            {
                var chunk = Pending[Pending.Count - 1];
                Pending.RemoveAt(Pending.Count - 1);
                if (world.GetChunkSync(chunk.X, chunk.Z) != chunk || !Ready(world, chunk))
                {
                    continue;
                }

                Advance(world, chunk, Target(chunk, days));
            }
        }

        private static double Days(World world)
        {
            return ForestMath.Days(world.worldTime, anchorTime, anchorDays, speed);
        }

        private static int Target(Chunk chunk, double days)
        {
            return ForestMath.StepAt(days, chunk.X, chunk.Z);
        }

        private static int StepOf(Chunk chunk)
        {
            return Patches.TryGetValue(Key(chunk.X, chunk.Z), out var patch) ? patch.Step : -1;
        }

        /// <summary>The chunk and the eight round it are loaded and decorated: seeds look for parents across the edges.</summary>
        private static bool Ready(World world, Chunk chunk)
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var z = -1; z <= 1; z++)
                {
                    if (!(world.GetChunkSync(chunk.X + x, chunk.Z + z) is Chunk near) || near.NeedsDecoration || near.InProgressDecorating)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Brings a chunk up to date in one go, so it changes once instead of playing its missed steps back in front of you. A chunk seen for the
        /// first time starts from now: the land you have not been to is as the world made it.
        /// </summary>
        private static void Advance(World world, Chunk chunk, int target)
        {
            var key = Key(chunk.X, chunk.Z);
            if (!Patches.TryGetValue(key, out var patch))
            {
                Patches[key] = patch = new Patch { Step = target - skipped };
                dirty = true;
            }

            patch.Far = false;
            // Beyond this many the oldest are let go (skipped days are all kept), and no more than that many in one turn: it bounds the hitch.
            patch.Step = Math.Max(patch.Step, target - ForestMath.MaxCatchUp - skipped);
            for (var turn = 0; turn < ForestMath.MaxCatchUp && patch.Step < target; turn++)
            {
                patch.Step++;
                dirty = true;
                Step(world, chunk, patch);
            }
        }

        private static void Step(World world, Chunk chunk, Patch patch)
        {
            Grow(world, patch);
            Cycle(world, chunk, patch);
            var forest = world.Biomes.GetBiome("pine_forest");
            for (var i = 0; forest != null && i < ForestMath.AttemptsPerStep; i++)
            {
                ForestMath.Attempt(chunk.X, chunk.Z, patch.Step, i, out var x, out var z, out var turn);
                if (chunk.GetBiomeId(x, z) != forest.m_Id && !Recovering(patch, x, z))
                {
                    continue;
                }

                var wx = chunk.X * 16 + x;
                var wz = chunk.Z * 16 + z;
                var pos = new Vector3i(wx, chunk.GetTerrainHeight(x, z) + 1, wz);
                var why = Refusal(world, pos, out var oak);
                if (why != null && why.StartsWith("no grown", StringComparison.Ordinal))
                {
                    oak = ForestMath.IsOakGround(wx, wz);   // carried in on the wind
                }

                // On recovering burnt ground with no parent near, one seed in four still arrives on the wind.
                if (why != null && !(why.StartsWith("no grown", StringComparison.Ordinal) && Recovering(patch, x, z) && ForestMath.Chance(wx, wz, patch.Step, 90, 0.25)))
                {
                    continue;
                }

                var bv = Block.GetBlockValue(oak ? Oak[0] : Pine[0]);
                bv.rotation = (byte)turn;
                world.SetBlockRPC(pos, bv);
                patch.Saplings.Add(new Sapling { Pos = pos, Oak = oak, Born = patch.Step });
                sown++;
            }
        }

        private static void Grow(World world, Patch patch)
        {
            for (var i = patch.Saplings.Count - 1; i >= 0; i--)
            {
                var s = patch.Saplings[i];
                var chain = s.Oak ? Oak : Pine;
                var bv = world.GetBlock(s.Pos);
                var size = bv.isair || bv.ischild ? -1 : Array.IndexOf(chain, bv.Block.GetBlockName());
                if (size < 0)
                {
                    // Cut down, or something else is there now.
                    patch.Saplings.RemoveAt(i);
                    continue;
                }

                if (Worksites.Covers(s.Pos))
                {
                    continue;   // it waits while the ground is being worked
                }

                var want = ForestMath.SizeAt(s.Oak, (patch.Step - s.Born) * ForestMath.StepDays);
                if (want > size)
                {
                    // Never downwards: the game's own wild growth may already have taken it further.
                    var next = Block.GetBlockValue(chain[want]);
                    if (WildTrees.HasRoom(world, s.Pos, bv.Block, next.Block))
                    {
                        next.rotation = bv.rotation;
                        world.SetBlockRPC(s.Pos, next);
                        size = want;
                    }
                }

                if (size >= ForestMath.LastSize(s.Oak))
                {
                    patch.Saplings.RemoveAt(i);
                }
            }
        }

        private static bool IsGroundPlant(BlockValue bv)
        {
            return bv.isair || (!(bv.Block is BlockModelTree) && !bv.Block.isMultiBlock && bv.Block.GetBlockName().StartsWith("tree", StringComparison.Ordinal));
        }

        /// <summary>Null when a seed could take here (and which kind it would be), otherwise the reason it cannot.</summary>
        private static string Refusal(World world, Vector3i pos, out bool oak)
        {
            oak = false;
            if (Worksites.Covers(pos))
            {
                return "on a worksite";
            }

            if (ForestMath.IsClearing(pos.x, pos.z))
            {
                return "a permanent clearing";
            }

            if (pos.y < 2 || pos.y > 225 || world.GetBlock(pos + Vector3i.down).Block.GetBlockName() != "terrForestGround")
            {
                return "not on forest ground";
            }

            for (var y = 0; y < 2; y++)
            {
                if (!IsGroundPlant(world.GetBlock(pos + new Vector3i(0, y, 0))))
                {
                    return "something is in the way";
                }
            }

            if (world.IsWithinTraderArea(pos) || world.ChunkCache.ChunkProvider.GetDynamicPrefabDecorator()?.GetPrefabFromWorldPosInside(pos.x, pos.z) != null)
            {
                return "inside a POI or trader area";
            }

            if (Claimed(pos, 4))
            {
                return "on a land claim or near a bedroll";
            }

            // Roads, paths, floors and walls: forest ground all round, and nothing but plants and terrain just above it.
            for (var x = -2; x <= 2; x++)
            {
                for (var z = -2; z <= 2; z++)
                {
                    for (var y = 0; y <= 2; y++)
                    {
                        var bv = world.GetBlock(pos + new Vector3i(x, y, z));
                        if (!bv.isair && !bv.Block.shape.IsTerrain() && !bv.Block.GetBlockName().StartsWith("tree", StringComparison.Ordinal) && !bv.Block.GetBlockName().StartsWith("tbmSown", StringComparison.Ordinal))
                        {
                            return "beside something built";
                        }
                    }
                }
            }

            return Parent(world, pos, out oak);
        }

        private static bool Claimed(Vector3i pos, int margin)
        {
            var list = GameManager.Instance.GetPersistentPlayerList();
            if (list == null)
            {
                return false;
            }

            var reach = (GameStats.GetInt(EnumGameStats.LandClaimSize) - 1) / 2 + margin;
            bool Near(Vector3i p) => Math.Abs(p.x - pos.x) <= reach && Math.Abs(p.z - pos.z) <= reach;
            return list.m_lpBlockMap.Keys.Any(Near) || list.Players.Values.Any(p => p.HasBedrollPos && Near(p.BedrollPos));
        }

        private enum Kind { None, Oak, Pine, Other }

        /// <summary>A grown oak or pine: one that seeds, ages and can burn to a trunk.</summary>
        internal static bool IsGrownKind(Block block)
        {
            var kind = KindOf(block);
            return kind == Kind.Oak || kind == Kind.Pine;
        }

        private static Kind KindOf(Block block)
        {
            if (!(block is BlockModelTree))
            {
                return Kind.None;
            }

            var name = block.GetBlockName();
            if (name.StartsWith("treeJuniper", StringComparison.Ordinal))
            {
                return Kind.None;   // underbrush: a tree may seed beside it
            }

            var young = name.EndsWith("1m", StringComparison.Ordinal) && (name.StartsWith("treePlanted", StringComparison.Ordinal) || name.StartsWith("tbmSown", StringComparison.Ordinal))
                || name == "treePlantedOak08m" || name == "tbmSownOak8m";
            if (young || name.Contains("Dry") || name.Contains("Dead") || name.Contains("Burnt") || name.Contains("Stump"))
            {
                return Kind.Other;
            }

            if (name.StartsWith("treeOak", StringComparison.Ordinal) || name.StartsWith("treePlantedOak", StringComparison.Ordinal))
            {
                return Kind.Oak;
            }

            return name.StartsWith("treeMountainPine", StringComparison.Ordinal) || name.StartsWith("treePlantedMountainPine", StringComparison.Ordinal) || name.StartsWith("treeFir", StringComparison.Ordinal)
                ? Kind.Pine
                : Kind.Other;
        }

        /// <summary>
        /// Whether the ground round a spot already holds its fill of oaks and pines of any age. Read from the tree record, so built and unbuilt
        /// land count the same way.
        /// </summary>
        private static bool Full(int wx, int wz)
        {
            var reach = ForestMath.CrowdRadius;
            var standing = 0;
            foreach (var d in Near(wx, wz, reach))
            {
                int x = d.pos.x - wx, z = d.pos.z - wz;
                if (x * x + z * z <= reach * reach && (IsGrownKind(d.bv.Block) || d.bv.Block.GetBlockName().StartsWith("tbmSown", StringComparison.Ordinal))
                    && ++standing >= ForestMath.CrowdLimit)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Room from other trees, and the kind of the nearest grown oak or pine within seeding range.</summary>
        private static string Parent(World world, Vector3i pos, out bool oak)
        {
            oak = false;
            if (Full(pos.x, pos.z))
            {
                return "enough trees round here";
            }

            int oakFar = int.MaxValue, pineFar = int.MaxValue;
            for (var x = -ForestMath.SeedRange; x <= ForestMath.SeedRange; x++)
            {
                for (var z = -ForestMath.SeedRange; z <= ForestMath.SeedRange; z++)
                {
                    var far = x * x + z * z;
                    if (far > ForestMath.SeedRange * ForestMath.SeedRange)
                    {
                        continue;
                    }

                    var p = new Vector3i(pos.x + x, 0, pos.z + z);
                    p.y = world.GetTerrainHeight(p.x, p.z) + 1;
                    var bv = world.GetBlock(p);
                    var kind = bv.isair ? Kind.None : KindOf(bv.Block);
                    if (kind == Kind.None)
                    {
                        continue;
                    }

                    if (Math.Abs(x) <= ForestMath.Spacing && Math.Abs(z) <= ForestMath.Spacing)
                    {
                        return "too close to another tree";
                    }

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

            return ForestMath.Parent(pos.x, pos.z, oakFar, pineFar, out oak) ? null : "no grown oak or pine within " + ForestMath.SeedRange + " blocks";
        }

        private static int skipped;     // steps skipped this session, all to be played back

        /// <summary>Test aid: moves the forest's clock on; the land then catches up, loaded and nearby first, playing every skipped day.</summary>
        public static string Skip(int days)
        {
            if (!loaded)
            {
                return "The forest record is not loaded.";
            }

            anchorDays += days;
            skipped += (days + ForestMath.StepDays - 1) / ForestMath.StepDays;
            QueueNearest();
            dirty = true;
            Pending.Clear();
            nextScan = 0f;
            return $"Skipped {days} forest days. They are played out over the next while, the land round you first; see tbm forest.";
        }

        /// <summary>Sets how many forest days pass in a game day; the clock carries on from where it is. Saved with the game.</summary>
        public static string SetSpeed(World world, double value)
        {
            if (!loaded)
            {
                return "The forest record is not loaded.";
            }

            anchorDays = Days(world);
            anchorTime = world.worldTime;
            speed = value;
            dirty = true;
            return Status(world);
        }

        public static string Status(World world)
        {
            if (!loaded)
            {
                return "The forest record is not loaded.";
            }

            var days = Days(world);
            var behind = world.ChunkCache.GetChunkArrayCopySync().Count(c => StepOf(c) < Target(c, days) && Ready(world, c));
            return $"Forest recovery {(Enabled ? "on" : "off")}: forest day {(int)days}, {speed:0.#} forest days to a game day, {behind} loaded chunks still catching up, "
                + $"{Patches.Values.Sum(p => p.Saplings.Count)} young trees on record, {sown} seeded this session. "
                + $"This session: {died} trees died, {scorched} columns scorched by fire; {Patches.Values.Sum(p => p.Dead.Count)} dead trunks and stumps standing. "
                + $"Unbuilt land: {farSown} seeded, {farDied} died, {Nearest.Count} nearby chunks still to look at.";
        }

        /// <summary>Why the ground the player stands on can or cannot take a seed.</summary>
        public static string Here(World world, Vector3i at)
        {
            var pos = new Vector3i(at.x, world.GetTerrainHeight(at.x, at.z) + 1, at.z);
            var forest = world.Biomes.GetBiome("pine_forest");
            var burnt = world.Biomes.GetBiome("burnt_forest");
            if (!(world.GetChunkFromWorldPos(pos) is Chunk chunk) || forest == null || burnt == null)
            {
                return "Here: not loaded.";
            }

            var cx = World.toBlockXZ(pos.x);
            var cz = World.toBlockXZ(pos.z);
            var biome = chunk.GetBiomeId(cx, cz);
            if (biome == burnt.m_Id)
            {
                var heal = Patches.TryGetValue(Key(chunk.X, chunk.Z), out var patch) && patch.Heal != null ? patch.Heal[cx + cz * 16] : 0;
                return "Here: burnt forest, " + (heal > 0 ? "recovering for " + (patch.Step - heal) * ForestMath.StepDays + " days" : "not yet recovering (it spreads in from living forest)") + ".";
            }

            if (biome != forest.m_Id)
            {
                return "Here: not pine forest.";
            }

            var why = Refusal(world, pos, out var oak);
            return "Here: " + (why ?? (oak ? "an oak" : "a pine") + " seed could take");
        }

        public static void Load()
        {
            Clear();
            var world = GameManager.Instance.World;
            if (world == null || world.IsRemote())
            {
                return;
            }

            anchorTime = world.worldTime;
            try
            {
                if (File.Exists(FilePath))
                {
                    var culture = CultureInfo.InvariantCulture;
                    Patch patch = null;
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        var f = line.Split(' ');
                        if (f[0] == "F" && f.Length >= 4)
                        {
                            anchorTime = ulong.Parse(f[1], culture);
                            anchorDays = double.Parse(f[2], culture);
                            speed = double.Parse(f[3], culture);
                        }
                        else if (f[0] == "T" && f.Length >= 3)
                        {
                            // A record from before the forest had its own clock (start time, days skipped): carry on from the day it was at.
                            anchorDays = ForestMath.Days(world.worldTime, ulong.Parse(f[1], culture), int.Parse(f[2], culture), 1);
                            dirty = true;
                        }
                        else if (f[0] == "C" && f.Length >= 4)
                        {
                            patch = new Patch { Step = int.Parse(f[3], culture) };
                            Patches[Key(int.Parse(f[1], culture), int.Parse(f[2], culture))] = patch;
                        }
                        else if (f[0] == "D" && f.Length >= 5 && patch != null)
                        {
                            patch.Dead.Add(new Dead { Pos = new Vector3i(int.Parse(f[1], culture), int.Parse(f[2], culture), int.Parse(f[3], culture)), Due = int.Parse(f[4], culture) });
                        }
                        else if (f[0] == "H" && f.Length >= 257 && patch != null)
                        {
                            patch.Heal = f.Skip(1).Take(256).Select(v => int.Parse(v, culture)).ToArray();
                        }
                        else if (f[0] == "S" && f.Length >= 6 && patch != null)
                        {
                            patch.Saplings.Add(new Sapling { Pos = new Vector3i(int.Parse(f[1], culture), int.Parse(f[2], culture), int.Parse(f[3], culture)), Oak = f[4] == "1", Born = int.Parse(f[5], culture) });
                        }
                    }
                }
                else
                {
                    dirty = true;
                }
            }
            catch (Exception e)
            {
                // Leave the file alone and do nothing this session, so a bad read cannot overwrite the record.
                Tbm.Log.Out("Forest: could not read " + FilePath + ": " + e.Message);
                return;
            }

            loaded = true;
            Tbm.Log.Out($"Forest: record loaded, {Patches.Count} chunks, forest day {(int)Days(world)} at {speed:0.#} to a game day");
        }

        public static void Save()
        {
            nextSave = Time.time + 300f;   // the record can cover the whole map: not every minute
            if (!loaded || !dirty)
            {
                return;
            }

            var lines = new List<string> { FormattableString.Invariant($"F {anchorTime} {anchorDays} {speed}") };
            foreach (var pair in Patches)
            {
                if (pair.Value.Far && pair.Value.Saplings.Count == 0 && pair.Value.Dead.Count == 0)
                {
                    continue;
                }

                lines.Add($"C {(int)(pair.Key >> 32)} {(int)pair.Key} {pair.Value.Step}");
                lines.AddRange(pair.Value.Saplings.Select(s => $"S {s.Pos.x} {s.Pos.y} {s.Pos.z} {(s.Oak ? 1 : 0)} {s.Born}"));
                lines.AddRange(pair.Value.Dead.Select(d => $"D {d.Pos.x} {d.Pos.y} {d.Pos.z} {d.Due}"));
                if (pair.Value.Heal != null && pair.Value.Heal.Any(h => h != 0))
                {
                    lines.Add("H " + string.Join(" ", pair.Value.Heal));
                }
            }

            try
            {
                File.WriteAllLines(FilePath, lines);
                dirty = false;
            }
            catch (Exception e)
            {
                Tbm.Log.Out("Forest: could not write " + FilePath + ": " + e.Message);
            }
        }

        public static void Clear()
        {
            Patches.Clear();
            Pending.Clear();
            Nearest.Clear();
            skipped = 0;
            loaded = false;
            dirty = false;
            anchorDays = 0;
            speed = ForestMath.DefaultSpeed;
            sown = 0;
            farSown = 0;
            farDied = 0;
            farCursor = 0;
            NoForest.Clear();
            died = 0;
            scorched = 0;
            ToScorch.Clear();
            nextScan = 0f;
        }
    }
}

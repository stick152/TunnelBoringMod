using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Fire in buildings: a torch can set furniture, cloth and wood alight, and it passes block to block. Burnt-out walls stay charred or burn
    /// through (the game then collapses what they held up), furniture and loot are destroyed, appliances are wrecked. Runs on the host; goes on out of sight
    /// (<see cref="FireAnchors"/>) and is saved with the game.
    /// Rules in <see cref="BuildingFireMath"/>.
    /// </summary>
    internal static partial class BuildingFire
    {
        private class Burning
        {
            public Vector3i Pos;
            public int Type;
            public BuildingFireMath.Fuel Fuel;
            public float Age, Life;
            public double Peak;                     // kW at its height
            public float Grow;

            public double Curve => HeatMath.Curve(Age, Life, Grow);
            public List<Vector3i> Cells;            // all the cells of a block that covers several
            public FireEffects.Torch Torch;
            public bool Smokes, Lit;
            public bool Turned, Swapped;            // gone over to its burnt look; and to one of the game's burnt blocks
        }

        private const int MaxSmoke = 8;
        private const int MaxLights = 4;
        private const int MaxSounds = 3;
        private const float SeenFrom = 120f;

        private static readonly Dictionary<Vector3i, Burning> Alight = new Dictionary<Vector3i, Burning>();
        private static readonly Dictionary<Vector3i, (double Heat, float At)> Warming = new Dictionary<Vector3i, (double, float)>();
        private static readonly Dictionary<Vector3i, double> Gains = new Dictionary<Vector3i, double>();   // kW/m2 this pass
        private static readonly System.Random Roll = new System.Random();
        private static float wait, passedAt;
        private static int burnedThrough, charred, wrecked;
        private static int burntOut, rainedOut;      // how blocks stopped burning, since the fire began
        private static float rainSaid;
        private static readonly Dictionary<Vector3i, string> Saved = new Dictionary<Vector3i, string>();   // from the last session, waiting for their ground

        public static void Clear()
        {
            foreach (var b in Alight.Values)
            {
                Douse(b, true);
            }

            Alight.Clear();
            Warming.Clear();
            Saved.Clear();
            Spent.Clear();
            Piles.Clear();
            Shed.Clear();
            FireLoose.Clear();
            burnedThrough = charred = wrecked = burntOut = rainedOut = 0;
        }

        public static bool Any => Alight.Count > 0 || Saved.Count > 0 || Piles.Count > 0;

        /// <summary>Every burning block, for holding its ground loaded.</summary>
        public static void Where(List<Vector3i> into)
        {
            into.AddRange(Alight.Keys);
            into.AddRange(Saved.Keys);
            into.AddRange(Piles.Keys);
        }

        /// <summary>A line a burning block for the fire's save file, and the reading of one.</summary>
        public static IEnumerable<string> Save()
        {
            return Alight.Values
                .Select(b => FormattableString.Invariant(
                    $"H {b.Pos.x} {b.Pos.y} {b.Pos.z} {Block.list[b.Type].GetBlockName()} {(int)b.Fuel} {b.Age:0.#} {b.Life:0.#} {b.Peak:0.#} {b.Grow:0.#} {(b.Turned ? 1 : 0)} {(b.Swapped ? 1 : 0)}"))
                .Concat(Saved.Values)
                .Concat(SaveEmbers());
        }

        public static void Load(Vector3i pos, string line)
        {
            Saved[pos] = line;
        }

        /// <summary>Sets alight again what was burning, as its ground comes back; what has changed since is let go.</summary>
        private static void Restore(World world)
        {
            foreach (var saved in Saved.ToList())
            {
                if (!TreeFire.Ready(world, saved.Key))
                {
                    continue;
                }

                Saved.Remove(saved.Key);
                var f = saved.Value.Split(' ');
                var bv = world.GetBlock(saved.Key);
                if (f.Length < 12 || bv.isair || bv.ischild || bv.Block.GetBlockName() != f[4])
                {
                    continue;
                }

                var c = CultureInfo.InvariantCulture;
                Alight[saved.Key] = new Burning
                {
                    Pos = saved.Key, Type = bv.type, Fuel = (BuildingFireMath.Fuel)int.Parse(f[5], c), Age = float.Parse(f[6], c), Life = float.Parse(f[7], c),
                    Peak = double.Parse(f[8], c), Grow = float.Parse(f[9], c), Turned = f[10] == "1", Swapped = f[11] == "1", Cells = Cells(world, saved.Key, bv),
                };
            }
        }

        /// <summary>Where the heat is: the burning blocks gathered into groups a few blocks across, each with its middle and power in kW.</summary>
        public static List<(Vector3 Middle, double Kw)> Hot()
        {
            return Alight.Values.GroupBy(b => (b.Pos.x >> 2, b.Pos.y >> 2, b.Pos.z >> 2))
                .Select(g => (g.Aggregate(Vector3.zero, (sum, b) => sum + b.Pos.ToVector3()) / g.Count(), g.Sum(b => b.Peak * b.Curve)))
                .ToList();
        }

        /// <summary>Every column of ground within a distance of any of the heat.</summary>
        public static HashSet<Vector2Int> Around(List<(Vector3 Middle, double Kw)> hot, int range)
        {
            var columns = new HashSet<Vector2Int>();
            foreach (var (middle, _) in hot)
            {
                for (var x = -range; x <= range; x++)
                {
                    for (var z = -range; z <= range; z++)
                    {
                        if (x * x + z * z <= range * range)
                        {
                            columns.Add(new Vector2Int((int)middle.x + x, (int)middle.z + z));
                        }
                    }
                }
            }

            return columns;
        }

        /// <summary>Shrubs and hedges standing out in the yard take the building's radiated heat.</summary>
        private static void WarmYard(World world)
        {
            var hot = Hot();
            foreach (var column in Around(hot, 10))
            {
                var pos = new Vector3i(column.x, world.GetTerrainHeight(column.x, column.y) + 1, column.y);
                var bv = world.GetBlock(pos);
                if (bv.isair || bv.ischild || Alight.ContainsKey(pos) || !YardPlant(bv.Block.GetBlockName()))
                {
                    continue;
                }

                var at = pos.ToVector3();
                var middle = at + new Vector3(0.5f, 0.8f, 0.5f);
                var flux = hot.Sum(h =>
                {
                    var one = HeatMath.Flux(h.Kw, Vector3.Distance(h.Middle, at));
                    return one < 0.1 ? one : one * HeatShade.Through(world, h.Middle + new Vector3(0.5f, 0.5f, 0.5f), middle);
                });
                if (flux >= HeatMath.LeastIgniting)
                {
                    Gains.TryGetValue(pos, out var gain);
                    Gains[pos] = gain + flux;
                }
            }
        }

        private static bool YardPlant(string name)
        {
            return name.StartsWith("plantShrub", StringComparison.Ordinal) || name.StartsWith("plantHedge", StringComparison.Ordinal);
        }

        private static HeatMath.Material MaterialOf(BuildingFireMath.Fuel fuel, string name)
        {
            if (YardPlant(name))
            {
                return HeatMath.LeafyCrown;
            }

            switch (fuel)
            {
                case BuildingFireMath.Fuel.Soft: return HeatMath.Cloth;
                case BuildingFireMath.Fuel.Wood: return HeatMath.Timber;
                case BuildingFireMath.Fuel.Tough: return HeatMath.Reinforced;
                case BuildingFireMath.Fuel.Burnt: return HeatMath.CharredWood;
                default: return Appliance;
            }
        }

        // Takes a room well alight to wreck one (assumed).
        private static readonly HeatMath.Material Appliance = new HeatMath.Material(30, 500);

        /// <summary>Whether fire from outside can do anything to the block in this cell, and what it is made of.</summary>
        public static bool Burnable(World world, Vector3i pos, out HeatMath.Material material)
        {
            material = default;
            var bv = world.GetBlock(pos);
            if (bv.isair || bv.ischild)
            {
                return false;
            }

            var at = pos;
            var fuel = At(world, ref at, out bv);
            if (fuel == BuildingFireMath.Fuel.None)
            {
                return false;
            }

            material = MaterialOf(fuel, bv.Block.GetBlockName());
            return true;
        }

        /// <summary>Adds heat toward lighting a block, 1 being enough; at that it catches, or an appliance is wrecked.</summary>
        public static bool Take(World world, Vector3i pos, double progress)
        {
            var fuel = At(world, ref pos, out var bv);
            if (fuel == BuildingFireMath.Fuel.None || Alight.ContainsKey(pos))
            {
                return false;
            }

            Warming.TryGetValue(pos, out var warm);
            var heat = warm.Heat + progress;
            if (heat < 1)
            {
                Warming[pos] = (heat, Time.time);
                return false;
            }

            if (IsSpent(pos, bv) || Protected(world, pos, bv))
            {
                return false;
            }

            if (fuel == BuildingFireMath.Fuel.Appliance)
            {
                var changes = new List<BlockChangeInfo>();
                Wreck(world, pos, changes);
                GameManager.Instance.SetBlocksRPC(changes);
                FireLoose.Note(pos);
                Warming.Remove(pos);
            }
            else if (Alight.Count < FireRealism.BuildingBlocks)
            {
                Light(world, pos, bv, fuel);
            }
            else
            {
                return false;
            }

            return true;
        }

        /// <summary>How far a block is toward lighting, 1 being there.</summary>
        public static double Warmth(World world, Vector3i pos)
        {
            return At(world, ref pos, out _) != BuildingFireMath.Fuel.None && Warming.TryGetValue(pos, out var warm) ? warm.Heat : 0;
        }

        /// <summary>Everything burning here, for what it does to anything alive.</summary>
        internal static void Sources(List<FireHarm.Source> into)
        {
            foreach (var b in Alight.Values)
            {
                var curve = b.Curve;
                into.Add(new FireHarm.Source(b.Pos.ToVector3() + new Vector3(0.5f, 0f, 0.5f), 0, 2f, b.Peak * curve, 1f, curve * HeatMath.Contact));
            }
        }

        public static bool IsAlight(Vector3i pos)
        {
            return Alight.ContainsKey(pos);
        }

        public static string Status()
        {
            return $"Buildings: {Alight.Count} blocks burning, {charred} left charred, {burnedThrough} burned away, {wrecked} appliances wrecked, {Piles.Count} ember piles live.";
        }

        private static int Paint(string name)
        {
            return BlockTextureData.list?.FirstOrDefault(t => t != null && t.Name == name)?.ID ?? 0;
        }

        private static bool BurntPaint(World world, Vector3i pos)
        {
            var face = (int)(world.ChunkCache.GetTextureFull(pos) & 0xFF);
            return face != 0 && (face == Paint("txName_WoodPaneling_burnt") || face == Paint("txName_Siding_white_burnt"));
        }

        /// <summary>The block that covers this cell, and what it is to a fire.</summary>
        private static BuildingFireMath.Fuel At(World world, ref Vector3i pos, out BlockValue bv)
        {
            bv = world.GetBlock(pos);
            if (bv.isair)
            {
                return BuildingFireMath.Fuel.None;
            }

            if (bv.ischild)
            {
                pos = bv.Block.multiBlockPos.GetParentPos(pos, bv);
                bv = world.GetBlock(pos);
            }

            if (bv.isair || bv.Block.shape.IsTerrain())
            {
                return BuildingFireMath.Fuel.None;
            }

            var fuel = BuildingFireMath.Of(bv.Block.blockMaterial.id, bv.Block.GetBlockName());
            return fuel == BuildingFireMath.Fuel.Wood && BurntPaint(world, pos) ? BuildingFireMath.Fuel.Burnt : fuel;
        }

        /// <summary>With the trader setting protecting, fire keeps off trader areas, land claims and what players have put down.</summary>
        internal static bool Protected(World world, Vector3i pos, BlockValue bv)
        {
            if (ForestRecovery.Kept(world, pos, 0))
            {
                return true;
            }

            if (World.SandboxUseTraderArea != TraderAreaStates.Default)
            {
                return false;
            }

            var entity = world.GetTileEntity(pos);
            return bv.Block.GetBlockName().EndsWith("_Player", StringComparison.Ordinal)
                || (entity is TileEntityComposite composite && composite.PlayerPlaced)
                || (entity is TileEntityWorkstation station && station.IsPlayerPlaced);
        }

        /// <summary>A torch blow on a block. True when the block is one for this fire (whether or not it caught).</summary>
        public static bool TorchHit(World world, EntityPlayer player, Vector3i pos)
        {
            var fuel = At(world, ref pos, out var bv);
            if (fuel == BuildingFireMath.Fuel.None)
            {
                return false;
            }

            if (Alight.ContainsKey(pos) || IsSpent(pos, bv))
            {
                return true;
            }

            if (Protected(world, pos, bv))
            {
                FireNet.Tell(player, "This is protected: it will not burn.");
                return true;
            }

            if (Roll.NextDouble() < BuildingFireMath.TorchChance(fuel))
            {
                Light(world, pos, bv, fuel);
                FireNet.Tell(player, "It catches fire!");
            }

            return true;
        }

        /// <summary>Test aid: lights the nearest furniture or cloth, or says where the nearest house is.</summary>
        public static string LightNear(World world, Vector3i at)
        {
            const int Out = 30;
            var spots = new List<Vector3i>();
            for (var x = -Out; x <= Out; x++)
            {
                for (var z = -Out; z <= Out; z++)
                {
                    for (var y = -8; y <= 12; y++)
                    {
                        spots.Add(new Vector3i(x, y, z));
                    }
                }
            }

            foreach (var spot in spots.OrderBy(s => s.x * s.x + s.y * s.y * 4 + s.z * s.z))
            {
                var pos = at + spot;
                if (world.GetChunkFromWorldPos(pos) != null && At(world, ref pos, out var bv) == BuildingFireMath.Fuel.Soft && (bv.Block.blockMaterial.id == "Mfurniture" || bv.Block.blockMaterial.id.StartsWith("Mcloth", StringComparison.Ordinal)) && !Alight.ContainsKey(pos) && !Protected(world, pos, bv))
                {
                    Light(world, pos, bv, BuildingFireMath.Fuel.Soft);
                    return $"Lit {bv.Block.GetBlockName()} at {pos.x} {pos.y} {pos.z}.";
                }
            }

            var house = world.ChunkCache.ChunkProvider.GetDynamicPrefabDecorator()?.allPrefabs
                .Where(p => p.name.StartsWith("house_", StringComparison.Ordinal))
                .OrderBy(p => (p.boundingBoxPosition.ToVector3() - at.ToVector3()).sqrMagnitude).FirstOrDefault();
            if (house == null)
            {
                return "Nothing to light here, and no house found.";
            }

            var mid = house.boundingBoxPosition + new Vector3i(house.boundingBoxSize.x / 2, 0, house.boundingBoxSize.z / 2);
            return $"Nothing to light within {Out} blocks. Nearest house ({house.name}): teleport {mid.x} {world.GetTerrainHeight(mid.x, mid.z) + 3} {mid.z}";
        }

        private static void Light(World world, Vector3i pos, BlockValue bv, BuildingFireMath.Fuel fuel)
        {
            var cells = Cells(world, pos, bv);

            var seconds = Math.Max(20, HeatMath.OnGameClock(BuildingFireMath.BurnMinutes(fuel) / 60, GameStats.GetInt(EnumGameStats.DayNightLength)));
            var life = (float)(seconds * (0.8 + 0.4 * Roll.NextDouble()));
            var soft = fuel == BuildingFireMath.Fuel.Soft;
            var peak = soft ? HeatMath.ClothBlock : fuel == BuildingFireMath.Fuel.Tough ? HeatMath.ReinforcedBlock : HeatMath.TimberBlock;
            Alight[pos] = new Burning { Pos = pos, Type = bv.type, Fuel = fuel, Life = life, Cells = cells, Peak = peak, Grow = soft ? 3f : 8f };
            Warming.Remove(pos);
        }

        /// <summary>All the cells of the block whose parent cell this is.</summary>
        internal static List<Vector3i> Cells(World world, Vector3i pos, BlockValue bv)
        {
            var cells = new List<Vector3i> { pos };
            if (bv.Block.isMultiBlock)
            {
                var dim = bv.Block.multiBlockPos.dim;
                var far = Math.Max(dim.x, Math.Max(dim.y, dim.z));
                for (var x = -far; x <= far; x++)
                {
                    for (var y = -far; y <= far; y++)
                    {
                        for (var z = -far; z <= far; z++)
                        {
                            var cell = pos + new Vector3i(x, y, z);
                            var other = world.GetBlock(cell);
                            if (other.ischild && other.type == bv.type && other.Block.multiBlockPos.GetParentPos(cell, other) == pos)
                            {
                                cells.Add(cell);
                            }
                        }
                    }
                }
            }

            return cells;
        }

        public static void Tick()
        {
            var world = GameManager.Instance.World;
            if (world != null && world.IsRemote())
            {
                ClientTick(world);
                return;
            }

            if (world == null || (!Any && Warming.Count == 0))
            {
                passedAt = Time.time;
                return;
            }

            foreach (var b in Alight.Values)
            {
                if (!FirePerf.Frozen && world.GetChunkFromWorldPos(b.Pos) != null)
                {
                    b.Age += Time.deltaTime;
                }

                var strength = Mathf.Clamp01(0.25f + b.Age / 4f) * Mathf.Clamp(4f * (1f - b.Age / b.Life), 0.3f, 1f);
                b.Torch?.Step(Time.deltaTime, strength, 1f, 0.5f, b.Smokes, b.Lit, Vector3.zero);
            }

            wait -= Time.deltaTime;
            if (wait > 0)
            {
                return;
            }

            wait = 1f;
            var passed = Mathf.Clamp(Time.time - passedAt, 0f, 1.5f);
            passedAt = Time.time;
            Restore(world);
            if (!FirePerf.Frozen)
            {
                var clock = FirePerf.Start();
                var changes = new List<BlockChangeInfo>();
                var chars = new List<Vector3i>();
                var before = Alight.Count;
                BurnDown(world, changes, chars);
                Warm(world, passed);
                if (before > 0 && Alight.Count == 0)
                {
                    Tbm.Log.Out($"Fire: no building block is burning now: {burntOut} burnt out, {rainedOut} put out by rain");
                    burntOut = rainedOut = 0;
                }
                if (changes.Count > 0)
                {
                    GameManager.Instance.SetBlocksRPC(changes);
                }

                foreach (var change in changes.Where(c => c.blockValue.isair))
                {
                    FireLoose.Note(change.blockValueRef.BlockPosition);
                }

                DropShed(world);

                foreach (var change in changes)
                {
                    if (!change.blockValue.isair && change.blockValue.Block.GetBlockName().StartsWith("burntWood", StringComparison.Ordinal))
                    {
                        GameManager.Instance.SetBlockTextureServer(change.blockValueRef.BlockPosition, BlockFace.None, 0, -1);
                    }
                }

                var paint = Paint("txName_WoodPaneling_burnt");
                foreach (var pos in chars)
                {
                    GameManager.Instance.SetBlockTextureServer(pos, BlockFace.None, paint, -1);
                }

                FirePerf.Stop("buildings", clock);
            }

            Draw(world);
        }

        private static void BurnDown(World world, List<BlockChangeInfo> changes, List<Vector3i> chars)
        {
            var rain = WeatherManager.Instance == null ? 0 : Math.Max(0, WeatherManager.Instance.GetCurrentRainfallPercent());
            foreach (var b in Alight.Values.ToList())
            {
                if (world.GetChunkFromWorldPos(b.Pos) == null)
                {
                    Douse(b, true);      // unloaded (more fires than are held loaded): it waits, to go on when someone is back
                    continue;
                }

                var bv = world.GetBlock(b.Pos);
                if (bv.isair || bv.type != b.Type)
                {
                    Douse(b, true);      // broken or fallen
                    Alight.Remove(b.Pos);
                    continue;
                }

                var open = world.GetChunkFromWorldPos(b.Pos) is Chunk over && b.Pos.y >= over.GetHeight(World.toBlockXZ(b.Pos.x), World.toBlockXZ(b.Pos.z));
                if (open && Roll.NextDouble() < FireMath.DouseChance(false, rain))
                {
                    Douse(b, false);
                    Alight.Remove(b.Pos);
                    rainedOut++;
                    continue;
                }

                if (b.Age < b.Life)
                {
                    if (!b.Turned && b.Age >= b.Life / 2)
                    {
                        Turn(b, bv, changes, chars);
                    }


                    continue;
                }

                Douse(b, false);
                Alight.Remove(b.Pos);
                burntOut++;
                Finish(world, b, bv, changes, chars);
            }

            // So that "did the rain put it out?" can be answered from the log.
            if (rain > 0.5 && Alight.Count > 0 && Time.time - rainSaid > 15f)
            {
                rainSaid = Time.time;
                var open = Alight.Keys.Count(p => world.GetChunkFromWorldPos(p) is Chunk c && p.y >= c.GetHeight(World.toBlockXZ(p.x), World.toBlockXZ(p.z)));
                Tbm.Log.Out($"Fire: rain {rain * 100:0}%: {open} of {Alight.Count} burning building blocks are open to the sky; {rainedOut} put out by rain, {burntOut} burnt out");
            }
        }

        /// <summary>Halfway through, wood takes its burnt look: the game's burnt block where one fits the shape, or else burnt paint.</summary>
        private static void Turn(Burning b, BlockValue bv, List<BlockChangeInfo> changes, List<Vector3i> chars)
        {
            b.Turned = true;
            var name = bv.Block.GetBlockName();
            if (b.Fuel != BuildingFireMath.Fuel.Wood || !name.Contains("Shapes:"))
            {
                return;
            }

            var variant = BuildingFireMath.BurntVariant(name, Roll.NextDouble());
            var burnt = variant == null ? BlockValue.Air : Block.GetBlockValue(variant);
            if (burnt.isair)
            {
                chars.Add(b.Pos);
                return;
            }

            burnt.rotation = bv.rotation;
            changes.Add(new BlockChangeInfo(b.Pos, burnt, true));
            b.Type = burnt.type;
            b.Swapped = true;
        }

        private static void Finish(World world, Burning b, BlockValue bv, List<BlockChangeInfo> changes, List<Vector3i> chars)
        {
            var name = bv.Block.GetBlockName();
            var down = bv.Block.DowngradeBlock;
            if (name.StartsWith("curtain", StringComparison.Ordinal) && !down.isair)
            {
                down.rotation = bv.rotation;
                changes.Add(new BlockChangeInfo(b.Pos, down, true));
                burnedThrough++;
            }
            else if ((b.Swapped || b.Fuel == BuildingFireMath.Fuel.Burnt || name.Contains("Shapes:")) && !BuildingFireMath.BurnsAway(name) && BuildingFireMath.StaysStanding(Roll.NextDouble()))
            {
                if (!b.Swapped && b.Fuel != BuildingFireMath.Fuel.Burnt)
                {
                    chars.Add(b.Pos);
                }

                Spent[b.Pos] = name;      // what is left does not light again

                charred++;
            }
            else
            {
                Empty(world, b.Pos);
                changes.Add(new BlockChangeInfo(b.Pos, BlockValue.Air, true));
                burnedThrough++;
                if (Roll.NextDouble() < BuildingFireMath.EmberChance(b.Fuel))
                {
                    Shed.Add(b.Pos);
                }
            }
        }

        /// <summary>Destroys what a container holds, loot not yet looked at included, so none of it drops.</summary>
        internal static void Empty(World world, Vector3i pos)
        {
            var entity = world.GetTileEntity(pos) as ITileEntity;
            var storage = entity?.GetSelfOrFeature<TEFeatureStorage>();
            if (storage != null)
            {
                storage.ItemGrid.Touch();
                storage.SetEmpty();
            }
        }

        /// <summary>Flames on the blocks round each burning one, climbing fastest, and the building's heat on the shrubs outside.</summary>
        private static void Warm(World world, float seconds)
        {
            Gains.Clear();
            foreach (var b in Alight.Values)
            {
                var flux = HeatMath.Contact * b.Curve;
                var thin = BuildingFireMath.BurnsAway(world.GetBlock(b.Pos).Block.GetBlockName());
                foreach (var cell in b.Cells)
                {
                    for (var x = -2; x <= 2; x++)
                    {
                        for (var z = -2; z <= 2; z++)
                        {
                            for (var y = -1; y <= 3; y++)
                            {
                                var share = BuildingFireMath.Heat(x, y, z, thin);
                                if (share <= 0 || !OpenTo(world, cell, x, y, z))
                                {
                                    continue;
                                }

                                var to = cell + new Vector3i(x, y, z);
                                if (At(world, ref to, out _) == BuildingFireMath.Fuel.None || Alight.ContainsKey(to))
                                {
                                    continue;
                                }

                                Gains.TryGetValue(to, out var gain);
                                Gains[to] = gain + share * flux;
                            }
                        }
                    }

                    Drop(world, cell, flux);
                }
            }

            WarmYard(world);
            WarmPiles(world, seconds);
            foreach (var pos in Warming.Keys.ToList())
            {
                var (heat, at) = Warming[pos];
                if (!Gains.ContainsKey(pos) && Time.time - at > 1.5f)
                {
                    heat = HeatMath.Cooled(heat, seconds);
                    if (heat < 0.02)
                    {
                        Warming.Remove(pos);
                    }
                    else
                    {
                        Warming[pos] = (heat, at);
                    }
                }
            }

            foreach (var gain in Gains)
            {
                var pos = gain.Key;
                var fuel = At(world, ref pos, out var bv);
                if (fuel != BuildingFireMath.Fuel.None)
                {
                    Take(world, pos, HeatMath.Progress(MaterialOf(fuel, bv.Block.GetBlockName()), Math.Min(HeatMath.MostFlux, gain.Value), seconds));
                    if (YardPlant(bv.Block.GetBlockName()))
                    {
                        PreSmoke.Report(pos.ToVector3() + new Vector3(0.5f, 0.8f, 0.5f), Warmth(world, pos), 0.8f);   // radiated, not touched
                    }
                }
            }
        }

        /// <summary>Burning pieces falling from a block with nothing under it.</summary>
        private static void Drop(World world, Vector3i from, double flux)
        {
            for (var down = 1; down <= BuildingFireMath.DropReach; down++)
            {
                var to = from + new Vector3i(0, -down, 0);
                if (to.y <= 0)
                {
                    return;
                }

                if (world.GetBlock(to).isair)
                {
                    continue;
                }

                // One straight below is already heated as a neighbour.
                if (down > 1 && At(world, ref to, out _) != BuildingFireMath.Fuel.None && !Alight.ContainsKey(to))
                {
                    Gains.TryGetValue(to, out var gain);
                    Gains[to] = gain + BuildingFireMath.DropShare * flux;
                }

                return;
            }
        }

        /// <summary>Flames pass through air only: across a gap, everything between must be empty.</summary>
        private static bool OpenTo(World world, Vector3i from, int x, int y, int z)
        {
            if (x == 0 && z == 0)
            {
                for (var i = 1; i < y; i++)
                {
                    if (!world.GetBlock(from + new Vector3i(0, i, 0)).isair)
                    {
                        return false;
                    }
                }
            }
            else if (y == 0 && Math.Abs(x) + Math.Abs(z) == 2)
            {
                return world.GetBlock(from + new Vector3i(x / 2, 0, z / 2)).isair;
            }

            return true;
        }

        private static void Wreck(World world, Vector3i pos, List<BlockChangeInfo> changes)
        {
            var scrap = Block.GetBlockValue("scrapMetalPile");
            var below = world.GetBlock(pos + new Vector3i(0, -1, 0));
            Empty(world, pos);
            changes.Add(new BlockChangeInfo(pos, scrap.isair || scrap.Block.isMultiBlock || below.isair ? BlockValue.Air : scrap, true));
            wrecked++;
        }

        private static void Douse(Burning b, bool atOnce)
        {
            b.Torch?.Remove(atOnce);
            b.Torch = null;
        }

        private static void Draw(World world)
        {
            var player = world.GetPrimaryPlayer();
            if (player == null || GameManager.IsDedicatedServer)
            {
                return;
            }

            var at = player.position;
            var root = GameObject.Find("/Particles");
            var drawn = 0;
            foreach (var b in Alight.Values.OrderBy(v => (v.Pos.ToVector3() - at).sqrMagnitude))
            {
                if (root == null || drawn >= FireRealism.BuildingFlames || (b.Pos.ToVector3() - at).sqrMagnitude > SeenFrom * SeenFrom)
                {
                    Douse(b, true);
                    continue;
                }

                if (b.Torch == null)
                {
                    var middle = Vector3.zero;
                    foreach (var cell in b.Cells)
                    {
                        middle += cell.ToVector3();
                    }

                    middle /= b.Cells.Count;
                    var foot = new Vector3(middle.x + 0.5f, b.Pos.y + 0.1f, middle.z + 0.5f);
                    b.Torch = FireEffects.Torch.Create(root.transform, foot, 1.4f, 0.6f, 0.1f, false, false);
                    if (b.Torch == null)
                    {
                        return;
                    }
                }

                b.Smokes = drawn < MaxSmoke;
                b.Lit = drawn < MaxLights;
                var thin = BuildingFireMath.BurnsAway(world.GetBlock(b.Pos).Block.GetBlockName());
                b.Torch.Loudness = thin ? 0.12f : 0.25f;
                b.Torch.Flames = thin ? 0.45f : 0.65f;
                b.Torch.Glow = 0.8f;
                b.Torch.Sound(drawn < MaxSounds, 0.6f);
                drawn++;
            }
        }
    }
}

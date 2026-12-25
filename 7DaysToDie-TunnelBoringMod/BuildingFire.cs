using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Fire in buildings: a torch can set furniture, cloth and wood alight, and it passes block to block. Burnt-out walls stay charred or burn
    /// through (the game then collapses what they held up), furniture and loot are destroyed, appliances are wrecked. Runs on the host; not saved.
    /// Rules in <see cref="BuildingFireMath"/>.
    /// </summary>
    internal static class BuildingFire
    {
        private class Burning
        {
            public Vector3i Pos;
            public int Type;
            public BuildingFireMath.Fuel Fuel;
            public float Age, Life;
            public List<Vector3i> Cells;            // all the cells of a block that covers several
            public FireEffects.Torch Torch;
            public bool Smokes, Lit;
        }

        private const int MaxFlames = 60;
        private const int MaxSmoke = 8;
        private const int MaxLights = 6;
        private const int MaxSounds = 5;
        private const float SeenFrom = 120f;

        private static readonly Dictionary<Vector3i, Burning> Alight = new Dictionary<Vector3i, Burning>();
        private static readonly Dictionary<Vector3i, double> Warming = new Dictionary<Vector3i, double>();
        private static readonly Dictionary<Vector3i, double> Gains = new Dictionary<Vector3i, double>();
        private static readonly System.Random Roll = new System.Random();
        private static float wait;
        private static int burnedThrough, charred, wrecked;

        public static void Clear()
        {
            foreach (var b in Alight.Values)
            {
                Douse(b, true);
            }

            Alight.Clear();
            Warming.Clear();
            burnedThrough = charred = wrecked = 0;
        }

        public static bool Any => Alight.Count > 0;

        /// <summary>Where the heat is: the burning blocks gathered into groups a few blocks across, each with its middle and number.</summary>
        public static List<(Vector3 Middle, int Blocks)> Hot()
        {
            return Alight.Keys.GroupBy(p => (p.x >> 2, p.y >> 2, p.z >> 2))
                .Select(g => (g.Aggregate(Vector3.zero, (sum, p) => sum + p.ToVector3()) / g.Count(), g.Count()))
                .ToList();
        }

        /// <summary>Every column of ground within a distance of any of the heat.</summary>
        public static HashSet<Vector2Int> Around(List<(Vector3 Middle, int Blocks)> hot, int range)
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
                if (bv.isair || bv.ischild || Alight.ContainsKey(pos))
                {
                    continue;
                }

                var name = bv.Block.GetBlockName();
                if (!name.StartsWith("plantShrub", StringComparison.Ordinal) && !name.StartsWith("plantHedge", StringComparison.Ordinal))
                {
                    continue;
                }

                var at = pos.ToVector3();
                var power = hot.Sum(h => h.Blocks * BuildingFireMath.Radiance(Vector3.Distance(h.Middle, at)));
                if (power > 3)
                {
                    Gains.TryGetValue(pos, out var gain);
                    Gains[pos] = gain + Math.Min(1, (power - 3) * 0.05);
                }
            }
        }

        public static string Status()
        {
            return $"Buildings: {Alight.Count} blocks burning, {charred} left charred, {burnedThrough} burned away, {wrecked} appliances wrecked.";
        }

        private static int Paint(string name)
        {
            return BlockTextureData.list?.FirstOrDefault(t => t != null && t.Name == name)?.ID ?? 0;
        }

        private static bool Charred(World world, Vector3i pos)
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

            return BuildingFireMath.Of(bv.Block.blockMaterial.id, bv.Block.GetBlockName());
        }

        /// <summary>With the trader setting protecting, fire keeps off trader areas, land claims and what players have put down.</summary>
        private static bool Protected(World world, Vector3i pos, BlockValue bv)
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
        public static bool TorchHit(World world, EntityPlayerLocal player, Vector3i pos)
        {
            var fuel = At(world, ref pos, out var bv);
            if (fuel == BuildingFireMath.Fuel.None)
            {
                return false;
            }

            if (Alight.ContainsKey(pos) || Charred(world, pos))
            {
                return true;
            }

            if (Protected(world, pos, bv))
            {
                GameManager.ShowTooltip(player, "This is protected: it will not burn.");
                return true;
            }

            if (Roll.NextDouble() < BuildingFireMath.TorchChance(fuel))
            {
                Light(world, pos, bv, fuel);
                GameManager.ShowTooltip(player, "It catches fire!");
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

            var life = (float)(BuildingFireMath.BurnSeconds(fuel) * (0.8 + 0.4 * Roll.NextDouble()));
            Alight[pos] = new Burning { Pos = pos, Type = bv.type, Fuel = fuel, Life = life, Cells = cells };
            Warming.Remove(pos);
        }

        public static void Tick()
        {
            if (Alight.Count == 0)
            {
                Warming.Clear();
                return;
            }

            var world = GameManager.Instance.World;
            if (world == null || world.IsRemote())
            {
                return;
            }

            foreach (var b in Alight.Values)
            {
                if (!FirePerf.Frozen)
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
            if (!FirePerf.Frozen)
            {
                var clock = FirePerf.Start();
                var changes = new List<BlockChangeInfo>();
                var chars = new List<Vector3i>();
                BurnDown(world, changes, chars);
                Warm(world, changes);
                if (changes.Count > 0)
                {
                    GameManager.Instance.SetBlocksRPC(changes);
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
                var bv = world.GetChunkFromWorldPos(b.Pos) is Chunk chunk ? world.GetBlock(b.Pos) : BlockValue.Air;
                if (bv.isair || bv.type != b.Type)
                {
                    Douse(b, true);      // broken, fallen, or walked away from
                    Alight.Remove(b.Pos);
                    continue;
                }

                var open = world.GetChunkFromWorldPos(b.Pos) is Chunk over && b.Pos.y >= over.GetHeight(World.toBlockXZ(b.Pos.x), World.toBlockXZ(b.Pos.z));
                if (open && Roll.NextDouble() < FireMath.DouseChance(false, rain))
                {
                    Douse(b, false);
                    Alight.Remove(b.Pos);
                    continue;
                }

                if (b.Age < b.Life)
                {
                    continue;
                }

                Douse(b, false);
                Alight.Remove(b.Pos);
                Finish(world, b, bv, changes, chars);
            }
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
            else if (name.Contains("Shapes:") && BuildingFireMath.StaysStanding(Roll.NextDouble()))
            {
                chars.Add(b.Pos);
                charred++;
            }
            else
            {
                Empty(world, b.Pos);
                changes.Add(new BlockChangeInfo(b.Pos, BlockValue.Air, true));
                burnedThrough++;
            }
        }

        /// <summary>Destroys what a container holds, loot not yet looked at included, so none of it drops.</summary>
        private static void Empty(World world, Vector3i pos)
        {
            var entity = world.GetTileEntity(pos) as ITileEntity;
            var storage = entity?.GetSelfOrFeature<TEFeatureStorage>();
            if (storage != null)
            {
                storage.ItemGrid.Touch();
                storage.SetEmpty();
            }
        }

        private static void Warm(World world, List<BlockChangeInfo> changes)
        {
            Gains.Clear();
            foreach (var b in Alight.Values)
            {
                if (b.Age < BuildingFireMath.SpreadDelay(b.Fuel))
                {
                    continue;
                }

                foreach (var cell in b.Cells)
                {
                    for (var x = -2; x <= 2; x++)
                    {
                        for (var z = -2; z <= 2; z++)
                        {
                            for (var y = -1; y <= 3; y++)
                            {
                                var heat = BuildingFireMath.Heat(x, y, z);
                                if (heat <= 0 || !OpenTo(world, cell, x, y, z))
                                {
                                    continue;
                                }

                                var to = cell + new Vector3i(x, y, z);
                                if (At(world, ref to, out _) == BuildingFireMath.Fuel.None || Alight.ContainsKey(to))
                                {
                                    continue;
                                }

                                Gains.TryGetValue(to, out var gain);
                                Gains[to] = gain + heat;
                            }
                        }
                    }
                }
            }

            WarmYard(world);
            foreach (var pos in Warming.Keys.Where(p => !Gains.ContainsKey(p)).ToList())
            {
                if ((Warming[pos] *= 0.93) < 0.05)
                {
                    Warming.Remove(pos);
                }
            }

            foreach (var gain in Gains)
            {
                var pos = gain.Key;
                var fuel = At(world, ref pos, out var bv);
                Warming.TryGetValue(pos, out var heat);
                heat += gain.Value;
                Warming[pos] = heat;
                if (heat < BuildingFireMath.Needs(fuel) || Charred(world, pos) || Protected(world, pos, bv))
                {
                    continue;
                }

                if (fuel == BuildingFireMath.Fuel.Appliance)
                {
                    Wreck(world, pos, changes);
                    Warming.Remove(pos);
                }
                else if (Alight.Count < BuildingFireMath.MaxBurning)
                {
                    Light(world, pos, bv, fuel);
                }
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
                if (root == null || drawn >= MaxFlames || (b.Pos.ToVector3() - at).sqrMagnitude > SeenFrom * SeenFrom)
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
                b.Torch.Sound(drawn < MaxSounds, 0.6f);
                drawn++;
            }
        }
    }
}

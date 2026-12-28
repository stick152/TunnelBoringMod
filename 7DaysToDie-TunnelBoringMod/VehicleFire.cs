using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Parked vehicles (the blocks) on fire. Heat lights them; they burn, and either burn out, flare at the fuel tank, or blow with the
    /// game's own blast. Runs on the host; goes on out of sight and is saved with the game. Driven vehicles are entities and are not covered. Rules in <see cref="VehicleFireMath"/>.
    /// </summary>
    internal static partial class VehicleFire
    {
        private class Burning
        {
            public Vector3i Pos;
            public int Type;
            public string Name;
            public Vector3 Foot;
            public float Age, Life, EndAt, Flare;
            public double Peak;
            public VehicleFireMath.End End;
            public bool Ended, Wrecked;
            public FireEffects.Torch Torch;

            public double Curve => HeatMath.Curve(Age, Life, Life * 0.2);
            public double Kw => Peak * Curve * (Flare > 0 ? 2.5 : 1);
        }

        private const float SeenFrom = 120f;
        private const int MaxFlames = 8;

        private static readonly Dictionary<Vector3i, Burning> Alight = new Dictionary<Vector3i, Burning>();
        private static readonly Dictionary<Vector3i, (double Heat, float At)> Warming = new Dictionary<Vector3i, (double, float)>();
        private static readonly HashSet<Vector3i> Spent = new HashSet<Vector3i>();     // burnt out and left standing
        private static readonly System.Random Roll = new System.Random();
        private static float wait, passedAt;
        private static int caught, flared, blown;

        private static readonly Dictionary<Vector3i, string> Saved = new Dictionary<Vector3i, string>();   // from the last session, waiting for their ground

        public static bool Any => Alight.Count > 0 || Saved.Count > 0;

        public static void Where(List<Vector3i> into)
        {
            into.AddRange(Alight.Keys);
            into.AddRange(Saved.Keys);
        }

        /// <summary>Lines for the fire's save file: V for one burning, X for one burnt out and left standing (it does not burn twice).</summary>
        public static IEnumerable<string> Save()
        {
            return Alight.Values
                .Select(b => FormattableString.Invariant(
                    $"V {b.Pos.x} {b.Pos.y} {b.Pos.z} {Block.list[b.Type].GetBlockName()} {b.Name} {b.Age:0.#} {b.Life:0.#} {b.EndAt:0.#} {(int)b.End} {(b.Ended ? 1 : 0)} {(b.Wrecked ? 1 : 0)}"))
                .Concat(Saved.Values)
                .Concat(Spent.Select(p => $"X {p.x} {p.y} {p.z}"));
        }

        public static void Load(Vector3i pos, string line)
        {
            if (line.StartsWith("X", StringComparison.Ordinal))
            {
                Spent.Add(pos);
            }
            else
            {
                Saved[pos] = line;
            }
        }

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
                    Pos = saved.Key, Type = bv.type, Name = f[5], Foot = Middle(world, saved.Key), Peak = VehicleFireMath.PeakKw(f[5]),
                    Age = float.Parse(f[6], c), Life = float.Parse(f[7], c), EndAt = float.Parse(f[8], c), End = (VehicleFireMath.End)int.Parse(f[9], c),
                    Ended = f[10] == "1", Wrecked = f[11] == "1",
                };
            }
        }

        public static void Clear()
        {
            foreach (var b in Alight.Values)
            {
                b.Torch?.Remove(true);
            }

            Alight.Clear();
            Warming.Clear();
            Spent.Clear();
            Saved.Clear();
            caught = flared = blown = 0;
        }

        public static string Status()
        {
            return $"Vehicles: {Alight.Count} burning, {caught} caught, {flared} tank flares, {blown} blasts.";
        }

        /// <summary>One pass of this much flux on a parked vehicle that is not yet on fire.</summary>
        public static void Heat(World world, Vector3i pos, BlockValue bv, double flux, float seconds)
        {
            if (Alight.ContainsKey(pos) || Spent.Contains(pos))
            {
                return;
            }

            var progress = HeatMath.Progress(HeatMath.Vehicle, flux, seconds);
            Warming.TryGetValue(pos, out var warm);
            var heat = progress > 0 ? warm.Heat + progress : HeatMath.Cooled(warm.Heat, seconds);
            if (heat < 0.02)
            {
                Warming.Remove(pos);
                return;
            }

            if (heat >= 1 && !BuildingFire.Protected(world, pos, bv))
            {
                Light(world, pos, bv, VehicleFireMath.Ending(Roll.NextDouble()));
                return;
            }

            Warming[pos] = (Math.Min(heat, 1), Time.time);
            if (progress > 0)
            {
                PreSmoke.Report(Middle(world, pos) + Vector3.up, heat, 1.2f);
            }
        }

        private static void Light(World world, Vector3i pos, BlockValue bv, VehicleFireMath.End end)
        {
            var name = bv.Block.GetBlockName();
            var seconds = Math.Max(60, HeatMath.OnGameClock(VehicleFireMath.BurnHours(name), GameStats.GetInt(EnumGameStats.DayNightLength)));
            var life = (float)(seconds * (0.8 + 0.4 * Roll.NextDouble()));
            Alight[pos] = new Burning
            {
                Pos = pos, Type = bv.type, Name = name, Foot = Middle(world, pos), Life = life, End = end,
                Peak = VehicleFireMath.PeakKw(name), EndAt = life * (float)(0.15 + 0.3 * Roll.NextDouble()),
            };
            Warming.Remove(pos);
            caught++;
            Tbm.Log.Out($"Fire: {name} at {pos.x}, {pos.y}, {pos.z} is on fire ({end}, {life:0} s)");
        }

        /// <summary>Where the middle of the model stands: the block itself is at one end or corner of it.</summary>
        private static Vector3 Middle(World world, Vector3i pos)
        {
            var at = new Vector3(pos.x + 0.5f, pos.y + 0.2f, pos.z + 0.5f);
            var model = world.ChunkCache.GetBlockEntity(pos)?.transform;
            var parts = model ? model.GetComponentsInChildren<Renderer>() : null;
            if (parts == null || parts.Length == 0)
            {
                return at;
            }

            var box = parts[0].bounds;
            foreach (var part in parts)
            {
                box.Encapsulate(part.bounds);
            }

            var middle = box.center + Origin.position;
            return new Vector3(middle.x, at.y, middle.z);
        }

        /// <summary>A tank, barrel or pump the game can blow up, or any parked vehicle: locked police cars have no such feature.</summary>
        public static bool CanGoUp(World world, TileEntity entity)
        {
            return entity is TileEntityComposite c
                && (c.GetFeature<TEFeatureExplodable>() != null || VehicleFireMath.IsVehicle(world.GetBlock(c.ToWorldPos()).Block.GetBlockName()));
        }

        /// <summary>The game's own blast; a locked police car has only the settings for it on its block, not the feature.</summary>
        private static void Blast(World world, Vector3i pos, BlockValue bv)
        {
            var feature = (world.GetTileEntity(pos) as TileEntityComposite)?.GetFeature<TEFeatureExplodable>();
            if (feature != null)
            {
                feature.Explode(pos, bv);
                return;
            }

            if (!bv.Block.Properties.Classes.ContainsKey("Explosion"))
            {
                return;
            }

            var model = world.ChunkCache.GetBlockEntity(pos)?.transform;
            GameManager.Instance.ExplosionServer(model ? model.position + Origin.position : pos.ToVector3(), pos,
                model ? model.rotation : Quaternion.identity, new ExplosionData(bv.Block.Properties), -1, 0.1f, false);
        }

        /// <summary>Test aid: lights the nearest parked vehicle.</summary>
        public static string LightNear(World world, Vector3i at, string how)
        {
            var found = new List<Vector3i>();
            for (var x = -2; x <= 2; x++)
            {
                for (var z = -2; z <= 2; z++)
                {
                    if (world.GetChunkSync(World.toChunkXZ(at.x) + x, World.toChunkXZ(at.z) + z) is Chunk chunk)
                    {
                        found.AddRange(chunk.GetTileEntities().list
                            .Where(e => CanGoUp(world, e))
                            .Select(e => e.ToWorldPos()));
                    }
                }
            }

            foreach (var pos in found.OrderBy(p => (p.ToVector3() - at.ToVector3()).sqrMagnitude))
            {
                var bv = world.GetBlock(pos);
                if (bv.isair || bv.ischild || Alight.ContainsKey(pos) || Spent.Contains(pos) || !VehicleFireMath.IsVehicle(bv.Block.GetBlockName()))
                {
                    continue;
                }

                if (BuildingFire.Protected(world, pos, bv))
                {
                    continue;
                }

                var end = how == "flare" ? VehicleFireMath.End.TankFlares : how == "blast" ? VehicleFireMath.End.Blows
                    : how == "burn" ? VehicleFireMath.End.BurnsOut : VehicleFireMath.Ending(Roll.NextDouble());
                Light(world, pos, bv, end);
                return $"Lit {bv.Block.GetBlockName()} at {pos.x} {pos.y} {pos.z}: {end}.";
            }

            return "No parked vehicle that can burn nearby.";
        }

        public static void AddSources(List<FireHarm.Source> into)
        {
            foreach (var b in Alight.Values)
            {
                into.Add(new FireHarm.Source(b.Foot, 0, 2.5f, b.Kw, 1.5f, b.Curve * HeatMath.Contact));
            }
        }

        /// <summary>For the trees and grass round about, which take heat from groups of this kind.</summary>
        public static void AddHot(List<(Vector3 Middle, double Kw)> into)
        {
            into.AddRange(Alight.Values.Select(b => (b.Foot, b.Kw)));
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
                    b.Flare -= Time.deltaTime;
                }

                var strength = Mathf.Clamp01(0.15f + (float)b.Curve) * (b.Flare > 0 ? 1.4f : 1f);
                b.Torch?.Step(Time.deltaTime, strength, b.Flare > 0 ? 1.5f : 1f, 0.8f, !FirePerf.Hidden.Contains("smoke"), !FirePerf.Hidden.Contains("lights"), Vector3.zero);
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
                BurnDown(world, passed);
            }

            // Left behind by the heat pass, which only looks while something burns nearby.
            foreach (var pos in Warming.Where(w => Time.time - w.Value.At > 3f).Select(w => w.Key).ToList())
            {
                Warming.Remove(pos);
            }

            Draw(world);
        }

        private static void BurnDown(World world, float seconds)
        {
            foreach (var b in Alight.Values.ToList())
            {
                if (world.GetChunkFromWorldPos(b.Pos) == null)
                {
                    b.Torch?.Remove(true);   // unloaded: it waits
                    b.Torch = null;
                    continue;
                }

                var bv = world.GetBlock(b.Pos);
                if (bv.isair || bv.type != b.Type)
                {
                    b.Torch?.Remove(false);      // broken, or blown apart
                    Alight.Remove(b.Pos);
                    continue;
                }

                if (!b.Ended && b.Age >= b.EndAt)
                {
                    b.Ended = true;
                    if (b.End == VehicleFireMath.End.TankFlares)
                    {
                        flared++;
                        b.Flare = 6f;
                        b.Torch?.Flare(2f);
                        Tbm.Log.Out($"Fire: the tank of {b.Name} flares");
                    }
                    else if (b.End == VehicleFireMath.End.Blows)
                    {
                        blown++;
                        Tbm.Log.Out($"Fire: {b.Name} blows up");
                        Blast(world, b.Pos, bv);
                        Wreck(world, b, bv);     // what is left burns on
                        continue;
                    }
                }

                if (!b.Wrecked && b.Age >= b.Life / 2)
                {
                    Wreck(world, b, bv);
                }

                if (b.Age >= b.Life)
                {
                    b.Torch?.Remove(false);
                    Alight.Remove(b.Pos);
                    Spent.Add(b.Pos);
                    continue;
                }

                HeatRound(world, b, seconds);
            }
        }

        /// <summary>Halfway through, the loot is gone and the vehicle takes its burnt shape where the game has one.</summary>
        private static void Wreck(World world, Burning b, BlockValue bv)
        {
            b.Wrecked = true;
            var storage = (world.GetTileEntity(b.Pos) as ITileEntity)?.GetSelfOrFeature<TEFeatureStorage>();
            if (storage != null)
            {
                storage.ItemGrid.Touch();
                storage.SetEmpty();
            }

            var name = VehicleFireMath.Wreck(b.Name);
            var burnt = name == null ? BlockValue.Air : Block.GetBlockValue(name);
            if (burnt.isair)
            {
                return;
            }

            burnt.rotation = bv.rotation;
            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(b.Pos, burnt, true) });
            b.Type = burnt.type;
        }

        /// <summary>The parts of buildings close by: flames on what it stands against, radiated heat a little further.</summary>
        private static void HeatRound(World world, Burning b, float seconds)
        {
            var middle = World.worldToBlockPos(b.Foot);
            for (var x = -4; x <= 4; x++)
            {
                for (var z = -4; z <= 4; z++)
                {
                    for (var y = -1; y <= 3; y++)
                    {
                        var pos = middle + new Vector3i(x, y, z);
                        var away = Math.Sqrt(x * x + z * z + Math.Max(0, y - 1) * Math.Max(0, y - 1));
                        var close = away <= 2.2;
                        var flux = close ? HeatMath.Contact * b.Curve : HeatMath.Flux(b.Kw, away);
                        if (flux < HeatMath.LeastIgniting || !BuildingFire.Burnable(world, pos, out var material))
                        {
                            continue;
                        }

                        var progress = HeatMath.Progress(material, flux, seconds);
                        if (progress > 0 && !BuildingFire.Take(world, pos, progress) && !close)
                        {
                            PreSmoke.Report(pos.ToVector3() + new Vector3(0.5f, 0.8f, 0.5f), BuildingFire.Warmth(world, pos), 0.6f);
                        }
                    }
                }
            }
        }

        private static void Draw(World world)
        {
            var player = world.GetPrimaryPlayer();
            var root = GameObject.Find("/Particles");
            if (player == null || root == null || GameManager.IsDedicatedServer)
            {
                return;
            }

            var at = player.position;
            var drawn = 0;
            foreach (var b in Alight.Values.OrderBy(v => (v.Foot - at).sqrMagnitude))
            {
                if (world.GetChunkFromWorldPos(b.Pos) == null || drawn >= MaxFlames || (b.Foot - at).sqrMagnitude > SeenFrom * SeenFrom)
                {
                    b.Torch?.Remove(true);
                    b.Torch = null;
                    continue;
                }

                var big = VehicleFireMath.IsBig(b.Name);
                if (b.Torch == null)
                {
                    b.Foot = Middle(world, b.Pos);     // the model may not have been there when it was lit
                    b.Torch = FireEffects.Torch.Create(root.transform, b.Foot, big ? 3f : 2f, big ? 2.4f : 1.6f, 0.15f, false, big);
                    if (b.Torch == null)
                    {
                        return;
                    }
                }

                b.Torch.Loudness = big ? 0.7f : 0.45f;
                b.Torch.Sound(drawn < 3, 0.6f);
                drawn++;
            }
        }
    }
}

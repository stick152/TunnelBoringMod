using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Fire you can watch: a torch blow can set a tree alight, and it jumps to trees and brush close enough. Flames are the game's own particle
    /// effects, scaled to the tree, with a cap on how many are drawn. When a tree has burnt out it is left as a burnt trunk. Runs on the host; the
    /// fire is not saved, so quitting puts it out. Rules in <see cref="FireMath"/>.
    /// </summary>
    public static class TreeFire
    {
        private class Burning
        {
            public Vector3i Pos;
            public string Name;
            public FireMath.Fuel Fuel;
            public int Height;
            public float Age;
            public float Life;
            public bool Low;          // grass or a bush, not a tree
            public List<GameObject> Flames = new List<GameObject>();   // on the ground
            public FireEffects.Torch Torch;                            // trees and bushes
            public bool Flared;
            public int Round;                                          // other trees burning close by
            public float Storm = 1f;                                   // more with other trees burning round it
            public float Detail = 1f;                                  // less far off
            public bool Smokes, Lit;
            public List<Share> Shares;                                 // what it heats, worked out every few seconds
            public float SharedAt;
            public int Piles;                                          // heaps of burnt wood shed so far
        }

        /// <summary>What one burning thing sends one spot each pass.</summary>
        private struct Share
        {
            public Vector3i Pos;
            public double Rate, Sources, Favour;
            public FireMath.Fuel Fuel;
            public bool Many, Low, Tinder;
        }

        private const float ShareFor = 3f;          // seconds before what a fire heats is worked out again
        private const double ShareBudget = 2;       // milliseconds a frame for working it out
        private static float columnsUntil;

        private const int MaxFlames = 110;         // trees
        private const int MaxSmoke = 24;
        private const int MaxGroundFlames = 60;
        private const int MaxLights = 8;
        private const int MaxSounds = 6;          // roaring trees
        private const int MaxSmallSounds = 5;     // young trees crackling, counted apart from the big ones
        private const int MaxGroundSounds = 3;    // counted apart: grass must not silence the trees
        private const float SeenFrom = 200f;

        private static readonly Dictionary<Vector3i, Burning> Alight = new Dictionary<Vector3i, Burning>();
        private static readonly System.Random Roll = new System.Random();
        private struct Gain
        {
            public double Rate;                 // heat this pass, from burning neighbours
            public double Sources, Favour;      // for the ones that go by the heat of many: how many, and how wind and slope serve them
            public FireMath.Fuel Fuel;
            public bool Many, Low, Tinder;
        }

        private static readonly Dictionary<Vector3i, Gain> Gains = new Dictionary<Vector3i, Gain>();
        private static readonly Dictionary<Vector3i, (double Heat, double Needs)> Warming = new Dictionary<Vector3i, (double, double)>();
        private static readonly Dictionary<Vector3i, bool> Litter = new Dictionary<Vector3i, bool>();
        private static Vector2 wind = new Vector2(0, 1);   // the way it blows, east and north
        private static double windStrength;
        private static double rain;
        private static float wait;
        private static int caught;
        private static int burntOut;
        private static int piles;

        private static string flame = "campfire";
        private static float size = 1f;
        private static float reach = 1f;

        public static void Clear()
        {
            foreach (var b in Alight.Values)
            {
                Douse(b);
            }

            Alight.Clear();
            Warming.Clear();
            BuildingFire.Clear();
            caught = burntOut = piles = 0;
        }

        internal static bool IsAlight(Vector3i pos)
        {
            return Alight.ContainsKey(pos);
        }

        /// <summary>A burning tree sheds its burnt wood as it goes, so the heaps build up under a fire.</summary>
        private static void Shed(World world, Burning b)
        {
            while (!b.Low && b.Piles < FireMath.PilesBy(b.Height, b.Age / b.Life))
            {
                if (ForestRecovery.Pile(world, b.Pos, b.Height, b.Piles++))
                {
                    piles++;
                }
            }
        }

        private static string NameAt(World world, Vector3i pos, out BlockValue bv)
        {
            bv = world.GetBlock(pos);
            return bv.isair || bv.ischild ? "" : bv.Block.GetBlockName();
        }

        private static int Tall(World world, Vector3i pos)
        {
            var bv = world.GetBlock(pos);
            return !bv.isair && !bv.ischild && bv.Block.isMultiBlock ? bv.Block.multiBlockPos.dim.y : 1;
        }

        private static int Count(bool low)
        {
            return Alight.Values.Count(b => b.Low == low);
        }

        /// <summary>Grass, bushes and trees each have their own limit, so one cannot crowd out another.</summary>
        private static bool Full(FireMath.Fuel fuel)
        {
            if (fuel == FireMath.Fuel.Brush)
            {
                return Alight.Values.Count(b => b.Fuel == fuel) >= FireMath.MaxBrushBurning;
            }

            return FireMath.IsGround(fuel)
                ? Alight.Values.Count(b => b.Low && b.Fuel != FireMath.Fuel.Brush) >= FireMath.MaxGroundBurning
                : Count(false) >= FireMath.MaxBurning;
        }

        /// <summary>Sets the tree or plant at a spot alight. False when it cannot burn, already is, sits on protected ground or the fire is at its cap
        /// (which holds back spreading only: a torch in the hand always may).</summary>
        private static bool Light(World world, Vector3i pos, bool byHand = false)
        {
            var name = NameAt(world, pos, out var bv);
            var fuel = FireMath.FuelOf(name);
            var low = FireMath.IsGround(fuel);
            if (fuel == FireMath.Fuel.None || Alight.ContainsKey(pos) || (!byHand && Full(fuel))
                || ForestRecovery.OffLimits(world, pos))
            {
                return false;
            }

            var height = bv.Block.isMultiBlock ? bv.Block.multiBlockPos.dim.y : 1;
            var life = (float)(FireMath.BurnSeconds(fuel, height) * (0.8 + 0.4 * Roll.NextDouble()));
            Alight[pos] = new Burning { Pos = pos, Name = name, Fuel = fuel, Height = height, Life = life, Low = low };
            caught++;
            if (!low)
            {
                Tbm.Log.Out($"Fire: {name} caught at {pos.x}, {pos.y}, {pos.z}");
            }

            wait = Math.Min(wait, 0.1f);
            return true;
        }

        /// <summary>The tree or plant standing on a column: its base is not always right on the terrain height (slopes).</summary>
        private static bool Find(World world, int x, int z, out Vector3i pos, out string name, out FireMath.Fuel fuel)
        {
            var ground = world.GetTerrainHeight(x, z);
            foreach (var up in new[] { 1, 0, 2 })
            {
                pos = new Vector3i(x, ground + up, z);
                name = NameAt(world, pos, out _);
                fuel = FireMath.FuelOf(name);
                if (fuel != FireMath.Fuel.None)
                {
                    return true;
                }
            }

            pos = default;
            name = "";
            fuel = FireMath.Fuel.None;
            return false;
        }

        private static readonly Dictionary<Vector2Int, (bool Found, Vector3i Pos, string Name, FireMath.Fuel Fuel)> Columns =
            new Dictionary<Vector2Int, (bool, Vector3i, string, FireMath.Fuel)>();

        /// <summary>The same, remembering the answer for the rest of this pass: a big fire asks about the same ground many times over.</summary>
        private static bool FindOnce(World world, int x, int z, out Vector3i pos, out string name, out FireMath.Fuel fuel)
        {
            var key = new Vector2Int(x, z);
            if (!Columns.TryGetValue(key, out var c))
            {
                var found = Find(world, x, z, out var at, out var n, out var f);
                Columns[key] = c = (found, at, n, f);
            }

            pos = c.Pos;
            name = c.Name;
            fuel = c.Fuel;
            return c.Found;
        }

        /// <summary>A torch blow at a cell. Grass and the ground itself are knocked aside by the blow, so what grows round them is tried.</summary>
        public static void TorchHit(World world, EntityPlayerLocal player, Vector3i pos, Block struck)
        {
            var name = NameAt(world, pos, out var bv);
            if (FireMath.FuelOf(name) != FireMath.Fuel.None)
            {
                Try(world, player, pos, name, Tall(world, pos));
                return;
            }

            if (!struck.shape.IsTerrain() && !FireMath.IsGround(FireMath.FuelOf(struck.GetBlockName())))
            {
                return;
            }

            for (var x = -1; x <= 1; x++)
            {
                for (var z = -1; z <= 1; z++)
                {
                    if (Find(world, pos.x + x, pos.z + z, out var near, out var nearName, out var fuel) && FireMath.IsGround(fuel))
                    {
                        Try(world, player, near, nearName, 1);
                    }
                }
            }
        }

        private static void Try(World world, EntityPlayerLocal player, Vector3i pos, string name, int height)
        {
            if (Alight.ContainsKey(pos))
            {
                return;
            }

            if (ForestRecovery.OffLimits(world, pos))
            {
                GameManager.ShowTooltip(player, "This ground is protected: nothing burns here.");
                return;
            }

            Weather(world);
            if (Roll.NextDouble() >= FireMath.TorchChance(name, height) * (FireMath.IsTinder(name, height) ? 1 : FireMath.RainFactor(rain)))
            {
                if (rain > 0.1)
                {
                    GameManager.ShowTooltip(player, "Too wet to catch easily.");
                }

                return;
            }

            if (Light(world, pos, true))
            {
                GameManager.ShowTooltip(player, windStrength < 0.1 ? "It catches fire!" : $"It catches fire! The wind is blowing {Compass()}.");
            }
        }

        public static void Tick()
        {
            FirePerf.Frame(Time.unscaledDeltaTime);
            BuildingFire.Tick();
            if (Alight.Count == 0 && !BuildingFire.Any)
            {
                return;
            }

            var world = GameManager.Instance.World;
            if (world == null || world.IsRemote())
            {
                return;
            }

            wait -= Time.deltaTime;
            var clock = FirePerf.Start();
            foreach (var b in Alight.Values)
            {
                if (!FirePerf.Frozen)
                {
                    b.Age += Time.deltaTime;
                }

                Animate(b, Time.deltaTime);
            }

            FirePerf.Stop("animate", clock);
            if (!FirePerf.Hidden.Contains("spread"))
            {
                CastSome(world);
            }

            if (wait > 0)
            {
                return;
            }

            wait = 1f;
            Gains.Clear();
            Weather(world);
            clock = FirePerf.Start();
            foreach (var b in Alight.Values.ToList())
            {
                if (FirePerf.Frozen)
                {
                    Send(b);
                    continue;
                }

                if (world.GetChunkFromWorldPos(b.Pos) == null || NameAt(world, b.Pos, out _) != b.Name)
                {
                    Douse(b);   // felled, or walked away from
                    Alight.Remove(b.Pos);
                }
                else if (Roll.NextDouble() < FireMath.DouseChance(b.Low, rain))
                {
                    Douse(b, false);
                    Alight.Remove(b.Pos);
                    if (b.Age > b.Life / 2)
                    {
                        ForestRecovery.Char(world, b.Pos);   // burnt enough to show it
                    }
                }
                else if (b.Age >= b.Life)
                {
                    Douse(b, false);
                    Alight.Remove(b.Pos);
                    ForestRecovery.Char(world, b.Pos);
                    burntOut++;
                }
                else if (Spreading(b))
                {
                    Shed(world, b);
                    if (FirePerf.Hidden.Contains("spread"))
                    {
                        continue;
                    }

                    Send(b);
                    if ((b.Fuel == FireMath.Fuel.Conifer || FireMath.IsBig(b.Fuel, b.Name, b.Height)) && Roll.NextDouble() < FireMath.SpotChance(b.Round))
                    {
                        Spot(world, b);
                    }
                }
            }

            FirePerf.Stop("spread pass", clock);
            if (!FirePerf.Frozen)
            {
                if (BuildingFire.Any)
                {
                    clock = FirePerf.Start();
                    Radiate(world);
                    FirePerf.Stop("radiate", clock);
                }

                clock = FirePerf.Start();
                Warm(world);
                FirePerf.Stop("warm", clock);
            }

            clock = FirePerf.Start();
            Draw(world);
            FirePerf.Stop("draw pass", clock);
        }

        private static void Animate(Burning b, float dt)
        {
            if (b.Torch == null)
            {
                return;
            }

            // Catches, roars up within a few seconds, and dies down over the last quarter.
            var strength = Mathf.Clamp01(0.25f + b.Age / 4f) * Mathf.Clamp(4f * (1f - b.Age / b.Life), 0.3f, 1f);
            if (!b.Flared && b.Age >= 3f)
            {
                b.Flared = true;
                b.Torch.Flare(b.Storm);
            }

            b.Torch.Step(dt, strength, b.Storm, b.Detail, b.Smokes, b.Lit, new Vector3(wind.x, 0, wind.y) * (float)windStrength);
        }

        private static void Weather(World world)
        {
            var bearing = FireMath.WindBearing(world.GetWorldTime() / 1000.0) * Math.PI / 180;
            wind = new Vector2((float)Math.Sin(bearing), (float)Math.Cos(bearing));
            windStrength = FireMath.WindStrength(WeatherManager.GetWindSpeed());
            rain = WeatherManager.Instance == null ? 0 : Math.Max(0, WeatherManager.Instance.GetCurrentRainfallPercent());
        }

        private static string Compass()
        {
            var names = new[] { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            return names[(int)Math.Round(Math.Atan2(wind.x, wind.y) * 180 / Math.PI / 45 + 8) % 8];
        }

        private static bool Spreading(Burning b)
        {
            return b.Age >= (FireMath.IsBig(b.Fuel, b.Name, b.Height) ? 2 : FireMath.SpreadDelay(b.Fuel, b.Height));
        }

        /// <summary>Works out what the fires heat, a few each frame: new ones first, then those whose answer is getting old. Doing all of
        /// them at once held a frame up long enough to see.</summary>
        private static void CastSome(World world)
        {
            var now = Time.time;
            if (now >= columnsUntil || now < columnsUntil - ShareFor)
            {
                columnsUntil = now + 1f;   // the ground changes as things burn
                Columns.Clear();
                Litter.Clear();
            }

            var clock = FirePerf.Start();
            var until = clock + (long)(ShareBudget * System.Diagnostics.Stopwatch.Frequency / 1000);
            var worked = false;
            foreach (var fresh in new[] { true, false })
            {
                foreach (var b in Alight.Values)
                {
                    if (!Spreading(b) || (fresh ? b.Shares != null : b.Shares == null || now - b.SharedAt < ShareFor))
                    {
                        continue;
                    }

                    Cast(world, b);
                    b.SharedAt = now;
                    worked = true;
                    if (FirePerf.Start() >= until)
                    {
                        FirePerf.Stop("reach", clock);
                        return;
                    }
                }
            }

            if (worked)
            {
                FirePerf.Stop("reach", clock);
            }
        }

        /// <summary>Adds one fire's heat to this pass.</summary>
        private static void Send(Burning from)
        {
            if (from.Shares == null || FirePerf.Hidden.Contains("spread"))
            {
                return;
            }

            foreach (var share in from.Shares)
            {
                if (Alight.ContainsKey(share.Pos))
                {
                    continue;
                }

                Gains.TryGetValue(share.Pos, out var gain);
                gain.Fuel = share.Fuel;
                gain.Low = share.Low;
                gain.Tinder = share.Tinder;
                gain.Many |= share.Many;
                gain.Rate += share.Rate;
                gain.Sources += share.Sources;
                gain.Favour += share.Favour;
                Gains[share.Pos] = gain;
            }
        }

        /// <summary>Works out the heat one burning thing sends to everything in reach each pass.</summary>
        private static void Cast(World world, Burning from)
        {
            (from.Shares ?? (from.Shares = new List<Share>())).Clear();
            var far = FireMath.Reach(from.Fuel, from.Height) * reach * (FireMath.GivesHeat(from.Fuel, from.Name) ? Math.Min(1.25, from.Storm) : 1);
            var weight = FireMath.HeatWeight(from.Fuel, from.Name, from.Height);
            if (FireMath.IsBig(from.Fuel, from.Name, from.Height))
            {
                far = Math.Max(far, FireMath.CrownReach * reach);
            }

            var cells = (int)Math.Ceiling(far * FireMath.WindStretch(windStrength, 1));
            for (var x = -cells; x <= cells; x++)
            {
                for (var z = -cells; z <= cells; z++)
                {
                    var flat = Math.Sqrt(x * x + z * z);
                    if (flat > cells || (x == 0 && z == 0))
                    {
                        continue;
                    }

                    var cosine = (x * wind.x + z * wind.y) / flat;
                    var stretch = FireMath.WindStretch(windStrength, cosine);
                    if (flat > far * stretch || !FindOnce(world, from.Pos.x + x, from.Pos.z + z, out var pos, out var name, out var fuel) || Alight.ContainsKey(pos))
                    {
                        continue;
                    }

                    // As the flames see it: the true distance, shortened downwind.
                    var rise = pos.y - from.Pos.y;
                    var distance = Math.Sqrt(flat * flat + (double)rise * rise) / stretch;
                    var within = from.Low ? FireMath.TinderReach : FireMath.TinderFromTrees;
                    var tinder = distance <= within && FireMath.IsTinder(name, Tall(world, pos));
                    if (!tinder && (distance > far || (!from.Low && FireMath.IsGround(fuel) && distance > FireMath.EmberReach)))
                    {
                        continue;
                    }

                    var favour = FireMath.WindFactor(windStrength, cosine) * FireMath.SlopeFactor(rise, flat) * FireMath.RainFactor(rain);
                    var height = Tall(world, pos);
                    var rate = FireMath.CrownChance(from.Name, from.Height, name, distance);
                    var share = new Share { Pos = pos, Fuel = fuel, Low = FireMath.IsGround(fuel), Tinder = tinder };
                    if (FireMath.NeedsHeat(name, height))
                    {
                        share.Many = true;
                        share.Sources = weight;
                        share.Favour = weight * favour;
                    }
                    else if (tinder)
                    {
                        rate = 1 * FireMath.Damp(name);
                    }
                    else
                    {
                        rate = Math.Max(rate, FireMath.SpreadChance(from.Fuel, fuel, name, distance, far));
                        if (fuel == FireMath.Fuel.GreenGrass && UnderConiferOnce(world, pos))
                        {
                            rate = Math.Max(rate, FireMath.LitterChance(distance, far));
                        }
                    }

                    share.Rate = rate * favour;
                    if (share.Rate > 0 || share.Many)
                    {
                        from.Shares.Add(share);
                    }
                }
            }
        }

        /// <summary>A burning building heats the trees and grass round it, more the more of it is alight.</summary>
        private static void Radiate(World world)
        {
            var hot = BuildingFire.Hot();
            var wet = FireMath.RainFactor(rain);
            foreach (var column in BuildingFire.Around(hot, BuildingFireMath.RadiantRange))
            {
                if (!FindOnce(world, column.x, column.y, out var pos, out var name, out var fuel) || Alight.ContainsKey(pos))
                {
                    continue;
                }

                var at = pos.ToVector3();
                var power = 0.0;
                foreach (var (middle, blocks) in hot)
                {
                    var away = at - middle;
                    var flat = Math.Sqrt(away.x * away.x + away.z * away.z);
                    var cosine = flat < 0.5 ? 0 : (away.x * wind.x + away.z * wind.y) / flat;
                    power += blocks * BuildingFireMath.Radiance(away.magnitude) * FireMath.WindFactor(windStrength, cosine);
                }

                var chance = BuildingFireMath.RadiantChance(power);
                if (chance <= 0)
                {
                    continue;
                }

                var height = Tall(world, pos);
                Gains.TryGetValue(pos, out var gain);
                gain.Fuel = fuel;
                gain.Low = FireMath.IsGround(fuel);
                gain.Tinder |= FireMath.IsTinder(name, height);
                if (FireMath.NeedsHeat(name, height))
                {
                    var sources = BuildingFireMath.RadiantSources(power);
                    gain.Many = true;
                    gain.Sources += sources;
                    gain.Favour += sources * wet;
                }
                else
                {
                    gain.Rate += chance * FireMath.Damp(name) * (fuel == FireMath.Fuel.GreenGrass ? 0.1 : 1) * wet;
                }

                Gains[pos] = gain;
            }
        }

        /// <summary>Heat builds in everything near the fire, and leaks away again where the fire has passed. What has taken enough lights.</summary>
        private static void Warm(World world)
        {
            foreach (var pos in Warming.Keys.ToList())
            {
                if (!Gains.ContainsKey(pos))
                {
                    var (heat, needs) = Warming[pos];
                    if (heat * 0.93 < 0.02)
                    {
                        Warming.Remove(pos);
                    }
                    else
                    {
                        Warming[pos] = (heat * 0.93, needs);
                    }
                }
            }

            var full = new bool[3];   // trees, grass, bushes: counting what burns for every spot that is ready took longer than all the rest
            foreach (var entry in Gains)
            {
                var gain = entry.Value;
                var rate = gain.Rate;
                if (gain.Many && gain.Sources > 0)
                {
                    // Big oaks and bare-trunk pines also go up when enough burns round them.
                    rate += FireMath.HeatChance(gain.Fuel, (int)gain.Sources) * gain.Favour / gain.Sources;
                }

                if (rate <= 0)
                {
                    continue;
                }

                if (!Warming.TryGetValue(entry.Key, out var warm))
                {
                    warm = (0, gain.Tinder ? 0.4 : FireMath.IgnitionHeat(gain.Low, Roll.NextDouble()));
                }

                warm.Heat += rate;
                var kind = gain.Fuel == FireMath.Fuel.Brush ? 2 : gain.Low ? 1 : 0;
                if (warm.Heat >= warm.Needs && !full[kind] && Light(world, entry.Key))
                {
                    Warming.Remove(entry.Key);
                }
                else
                {
                    if (warm.Heat >= warm.Needs && !full[kind])
                    {
                        full[kind] = Full(gain.Fuel);
                    }

                    Warming[entry.Key] = warm;
                }
            }
        }

        /// <summary>A burning ember carried off a firestorm: it flies downwind and takes any conifer or dry grass it finds there.</summary>
        private static void Spot(World world, Burning from)
        {
            if (Roll.NextDouble() < rain)
            {
                return;
            }

            // Anywhere in calm air, a narrowing cone downwind as it blows harder.
            var angle = Math.Atan2(wind.y, wind.x) + (Roll.NextDouble() * 2 - 1) * Math.PI * (1 - 0.75 * windStrength);
            var distance = (15 + Roll.NextDouble() * 20) * (1 + windStrength);
            var x = from.Pos.x + (int)Math.Round(Math.Cos(angle) * distance);
            var z = from.Pos.z + (int)Math.Round(Math.Sin(angle) * distance);
            for (var dx = -3; dx <= 3; dx++)
            {
                for (var dz = -3; dz <= 3; dz++)
                {
                    if (FindOnce(world, x + dx, z + dz, out var pos, out var name, out var fuel) && (fuel == FireMath.Fuel.Conifer || fuel == FireMath.Fuel.DryGrass)
                        && !FireMath.NeedsHeat(name, Tall(world, pos)) && Light(world, pos))
                    {
                        return;
                    }
                }
            }
        }

        private static bool UnderConiferOnce(World world, Vector3i at)
        {
            if (!Litter.TryGetValue(at, out var under))
            {
                Litter[at] = under = UnderConifer(world, at);
            }

            return under;
        }

        private static bool UnderConifer(World world, Vector3i at)
        {
            for (var x = -FireMath.LitterReach; x <= FireMath.LitterReach; x++)
            {
                for (var z = -FireMath.LitterReach; z <= FireMath.LitterReach; z++)
                {
                    if (FindOnce(world, at.x + x, at.z + z, out _, out _, out var fuel) && fuel == FireMath.Fuel.Conifer)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void Douse(Burning b, bool atOnce = true)
        {
            b.Torch?.Remove(atOnce);
            b.Torch = null;
            foreach (var go in b.Flames)
            {
                if (go)
                {
                    UnityEngine.Object.Destroy(go);
                }
            }

            b.Flames.Clear();
        }

        /// <summary>Gives flames to the burning trees nearest the player, up to the cap, and takes them from the rest.</summary>
        private static void Draw(World world)
        {
            var player = world.GetPrimaryPlayer();
            if (player == null || GameManager.IsDedicatedServer)
            {
                return;
            }

            var at = player.position;
            var root = GameObject.Find("/Particles");
            var trees = 0;
            var low = 0;
            var smoking = FirePerf.Hidden.Contains("smoke") ? MaxSmoke : 0;
            var lights = FirePerf.Hidden.Contains("lights") ? MaxLights : 0;
            var quiet = FirePerf.Hidden.Contains("sound");
            var sounds = quiet ? MaxSounds : 0;
            var smallSounds = quiet ? MaxSmallSounds : 0;
            var groundSounds = quiet ? MaxGroundSounds : 0;
            foreach (var b in Alight.Values.OrderBy(v => (v.Pos.ToVector3() - at).sqrMagnitude))
            {
                var over = b.Low ? low >= MaxGroundFlames : trees >= MaxFlames;
                if (over || FirePerf.Hidden.Contains(b.Low && b.Fuel != FireMath.Fuel.Brush ? "ground" : "trees") || (b.Pos.ToVector3() - at).sqrMagnitude > SeenFrom * SeenFrom || root == null)
                {
                    Douse(b);
                    continue;
                }

                if (b.Low && b.Fuel != FireMath.Fuel.Brush)
                {
                    if (b.Flames.Count == 0)
                    {
                        var ground = Make(root.transform, Foot(b), size * 1.2f);
                        if (ground == null)
                        {
                            return;
                        }

                        b.Flames.Add(ground);
                    }

                    low++;
                    foreach (var flames in b.Flames)
                    {
                        foreach (var sound in flames.GetComponentsInChildren<Behaviour>(true).Where(c => c.GetType().Name.StartsWith("Audio", StringComparison.Ordinal)))
                        {
                            sound.enabled = groundSounds++ < MaxGroundSounds;
                        }

                        foreach (var light in flames.GetComponentsInChildren<Light>(true))
                        {
                            light.gameObject.SetActive(lights++ < MaxLights);
                        }
                    }

                    continue;
                }

                if (b.Torch == null)
                {
                    b.Torch = MakeTorch(root.transform, b);
                    if (b.Torch == null)
                    {
                        continue;
                    }
                }

                if (b.Low)
                {
                    low++;
                }
                else
                {
                    trees++;
                }

                var near = Alight.Values.Count(o => o != b && !o.Low && (o.Pos.x - b.Pos.x) * (o.Pos.x - b.Pos.x) + (o.Pos.z - b.Pos.z) * (o.Pos.z - b.Pos.z) <= 100);
                b.Round = near;
                b.Storm = 1f + Mathf.Min(0.7f, near * 0.08f);
                b.Detail = (b.Pos.ToVector3() - at).sqrMagnitude > 70f * 70f ? 0.45f : 1f;
                b.Smokes = !b.Low && smoking++ < MaxSmoke;
                b.Lit = lights++ < MaxLights;
                var heard = (!b.Low || b.Fuel == FireMath.Fuel.Brush) && (FireMath.IsBig(b.Fuel, b.Name, b.Height) ? sounds++ < MaxSounds : smallSounds++ < MaxSmallSounds);
                b.Torch.Sound(heard, 0.55f + near * 0.06f);
            }
        }

        private static Vector3 Foot(Burning b)
        {
            return b.Pos.ToVector3() + new Vector3(0.5f, 0.1f, 0.5f);
        }

        private static FireEffects.Torch MakeTorch(Transform root, Burning b)
        {
            var metres = FireMath.Metres(b.Name, b.Height) * size;
            var conical = b.Fuel == FireMath.Fuel.Conifer && !FireMath.BareTrunk(b.Name);
            var bare = FireMath.BareTrunk(b.Name);
            var radius = Mathf.Clamp(metres * (bare ? 0.14f : conical ? 0.19f : 0.26f), 0.9f, 7f) * size;
            var from = bare ? 0.6f : conical ? 0.08f : b.Fuel == FireMath.Fuel.Brush ? 0.1f : 0.35f;
            return FireEffects.Torch.Create(root, Foot(b), metres, radius, from, conical, FireMath.IsBig(b.Fuel, b.Name, b.Height));
        }

        private static GameObject Make(Transform root, Vector3 worldPos, float scale)
        {
            var prefab = ParticleEffect.GetDynamicTransform(ParticleEffect.ToId(flame));
            if (!prefab)
            {
                return null;
            }

            var go = UnityEngine.Object.Instantiate(prefab.gameObject, root, false);
            go.transform.position = worldPos - Origin.position;
            foreach (var temporary in go.GetComponentsInChildren<TemporaryObject>(true))
            {
                UnityEngine.Object.Destroy(temporary);
            }

            foreach (var system in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = system.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.loop = true;
            }

            go.transform.localScale = Vector3.one * scale;
            foreach (var system in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                system.Play(false);
            }

            return go;
        }

        private static int Roars()
        {
            return Alight.Values.Count(b => b.Torch != null && b.Torch.Roaring);
        }

        /// <summary>Test aid: the heat going out as remembered, beside the same worked out afresh.</summary>
        private static string Verify(World world)
        {
            var waiting = Alight.Values.Count(b => Spreading(b) && b.Shares == null);
            var kept = Totals();
            Columns.Clear();
            Litter.Clear();
            Weather(world);
            foreach (var b in Alight.Values.Where(Spreading))
            {
                Cast(world, b);
                b.SharedAt = Time.time;
            }

            var text = $"VERIFY kept {kept} / fresh {Totals()}; {waiting} waiting, {Count(false)} trees, {Count(true)} low.";
            Gains.Clear();
            return text;
        }

        private static string Totals()
        {
            Gains.Clear();
            foreach (var b in Alight.Values.Where(Spreading))
            {
                Send(b);
            }

            var trees = Gains.Values.Where(g => !g.Low).ToList();
            return $"trees {trees.Sum(g => g.Rate):0.00} heat on {trees.Count} ({trees.Sum(g => g.Sources):0} big sources), low {Gains.Values.Where(g => g.Low).Sum(g => g.Rate):0.0} on {Gains.Count - trees.Count}";
        }

        /// <summary>The <c>tbm fire</c> command: status and test aids.</summary>
        public static string Command(World world, Vector3i at, string verb, string value)
        {
            var number = float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0f;
            switch (verb)
            {
                case "light" when value == "row":
                    return $"Lit {RowSpots.Count(p => Light(world, p))} of the row.";
                case "light" when value == "house":
                    return BuildingFire.LightNear(world, at);
                case "light":
                {
                    // Trees before brush: the nearest thing is nearly always a bush.
                    foreach (var pos in Around(world, at, 20).OrderBy(p => Tall(world, p) >= 6 ? 0 : 1))
                    {
                        if (Light(world, pos))
                        {
                            return $"Lit {NameAt(world, pos, out _)} at {pos.x}, {pos.z}.";
                        }
                    }

                    return "Nothing within 20 blocks that can be lit.";
                }
                case "row":
                    return Row(world, at, value);
                case "check":
                    return "Row now: " + string.Join(", ", RowSpots.Select(p => $"'{NameAt(world, p, out var v)}' rot {v.rotation}"));
                case "parts":
                    return Parts(value);
                case "perf":
                    return FirePerf.Report() + $" {Count(false)} trees, {Count(true)} grass or bushes.";
                case "verify":
                    return Verify(world);
                case "freeze":
                    FirePerf.Frozen = value != "off";
                    return $"Fire frozen: {FirePerf.Frozen}.";
                case "hide":
                    FirePerf.Hidden.Clear();
                    FirePerf.Hidden.UnionWith(value.Split(',').Where(v => v.Length > 0 && v != "none"));
                    wait = 0;
                    return "Fire parts left out: " + (FirePerf.Hidden.Count == 0 ? "none" : string.Join(", ", FirePerf.Hidden));
                case "stand":
                    return BiggestStand(at);
                case "out":
                    var count = Alight.Count;
                    Clear();
                    return $"Put out {count} burning.";
                case "flame":
                    if (!ParticleEffect.IsAvailable(value))
                    {
                        return "No such particle. Try flame_hazard, campfire or onFire, or tbm fire list.";
                    }

                    flame = value;
                    Redraw();
                    return $"Flames are now '{flame}'.";
                case "size":
                    size = Mathf.Clamp(number <= 0 ? 1f : number, 0.2f, 8f);
                    Redraw();
                    return $"Flame size x{size:0.##}.";
                case "reach":
                    reach = Mathf.Clamp(number <= 0 ? 1f : number, 0.3f, 3f);
                    return $"Fire reach x{reach:0.##}.";
                case "list":
                    return "Fire and smoke particles: " + string.Join(", ", ParticleNames().Where(p => new[] { "fire", "flame", "smoke", "burn", "torch" }.Any(k => p.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)));
                default:
                    Weather(world);
                    return $"Wind toward {Compass()} at {windStrength * 100:0}%, rain {rain * 100:0}%. {Roars()} roars playing. {Count(false)} trees and {Count(true)} grass or bushes burning ({caught} caught, {burntOut} burnt out, {piles} heaps of burnt wood). Flames '{flame}' size x{size:0.##}, reach x{reach:0.##}. " + BuildingFire.Status();
            }
        }

        /// <summary>The largest group of pines, firs and dead trees within 400 blocks, each close enough to the next for fire to pass along.</summary>
        private static string BiggestStand(Vector3i at)
        {
            const int Around = 400, Gap = 9;
            var cells = new Dictionary<Vector2Int, List<Vector3i>>();
            for (var cx = World.toChunkXZ(at.x - Around); cx <= World.toChunkXZ(at.x + Around); cx++)
            {
                for (var cz = World.toChunkXZ(at.z - Around); cz <= World.toChunkXZ(at.z + Around); cz++)
                {
                    foreach (var d in TreeRecord.InChunk(cx, cz))
                    {
                        var fuel = FireMath.FuelOf(d.bv.Block.GetBlockName());
                        if (fuel != FireMath.Fuel.Conifer && fuel != FireMath.Fuel.DeadWood)
                        {
                            continue;
                        }

                        var cell = new Vector2Int(Mathf.FloorToInt(d.pos.x / (float)Gap), Mathf.FloorToInt(d.pos.z / (float)Gap));
                        if (!cells.TryGetValue(cell, out var list))
                        {
                            cells[cell] = list = new List<Vector3i>();
                        }

                        list.Add(d.pos);
                    }
                }
            }

            var seen = new HashSet<Vector3i>();
            var best = new List<Vector3i>();
            foreach (var start in cells.Values.SelectMany(l => l))
            {
                if (!seen.Add(start))
                {
                    continue;
                }

                var group = new List<Vector3i> { start };
                for (var i = 0; i < group.Count; i++)
                {
                    var p = group[i];
                    var home = new Vector2Int(Mathf.FloorToInt(p.x / (float)Gap), Mathf.FloorToInt(p.z / (float)Gap));
                    for (var x = -1; x <= 1; x++)
                    {
                        for (var z = -1; z <= 1; z++)
                        {
                            if (!cells.TryGetValue(home + new Vector2Int(x, z), out var near))
                            {
                                continue;
                            }

                            foreach (var q in near)
                            {
                                if ((q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z) <= Gap * Gap && seen.Add(q))
                                {
                                    group.Add(q);
                                }
                            }
                        }
                    }
                }

                if (group.Count > best.Count)
                {
                    best = group;
                }
            }

            if (best.Count == 0)
            {
                return "No pines or firs within 400 blocks.";
            }

            var first = best[0];
            return $"Biggest stand within 400 blocks: {best.Count} pines, firs and dead trees. One of them: teleport {first.x} {first.y + 1} {first.z + 4}";
        }

        private static readonly List<Vector3i> RowSpots = new List<Vector3i>();

        /// <summary>Test aid: the named blocks in a row 24 blocks to the east, 9 apart, to compare models.</summary>
        private static string Row(World world, Vector3i at, string names)
        {
            var list = names.Split(',').Where(n => n.Length > 0).ToArray();
            if (list.Length > 0 && list[0] == "clear")
            {
                // Test copies only: takes every tree and plant out of the ground in front, so the row can be seen.
                list = list.Skip(1).ToArray();
                for (var x = at.x + 2; x <= at.x + 60; x++)
                {
                    for (var z = at.z - 35; z <= at.z + 35; z++)
                    {
                        var pos = new Vector3i(x, world.GetTerrainHeight(x, z) + 1, z);
                        if (NameAt(world, pos, out _).StartsWith("tree", StringComparison.Ordinal))
                        {
                            world.SetBlockRPC(pos, BlockValue.Air);
                        }
                    }
                }
            }

            var done = new List<string>();
            for (var i = 0; i < list.Length; i++)
            {
                var bv = Block.GetBlockValue(list[i]);
                if (bv.isair)
                {
                    done.Add(list[i] + " (unknown)");
                    continue;
                }

                int x = at.x + 24, z = at.z + (int)((list.Length - 1) * 4.5f) - i * 9;
                world.SetBlockRPC(new Vector3i(x, world.GetTerrainHeight(x, z) + 1, z), bv);
                done.Add($"{list[i]} at {x},{z} (now {NameAt(world, new Vector3i(x, world.GetTerrainHeight(x, z) + 1, z), out _)})");
                RowSpots.Add(new Vector3i(x, world.GetTerrainHeight(x, z) + 1, z));
            }

            return "Row, left to right seen facing east: " + string.Join(", ", done);
        }

        private static string Parts(string name)
        {
            var prefab = ParticleEffect.GetDynamicTransform(ParticleEffect.ToId(name));
            if (!prefab)
            {
                return "No such particle.";
            }

            foreach (var s in prefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                var r = s.GetComponent<ParticleSystemRenderer>();
                var main = s.main;
                var shape = s.shape;
                var sheet = s.textureSheetAnimation;
                Tbm.Log.Out($"{name}/{s.name}: shape {(shape.enabled ? shape.shapeType.ToString() : "off")} r {shape.radius:0.##} scale {shape.scale} rot {shape.rotation} angle {shape.angle:0}; "
                    + $"size {main.startSize.constantMin:0.##}-{main.startSize.constantMax:0.##} life {main.startLifetime.constantMax:0.##} speed {main.startSpeed.constantMax:0.##} max {main.maxParticles} rate {s.emission.rateOverTime.constant:0} space {main.simulationSpace} gravity {main.gravityModifier.constant:0.##}; "
                    + $"render {r.renderMode} pivot {r.pivot} material {(r.sharedMaterial ? r.sharedMaterial.name + " / " + r.sharedMaterial.shader.name : "none")} sheet {(sheet.enabled ? sheet.numTilesX + "x" + sheet.numTilesY : "off")}; local {s.transform.localPosition} {s.transform.localEulerAngles}");
            }

            return "Parts of " + name + " are in the log.";
        }

        private static void Redraw()
        {
            foreach (var b in Alight.Values)
            {
                Douse(b);
            }
        }

        private static IEnumerable<string> ParticleNames()
        {
            var loaded = typeof(ParticleEffect).GetField("loadedTs", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as Dictionary<int, Transform>;
            return loaded == null ? Enumerable.Empty<string>() : loaded.Values.Where(t => t).Select(t => t.name.StartsWith("p_", StringComparison.Ordinal) ? t.name.Substring(2) : t.name).OrderBy(s => s);
        }

        private static IEnumerable<Vector3i> Around(World world, Vector3i at, int radius)
        {
            var spots = new List<Vector2Int>();
            for (var x = -radius; x <= radius; x++)
            {
                for (var z = -radius; z <= radius; z++)
                {
                    spots.Add(new Vector2Int(x, z));
                }
            }

            return spots.OrderBy(s => s.sqrMagnitude).Select(s => new Vector3i(at.x + s.x, world.GetTerrainHeight(at.x + s.x, at.z + s.y) + 1, at.z + s.y));
        }

        /// <summary>A blow from a torch in the local player's hand, on the host.</summary>
        [HarmonyPatch(typeof(Block), nameof(Block.DamageBlock))]
        private static class TorchBlows
        {
            private static void Postfix(WorldBase _world, BlockValueRef _blockValueRef, BlockValue _blockValue, int _entityIdThatDamaged)
            {
                if (!(_world is World world) || world.IsRemote() || !(world.GetEntity(_entityIdThatDamaged) is EntityPlayerLocal player)
                    || !(player.inventory.holdingItem is ItemClassTorch) || !_blockValueRef.TryGetBlockPos(out var pos))
                {
                    return;
                }

                // If the cell reported is partway up the trunk, go to the tree's own cell.
                var hit = world.GetBlock(pos);
                if (hit.ischild)
                {
                    pos = hit.Block.multiBlockPos.GetParentPos(pos, hit);
                }

                if (!BuildingFire.TorchHit(world, player, pos))
                {
                    TorchHit(world, player, pos, _blockValue.Block);
                }
            }
        }
    }
}

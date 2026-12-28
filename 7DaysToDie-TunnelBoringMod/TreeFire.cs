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
    public static partial class TreeFire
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
            public int Strokes;                                        // shovel blows taken so far
            public int Round;                                          // other trees burning close by
            public float Storm = 1f;                                   // more with other trees burning round it
            public float Detail = 1f;                                  // less far off
            public bool Smokes, Lit;
            public List<Share> Shares;                                 // what it heats, worked out every few seconds
            public float SharedAt;
            public int Piles;                                          // heaps of burnt wood shed so far
            public double Peak;                                        // kW at its height
            public float Grow;                                         // seconds to reach it
            public float Width;                                        // how far its flames touch
            public float Up;                                           // how high up they start

            public float Crown;                                        // seconds of crown fire; less than Life when the trunk burns on
            public float BlowAt;                                       // when it explodes; 0 for never

            public double Curve => FireRealism.TreeCurve(Age, Crown, Life, Grow);
            public double Power => Peak * Curve;
        }

        /// <summary>What one burning thing sends one spot: flux for each kW it gives, and flux from its flames where they touch.</summary>
        private struct Share
        {
            public Vector3i Pos;
            public double PerKw, Touch;
            public HeatMath.Material Material;
            public double Damp;
            public FireMath.Fuel Fuel;
            public bool Low, Building;
            public bool Crown;      // the heat arrives in its branches, not at its bark
        }

        /// <summary>A burnt trunk still glowing and smoking.</summary>
        private class Smoulder
        {
            public Vector3i Pos;
            public string Name;
            public float Left;
            public FireEffects.Torch Torch;
        }

        private static readonly List<Smoulder> Smoulders = new List<Smoulder>();
        private const int MaxSmoulders = 200;

        private const float ShareFor = 3f;          // seconds before what a fire heats is worked out again
        private const double ShareBudget = 2;       // milliseconds a frame for working it out
        private static float columnsUntil;

        private const int MaxSounds = 6;          // roaring trees
        private const int MaxSmallSounds = 5;     // young trees crackling, counted apart from the big ones
        private const int MaxGroundSounds = 3;    // counted apart: grass must not silence the trees
        private const float SeenFrom = 200f;

        private static readonly Dictionary<Vector3i, Burning> Alight = new Dictionary<Vector3i, Burning>();
        private static readonly System.Random Roll = new System.Random();
        private struct Gain
        {
            public double Radiant, Touch;       // kW/m2: heat from all round adds up, flames touching do not
            public bool Hearth;                 // a campfire is beside it
            public double Body;                 // and the flames of a burning zombie or animal against it
            public HeatMath.Material Material;
            public double Damp;
            public FireMath.Fuel Fuel;
            public bool Low, Building;
            public bool Crown;                  // a burning crown heats its branches
        }

        private static readonly Dictionary<Vector3i, Gain> Gains = new Dictionary<Vector3i, Gain>();
        private static readonly Dictionary<Vector3i, (double Heat, double Needs)> Warming = new Dictionary<Vector3i, (double, double)>();
        private static readonly Dictionary<Vector3i, bool> Litter = new Dictionary<Vector3i, bool>();
        private static float passedAt;
        private static Vector2 wind = new Vector2(0, 1);   // the way it blows, east and north
        private static double windStrength;
        private static double rain;
        private static float wait;
        private static int caught;
        private static int burntOut;
        private static int piles;
        private static int beaten;

        private const float SmotheredFor = 30f;    // seconds thrown dirt keeps a spot from catching again (assumed)
        private static readonly Dictionary<Vector2Int, float> Smothered = new Dictionary<Vector2Int, float>();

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
            Gone.Clear();
            Scorched.Clear();
            Smothered.Clear();
            foreach (var s in Smoulders)
            {
                s.Torch?.Remove(true);
            }

            Smoulders.Clear();
            FireHarm.Clear();
            BuildingFire.Clear();
            VehicleFire.Clear();
            FireAnchors.Clear();
            PreSmoke.Clear();
            BurningBodies.Clear();
            ClearNatural();
            ClearBlasts();
            caught = burntOut = piles = beaten = 0;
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
                return Alight.Values.Count(b => b.Fuel == fuel) >= FireRealism.Bushes;
            }

            return FireMath.IsGround(fuel)
                ? Alight.Values.Count(b => b.Low && b.Fuel != FireMath.Fuel.Brush) >= FireRealism.Grass
                : Count(false) >= FireRealism.Trees;
        }

        /// <summary>Sets the tree or plant at a spot alight. False when it cannot burn, already is, sits on protected ground or the fire is at its cap
        /// (which holds back spreading only: a torch in the hand always may).</summary>
        /// <summary>Embers on a plant.</summary>
        internal static void Ignite(World world, Vector3i pos)
        {
            Light(world, pos);
        }

        private static bool Light(World world, Vector3i pos, bool byHand = false)
        {
            if (world.GetChunkFromWorldPos(pos) == null)
            {
                return LightListed(world, pos);
            }

            var name = NameAt(world, pos, out var bv);
            var fuel = FireMath.FuelOf(name);
            var low = FireMath.IsGround(fuel);
            if (fuel == FireMath.Fuel.None || Alight.ContainsKey(pos) || (!byHand && Full(fuel))
                || ForestRecovery.OffLimits(world, pos) || (!byHand && IsSmothered(pos)))
            {
                return false;
            }

            var height = bv.Block.isMultiBlock ? bv.Block.multiBlockPos.dim.y : 1;
            var fire = Make(pos, name, fuel, height, Lifetime(name, fuel, height));
            if (FireRealism.Realistic && fuel == FireMath.Fuel.Conifer && FireMath.Metres(name, height) >= FireRealism.BlowsFrom && Roll.NextDouble() < FireRealism.BlowChance)
            {
                fire.BlowAt = fire.Grow + (float)(0.3 * fire.Crown * Roll.NextDouble());
            }

            Alight[pos] = fire;
            caught++;
            if (!low)
            {
                Tbm.Log.Out($"Fire: {name} caught at {pos.x}, {pos.y}, {pos.z}");
            }

            wait = Math.Min(wait, 0.1f);
            return true;
        }

        /// <summary>Seconds from catching to burnt out: on the realistic level, trunk and limbs of a bigger tree go on by the game's clock.</summary>
        private static float Lifetime(string name, FireMath.Fuel fuel, int height)
        {
            var seconds = FireMath.BurnSeconds(fuel, height) * (0.8 + 0.4 * Roll.NextDouble());
            if (FireRealism.Realistic && !FireMath.IsGround(fuel))
            {
                seconds += HeatMath.OnGameClock(FireRealism.ResidualHours(FireMath.Metres(name, height)), GameStats.GetInt(EnumGameStats.DayNightLength));
            }

            return (float)seconds;
        }

        /// <summary>A fire with its power and the shape of its flames.</summary>
        private static Burning Make(Vector3i pos, string name, FireMath.Fuel fuel, int height, float life)
        {
            var metres = (double)FireMath.Metres(name, height);
            var bare = FireMath.BareTrunk(name);
            var b = new Burning { Pos = pos, Name = name, Fuel = fuel, Height = height, Life = life, Low = FireMath.IsGround(fuel) };
            b.Crown = (float)FireRealism.CrownSeconds(life, FireMath.BurnSeconds(fuel, height));
            switch (fuel)
            {
                case FireMath.Fuel.DryGrass:
                case FireMath.Fuel.GreenGrass:
                    b.Peak = HeatMath.GrassPeak;
                    b.Grow = 1.5f;
                    b.Width = 1.6f;
                    break;
                case FireMath.Fuel.Brush:
                    b.Peak = HeatMath.BushPeak;
                    b.Grow = 3f;
                    b.Width = 2f;
                    break;
                default:
                    b.Peak = fuel == FireMath.Fuel.Conifer ? HeatMath.ConiferPeak(metres)
                        : fuel == FireMath.Fuel.DeadWood ? HeatMath.DeadPeak(metres) : HeatMath.BroadleafPeak(metres);
                    b.Grow = (float)Math.Min(fuel == FireMath.Fuel.Broadleaf ? 12 : 8, 2 + metres / 2);
                    b.Width = (float)FireMath.CrownRadius(name, height) + 1f;   // and half the width of what it touches
                    b.Up = bare ? (float)(0.6 * metres) : 0;
                    break;
            }

            return b;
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
        public static void TorchHit(World world, EntityPlayer player, Vector3i pos, Block struck)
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

        private static bool IsSmothered(Vector3i pos)
        {
            return Smothered.TryGetValue(new Vector2Int(pos.x, pos.z), out var until) && Time.time < until;
        }

        /// <summary>A shovel blow on the ground or a plant: what burns low within a block of it is beaten and buried. True when there was
        /// fire there to work on, so the blow digs nothing.</summary>
        internal static bool ShovelHit(World world, EntityPlayer player, Vector3i pos)
        {
            var at = new List<Burning>();
            for (var x = -1; x <= 1; x++)
            {
                for (var z = -1; z <= 1; z++)
                {
                    foreach (var y in new[] { -1, 0, 1 })
                    {
                        if (Alight.TryGetValue(pos + new Vector3i(x, y, z), out var b))
                        {
                            at.Add(b);
                        }
                    }
                }
            }

            var worked = false;
            var tooBig = false;
            var out_ = false;
            foreach (var b in at)
            {
                var strokes = FireMath.ShovelStrokes(b.Name, b.Height);
                if (strokes == 0)
                {
                    tooBig |= b.Pos == pos;
                    continue;
                }

                worked = true;
                if (++b.Strokes < strokes)
                {
                    continue;
                }

                Douse(b, false);
                Alight.Remove(b.Pos);
                if (b.Age > b.Crown / 2)
                {
                    ForestRecovery.Char(world, b.Pos);
                }

                beaten++;
                out_ = true;
            }

            if (worked)
            {
                for (var x = -1; x <= 1; x++)
                {
                    for (var z = -1; z <= 1; z++)
                    {
                        Smothered[new Vector2Int(pos.x + x, pos.z + z)] = Time.time + SmotheredFor;
                        foreach (var y in new[] { -1, 0, 1 })
                        {
                            Warming.Remove(pos + new Vector3i(x, y, z));
                        }
                    }
                }

                if (out_)
                {
                    Audio.Manager.BroadcastPlay(pos.ToVector3() + new Vector3(0.5f, 0.5f, 0.5f), "buff_burn_extinguish");
                }
            }
            else if (tooBig)
            {
                FireNet.Tell(player, "Too big to beat out: cut a break round it.");
            }

            return worked;
        }

        /// <summary>A shovel in the local player's hand, on the host: beating at a fire takes the place of digging.</summary>
        [HarmonyPatch(typeof(Block), nameof(Block.DamageBlock))]
        private static class ShovelBlows
        {
            private static bool Prefix(WorldBase _world, BlockValueRef _blockValueRef, BlockValue _blockValue, int _damagePoints,
                int _entityIdThatDamaged, ref int __result)
            {
                if (Alight.Count == 0 || _damagePoints <= 0 || !(_world is World world) || world.IsRemote()
                    || !(world.GetEntity(_entityIdThatDamaged) is EntityPlayerLocal player)
                    || player.inventory.holdingItem?.ItemTags.Test_AnySet(FastTags<TagGroup.Global>.Parse("shovel")) != true
                    || !_blockValueRef.TryGetBlockPos(out var pos))
                {
                    return true;
                }

                var hit = world.GetBlock(pos);
                if (hit.ischild)
                {
                    pos = hit.Block.multiBlockPos.GetParentPos(pos, hit);
                    hit = world.GetBlock(pos);
                }

                if (!hit.Block.shape.IsTerrain() && FireMath.FuelOf(hit.Block.GetBlockName()) == FireMath.Fuel.None)
                {
                    return true;
                }

                if (!ShovelHit(world, player, pos))
                {
                    return true;
                }

                __result = _blockValue.damage;      // as it was: nothing dug, nothing harvested
                return false;
            }
        }

        /// <summary>The rain that reaches a place: none under a roof. Leaves and grass overhead are no roof.</summary>
        private static double RainOn(World world, Vector3i pos, int height = 1)
        {
            if (rain <= 0 || !(world.GetChunkFromWorldPos(pos) is Chunk chunk))
            {
                return rain;
            }

            int top = chunk.GetHeight(World.toBlockXZ(pos.x), World.toBlockXZ(pos.z));
            if (top < pos.y + Math.Max(1, height))
            {
                return rain;
            }

            var over = world.GetBlock(new Vector3i(pos.x, top, pos.z)).Block;
            return FireMath.FuelOf(over.GetBlockName()) == FireMath.Fuel.None ? 0 : rain;
        }

        private static void Try(World world, EntityPlayer player, Vector3i pos, string name, int height)
        {
            if (Alight.ContainsKey(pos))
            {
                return;
            }

            if (ForestRecovery.OffLimits(world, pos))
            {
                FireNet.Tell(player, "This ground is protected: nothing burns here.");
                return;
            }

            Weather(world);
            if (Roll.NextDouble() >= FireMath.TorchChance(name, height) * (FireMath.IsTinder(name, height) ? 1 : FireMath.RainFactor(RainOn(world, pos, height))))
            {
                if (RainOn(world, pos, height) > 0.1)
                {
                    FireNet.Tell(player, "Too wet to catch easily.");
                }

                return;
            }

            if (Light(world, pos, true))
            {
                FireNet.Tell(player, windStrength < 0.1 ? "It catches fire!" : $"It catches fire! The wind is blowing {Compass()}.");
            }
        }

        public static void Tick()
        {
            FirePerf.Frame(Time.unscaledDeltaTime);
            BuildingFire.Tick();
            FireLoose.Tick();
            VehicleFire.Tick();
            PreSmoke.Tick(new Vector3(wind.x, 0, wind.y) * (float)windStrength);
            var world = GameManager.Instance.World;
            if (world == null)
            {
                return;
            }

            if (world.IsRemote())
            {
                ClientTick(world);
                FireHarm.FeelOnly(world); // the server does the hurting; how hot it is here is shown by this game
                return;
            }

            FireNet.ServerTick(world);
            var bodies = BurningBodies.Where(world);
            FireAnchors.Tick();
            Elements(world);
            if (Campfires.Count == 0 && Alight.Count == 0 && !BuildingFire.Any && !VehicleFire.Any && Smoulders.Count == 0 && Warming.Count == 0 && bodies.Count == 0 && !AnyAway && !Aftermath)
            {
                passedAt = Time.time;
                FireHarm.Clear();
                if (awayWritten)
                {
                    SaveAway();     // all out: the file goes with it
                }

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
            Glow(Time.deltaTime);
            Blasts(world, Time.deltaTime);
            clock = FirePerf.Start();
            FireHarm.Tick(world);
            FirePerf.Stop("harm", clock);
            if (!FirePerf.Hidden.Contains("spread"))
            {
                CastSome(world);
            }

            if (wait > 0)
            {
                return;
            }

            wait = 1f;
            var passed = Mathf.Clamp(Time.time - passedAt, 0f, 1.5f);
            passedAt = Time.time;
            Gains.Clear();
            Weather(world);
            if (!FirePerf.Frozen)
            {
                clock = FirePerf.Start();
                Away(world, passed);
                FirePerf.Stop("away", clock);
            }

            clock = FirePerf.Start();
            foreach (var b in Alight.Values.ToList())
            {
                if (FirePerf.Frozen)
                {
                    Send(b);
                    continue;
                }

                if (world.GetChunkFromWorldPos(b.Pos) == null)
                {
                    Leave(b);   // walked away from: it goes on out of sight
                    Douse(b);
                    Alight.Remove(b.Pos);
                }
                else if (NameAt(world, b.Pos, out _) != b.Name)
                {
                    Douse(b);   // felled
                    Alight.Remove(b.Pos);
                }
                else if (Roll.NextDouble() < FireMath.DouseChance(b.Low, RainOn(world, b.Pos, b.Height)))
                {
                    Douse(b, false);
                    Alight.Remove(b.Pos);
                    if (b.Age > b.Crown / 2)
                    {
                        ForestRecovery.Char(world, b.Pos);   // burnt enough to show it
                    }
                }
                else if (b.Age >= b.Life)
                {
                    Douse(b, false);
                    Alight.Remove(b.Pos);
                    ForestRecovery.Char(world, b.Pos);
                    KeepGlowing(world, b);
                    burntOut++;
                }
                else if (b.BlowAt > 0 && b.Age >= b.BlowAt)
                {
                    Douse(b);
                    Alight.Remove(b.Pos);
                    Explode(world, b);
                }
                else
                {
                    Shed(world, b);
                    if (FirePerf.Hidden.Contains("spread"))
                    {
                        continue;
                    }

                    Send(b);
                    if (b.Curve > 0.5 && Roll.NextDouble() < passed && (b.Fuel == FireMath.Fuel.Conifer || FireMath.IsBig(b.Fuel, b.Name, b.Height)) && Roll.NextDouble() < FireMath.SpotChance(b.Round))
                    {
                        Spot(world, b);
                    }
                }
            }

            FirePerf.Stop("spread pass", clock);
            if (!FirePerf.Frozen)
            {
                if (BuildingFire.Any || VehicleFire.Any)
                {
                    clock = FirePerf.Start();
                    Radiate(world);
                    FirePerf.Stop("radiate", clock);
                }

                Touch(world, bodies);
                Hearths(world, passed);
                clock = FirePerf.Start();
                Warm(world, passed);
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
            // A long burner's trunk and limbs stay well alight after the crown, settling only slowly (for the eye: its heat is in Curve).
            var floor = b.Crown < b.Life ? Mathf.Lerp(0.8f, 0.4f, (b.Age - b.Crown) / (b.Life - b.Crown)) : 0.3f;
            var strength = Mathf.Clamp01(0.25f + b.Age / 4f) * Mathf.Clamp(4f * (1f - b.Age / b.Crown), floor, 1f);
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

        /// <summary>A big tree's trunk goes on glowing after the flames, for hours of the game's clock.</summary>
        private static void KeepGlowing(World world, Burning b)
        {
            var hours = b.Low ? 0 : HeatMath.SmoulderHours(FireMath.Metres(b.Name, b.Height));
            var left = NameAt(world, b.Pos, out _);
            if (hours > 0 && left.IndexOf("Burnt", StringComparison.OrdinalIgnoreCase) >= 0 && Smoulders.Count < MaxSmoulders)
            {
                Smoulders.Add(new Smoulder { Pos = b.Pos, Name = left, Left = (float)HeatMath.OnGameClock(hours, GameStats.GetInt(EnumGameStats.DayNightLength)) });
            }
        }

        private static void Glow(float dt)
        {
            var world = GameManager.Instance.World;
            for (var i = Smoulders.Count - 1; i >= 0; i--)
            {
                var s = Smoulders[i];
                if (!FirePerf.Frozen)
                {
                    s.Left -= dt;
                }

                var there = world.GetChunkFromWorldPos(s.Pos) != null && NameAt(world, s.Pos, out _) == s.Name;
                if (!there || s.Left <= 0 || rain > 0.6)
                {
                    s.Torch?.Remove(false);
                    Smoulders.RemoveAt(i);
                    continue;
                }

                s.Torch?.Step(dt, 0.3f, 1f, 0.45f, true, false, new Vector3(wind.x, 0, wind.y) * (float)windStrength);
            }
        }

        /// <summary>Everything giving off heat in the woods, for what it does to anything alive.</summary>
        internal static void Sources(List<FireHarm.Source> into)
        {
            foreach (var w in Wrecks)
            {
                foreach (var heap in w.Heaps)
                {
                    into.Add(new FireHarm.Source(heap.Pos.ToVector3() + new Vector3(0.5f, 0, 0.5f), 0, 1f, HeapKw / 3 * w.Strength, 0.6f, HeatMath.Contact * w.Strength));
                }
            }

            foreach (var b in Alight.Values)
            {
                var curve = b.Curve;
                var tall = b.Low ? 1.5f : FireMath.Metres(b.Name, b.Height);
                into.Add(new FireHarm.Source(Foot(b), b.Up, tall, b.Peak * curve, b.Low ? 0.8f : b.Width - 1f, curve * (b.Low && b.Fuel != FireMath.Fuel.Brush ? GrassOnSkin : HeatMath.Contact)));
            }

            foreach (var s in Smoulders)
            {
                into.Add(new FireHarm.Source(s.Pos.ToVector3() + new Vector3(0.5f, 0, 0.5f), 0, 3f, HeatMath.SmoulderPower, 0.7f, 0.4 * HeatMath.Contact));
            }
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
                if (now >= builtUntil || now < builtUntil - 10f)
                {
                    builtUntil = now + 10f;
                    Built.Clear();
                }
            }

            var clock = FirePerf.Start();
            var until = clock + (long)(ShareBudget * System.Diagnostics.Stopwatch.Frequency / 1000);
            var worked = false;
            foreach (var fresh in new[] { true, false })
            {
                foreach (var b in Alight.Values)
                {
                    if (fresh ? b.Shares != null : b.Shares == null || now - b.SharedAt < ShareFor)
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

            var curve = from.Curve;
            var power = from.Peak * curve;
            foreach (var share in from.Shares)
            {
                if (Alight.ContainsKey(share.Pos) || Gone.ContainsKey(share.Pos) || Scorched.ContainsKey(share.Pos))
                {
                    continue;
                }

                Gains.TryGetValue(share.Pos, out var gain);
                gain.Fuel = share.Fuel;
                gain.Low = share.Low;
                gain.Building = share.Building;
                gain.Crown |= share.Crown;
                gain.Material = gain.Crown && !share.Crown ? gain.Material : share.Material;    // leaves or needles catch first, whatever the bark would take
                gain.Damp = share.Damp;
                gain.Radiant += share.PerKw * power;
                gain.Touch = Math.Max(gain.Touch, share.Touch * curve);
                Gains[share.Pos] = gain;
            }
        }

        /// <summary>What a tree or plant is made of, as heat sees it.</summary>
        private static HeatMath.Material MaterialOf(World world, Vector3i pos, string name, FireMath.Fuel fuel, int height)
        {
            if (FireMath.IsTinder(name, height))
            {
                return HeatMath.Juniper;
            }

            if (FireMath.NeedsHeat(name, height))
            {
                return HeatMath.Trunk;
            }

            switch (fuel)
            {
                case FireMath.Fuel.DryGrass: return HeatMath.DryGrass;
                case FireMath.Fuel.GreenGrass: return UnderConiferOnce(world, pos) ? HeatMath.Litter : HeatMath.GreenGrass;
                case FireMath.Fuel.Conifer: return HeatMath.ConiferCrown;
                case FireMath.Fuel.DeadWood: return HeatMath.DeadWood;
                default: return HeatMath.LeafyCrown;
            }
        }

        /// <summary>What a burning tree's heat meets when it reaches another's branches.</summary>
        private static HeatMath.Material CrownOf(FireMath.Fuel fuel)
        {
            return fuel == FireMath.Fuel.Conifer ? HeatMath.ConiferCrown : fuel == FireMath.Fuel.DeadWood ? HeatMath.DeadWood : HeatMath.LeafyCrown;
        }

        /// <summary>Works out what one burning thing can heat: each spot's share of its power, with wind and slope.</summary>
        private static void Cast(World world, Burning from)
        {
            (from.Shares ?? (from.Shares = new List<Share>())).Clear();
            var far = Far(from);
            var touching = from.Low ? GrassTouch : HeatMath.Contact;
            var cells = (int)Math.Ceiling(Math.Max(far, FireMath.TinderFromTrees) * FireMath.WindStretch(windStrength, 1));
            for (var x = -cells; x <= cells; x++)
            {
                for (var z = -cells; z <= cells; z++)
                {
                    var flat = Math.Sqrt(x * x + z * z);
                    if (flat > cells)
                    {
                        continue;
                    }

                    var cosine = flat < 0.5 ? 0 : (x * wind.x + z * wind.y) / flat;
                    var stretch = FireMath.WindStretch(windStrength, cosine);
                    var wx = from.Pos.x + x;
                    var wz = from.Pos.z + z;
                    if (flat <= far * stretch)
                    {
                        CastBuilt(world, from, wx, wz, flat, stretch, cosine, touching);
                    }

                    if ((x == 0 && z == 0) || !FindOnce(world, wx, wz, out var pos, out var name, out var fuel) || Alight.ContainsKey(pos))
                    {
                        continue;
                    }

                    Reach(world, from, pos, name, fuel, Tall(world, pos), far);
                }
            }
        }

        private static double Far(Burning from)
        {
            return Math.Min(18, Math.Max(HeatMath.Range(from.Peak, HeatMath.LeastIgniting), from.Width)) * reach;
        }

        /// <summary>Adds one tree or plant to what a fire heats, when the flames get that far.</summary>
        private static void Reach(World world, Burning from, Vector3i pos, string name, FireMath.Fuel fuel, int height, double far)
        {
            var x = pos.x - from.Pos.x;
            var z = pos.z - from.Pos.z;
            var flat = Math.Sqrt(x * x + z * z);
            var cosine = flat < 0.5 ? 0 : (x * wind.x + z * wind.y) / flat;
            var stretch = FireMath.WindStretch(windStrength, cosine);

            // As the flames see it: the true distance, shortened downwind.
            var rise = pos.y - from.Pos.y;
            var down = rise - from.Up;
            var low = FireMath.IsGround(fuel);
            var trees = !from.Low && !low;
            if (trees)
            {
                down = (float)FireMath.CrownGap(from.Name, from.Height, name, height, rise);    // flames to branches, not to the foot of the trunk
            }

            var distance = Math.Sqrt(flat * flat + down * down) / stretch;
            var inCrown = trees && down <= 0;
            var trunk = FireMath.NeedsHeat(name, height);
            var within = from.Low ? FireMath.TinderReach : FireMath.TinderFromTrees;
            var tinder = distance <= within && FireMath.IsTinder(name, height);
            // Branches in the flames: crown to crown, however high up, bare trunk below or not.
            var crown = !from.Low && FireMath.CrownsTouch(from.Name, from.Height, name, height, flat, rise, stretch);
            if (!tinder && !crown && distance > far)
            {
                return;
            }

            var favour = FireMath.WindFactor(windStrength, cosine) * FireMath.SlopeFactor(rise, flat);

            // Flames at the foot of a trunk do not get through the bark: it takes the radiated heat of something big.
            var touching = from.Low ? GrassTouch : HeatMath.Contact;
            var touch = !trunk && (tinder || distance <= from.Width) ? touching * Math.Min(1.5, favour) : 0;
            if (trunk && from.Low)
            {
                return;
            }

            var passes = Passes(world, from, height * 0.5f, new Vector3(pos.x + 0.5f, pos.y + Math.Max(0.8f, height * 0.5f), pos.z + 0.5f));
            if (passes <= 0 && !crown)
            {
                return;
            }

            touch = crown ? HeatMath.Contact * Math.Min(1.5, favour) : passes > 0.5 ? touch : 0;
            var perKw = HeatMath.Radiative / (4 * Math.PI * Math.Max(1, distance * distance)) * favour * passes;

            from.Shares.Add(new Share
            {
                Pos = pos, Fuel = fuel, Low = low, PerKw = perKw, Touch = touch, Crown = inCrown,
                Material = inCrown ? CrownOf(fuel) : MaterialOf(world, pos, name, fuel, height), Damp = FireMath.Damp(name),
            });
        }

        /// <summary>What gets past walls and hills from a fire's flames, looked at from as near the wanted height as the flames come.</summary>
        private static double Passes(World world, Burning from, double height, Vector3 to)
        {
            var low = from.Up + 0.5;
            var high = Math.Max(low, (from.Low ? 1.5 : FireMath.Metres(from.Name, from.Height)) - 0.5);
            var up = (float)Math.Max(low, Math.Min(high, Math.Max(0.8, height)));
            return HeatShade.Through(world, new Vector3(from.Pos.x + 0.5f, from.Pos.y + up, from.Pos.z + 0.5f), to);
        }

        private const double GrassTouch = 40;       // kW/m2 from a burning tuft on its neighbour (assumed)
        private const double GrassOnSkin = 25;      // and on someone standing in it, briefly (assumed)
        private const int BuiltUp = 6;              // blocks above the ground that trees and grass can set alight

        private static readonly Dictionary<Vector2Int, List<(Vector3i Pos, HeatMath.Material Material)>> Built =
            new Dictionary<Vector2Int, List<(Vector3i, HeatMath.Material)>>();
        private static readonly List<(Vector3i, HeatMath.Material)> Nothing = new List<(Vector3i, HeatMath.Material)>();
        private static float builtUntil;

        /// <summary>The same for the parts of buildings and the yard shrubs standing on one column.</summary>
        private static void CastBuilt(World world, Burning from, int x, int z, double flat, double stretch, double cosine, double touching)
        {
            var key = new Vector2Int(x, z);
            if (!Built.TryGetValue(key, out var there))
            {
                there = Nothing;
                var ground = world.GetTerrainHeight(x, z);
                for (var y = ground + 1; y <= ground + BuiltUp; y++)
                {
                    var pos = new Vector3i(x, y, z);
                    if (BuildingFire.Burnable(world, pos, out var material))
                    {
                        if (there == Nothing)
                        {
                            there = new List<(Vector3i, HeatMath.Material)>();
                        }

                        there.Add((pos, material));
                    }
                }

                Built[key] = there;
            }

            foreach (var (pos, material) in there)
            {
                var rise = pos.y - from.Pos.y;
                var down = rise - from.Up;
                var distance = Math.Sqrt(flat * flat + down * down) / stretch;
                var favour = FireMath.WindFactor(windStrength, cosine) * FireMath.SlopeFactor(rise, flat);
                var passes = Passes(world, from, rise + 0.5f, pos.ToVector3() + new Vector3(0.5f, 0.5f, 0.5f));
                if (passes <= 0)
                {
                    continue;
                }

                from.Shares.Add(new Share
                {
                    Pos = pos, Building = true, Material = material, Damp = 1,
                    PerKw = HeatMath.Radiative / (4 * Math.PI * Math.Max(1, distance * distance)) * favour * passes,
                    Touch = distance <= from.Width && passes > 0.5 ? touching : 0,
                });
            }
        }

        /// <summary>A burning building heats the trees and grass round it, more the more of it is alight.</summary>
        private static void Radiate(World world)
        {
            var hot = BuildingFire.Hot();
            VehicleFire.AddHot(hot);
            var range = (int)Math.Min(20, Math.Ceiling(hot.Sum(h => HeatMath.Range(h.Kw, HeatMath.LeastIgniting))));
            foreach (var column in BuildingFire.Around(hot, range))
            {
                if (!FindOnce(world, column.x, column.y, out var pos, out var name, out var fuel) || Alight.ContainsKey(pos))
                {
                    continue;
                }

                var at = pos.ToVector3();
                var flux = 0.0;
                foreach (var (middle, kw) in hot)
                {
                    var away = at - middle;
                    var flat = Math.Sqrt(away.x * away.x + away.z * away.z);
                    var cosine = flat < 0.5 ? 0 : (away.x * wind.x + away.z * wind.y) / flat;
                    var one = HeatMath.Flux(kw, away.magnitude) * FireMath.WindFactor(windStrength, cosine);
                    flux += one < 0.1 ? one : one * HeatShade.Through(world, middle + new Vector3(0.5f, 0.5f, 0.5f), at + new Vector3(0.5f, 0.8f, 0.5f));
                }

                if (flux < HeatMath.LeastIgniting)
                {
                    continue;
                }

                var height = Tall(world, pos);
                Gains.TryGetValue(pos, out var gain);
                gain.Fuel = fuel;
                gain.Low = FireMath.IsGround(fuel);
                gain.Material = gain.Crown ? gain.Material : MaterialOf(world, pos, name, fuel, height);
                gain.Damp = FireMath.Damp(name);
                gain.Radiant += flux;
                Gains[pos] = gain;
            }
        }

        /// <summary>Burning zombies and animals heat the plants and the parts of buildings they are against, from their feet to over their heads.</summary>
        private static void Touch(World world, List<Vector3> bodies)
        {
            foreach (var feet in bodies)
            {
                var at = World.worldToBlockPos(feet + new Vector3(0, 0.1f, 0));
                for (var x = -1; x <= 1; x++)
                {
                    for (var z = -1; z <= 1; z++)
                    {
                        var dx = at.x + x + 0.5 - feet.x;
                        var dz = at.z + z + 0.5 - feet.z;
                        var flux = HeatMath.BodyFlux(Math.Sqrt(dx * dx + dz * dz));
                        for (var y = -1; y <= 2 && flux > 0; y++)   // one below: on a slope the grass can sit under its feet
                        {
                            Touch(world, at + new Vector3i(x, y, z), flux, true);
                        }
                    }
                }
            }
        }

        private static void Touch(World world, Vector3i pos, double flux, bool body)
        {
            var name = NameAt(world, pos, out _);
            var fuel = FireMath.FuelOf(name);
            HeatMath.Material material;
            var height = 1;
            if (fuel != FireMath.Fuel.None)
            {
                height = Tall(world, pos);
                if (Alight.ContainsKey(pos) || FireMath.NeedsHeat(name, height))
                {
                    return;     // flames at the foot of a trunk do not get through the bark
                }

                material = MaterialOf(world, pos, name, fuel, height);
            }
            else if (!BuildingFire.Burnable(world, pos, out material))
            {
                return;
            }

            if (body && BurningBodies.Noted.Add(name))
            {
                var takes = material.Brush > 0 ? "lights from a brush" : $"takes {HeatMath.SecondsToLight(material, HeatMath.Contact):0} s against it";
                Tbm.Log.Out($"Fire: a burning body is against {name} at {pos.x}, {pos.y}, {pos.z} ({takes})");
            }

            Gains.TryGetValue(pos, out var gain);
            gain.Fuel = fuel;
            gain.Building = fuel == FireMath.Fuel.None;
            gain.Low = !gain.Building && FireMath.IsGround(fuel);
            gain.Material = material;
            gain.Damp = gain.Building ? 1 : FireMath.Damp(name);
            if (body)
            {
                gain.Body = Math.Max(gain.Body, flux);
            }
            else
            {
                gain.Touch = Math.Max(gain.Touch, flux);
                gain.Hearth = true;
            }

            Gains[pos] = gain;
        }

        /// <summary>Heat builds in everything near the fire, and leaks away again where the fire has passed. What has taken enough lights.</summary>
        private static void Warm(World world, float seconds)
        {
            foreach (var pos in Warming.Keys.ToList())
            {
                if (!Gains.ContainsKey(pos))
                {
                    var (heat, needs) = Warming[pos];
                    heat = HeatMath.Cooled(heat, seconds);
                    if (heat < 0.02)
                    {
                        Warming.Remove(pos);
                    }
                    else
                    {
                        Warming[pos] = (heat, needs);
                    }
                }
            }

            var full = new bool[3];   // trees, grass, bushes: counting what burns for every spot that is ready took longer than all the rest
            foreach (var entry in Gains)
            {
                var gain = entry.Value;
                var flux = Math.Min(HeatMath.MostFlux, gain.Radiant + gain.Touch);
                var radiated = gain.Radiant > gain.Touch && gain.Body <= 0 && !gain.Hearth;
                var rate = Math.Max(HeatMath.Progress(gain.Material, flux, seconds), HeatMath.BodyProgress(gain.Material, gain.Body, seconds)) * gain.Damp;
                rate *= rate > 0 ? FireMath.RainFactor(RainOn(world, entry.Key)) : 0;
                if (rate <= 0)
                {
                    continue;
                }

                if (gain.Building)
                {
                    if (BuildingFire.Take(world, entry.Key, rate) && (gain.Body > 0 || gain.Hearth))
                    {
                        Tbm.Log.Out($"Fire: lit by {(gain.Body > 0 ? "a burning body" : "a campfire")}, a building block at {entry.Key.x}, {entry.Key.y}, {entry.Key.z}");
                    }

                    else if (radiated)
                    {
                        PreSmoke.Report(entry.Key.ToVector3() + new Vector3(0.5f, 0.8f, 0.5f), BuildingFire.Warmth(world, entry.Key), 0.6f);
                    }

                    continue;
                }

                if (!Warming.TryGetValue(entry.Key, out var warm))
                {
                    warm = (0, 0.7 + 0.6 * Roll.NextDouble());   // no two quite alike
                }

                warm.Heat += rate;
                var kind = gain.Fuel == FireMath.Fuel.Brush ? 2 : gain.Low ? 1 : 0;
                if (warm.Heat >= warm.Needs && !full[kind] && Light(world, entry.Key))
                {
                    Warming.Remove(entry.Key);
                    if (gain.Body > 0 || gain.Hearth)
                    {
                        Tbm.Log.Out($"Fire: lit by {(gain.Body > 0 ? "a burning body" : "a campfire")}, {NameAt(world, entry.Key, out _)} at {entry.Key.x}, {entry.Key.y}, {entry.Key.z}");
                    }
                }
                else
                {
                    if (warm.Heat >= warm.Needs && !full[kind])
                    {
                        full[kind] = Full(gain.Fuel);
                    }

                    Warming[entry.Key] = warm;
                    if (radiated)
                    {
                        var tall = gain.Low ? 1 : Tall(world, entry.Key);
                        PreSmoke.Report(entry.Key.ToVector3() + new Vector3(0.5f, Mathf.Clamp(tall * 0.35f, 0.3f, 4f), 0.5f), warm.Heat / warm.Needs, Mathf.Clamp(tall * 0.12f, 0.3f, 1.8f));
                    }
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
            var smoking = FirePerf.Hidden.Contains("smoke") ? FireRealism.TreeSmoke : 0;
            var lights = FirePerf.Hidden.Contains("lights") ? FireRealism.TreeLights : 0;
            var quiet = FirePerf.Hidden.Contains("sound");
            var sounds = quiet ? MaxSounds : 0;
            var smallSounds = quiet ? MaxSmallSounds : 0;
            var groundSounds = quiet ? MaxGroundSounds : 0;
            foreach (var b in Alight.Values.OrderBy(v => (v.Pos.ToVector3() - at).sqrMagnitude))
            {
                var over = b.Low ? low >= FireRealism.GroundFlames : trees >= FireRealism.TreeFlames;
                if (over || FirePerf.Hidden.Contains(b.Low && b.Fuel != FireMath.Fuel.Brush ? "ground" : "trees") || (b.Pos.ToVector3() - at).sqrMagnitude > SeenFrom * SeenFrom || root == null)
                {
                    Douse(b);
                    continue;
                }

                if (b.Low && b.Fuel != FireMath.Fuel.Brush)
                {
                    if (b.Flames.Count == 0)
                    {
                        var ground = Particle(root.transform, Foot(b), size * 1.2f);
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
                            light.gameObject.SetActive(lights++ < FireRealism.TreeLights);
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
                // The nearest get everything; a big fire's further trees get less, for the frame rate.
                b.Detail = (b.Pos.ToVector3() - at).sqrMagnitude > 70f * 70f ? 0.45f : trees > 30 ? Math.Min(0.6f, FireRealism.Detail) : FireRealism.Detail;
                b.Smokes = !b.Low && smoking++ < FireRealism.TreeSmoke;
                b.Lit = lights++ < FireRealism.TreeLights;
                var heard = (!b.Low || b.Fuel == FireMath.Fuel.Brush) && (FireMath.IsBig(b.Fuel, b.Name, b.Height) ? sounds++ < MaxSounds : smallSounds++ < MaxSmallSounds);
                b.Torch.Sound(heard, 0.55f + near * 0.06f);
            }

            var glowing = 0;
            foreach (var s in Smoulders.OrderBy(v => (v.Pos.ToVector3() - at).sqrMagnitude))
            {
                if (root == null || glowing >= FireRealism.Smoulders || (s.Pos.ToVector3() - at).sqrMagnitude > SeenFrom * SeenFrom)
                {
                    s.Torch?.Remove(true);
                    s.Torch = null;
                    continue;
                }

                glowing++;
                if (s.Torch == null)
                {
                    s.Torch = FireEffects.Torch.Create(root.transform, s.Pos.ToVector3() + new Vector3(0.5f, 0.1f, 0.5f), 2.5f, 0.6f, 0.05f, false, false);
                }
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

        private static GameObject Particle(Transform root, Vector3 worldPos, float scale)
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
            var waiting = Alight.Values.Count(b => b.Shares == null);
            var kept = Totals();
            Columns.Clear();
            Litter.Clear();
            Weather(world);
            Built.Clear();
            foreach (var b in Alight.Values)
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
            foreach (var b in Alight.Values)
            {
                Send(b);
            }

            var trees = Gains.Values.Where(g => !g.Low && !g.Building).ToList();
            var built = Gains.Values.Count(g => g.Building);
            return $"trees {trees.Sum(g => g.Radiant + g.Touch):0} kW/m2 on {trees.Count}, low {Gains.Values.Where(g => g.Low).Sum(g => g.Radiant + g.Touch):0} on {Gains.Count - trees.Count - built}, buildings on {built}";
        }

        /// <summary>The <c>tbm fire</c> command: status and test aids.</summary>
        public static string Command(World world, Vector3i at, string verb, string value, EntityPlayer who)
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
                case "tree":
                    return LightTree(world, at, value == "explode");
                case "car":
                    return VehicleFire.LightNear(world, at, value);
                case "explode":
                {
                    // Test aid: the nearest burning tall conifer goes off now, whatever the level.
                    var tree = Alight.Values.Where(b => b.Fuel == FireMath.Fuel.Conifer && FireMath.Metres(b.Name, b.Height) >= FireRealism.BlowsFrom)
                        .OrderBy(b => (b.Pos.ToVector3() - at.ToVector3()).sqrMagnitude).FirstOrDefault();
                    if (tree == null)
                    {
                        return "Light a tall pine or fir first (20 m or more).";
                    }

                    tree.BlowAt = Math.Max(0.01f, tree.Age);
                    return $"Exploding {tree.Name} at {tree.Pos.x} {tree.Pos.y} {tree.Pos.z}.";
                }
                case "level":
                    GlobalSettings.EnsureLoaded();
                    if (value.Length > 0)
                    {
                        if (!Enum.TryParse(value, true, out FireRealism.Level chosen) || !Enum.IsDefined(typeof(FireRealism.Level), chosen))
                        {
                            return "Usage: tbm fire level light|standard|realistic";
                        }

                        FireRealism.Current = chosen;
                        wait = 0;
                    }

                    return $"Fire level: {FireRealism.Current} (light: less burns and much less is drawn; standard; realistic: bigger trees burn long, the odd conifer explodes).";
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
                case "loose":
                    return $"Cleared {FireLoose.SweepNear(world, at, 20)} pieces hanging in the air within 20 blocks.";
                case "stand":
                    return BiggestStand(at);
                case "natural":
                    GlobalSettings.EnsureLoaded();
                    if (value == "on" || value == "off")
                    {
                        Natural = value == "on";
                    }

                    Weather(world);
                    return NaturalStatus();
                case "strike":
                {
                    // Test aid: lightning 25 m ahead of you that always lights what will burn.
                    var me = who;
                    var ahead = me.GetForwardVector();
                    ahead.y = 0;
                    Weather(world);
                    return Strike(world, me.position + ahead.normalized * 25f, true);
                }
                case "mortal":
                {
                    // Test aid: god mode off, to see what a fire does to you.
                    if (!(who is EntityPlayerLocal player))
                    {
                        return "That only works in your own game: turn god mode off with dm on a server.";
                    }

                    player.IsGodMode.Value = false;
                    player.Buffs.RemoveBuff("god");
                    return "God mode off.";
                }
                case "out":
                    var count = Alight.Count + Gone.Count;
                    Clear();
                    SaveAway();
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
                    return $"Level {FireRealism.Current}. Wind toward {Compass()} at {windStrength * 100:0}%, rain {rain * 100:0}%. {Roars()} roars playing. {Count(false)} trees and {Count(true)} grass or bushes burning ({caught} caught, {burntOut} burnt out, {Smoulders.Count} trunks smouldering, {piles} heaps of burnt wood, {BurningBodies.Count} burning bodies, {beaten} beaten out). Out of sight: {Gone.Count} burning, {Scorched.Count} burnt and waiting to be charred. Flames '{flame}' size x{size:0.##}, reach x{reach:0.##}. " + BuildingFire.Status() + $" Areas held loaded: {FireAnchors.Count}. " + FireHarm.Status(world) + $" {PreSmoke.Count} spots smoking." + " " + NaturalStatus();
            }
        }

        /// <summary>Test aid: sets the nearest standing tree of 15 m or more alight, conifers first, however hard it is to light by hand.
        /// With <c>explode</c>, a conifer of 20 m or more, which goes off a few seconds after it is in full flame.</summary>
        private static string LightTree(World world, Vector3i at, bool explode)
        {
            const int Near = 40;
            var found = new List<(Vector3i Pos, string Name, int Metres, bool Conifer, int Away)>();
            for (var x = -Near; x <= Near; x++)
            {
                for (var z = -Near; z <= Near; z++)
                {
                    if (!Find(world, at.x + x, at.z + z, out var pos, out var name, out var fuel) || FireMath.IsGround(fuel) || Alight.ContainsKey(pos))
                    {
                        continue;
                    }

                    var metres = FireMath.Metres(name, Tall(world, pos));
                    var conifer = fuel == FireMath.Fuel.Conifer;
                    if (metres >= (explode ? FireRealism.BlowsFrom : 15) && (conifer || !explode))
                    {
                        found.Add((pos, name, metres, conifer, x * x + z * z));
                    }
                }
            }

            foreach (var tree in found.OrderBy(t => t.Conifer ? 0 : 1).ThenBy(t => t.Away))
            {
                if (!Light(world, tree.Pos, true))
                {
                    continue;
                }

                if (explode)
                {
                    var fire = Alight[tree.Pos];
                    fire.BlowAt = fire.Grow + 3f;
                }

                return $"Lit {tree.Name} at {tree.Pos.x}, {tree.Pos.z}, {Math.Sqrt(tree.Away):0} blocks away{(explode ? "; it will explode" : "")}.";
            }

            return explode ? "No pine or fir of 20 m or more within 40 blocks." : "No tree of 15 m or more within 40 blocks.";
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

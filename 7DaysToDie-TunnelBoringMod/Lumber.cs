using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The lumberjack drones' shared side (slice 6 of Documentation/FleetRefactor.md): the base crate they unload into, the trees already claimed, the chainsaw they cut with, and the yield of a
    /// cut by the game's own harvest rules. <see cref="LumberJob"/> is the flight and the work loop of one drone.
    /// </summary>
    internal static class Lumber
    {
        public const string Saw = "meleeToolAxeT3Chainsaw";
        public const string SawSound = "chainsaw_fire_start";   // a looped sound (start, loop, end): whoever plays it must stop it

        /// <summary>A saw's fuel the drone will not start a tree on: below this it goes to the base to refuel (the biggest pines take about 35 swings).</summary>
        public const int Reserve = 45;

        /// <summary>Metres a drone flies above the highest top on its way (trees counted to the top of their model).</summary>
        public static float Clearance = 12f;

        /// <summary>The panel's radius (metres round the player) and drone count for a job; saved with the global settings.</summary>
        /// <summary>How each drone's last lumber job ended (drone id to text and the time), for the panel. A new job on the drone clears its line.</summary>
        public static readonly Dictionary<int, KeyValuePair<string, float>> Ended = new Dictionary<int, KeyValuePair<string, float>>();

        public static int Radius = 100;
        public static int Drones = 2;

        /// <summary>The nearest storage crate within 8 m of the player becomes the base (the panel's way: a laptop is open, so nothing is aimed at).</summary>
        public static string SetBaseNear(EntityPlayer who)
        {
            if (who == null)
            {
                return "No player.";
            }

            if (Tbm.Joined)
            {
                return WorksiteNet.Send(WorksiteNet.Op.SetBase);
            }

            var world = GameManager.Instance.World;
            var at = new Vector3i(Mathf.FloorToInt(who.position.x), Mathf.FloorToInt(who.position.y), Mathf.FloorToInt(who.position.z));
            var best = Vector3i.zero;
            var bestD = float.MaxValue;
            for (var x = -8; x <= 8; x++)
            {
                for (var y = -4; y <= 6; y++)
                {
                    for (var z = -8; z <= 8; z++)
                    {
                        var p = new Vector3i(at.x + x, at.y + y, at.z + z);
                        var d = x * x + y * y + z * z;
                        if (d < bestD && d <= 64 && Tender.StorageAt(world, p) != null)
                        {
                            bestD = d;
                            best = p;
                        }
                    }
                }
            }

            if (bestD == float.MaxValue)
            {
                return "No storage crate within 8 m. Stand next to the one the drones should unload into.";
            }

            return SetBaseAt(best);
        }

        /// <summary>This storage block becomes the base.</summary>
        internal static string SetBaseAt(Vector3i at)
        {
            if (Tender.StorageAt(GameManager.Instance.World, at) == null)
            {
                return "That block (" + at + ") is not a storage crate.";
            }

            baseCrate = at;
            hasBase = true;
            SaveBase();
            return "Base crate set at " + at + ".";
        }

        /// <summary>The summed zombie activity (heat) over the chunks the director tracks, for the log (0 when it tracks none or the game's heat meter is off).</summary>
        public static string HeatState()
        {
            return "heat meter " + GameStats.GetBool(EnumGameStats.ZombieHordeMeter) + ", spawn enemies " + GameStats.GetBool(EnumGameStats.IsSpawnEnemies) + ", blood moon " + (GameManager.Instance.World.aiDirector != null && GameManager.Instance.World.aiDirector.BloodMoonComponent.BloodMoonActive) + ", sensitivity " + AIDirector.HeatMapSensitivityModifier;
        }

        public static float HeatNow()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var comp = world != null && world.aiDirector != null ? world.aiDirector.chunkEventComponent : null;
            if (comp == null)
            {
                return 0f;
            }

            var sum = 0f;
            foreach (var kv in comp.activeChunks)
            {
                sum += kv.Value.ActivityLevel;
            }

            return sum;
        }

        /// <summary>What tools and repair kits the base crate holds, for the panel.</summary>
        public static string BaseTools()
        {
            var storage = hasBase ? CrateSet.At(GameManager.Instance.World, baseCrate) : null;
            if (storage == null)
            {
                return "";
            }

            int axes = 0, saws = 0, shovels = 0, augers = 0, kits = 0;
            foreach (var g in storage.Grids)
            {
                for (var i = 0; i < g.Length; i++)
                {
                    var c = DroneTools.ClassOf(g[i]);
                    axes += c == ToolClass.Axe ? 1 : 0;
                    saws += c == ToolClass.Chainsaw ? 1 : 0;
                    shovels += c == ToolClass.Shovel ? 1 : 0;
                    augers += c == ToolClass.Auger ? 1 : 0;
                }

                kits += DroneTools.Count(g, ItemClass.GetItem(DroneTools.Kit));
            }

            return axes + " axes, " + saws + " chainsaws, " + shovels + " shovels, " + augers + " augers, " + kits + " repair kits";
        }

        /// <summary>How many of an item the base crate holds (0 with no base).</summary>
        public static int InBase(string item)
        {
            var storage = hasBase ? CrateSet.At(GameManager.Instance.World, baseCrate) : null;
            if (storage == null)
            {
                return 0;
            }

            var n = 0;
            foreach (var g in storage.Grids)
            {
                for (var i = 0; i < g.Length; i++)
                {
                    if (!g[i].IsEmpty() && g[i].itemValue.ItemClass != null && g[i].itemValue.ItemClass.GetItemName() == item)
                    {
                        n += g[i].count;
                    }
                }
            }

            return n;
        }

        /// <summary>A test aid: the drone counts as full at this much wood (0: when its storage has no room).</summary>
        public static int CarryLimit;

        private static Vector3i baseCrate;
        private static bool hasBase;
        private static readonly HashSet<Vector3i> claimed = new HashSet<Vector3i>();

        public static bool HasBase { get { return hasBase; } }
        public static Vector3i BaseCrate { get { return baseCrate; } }

        /// <summary>Where a drone hovers to unload: just over the crate.</summary>
        public static Vector3 BasePoint { get { return new Vector3(baseCrate.x + 0.5f, baseCrate.y + 1.6f, baseCrate.z + 0.5f); } }

        private static string BasePath()
        {
            return System.IO.Path.Combine(Tbm.SaveDir, "TunnelBoringMod.lumberbase.txt");
        }

        private static void SaveBase()
        {
            try
            {
                System.IO.File.WriteAllText(BasePath(), baseCrate.x + "|" + baseCrate.y + "|" + baseCrate.z);
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Lumber base file: " + ex.Message);
            }
        }

        /// <summary>A save's world has loaded: the base crate the drones work from is the one that was set before (kept in the save folder), if any.</summary>
        internal static void LoadBase()
        {
            hasBase = false;
            try
            {
                var path = BasePath();
                if (!System.IO.File.Exists(path))
                {
                    return;
                }

                var p = System.IO.File.ReadAllText(path).Trim().Split('|');
                int x, y, z;
                if (p.Length == 3 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out z))
                {
                    baseCrate = new Vector3i(x, y, z);
                    hasBase = true;
                    Tbm.Log.Out($"Lumber base crate restored at {baseCrate}");
                }
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Lumber base file: " + ex.Message);
            }
        }

        /// <summary>The world is closing: the base crate belongs to that save, not the next one.</summary>
        internal static void ForgetBase()
        {
            hasBase = false;
        }

        /// <summary>The base crate is the storage the player is aiming at (kept in the save folder, so it is still the base after a reload).</summary>
        public static string SetBase(EntityPlayerLocal who)
        {
            if (who == null || !who.HitInfo.bHitValid)
            {
                return "Aim at the storage crate first (within reach).";
            }

            var pos = who.HitInfo.hit.blockPos;
            if (Tbm.Joined)
            {
                return WorksiteNet.Send(WorksiteNet.Op.SetBase, pos.x.ToString(), pos.y.ToString(), pos.z.ToString());
            }

            if (Tender.StorageAt(GameManager.Instance.World, pos) == null)
            {
                return "That block (" + pos + ") is not a storage crate.";
            }

            baseCrate = pos;
            hasBase = true;
            SaveBase();
            return null;
        }

        /// <summary>A test aid: sets a wood storage crate on the ground 3 m ahead of the player and makes it the base.</summary>
        public static string PlaceBase(EntityPlayerLocal who)
        {
            var world = GameManager.Instance.World;
            var f = who.transform.forward;
            f.y = 0f;
            var at = who.position + f.normalized * 3f;
            var bp = new Vector3i(Mathf.FloorToInt(at.x), 0, Mathf.FloorToInt(at.z));
            for (var y = Mathf.FloorToInt(world.GetHeightAt(at.x, at.z)) + 6; y > 0; y--)
            {
                if (world.GetBlock(bp.x, y, bp.z).isTerrain)
                {
                    bp.y = y + 1;
                    break;
                }
            }

            world.SetBlockRPC(bp, Block.GetBlockValue("cntWoodWritableCrate"));
            baseCrate = bp;
            hasBase = true;
            SaveBase();
            return "Placed a crate at " + bp + " and made it the base.";
        }

        /// <summary>Whether an item is a chainsaw (the game tags them so).</summary>
        public static bool IsSaw(ItemStack s)
        {
            return s != null && !s.IsEmpty() && s.itemValue.ItemClass != null && s.itemValue.ItemClass.ItemTags.Test_AnySet(FastTags<TagGroup.Global>.Parse("chainsaw"));
        }

        /// <summary>Takes up to n of an item out of a storage grid; returns how many it took.</summary>
        public static int TakeFrom(ItemStackGrid grid, ItemValue item, int n)
        {
            var took = 0;
            for (var i = 0; i < grid.Length && took < n; i++)
            {
                var s = grid[i];
                if (s == null || s.IsEmpty() || s.itemValue.type != item.type || grid.IsSlotLocked(i))
                {
                    continue;
                }

                var t = Mathf.Min(s.count, n - took);
                s.count -= t;
                took += t;
                if (s.count <= 0)
                {
                    s.Clear();
                }
            }

            return took;
        }

        /// <summary>A test aid: a chainsaw of this quality into the storage of each free drone, holding this much fuel.</summary>
        public static string Arm(EntityPlayerLocal who, int quality, int fuel)
        {
            var n = 0;
            foreach (var d in SurveySwarm.FreeDrones(who))
            {
                var iv = ItemClass.GetItem(Saw);
                iv.Quality = (ushort)quality;
                iv.Meta = fuel;
                d.bag.AddItem(new ItemStack(iv, 1));
                n++;
            }

            return n + " drones armed with a Q" + quality + " chainsaw holding " + fuel + " fuel.";
        }

        /// <summary>
        /// A test aid: tools or repair kits into the free drones' storage or the base crate. what: axe (the iron fireaxe), steelaxe, saw (the chainsaw) or kit; quality for a tool (0: the item's own).
        /// </summary>
        public static string Give(EntityPlayerLocal who, string what, int n, int quality, bool toCrate)
        {
            var name = what == "axe" ? "meleeToolAxeT1IronFireaxe" : what == "steelaxe" ? "meleeToolAxeT2SteelAxe" : what == "saw" ? Saw : what == "auger" ? "meleeToolPickT3Auger" : what == "shovel" ? "meleeToolShovelT1IronShovel" : what == "steelshovel" ? "meleeToolShovelT2SteelShovel" : what == "kit" ? DroneTools.Kit : what == "mix" ? "resourceConcreteMix" : null;
            if (name == null)
            {
                return "What? axe, steelaxe, saw, shovel, steelshovel, auger, kit or mix.";
            }

            if (toCrate)
            {
                var storage = hasBase ? Tender.StorageAt(GameManager.Instance.World, baseCrate) : null;
                if (storage == null)
                {
                    return "No base crate.";
                }

                var iv = ItemClass.GetItem(name);
                if (quality > 0 && (what != "kit" && what != "mix"))
                {
                    iv.Quality = (ushort)quality;
                }

                if (what == "saw" || what == "auger")
                {
                    iv.Meta = 0;
                }

                var ok = true;
                for (var i = 0; i < ((what == "kit" || what == "mix") ? 1 : n); i++)
                {
                    ok &= Tender.Put(storage.ItemGrid, new ItemStack(iv.Clone(), (what == "kit" || what == "mix") ? n : 1));
                }

                storage.Parent.SetModified();
                storage.Parent.NotifyListeners();
                return (ok ? "Put " : "Put what fitted of ") + n + " " + what + " in the base crate.";
            }

            var given = 0;
            foreach (var d in SurveySwarm.FreeDrones(who))
            {
                var iv = ItemClass.GetItem(name);
                if (quality > 0 && (what != "kit" && what != "mix"))
                {
                    iv.Quality = (ushort)quality;
                }

                d.bag.AddItem(new ItemStack(iv, (what == "kit" || what == "mix") ? n : 1));
                given++;
            }

            return "Gave " + ((what == "kit" || what == "mix") ? n + " " : "1 ") + what + " to each of " + given + " free drones.";
        }

        /// <summary>A test aid: sets the life left (a fraction, 0 to 1) of every tool in the free drones' storage, to try the repair.</summary>
        public static string Wear(EntityPlayerLocal who, float left)
        {
            var n = 0;
            foreach (var d in SurveySwarm.FreeDrones(who))
            {
                var g = d.bag.ItemGrid;
                if (left < 0f)
                {
                    Lumber.TakeFrom(g, ItemClass.GetItem(DroneTools.Kit), 1000); // wear -1: takes the repair kits away
                    continue;
                }

                for (var i = 0; i < g.Length; i++)
                {
                    if (DroneTools.ClassOf(g[i]) != ToolClass.None)
                    {
                        g[i].itemValue.UseTimes = g[i].itemValue.MaxUseTimes * (1f - Mathf.Clamp01(left));
                        d.bag.SetSlot(i, g[i]);
                        n++;
                    }
                }
            }

            return left < 0f ? "Repair kits taken from the free drones." : n + " tools set to " + Mathf.RoundToInt(left * 100f) + "% life left.";
        }

        /// <summary>A test aid: each of the player's drones with its tier and what it holds.</summary>
        public static string Tiers(EntityPlayerLocal who)
        {
            var s = "";
            foreach (var f in Fleet.List(who))
            {
                var d = f.Entity as EntityDrone;
                if (d == null)
                {
                    continue;
                }

                s += "Drone " + d.entityId + ": tier " + DroneTools.Tier(d) + (Fleet.JobOf(d.entityId) != null ? " (busy)" : "") + ", holds";
                var g = d.bag.ItemGrid;
                var any = false;
                for (var i = 0; i < g.Length; i++)
                {
                    if (DroneTools.ClassOf(g[i]) != ToolClass.None)
                    {
                        s += " " + g[i].itemValue.ItemClass.GetItemName() + " Q" + g[i].itemValue.Quality + " " + Mathf.RoundToInt(g[i].itemValue.PercentUsesLeft * 100f) + "%" + (DroneTools.Allowed(d, g[i]) ? "" : " (too high a tier)") + ";";
                        any = true;
                    }
                }

                s += (any ? "" : " no tool") + ", " + DroneTools.Count(g, ItemClass.GetItem(DroneTools.Kit)) + " repair kits\n";
            }

            return s.Length == 0 ? "No drone of yours is loaded." : s.TrimEnd('\n');
        }

        /// <summary>A test aid: gas cans into the base crate.</summary>
        public static string PutGas(int n)
        {
            var storage = hasBase ? Tender.StorageAt(GameManager.Instance.World, baseCrate) : null;
            if (storage == null)
            {
                return "No base crate.";
            }

            Tender.Put(storage.ItemGrid, new ItemStack(ItemClass.GetItem("ammoGasCan"), n));
            storage.Parent.SetModified();
            storage.Parent.NotifyListeners();
            return "Put " + n + " gas cans in the base crate.";
        }

        public static bool Claim(Vector3i tree)
        {
            return claimed.Add(tree);
        }

        internal static bool IsClaimed(Vector3i tree)
        {
            return claimed.Contains(tree);
        }

        public static void Release(Vector3i tree)
        {
            claimed.Remove(tree);
        }

        public static string Start(EntityPlayer who, float radius, int most)
        {
            if (who == null)
            {
                return "No player.";
            }

            if (Tbm.Joined)
            {
                return WorksiteNet.Send(WorksiteNet.Op.LumberStart, WorksiteNet.F(radius), most.ToString());
            }

            var free = SurveySwarm.FreeDrones(who);
            if (free.Count == 0)
            {
                return "No drone of yours is free.";
            }

            free.Sort((a, b) => (a.position - who.position).sqrMagnitude.CompareTo((b.position - who.position).sqrMagnitude));
            var n = Mathf.Min(most <= 0 ? 1 : most, free.Count);
            var started = 0;
            var last = "";
            for (var i = 0; i < n; i++)
            {
                var why = Fleet.Assign(new LumberJob(who, free[i], who.position, radius));
                if (why != null)
                {
                    last = why;
                }
                else
                {
                    started++;
                }
            }

            return started == 0 ? last : null;
        }

        /// <summary>The standing, unfelled tree in this column (the position of its parent block), or false. A tree already falling is not one to cut; <paramref name="minHits"/> is the least hit points it may have (the plain search skips saplings, <see cref="SaplingHits"/>; a marked obstruction is cleared however small).</summary>
        internal static bool TreeAt(World world, int x, int z, int minHits, out Vector3i pos)
        {
            pos = Vector3i.zero;
            var h = world.GetHeightAt(x, z);
            for (var y = (int)h - 2; y <= (int)h + 3; y++)
            {
                var bv = world.GetBlock(x, y, z);
                if (bv.isair || !(bv.Block is BlockModelTree) || bv.Block.MaxDamage < minHits || bv.damage >= bv.Block.MaxDamage)
                {
                    continue;
                }

                pos = bv.ischild ? new Vector3i(x + bv.parentx, y + bv.parenty, z + bv.parentz) : new Vector3i(x, y, z);
                return true;
            }

            return false;
        }

        /// <summary>
        /// The trees of one job area, found by a sweep spread over many frames and shared by every drone working that area (each drone used to scan the whole circle itself, every second: 8 drones over a
        /// 1000 m area took the frame rate to about 3). The sweep restarts every <see cref="Resweep"/> seconds, which also picks up chunks that have loaded since; a felled tree is dropped when a drone finds it gone.
        /// </summary>
        private sealed class TreeIndex
        {
            public Vector3 Centre;
            public float Radius;
            public List<Vector3i> Trees = new List<Vector3i>();
            public HashSet<Vector3i> Seen = new HashSet<Vector3i>();
            public List<Vector3i> Building = new List<Vector3i>();
            public int Row, Col;          // the sweep's cursor, in chunks
            public int Rows, Cols, X0, Z0;
            public float NextSweep, LastUsed, SweepStart, SweptAt;
            public int Loaded;
            public bool Sweeping;
            public int Frame = -1;
        }

        /// <summary>The hit points of a one-metre planted sapling: the plain search takes anything tougher, so the small trees (300) are cut too.</summary>
        private const int SaplingHits = 10;

        private const float Resweep = 20f;
        private const double SweepMs = 3.0;   // the most one frame spends on sweeping
        private static readonly List<TreeIndex> indexes = new List<TreeIndex>();

        private static TreeIndex IndexFor(Vector3 centre, float radius)
        {
            var now = Time.time;
            indexes.RemoveAll(i => now - i.LastUsed > 60f);
            foreach (var i in indexes)
            {
                if ((i.Centre - centre).sqrMagnitude < 1f && Mathf.Abs(i.Radius - radius) < 0.5f)
                {
                    i.LastUsed = now;
                    return i;
                }
            }

            var added = new TreeIndex { Centre = centre, Radius = radius, LastUsed = now, NextSweep = 0f };
            indexes.Add(added);
            return added;
        }

        /// <summary>Carries on the sweeps under way, every frame: driven only by a drone looking for a tree, a wide sweep took minutes while the drones were busy cutting.</summary>
        internal static void Tick()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            foreach (var ix in indexes)
            {
                if (ix.Sweeping)
                {
                    Sweep(world, ix);
                }
            }
        }

        /// <summary>Spends a few milliseconds of this frame on the sweep of the area (once a frame however many drones ask).</summary>
        private static void Sweep(World world, TreeIndex ix)
        {
            if (ix.Frame == Time.frameCount)
            {
                return;
            }

            ix.Frame = Time.frameCount;
            if (!ix.Sweeping)
            {
                if (Time.time < ix.NextSweep)
                {
                    return;
                }

                ix.Sweeping = true;
                ix.X0 = Mathf.FloorToInt((ix.Centre.x - ix.Radius) / 16f);
                ix.Z0 = Mathf.FloorToInt((ix.Centre.z - ix.Radius) / 16f);
                ix.Cols = Mathf.FloorToInt((ix.Centre.x + ix.Radius) / 16f) - ix.X0 + 1;
                ix.Rows = Mathf.FloorToInt((ix.Centre.z + ix.Radius) / 16f) - ix.Z0 + 1;
                ix.Row = 0;
                ix.Col = 0;
                ix.Building = new List<Vector3i>();
                ix.Seen.Clear();
                ix.Loaded = 0;
                ix.SweepStart = Time.time;
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var r2 = ix.Radius * ix.Radius;
            while (ix.Row < ix.Rows)
            {
                var cx = (ix.X0 + ix.Col) * 16;
                var cz = (ix.Z0 + ix.Row) * 16;
                ix.Col++;
                if (ix.Col >= ix.Cols)
                {
                    ix.Col = 0;
                    ix.Row++;
                }

                // the chunk's nearest point to the centre is outside the circle: nothing in it counts
                var nx = Mathf.Clamp(ix.Centre.x, cx, cx + 15) - ix.Centre.x;
                var nz = Mathf.Clamp(ix.Centre.z, cz, cz + 15) - ix.Centre.z;
                if (nx * nx + nz * nz <= r2 && world.GetChunkFromWorldPos(new Vector3i(cx, 64, cz)) != null)
                {
                    ix.Loaded++;
                    for (var x = cx; x < cx + 16; x++)
                    {
                        for (var z = cz; z < cz + 16; z++)
                        {
                            var dx = x - ix.Centre.x;
                            var dz = z - ix.Centre.z;
                            Vector3i pos;
                            if (dx * dx + dz * dz <= r2 && TreeAt(world, x, z, SaplingHits + 1, out pos) && ix.Seen.Add(pos))
                            {
                                ix.Building.Add(pos);
                            }
                        }
                    }
                }

                if (clock.Elapsed.TotalMilliseconds > SweepMs)
                {
                    return;
                }
            }

            ix.Trees = ix.Building;
            Tbm.Log.Out($"Lumber: swept {ix.Radius:0} m round {ix.Centre}: {ix.Trees.Count} trees in {ix.Loaded} loaded chunks, {Time.time - ix.SweepStart:0.0} s");
            ix.Sweeping = false;
            ix.SweptAt = Time.time;
            ix.NextSweep = Time.time + Mathf.Max(Resweep, (Time.time - ix.SweepStart) * 3f);   // a long sweep is not started again at once: at most a quarter of the time is spent sweeping
        }

        /// <summary>
        /// The nearest standing tree (to <paramref name="from"/>) within the radius of the centre that nobody has claimed: the trees marked as obstructions (the runway and site markers) first, whatever
        /// their distance from the drone, the rest only when none of those is left. Returns the position of its parent block, or zero. Zero is also returned while the first sweep of the area is still under way
        /// (<paramref name="sweeping"/>), and while the area is read again after the list runs out, so the caller waits instead of calling the area clear.
        /// </summary>
        public static Vector3i FindTree(World world, Vector3 centre, float radius, Vector3 from, out bool sweeping)
        {
            var marked = FindMarked(world, centre, radius, from);
            sweeping = false;
            if (marked != Vector3i.zero)
            {
                return marked;
            }

            var ix = IndexFor(centre, radius);
            Sweep(world, ix);
            sweeping = ix.Sweeping && ix.Trees.Count == 0 && ix.NextSweep == 0f;
            var best = Vector3i.zero;
            var bestD = float.MaxValue;
            var gone = 0;
            for (var i = ix.Trees.Count - 1; i >= 0; i--)
            {
                var pos = ix.Trees[i];
                var bv = world.GetBlock(pos);
                if (bv.isair || !(bv.Block is BlockModelTree) || bv.damage >= bv.Block.MaxDamage)
                {
                    ix.Trees[i] = ix.Trees[ix.Trees.Count - 1 - gone];   // felled: dropped from the list (swap with the live end)
                    gone++;
                    continue;
                }

                if (claimed.Contains(pos))
                {
                    continue;
                }

                var d = new Vector2(pos.x + 0.5f - from.x, pos.z + 0.5f - from.z).sqrMagnitude;
                if (d < bestD)
                {
                    bestD = d;
                    best = pos;
                }
            }

            if (gone > 0)
            {
                ix.Trees.RemoveRange(ix.Trees.Count - gone, gone);
            }

            // nothing left on the list, which may be old (chunks load as the drones move): read the area again before calling it clear
            if (best == Vector3i.zero && (ix.Sweeping || Time.time - ix.SweptAt > Resweep))
            {
                if (!ix.Sweeping)
                {
                    ix.NextSweep = Time.time;
                }

                sweeping = true;
            }

            return best;
        }

        /// <summary>The nearest unclaimed standing tree at (within 2 blocks of) a spot marked as an obstruction, inside the radius of the centre; zero when there is none.</summary>
        private static Vector3i FindMarked(World world, Vector3 centre, float radius, Vector3 from)
        {
            var best = Vector3i.zero;
            var bestD = float.MaxValue;
            var spots = SharedNet.MarkedColumns();
            foreach (var m in spots)
            {
                if ((m.x - centre.x) * (m.x - centre.x) + (m.y - centre.z) * (m.y - centre.z) > radius * radius)
                {
                    continue;
                }

                for (var dx = -2; dx <= 2; dx++)
                {
                    for (var dz = -2; dz <= 2; dz++)
                    {
                        Vector3i pos;
                        if (world.GetChunkFromWorldPos(new Vector3i(m.x + dx, 64, m.y + dz)) == null || !TreeAt(world, m.x + dx, m.y + dz, 1, out pos) || claimed.Contains(pos))
                        {
                            continue;
                        }

                        var d = new Vector2(pos.x + 0.5f - from.x, pos.z + 0.5f - from.z).sqrMagnitude;
                        if (d < bestD)
                        {
                            bestD = d;
                            best = pos;
                        }
                    }
                }
            }

            return best;
        }

        /// <summary>The "Replant" switch on the Lumberjack tab: a sapling goes back where a tree was felled (never for worksite clearing).</summary>
        public static bool Replant;

        /// <summary>The sapling a tree gives when it is destroyed (the game's Destroy drop), or false when it gives none (dead trees, burnt maples).</summary>
        public static bool SeedOf(Block block, out Block.SItemDropProb seed)
        {
            seed = default(Block.SItemDropProb);
            List<Block.SItemDropProb> drops;
            if (!block.itemsToDrop.TryGetValue(EnumDropEvent.Destroy, out drops))
            {
                return false;
            }

            foreach (var d in drops)
            {
                if (d.name != null && d.name.StartsWith("treePlanted") && d.name.EndsWith("1m"))
                {
                    seed = d;
                    return true;
                }
            }

            return false;
        }

        /// <summary>How many saplings felling this tree gives, rolled as the game rolls a Destroy drop.</summary>
        public static int SeedCount(EntityPlayer owner, ItemValue tool, Block.SItemDropProb seed)
        {
            if (seed.prob <= 0.999f && Random.value > seed.prob)
            {
                return 0;
            }

            var mult = EffectManager.GetValue(PassiveEffects.HarvestCount, tool, 1f, owner, null, FastTags<TagGroup.Global>.Parse(seed.tag ?? ""));
            var n = (int)(Random.Range(seed.minCount, seed.maxCount + 1) * mult);
            return n > 0 ? Mathf.Max(1, (int)(n * XUiM_Recipes.HarvestingOutputModifier)) : 0;
        }

        /// <summary>Whether a spot is by one marked as an obstruction (a runway or site): nothing is planted there.</summary>
        public static bool IsMarked(Vector3i pos)
        {
            var spots = SharedNet.MarkedColumns();
            foreach (var m in spots)
            {
                if (Mathf.Abs(m.x - pos.x) <= 2 && Mathf.Abs(m.y - pos.z) <= 2)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// What cutting this tree gives and how long it takes, by the game's rules for the saw and its owner: the block's Harvest drops, the saw's tool bonuses, the HarvestCount passive effect with the
        /// owner's perks, the harvest output modifier; the time is the tree's hit points over the saw's damage per swing and its swings a second. (The game's own hand-out writes to the local player's
        /// inventory, so a drone works the numbers itself.)
        /// </summary>
        public static Dictionary<string, int> Yield(EntityPlayer owner, ItemValue iv, BlockValue tree, out float seconds, out int swings, int droneTier = 1)
        {
            seconds = 3f;
            swings = 0;
            var result = new Dictionary<string, int>();
            if (iv == null || iv.type == 0 || iv.ItemClass == null)
            {
                return result;
            }

            var block = tree.Block;
            var attack = iv.ItemClass.Actions[0] as ItemActionAttack;   // a chainsaw
            var melee = iv.ItemClass.Actions[0] as ItemActionDynamic;   // an axe
            if (attack == null && melee == null)
            {
                return result;
            }

            float dmg, rpm;
            System.Collections.Generic.Dictionary<string, ItemActionAttack.Bonuses> bonuses;
            if (attack != null)
            {
                dmg = attack.GetDamageBlock(iv, tree, owner, 0);
                rpm = EffectManager.GetValue(PassiveEffects.RoundsPerMinute, iv, 0f, owner);
                bonuses = attack.ToolBonuses;
            }
            else
            {
                dmg = melee.GetDamageBlock(iv, tree, owner, 0);
                rpm = EffectManager.GetValue(PassiveEffects.AttacksPerMinute, iv, 0f, owner, null, iv.ItemClass.ItemTags);
                if (rpm <= 0f)
                {
                    rpm = 60f;
                }

                bonuses = melee.ToolBonuses;
            }

            swings = Mathf.Max(1, Mathf.CeilToInt(block.MaxDamage / Mathf.Max(1f, dmg)));
            seconds = Mathf.Max(1f, swings / Mathf.Max(0.1f, rpm / 60f) / DroneTools.SpeedFactor(droneTier)); // a higher tier drone works faster
            List<Block.SItemDropProb> drops;
            if (!block.itemsToDrop.TryGetValue(EnumDropEvent.Harvest, out drops))
            {
                return result;
            }

            foreach (var d in drops)
            {
                var tool = 1f;
                if (d.toolCategory != null)
                {
                    tool = bonuses != null && bonuses.ContainsKey(d.toolCategory) ? bonuses[d.toolCategory].Tool : 0f;
                }

                var mult = EffectManager.GetValue(PassiveEffects.HarvestCount, iv, tool, owner, null, FastTags<TagGroup.Global>.Parse(d.tag));
                var expected = (d.minCount + d.maxCount) / 2f * mult * XUiM_Recipes.HarvestingOutputModifier * d.prob * DroneTools.YieldFactor(droneTier);
                var count = Mathf.FloorToInt(expected);
                if (Random.value < expected - count)
                {
                    count++; // the fraction is a chance of one more
                }

                if (count > 0)
                {
                    int have;
                    result.TryGetValue(d.name, out have);
                    result[d.name] = have + count;
                }
            }

            return result;
        }
    }
}

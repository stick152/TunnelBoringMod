using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A lumberjack drone (slice 6a of Documentation/FleetRefactor.md): finds the nearest unclaimed tree round a centre, flies to it, hovers beside it with its chainsaw sounding, fells it, takes the wood the
    /// game's rules give for that saw and that owner into its own storage, and when the storage is full flies to the base crate, unloads and goes back to the work. Not yet: fuel and wear of the saw (6b).
    /// </summary>
    public sealed class LumberJob : DroneJob
    {
        private enum Phase { Seek, ToTree, Cut, ToBase, Unload }

        private const float Lead = 14f;      // the drone is steered at the point this far ahead
        private const float Reach = 3.5f;    // the sentry point is never more than this from the drone (see LaneJob)
        private const float Speed = 10f;
        private const int ViewDim = 3;       // chunks kept loaded round the drone
        private const float Stand = 3f;      // metres from the trunk the drone hovers

        private readonly Vector3 centre;
        private readonly float radius;
        private WorksiteSection section;   // when set, the job clears this worksite section (and, when auto, goes on to the next one that needs it)
        private readonly bool auto;
        private readonly HashSet<string> carried = new HashSet<string>();
        private Phase phase = Phase.Seek;
        private ChunkManager.ChunkObserver observer;
        private DroneAvoid avoid;
        private Cruise cruise;
        private Vector3 checkedFrom;
        private float boost, checkAt, nextSeek, cutEnd, startedAt, nextLog;
        private Vector3i tree;
        private bool hasTree, soundOn, finishing, refuelling;
        private Vector3 hover;
        private Dictionary<string, int> yield;
        private readonly HashSet<string> seeds = new HashSet<string>();                 // sapling items collected, unloaded at the base like the wood
        private readonly List<Replanting> pending = new List<Replanting>();            // felled spots waiting for a sapling
        private int planted;
        private int honey;           // jars taken from felled trees (the game's drop, only with the Wasteland Treasures honey book)
        private float plantAt;
        private int plantNext;       // where the next pass over the waiting spots carries on
        private const int PlantTries = 4;   // spots looked at in one pass: the game's spacing check reads some 600 blocks
        private int trees, wood, trips, swingsDone, gasTaken;
        private int cutSwings;
        private bool cutChain;           // this cut is by a chainsaw (a looping sound, heat when it starts) and not an axe (a swing and a hit sound a swing)
        private float nextSwing, swingGap, nextHeat;
        private int swingsHeard, heatSent, soundsPlayed;
        private string swingSound = "axe_fire_swinglight";

        private struct Replanting
        {
            public Vector3i Pos;
            public string Sapling;
        }

        public LumberJob(EntityPlayer who, EntityDrone drone, Vector3 centre, float radius)
        {
            Owner = who;
            Drone = drone;
            this.centre = centre;
            this.radius = radius;
        }

        /// <summary>A lumberjack that clears one worksite section (slice W2): every tree in the box, saplings too, then it is done.</summary>
        internal LumberJob(EntityPlayer who, EntityDrone drone, WorksiteSection section, bool auto = false) : this(who, drone, section.Centre, section.Length)
        {
            this.section = section;
            this.auto = auto;
        }

        internal WorksiteSection Section { get { return section; } }

        internal bool Auto { get { return auto; } }

        public override string Kind { get { return "lumber"; } }

        public override string Status
        {
            get
            {
                return "lumber, " + phase.ToString().ToLowerInvariant() + ", " + trees + " trees, " + wood + " wood, " + (honey > 0 ? honey + " honey, " : "") + (planted > 0 || pending.Count > 0 ? planted + " replanted, " : "") + trips + " trips, " + DroneTools.ToolText(Drone) + ", " + DroneTools.KitText(Drone);
            }
        }

        public override string Start()
        {
            Drone.SentryMode();
            Drone.SpeedFlying = Speed;
            observer = GameManager.Instance.AddChunkObserver(Drone.position, false, ViewDim, -1);
            avoid = new DroneAvoid();
            cruise = new Cruise();
            boost = 0f;
            checkedFrom = Drone.position;
            checkAt = Time.time + 1f;
            startedAt = Time.time;
            nextLog = Time.time + 5f;
            Link.Reset();
            Lumber.Ended.Remove(Drone.entityId);
            Tbm.Log.Out($"Lumber: drone {Drone.entityId} starts, trees within {radius:0} m of {centre}, base crate {(Lumber.HasBase ? Lumber.BaseCrate.ToString() : "not set")}");
            return null;
        }

        protected override void OnStop(string why)
        {
            StopSaw();
            if (observer != null)
            {
                GameManager.Instance.RemoveChunkObserver(observer);
                observer = null;
            }

            if (hasTree && phase != Phase.Seek)
            {
                Lumber.Release(tree);
            }

            if (Drone != null && !Drone.IsDead())
            {
                Drone.SentryPos = Drone.position;
                if (!why.StartsWith("stopped") && !why.StartsWith("the drone is gone")) // any end but a deliberate stop: hand the drone back to its owner, never leave it pinned in sentry
                {
                    DroneLane.Release(Drone);
                    Drone.FollowMode();
                }
            }

            if (Drone != null)
            {
                Lumber.Ended[Drone.entityId] = new KeyValuePair<string, float>(why + ": " + trees + " trees, " + wood + " wood, " + honey + " honey, " + planted + " replanted, " + trips + " trips, " + swingsDone + " swings", Time.time);
            }

            Tbm.Log.Out($"Lumber ended ({why}): drone {(Drone != null ? Drone.entityId : 0)}, {trees} trees, {wood} wood, {trips} trips to the base, {swingsDone} swings, {gasTaken} gas cans taken, {Time.time - startedAt:0} s");
        }

        private const float HeatEvery = 8f;   // seconds between the saw's heat while one cut goes on

        /// <summary>
        /// Tells the game's AI director about a sound the drone makes, the way the game does for a player's tool: the director looks the clip up in its noise table (sounds.xml) and, if
        /// the entry has a heat map strength, raises the chunk's activity (the zombie heat). No instigator is passed, so the owner's stealth noise is not touched. The vanilla table gives the
        /// chainsaw's start sound a heat of 1.0, and the axe's swing and hit sounds none, so an axe is silent to the heat map.
        /// </summary>
        private void MakeNoise(string clip)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || world.aiDirector == null || Drone == null)
            {
                return;
            }

            AIDirectorData.Noise noise;
            if (!AIDirectorData.FindNoise(clip, out noise) || noise.heatMapStrength <= 0f)
            {
                return;
            }

            var before = Lumber.HeatNow();
            world.aiDirector.NotifyNoise(null, Drone.position, clip, 1f);
            heatSent++;
            Tbm.Log.Out($"Lumber: drone {Drone.entityId} made noise '{clip}' (heat map strength {noise.heatMapStrength}): activity {before:0.00} -> {Lumber.HeatNow():0.00} ({Lumber.HeatState()})");
        }

        private void StopSaw()
        {
            if (soundOn && Drone != null)
            {
                SharedNet.Loop(Drone, Lumber.SawSound, false);   // a sequence sound: the game ends it with StopSequence, not Stop
            }

            soundOn = false;
        }

        /// <summary>The best tool in the drone's storage that it may use and that still has life in it (<see cref="DroneTools"/>: the game's own item, so its quality, mods, fuel and wear are what the cut uses).</summary>
        private ItemValue Saw(out int slot)
        {
            slot = DroneTools.Best(Drone.bag.ItemGrid, Drone);
            return slot >= 0 ? Drone.bag.ItemGrid[slot].itemValue : null;
        }

        private static bool IsChainsaw(ItemValue iv)
        {
            return iv != null && iv.ItemClass != null && iv.ItemClass.ItemTags.Test_AnySet(FastTags<TagGroup.Global>.Parse("chainsaw"));
        }

        /// <summary>Why the drone has no tool to work with, for the stop reason.</summary>
        private string NoTool()
        {
            var g = Drone.bag.ItemGrid;
            var tier = DroneTools.Tier(Drone);
            var any = false;
            var tooHigh = false;
            for (var i = 0; i < g.Length; i++)
            {
                var c = DroneTools.ClassOf(g[i]);
                if (c == ToolClass.None)
                {
                    continue;
                }

                if (DroneTools.Allowed(Drone, g[i]))
                {
                    any = true;
                }
                else
                {
                    tooHigh = true;
                }
            }

            if (any)
            {
                return "every tool the drone may use is worn out and there is no repair kit";
            }

            return tooHigh ? "the drone (tier " + tier + ") may not use the tool it holds (a chainsaw needs tier 3)" : "no axe or chainsaw in the drone's storage: put one in it or in the base crate";
        }

        /// <summary>Gas cans from the drone's storage and then the base crate into the saw's magazine, as the game's reload does (one can a round).</summary>
        private void Refuel(TEFeatureStorage storage)
        {
            int slot;
            var saw = Saw(out slot);
            var ranged = saw != null ? saw.ItemClass.Actions[0] as ItemActionRanged : null;
            if (ranged == null)
            {
                return;
            }

            var mag = (int)EffectManager.GetValue(PassiveEffects.MagazineSize, saw, ranged.BulletsPerMagazine, Owner);
            var need = mag - saw.Meta;
            if (need <= 0)
            {
                return;
            }

            var gas = ItemClass.GetItem("ammoGasCan");
            var took = Lumber.TakeFrom(Drone.bag.ItemGrid, gas, need);
            if (took < need && storage != null)
            {
                took += Lumber.TakeFrom(storage.ItemGrid, gas, need - took);
                storage.Parent.SetModified();
                storage.Parent.NotifyListeners();
            }

            if (took > 0)
            {
                saw.Meta += took;
                gasTaken += took;
                Drone.bag.SetSlot(slot, Drone.bag.ItemGrid[slot]);
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} refuelled the saw with {took} gas cans, fuel {saw.Meta} of {mag}");
            }
        }

        private int Carrying()
        {
            var n = 0;
            foreach (var name in carried)
            {
                var iv = ItemClass.GetItem(name);
                if (iv != null && iv.type != 0)
                {
                    n += Drone.bag.GetItemCount(iv);
                }
            }

            return n;
        }

        private bool HasSeeds()
        {
            foreach (var name in seeds)
            {
                if (Drone.bag.GetItemCount(ItemClass.GetItem(name)) > 0)
                {
                    return true;
                }
            }

            return false;
        }

        private bool Full()
        {
            if (Lumber.CarryLimit > 0)
            {
                return Carrying() >= Lumber.CarryLimit;
            }

            var wood = ItemClass.GetItem("resourceWood");
            return !Drone.bag.CanTakeItem(new ItemStack(wood, 1));
        }

        public override void Tick()
        {
            var world = GameManager.Instance.World;
            if (world == null || Drone == null || Drone.IsDead() || Drone.GetState() == EntityDrone.State.Shutdown)
            {
                Stop("the drone is gone or shut down");
                return;
            }

            if (Owner is EntityPlayerLocal && TbmKey.BackspacePressed())
            {
                Stop("stopped");
                return;
            }

            var pos = Drone.position;
            observer.SetPosition(pos);
            if (Owner is EntityPlayerLocal && Link.Lost(pos))
            {
                Drone.SentryPos = pos;
                checkedFrom = pos;
                checkAt = Time.time + 1f;
                return;
            }

            if (pending.Count > 0 && Time.time >= plantAt)
            {
                plantAt = Time.time + 2f;
                PlantPending(world);
            }

            switch (phase)
            {
                case Phase.Seek:
                    Seek(world, pos);
                    break;
                case Phase.ToTree:
                    ToTree(world, pos);
                    break;
                case Phase.Cut:
                    Cut(world);
                    break;
                case Phase.ToBase:
                    ToBase(world, pos);
                    break;
                case Phase.Unload:
                    Unload(world);
                    break;
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 5f;
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} frame {Time.frameCount} {Status}, carrying {Carrying()}, height {pos.y:0} (ground {world.GetHeightAt(pos.x, pos.z):0}), state {Drone.GetState()}, sentry point {Drone.SentryPos} ({(Drone.SentryPos - pos).magnitude:0.0} m away), speed {Drone.motion.magnitude:0.0}, avoid '{avoid.Mode}' stuck {avoid.StuckFor:0}");
            }
        }

        /// <summary>Nothing left to cut. A drone clearing a whole worksite goes on to build it, when there is building to do; otherwise the job ends.</summary>
        private void Done()
        {
            if (section != null && auto && Worksites.HandOver(this))
            {
                return;
            }

            Stop("done");
        }

        /// <summary>
        /// Puts a sapling, taken from the drone's storage, on each waiting spot where the game would let the player plant it. A spot stays waiting while the felled tree is still there, its chunk is not
        /// loaded, or a neighbouring tree is within the game's spacing rule (it may be cut later in the job).
        /// </summary>
        private void PlantPending(World world, int most = PlantTries)
        {
            for (var tries = Mathf.Min(most, pending.Count); tries > 0 && pending.Count > 0; tries--)
            {
                plantNext = plantNext <= 0 || plantNext > pending.Count ? pending.Count - 1 : plantNext - 1;
                var i = plantNext;
                var p = pending[i];
                if (world.GetChunkFromWorldPos(p.Pos) == null || !world.GetBlock(p.Pos).isair || StillFalling(world, p.Pos))
                {
                    continue;
                }

                var item = ItemClass.GetItem(p.Sapling);
                var g = Drone.bag.ItemGrid;
                var slot = -1;
                for (var k = 0; k < g.Length; k++)
                {
                    if (g[k] != null && !g[k].IsEmpty() && g[k].itemValue.type == item.type && !g.IsSlotLocked(k))
                    {
                        slot = k;
                        break;
                    }
                }

                if (slot < 0)
                {
                    pending.RemoveAt(i); // no sapling of this kind (none dropped, or no room for it)
                    continue;
                }

                var bv = Block.GetBlockValue(p.Sapling);
                var plant = bv.Block as BlockPlant;
                if (plant != null && !plant.CanGrowOn(world, p.Pos - Vector3i.up, bv))
                {
                    pending.RemoveAt(i); // the ground will not take it, now or later
                    continue;
                }

                if (!bv.Block.CanPlaceBlockAt(world, p.Pos, bv))
                {
                    continue;
                }

                world.SetBlockRPC(p.Pos, bv.Block.OnBlockPlaced(world, p.Pos, bv, world.GetGameRandom()));
                var left = g[slot].Clone();
                left.count--;
                Drone.bag.SetSlot(slot, left.count > 0 ? left : ItemStack.Empty.Clone());
                pending.RemoveAt(i);
                planted++;
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} replanted {p.Sapling} at {p.Pos}");
            }
        }

        /// <summary>
        /// Whether the falling tree from this spot still exists. The block is air as soon as the fall begins, but the game sets it to air again when the falling tree is removed, which would wipe a sapling
        /// planted before then.
        /// </summary>
        private static bool StillFalling(World world, Vector3i pos)
        {
            foreach (var e in world.Entities.list)
            {
                var falling = e as EntityFallingTree;
                if (falling != null && falling.treeBlockPos == pos)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether a felled tree that wants a sapling is still on its way down.</summary>
        private bool WaitingForFall(World world)
        {
            foreach (var p in pending)
            {
                if (StillFalling(world, p.Pos))
                {
                    return true;
                }
            }

            return false;
        }

        private void Seek(World world, Vector3 pos)
        {
            Drone.SentryPos = pos;
            int slot;
            if (DroneTools.RepairWorn(Drone) > 0)
            {
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} repaired a worn tool");
            }

            var saw = Saw(out slot);
            if (saw == null)
            {
                if (Lumber.HasBase && !refuelling)
                {
                    refuelling = true;   // to the base to trade for a tool with life in it (the check after the unload stops it if there is none)
                    phase = Phase.ToBase;
                    Tbm.Log.Out($"Lumber: drone {Drone.entityId} has no usable tool: to the base");
                    return;
                }

                Stop(NoTool());
                return;
            }

            if (IsChainsaw(saw) && saw.Meta < Lumber.Reserve && !refuelling)
            {
                if (!Lumber.HasBase)
                {
                    Stop("the saw is out of fuel and no base crate is set (SET BASE in the Drones app)");
                    return;
                }

                refuelling = true;
                phase = Phase.ToBase;
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} goes to the base for fuel, saw fuel {saw.Meta}");
                return;
            }

            if (Full())
            {
                if (!Lumber.HasBase)
                {
                    Stop("the drone is full and no base crate is set (SET BASE in the Drones app)");
                    return;
                }

                phase = Phase.ToBase;
                return;
            }

            if (Time.time < nextSeek)
            {
                return;
            }

            bool sweeping = false;
            var found = section != null ? Worksites.NextTree(world, section, pos) : Lumber.FindTree(world, centre, radius, pos, out sweeping);
            if (found == Vector3i.zero)
            {
                if (sweeping)
                {
                    nextSeek = Time.time + 0.5f;
                    return; // the first sweep of the area is still under way: not the same as no trees
                }

                if (section != null && auto && section.ClearDone)
                {
                    var next = Worksites.NextSection(section);
                    if (next != null)
                    {
                        Tbm.Log.Out($"Lumber: drone {Drone.entityId} goes on to worksite section {next.Index + 1}");
                        section = next;
                        Worksites.Attach(next);
                        nextSeek = Time.time;
                        return;
                    }
                }

                if (section != null && !section.ClearDone)
                {
                    nextSeek = Time.time + 1f;
                    return; // the section's own read has not yet shown it clear: it is read again as soon as the list runs dry
                }

                if (pending.Count > 0)
                {
                    if (WaitingForFall(world) && Time.time < cutEnd + 30f)
                    {
                        nextSeek = Time.time + 1f;
                        return; // the last tree is not down yet
                    }

                    PlantPending(world, pending.Count);
                    if (pending.Count > 0)
                    {
                        Tbm.Log.Out($"Lumber: drone {Drone.entityId} leaves {pending.Count} felled spots unplanted (too close to another tree, ground not fertile, or not loaded)");
                        pending.Clear(); // the saplings held for them are unloaded now
                    }
                }

                if ((Carrying() > 0 || HasSeeds()) && Lumber.HasBase)
                {
                    finishing = true;
                    phase = Phase.ToBase;
                    return;
                }

                Tbm.Log.Out($"Lumber: drone {Drone.entityId} finds no tree to cut and nothing to carry");
                Done();
                return;
            }

            if (!Lumber.Claim(found))
            {
                nextSeek = Time.time + 0.5f;
                return;
            }

            tree = found;
            hasTree = true;
            var away = new Vector3(pos.x - (found.x + 0.5f), 0f, pos.z - (found.z + 0.5f));
            away = away.sqrMagnitude < 0.01f ? Vector3.forward : away.normalized;
            hover = new Vector3(found.x + 0.5f, found.y + 3f, found.z + 0.5f) + away * Stand;
            phase = Phase.ToTree;
            Tbm.Log.Out($"Lumber: drone {Drone.entityId} takes {world.GetBlock(found).Block.GetBlockName()} at {found}, {(pos - hover).magnitude:0} m away");
        }

        private void ToTree(World world, Vector3 pos)
        {
            var bv = world.GetBlock(tree);
            if (bv.isair || !(bv.Block is BlockModelTree) || bv.damage >= bv.Block.MaxDamage)
            {
                Lumber.Release(tree);
                hasTree = false;
                phase = Phase.Seek;
                return;
            }

            var hd = new Vector2(hover.x - pos.x, hover.z - pos.z).magnitude;
            if (hd > 2f)
            {
                Fly(world, hover);
            }
            else
            {
                // over the spot beside the trunk: straight down to the hover height
                var y = Mathf.Max(hover.y, pos.y - Reach);
                Drone.SentryPos = new Vector3(hover.x, y, hover.z);
                Drone.currentSpeedFlying = Speed;
                if (pos.y - hover.y < 1.5f)
                {
                    BeginCut(bv);
                }
            }
        }

        private void BeginCut(BlockValue bv)
        {
            float seconds;
            int slot;
            var saw = Saw(out slot);
            if (saw == null)
            {
                Lumber.Release(tree);
                hasTree = false;
                phase = Phase.Seek;
                return;
            }

            var chain = IsChainsaw(saw);
            yield = Lumber.Yield(Owner, saw, bv, out seconds, out cutSwings, DroneTools.Tier(Drone));
            if (chain && saw.Meta < cutSwings) // a tool short of life for the whole tree is used up on it (it then counts as worn out), not sent to the base in a loop
            {
                // not enough fuel (or saw) for this tree: back to the base for fuel; a saw with no life left in it is found out in Seek
                Lumber.Release(tree);
                hasTree = false;
                if (!Lumber.HasBase)
                {
                    Stop("the saw cannot finish this tree and no base crate is set");
                    return;
                }

                refuelling = true;
                phase = Phase.ToBase;
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} needs {cutSwings} swings for this tree, the saw has fuel {saw.Meta}: to the base");
                return;
            }

            cutEnd = Time.time + seconds;
            cutChain = chain;
            swingsHeard = 0;
            swingGap = seconds / Mathf.Max(1, cutSwings);
            nextSwing = Time.time;
            if (chain)
            {
                MakeNoise("chainsaw_fire_start");   // the game's noise table gives the saw's start sound its heat; the held saw makes it once as the trigger is pulled
                nextHeat = Time.time + HeatEvery;
            }
            else
            {
                var dyn = saw.ItemClass.Actions[0] as ItemActionDynamic;
                var snd = dyn != null ? dyn.GetSoundStart() : null;
                swingSound = string.IsNullOrEmpty(snd) ? "axe_fire_swinglight" : snd;
            }

            if (chain)
            {
                SharedNet.Loop(Drone, Lumber.SawSound, true);   // a sequence, as the game plays a held chainsaw: Play/Stop leave the sequence state stale
                soundOn = true;
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} saw sequence live: {Audio.Manager.sequenceOnEntity.TryGetValue(Drone.entityId, out var sq) && sq.ContainsKey(Lumber.SawSound)}");
            }

            phase = Phase.Cut;
            Tbm.Log.Out($"Lumber: drone {Drone.entityId} cuts {bv.Block.GetBlockName()} at {tree}: {seconds:0.0} s");
        }

        private void Cut(World world)
        {
            Drone.SentryPos = hover;
            if (!cutChain)
            {
                // an axe: the tool's own swing sound and the hit on the wood, a swing at a time over the length of the cut
                while (swingsHeard < cutSwings && Time.time >= nextSwing)
                {
                    WorksiteNet.Sound(Drone, swingSound);
                    Audio.Manager.BroadcastPlay(tree.ToVector3Center(), "metalhitwood");
                    soundsPlayed += 2;
                    MakeNoise(swingSound);
                    MakeNoise("metalhitwood");
                    swingsHeard++;
                    nextSwing += swingGap;
                }
            }
            else if (Time.time < cutEnd)
            {
                SharedNet.Loop(Drone, Lumber.SawSound, true);
            }

            if (cutChain && Time.time >= nextHeat && Time.time < cutEnd)
            {
                MakeNoise("chainsaw_fire_start");   // a long cut keeps the heat coming
                nextHeat = Time.time + HeatEvery;
            }

            if (Time.time < cutEnd)
            {
                return;
            }

            StopSaw();
            var bv = world.GetBlock(tree);
            if (!bv.isair && bv.Block is BlockModelTree && bv.damage < bv.Block.MaxDamage)
            {
                // the game's cost of the swings: one fuel a round, and the item's wear a use (DegradationPerUse)
                int slot;
                var saw = Saw(out slot);
                if (saw != null)
                {
                    var wear = EffectManager.GetValue(PassiveEffects.DegradationPerUse, saw, 1f, Owner, null, saw.ItemClass.ItemTags) * ItemAction.ItemDegradationModifier;
                    if (IsChainsaw(saw))
                    {
                        saw.Meta = Mathf.Max(0, saw.Meta - cutSwings);
                    }

                    saw.UseTimes += cutSwings * wear;
                    swingsDone += cutSwings;
                    Drone.bag.SetSlot(slot, Drone.bag.ItemGrid[slot]);
                }

                Block.SItemDropProb seed;
                if (Lumber.SeedOf(bv.Block, out seed))
                {
                    var n = Lumber.SeedCount(Owner, saw, seed);
                    var iv = ItemClass.GetItem(seed.name);
                    if (n > 0 && iv != null && iv.type != 0)
                    {
                        Drone.bag.AddItem(new ItemStack(iv, n));
                        seeds.Add(seed.name);
                    }

                    if (section == null && Lumber.Replant && !Lumber.IsMarked(tree))
                    {
                        pending.Add(new Replanting { Pos = tree, Sapling = seed.name });
                    }
                }

                // a tree that topples removes itself; one that does not (a planted sapling) is left to the caller, and would stand there for good
                if (bv.Block.OnBlockDestroyedBy(world, tree, bv, Drone.entityId, false) != Block.DestroyedResult.Keep) // the tree falls away from the drone
                {
                    world.SetBlockRPC(tree, BlockValue.Air);
                }
                var got = 0;
                var before = Carrying();
                var jar = ItemClass.GetItem("foodHoney");
                var jarsBefore = Drone.bag.GetItemCount(jar);
                foreach (var kv in yield)
                {
                    var iv = ItemClass.GetItem(kv.Key);
                    if (iv == null || iv.type == 0)
                    {
                        continue;
                    }

                    var stack = new ItemStack(iv, kv.Value);
                    Drone.bag.AddItem(stack);
                    carried.Add(kv.Key);
                }

                var wanted = 0;
                foreach (var kv in yield)
                {
                    wanted += kv.Value;
                }

                got = Carrying() - before; // what went in (the stack passed in is copied, so its count says nothing)
                if (got < wanted)
                {
                    Tbm.Log.Out($"Lumber: no room for {wanted - got} of the yield");
                }

                var jars = Drone.bag.GetItemCount(jar) - jarsBefore;
                honey += jars;
                if (jars > 0)
                {
                    Tbm.Log.Out($"Lumber: drone {Drone.entityId} found {jars} honey in the tree at {tree}");
                }

                trees++;
                wood += got - jars;
                if (section != null)
                {
                    section.Stale = true;
                }

                Tbm.Log.Out($"Lumber: drone {Drone.entityId} felled the tree at {tree} in {cutSwings} swings, took {got}, carrying {Carrying()}, saw fuel {(saw != null ? saw.Meta : 0)}, wear {(saw != null ? (int)saw.UseTimes : 0)} of {(saw != null ? saw.MaxUseTimes : 0)}, axe sounds played {soundsPlayed}, heat events sent so far {heatSent}, activity now {Lumber.HeatNow():0.0} ({Lumber.HeatState()})");
            }
            else
            {
                Tbm.Log.Out($"Lumber: the tree at {tree} was gone before the cut ended");
            }

            hasTree = false;
            phase = Phase.Seek;
            nextSeek = Time.time + 1f; // the fall is seen before the next tree is picked
        }

        private void ToBase(World world, Vector3 pos)
        {
            var target = Lumber.BasePoint;
            var hd = new Vector2(target.x - pos.x, target.z - pos.z).magnitude;
            if (hd > 2f)
            {
                Fly(world, target);
            }
            else
            {
                var y = Mathf.Max(target.y, pos.y - Reach);
                Drone.SentryPos = new Vector3(target.x, y, target.z);
                Drone.currentSpeedFlying = Speed;
                if (pos.y - target.y < 1.5f)
                {
                    phase = Phase.Unload;
                }
            }
        }

        private void Unload(World world)
        {
            Drone.SentryPos = Lumber.BasePoint;
            var storage = Tender.StorageAt(world, Lumber.BaseCrate);
            if (storage == null)
            {
                Stop("the base crate is gone");
                return;
            }

            if (storage.Parent.IsUserAccessing())
            {
                return; // open in someone's window: wait
            }

            var from = Drone.bag.ItemGrid;
            var left = 0;
            var put = 0;
            var kept = new Dictionary<string, int>();
            for (var i = 0; i < from.Length; i++)
            {
                var s = from[i];
                if (s == null || s.IsEmpty() || from.IsSlotLocked(i))
                {
                    continue;
                }

                var name = s.itemValue.ItemClass.GetItemName();
                if (!carried.Contains(name) && !seeds.Contains(name))
                {
                    continue;
                }

                var keep = 0; // saplings still wanted for felled spots stay in the drone
                if (seeds.Contains(name))
                {
                    int held;
                    kept.TryGetValue(name, out held);
                    keep = Mathf.Min(s.count, Mathf.Max(0, pending.FindAll(p => p.Sapling == name).Count - held));
                    kept[name] = held + keep;
                    if (keep == s.count)
                    {
                        continue;
                    }
                }

                var give = s.Clone();
                give.count -= keep;
                var label = give.count + " x " + name;
                var rest = s.Clone();
                rest.count = keep;
                if (Tender.Put(storage.ItemGrid, give))
                {
                    Drone.bag.SetSlot(i, keep > 0 ? rest : ItemStack.Empty.Clone());
                    put++;
                    Tbm.Log.Out("Lumber: put " + label + " in the base crate");
                }
                else
                {
                    left++;
                    Tbm.Log.Out("Lumber: the base crate has no room for " + label);
                }
            }

            storage.Parent.SetModified();
            storage.Parent.NotifyListeners();
            if (left > 0)
            {
                Stop("the base crate is full, " + left + " stacks still in the drone");
                return;
            }

            var traded = DroneTools.Restock(Drone, storage.ItemGrid);
            if (traded != null)
            {
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} at the base:{traded}");
                storage.Parent.SetModified();
                storage.Parent.NotifyListeners();
            }

            DroneTools.RepairWorn(Drone);
            Refuel(storage);
            refuelling = false;
            trips++;
            int sawSlot;
            var sawNow = Saw(out sawSlot);
            if (sawNow == null)
            {
                Stop(NoTool());
                return;
            }

            if (IsChainsaw(sawNow) && sawNow.Meta < Lumber.Reserve)
            {
                Stop("the saw is out of fuel and the base crate has no gas cans");
                return;
            }

            if (finishing)
            {
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} finds no tree to cut and nothing to carry");
                Done();
                return;
            }

            phase = Phase.Seek;
        }

        /// <summary>A cruise leg: at a steady height over everything between here and the target, steered round obstacles.</summary>
        private void Fly(World world, Vector3 target)
        {
            var pos = Drone.position;
            var to = new Vector3(target.x - pos.x, 0f, target.z - pos.z);
            var dist = to.magnitude;
            var dir = dist > 0.01f ? to / dist : Vector3.forward;
            var ahead = pos + dir * Mathf.Min(Lead, dist);
            var loaded = world.GetChunkFromWorldPos(new Vector3i((int)ahead.x, 64, (int)ahead.z)) != null;
            var y = pos.y;
            if (loaded)
            {
                var required = -1f;
                if (cruise.Due())
                {
                    var top = DroneAvoid.Top(world, pos.x, pos.z);
                    for (var k = Cruise.Step; k <= Mathf.Min(dist + 8f, Cruise.Ahead); k += Cruise.Step)
                    {
                        var at = pos + dir * k;
                        top = Mathf.Max(top, DroneAvoid.Top(world, at.x, at.z));
                    }

                    required = top;
                }

                y = cruise.Update(required, Lumber.Clearance) + boost;
            }

            if (Time.time >= checkAt)
            {
                var moved = (pos - checkedFrom).magnitude;
                boost = moved < Speed * 0.25f && loaded ? Mathf.Min(boost + 6f, 40f) : Mathf.Max(0f, boost - 2f);
                checkedFrom = pos;
                checkAt = Time.time + 1f;
            }

            var step = new Vector3(ahead.x, y, ahead.z) - pos;
            if (step.magnitude > Reach)
            {
                step = step.normalized * Reach;
            }

            // the avoidance holds a height it has found or lifted to; a sentry point further than 5 m from the drone is not flown to (the drone plans a path instead, and finds none), so it is kept within reach
            var want = avoid.Steer(Drone, Fleet.Apart(Drone, pos + step), loaded) - pos;
            Drone.SentryPos = pos + (want.magnitude > Reach ? want.normalized * Reach : want);
            Drone.currentSpeedFlying = Speed;
        }
    }
}

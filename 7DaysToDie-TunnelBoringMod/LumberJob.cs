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
        private readonly HashSet<string> carried = new HashSet<string>();
        private Phase phase = Phase.Seek;
        private ChunkManager.ChunkObserver observer;
        private DroneAvoid avoid;
        private Cruise cruise;
        private Vector3 checkedFrom;
        private float boost, checkAt, nextSeek, cutEnd, startedAt, nextLog;
        private Vector3i tree;
        private bool hasTree, soundOn, finishing;
        private Vector3 hover;
        private Dictionary<string, int> yield;
        private int trees, wood, trips;

        public LumberJob(EntityPlayerLocal who, EntityDrone drone, Vector3 centre, float radius)
        {
            Owner = who;
            Drone = drone;
            this.centre = centre;
            this.radius = radius;
        }

        public override string Kind { get { return "lumber"; } }

        public override string Status
        {
            get
            {
                return "lumber, " + phase.ToString().ToLowerInvariant() + ", " + trees + " trees, " + wood + " wood, " + trips + " trips";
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
                if (why == "done")
                {
                    DroneLane.Release(Drone);
                    Drone.FollowMode();
                }
            }

            Tbm.Log.Out($"Lumber ended ({why}): drone {(Drone != null ? Drone.entityId : 0)}, {trees} trees, {wood} wood, {trips} trips to the base, {Time.time - startedAt:0} s");
        }

        private void StopSaw()
        {
            if (soundOn && Drone != null)
            {
                Audio.Manager.BroadcastStop(Drone.entityId, Lumber.SawSound);
            }

            soundOn = false;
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

            if (TbmKey.BackspacePressed())
            {
                Stop("stopped");
                return;
            }

            var pos = Drone.position;
            observer.SetPosition(pos);
            if (Link.Lost(pos))
            {
                Drone.SentryPos = pos;
                checkedFrom = pos;
                checkAt = Time.time + 1f;
                return;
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
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} {Status}, carrying {Carrying()}, height {pos.y:0} (ground {world.GetHeightAt(pos.x, pos.z):0}), state {Drone.GetState()}, sentry point {Drone.SentryPos} ({(Drone.SentryPos - pos).magnitude:0.0} m away), speed {Drone.motion.magnitude:0.0}, avoid '{avoid.Mode}' stuck {avoid.StuckFor:0}");
            }
        }

        private void Seek(World world, Vector3 pos)
        {
            Drone.SentryPos = pos;
            if (Full())
            {
                if (!Lumber.HasBase)
                {
                    Stop("the drone is full and no base crate is set (tbm lumber base)");
                    return;
                }

                phase = Phase.ToBase;
                return;
            }

            if (Time.time < nextSeek)
            {
                return;
            }

            var found = Lumber.FindTree(world, centre, radius, pos);
            if (found == Vector3i.zero)
            {
                if (Carrying() > 0 && Lumber.HasBase)
                {
                    finishing = true;
                    phase = Phase.ToBase;
                    return;
                }

                Stop("done");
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
            yield = Lumber.Yield(Owner, bv, out seconds);
            cutEnd = Time.time + seconds;
            Audio.Manager.BroadcastPlay(Drone, Lumber.SawSound);
            soundOn = true;
            phase = Phase.Cut;
            Tbm.Log.Out($"Lumber: drone {Drone.entityId} cuts {bv.Block.GetBlockName()} at {tree}: {seconds:0.0} s");
        }

        private void Cut(World world)
        {
            Drone.SentryPos = hover;
            if (Time.time < cutEnd)
            {
                return;
            }

            StopSaw();
            var bv = world.GetBlock(tree);
            if (!bv.isair && bv.Block is BlockModelTree && bv.damage < bv.Block.MaxDamage)
            {
                bv.Block.OnBlockDestroyedBy(world, tree, bv, Drone.entityId, false); // the tree falls away from the drone
                var got = 0;
                var before = Carrying();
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

                trees++;
                wood += got;
                Tbm.Log.Out($"Lumber: drone {Drone.entityId} felled the tree at {tree}, took {got}, carrying {Carrying()}");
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
            for (var i = 0; i < from.Length; i++)
            {
                var s = from[i];
                if (s == null || s.IsEmpty() || from.IsSlotLocked(i) || !carried.Contains(s.itemValue.ItemClass.GetItemName()))
                {
                    continue;
                }

                var label = s.count + " x " + s.itemValue.ItemClass.GetItemName();
                if (Tender.Put(storage.ItemGrid, s.Clone()))
                {
                    Drone.bag.SetSlot(i, ItemStack.Empty.Clone());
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

            trips++;
            if (finishing)
            {
                Stop("done");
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

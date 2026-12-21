using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE (2026-12-15): a drone shuttles between a carrier digging underground and a storage crate outside, emptying what builds up. Vanilla drone pathing is a ground-walking
    /// route search and its steering drops any step that points at a wall, so in a bore it stalls; here we fly the route we already know instead. While a carrier digs
    /// (CarrierDrive), its position is recorded as breadcrumbs, which are the tunnel's centre line. The drone joins that line, follows it to the carrier, takes what the
    /// machine does not need out of the carrier's bag, flies the line back out to the crate (a TEFeatureStorage block the player aimed at) and puts it in, then goes back.
    /// It is moved by SetPosition in no-collision mode with the drone's own AI parked in State.NoClip (updateState does nothing there), a chunk observer travelling with it.
    /// Server only. Nothing is saved: crumbs and the crate exist only for this session.
    /// What it leaves in the carrier: wood, forged iron and steel, pipe, torches, ladders, hatches, springs and mechanical parts (frames, ladders, doors, torches), and a
    /// reserve of the lining stock (cobblestones, clay, small rocks, concrete mix; bundles counted) so the lining never runs short. Everything else goes.
    /// </summary>
    public static class Tender
    {
        public static bool Active { get; private set; }

        /// <summary>Units of each lining material (loose and bundled) left in the carrier.</summary>
        public static int Reserve = 1500;

        /// <summary>The drone only sets off for the carrier when its storage is at least this percent full (slots in use) and holds something it may take.</summary>
        public static int FullPercent = 50;

        private const float Spacing = 2.5f;     // metres between crumbs
        private const int MaxCrumbs = 6000;
        private const float Speed = 8f;         // metres a second along the route
        private const float Arrive = 0.6f;      // a waypoint counts as reached this close
        private const float Hand = 3f;          // the take happens this close to the carrier
        private const float Recheck = 20f;      // seconds between looks at the carrier's bag when there was nothing to take
        private const int ViewDim = 6;          // chunks kept loaded round the drone

        // kept in the carrier whatever the amount: the machine builds with these
        private static readonly string[] Held =
        {
            "resourceWood", "resourceForgedSteel", "resourceForgedIron", "resourceMetalPipe", "meleeToolTorch", "resourceSpring", "resourceMechanicalParts"
        };

        // the lining stock: taken only above Reserve
        private static readonly string[] ReserveItems = { "resourceCobblestones", "resourceClayLump", "resourceRockSmall", "resourceConcreteMix" };

        private enum Phase { ToCarrier, Waiting, ToCrate, Idle }

        private static readonly Dictionary<int, List<Vector3>> Crumbs = new Dictionary<int, List<Vector3>>();

        private static EntityDrone drone;
        private static EntityVehicle carrier;
        private static int chosenId;            // a vehicle the player picked (tbm drone tender vehicle); 0 = the carrier with the newest recorded route
        private static EntityPlayer owner;      // whose recipes decide which bundles the drone may pack
        private static ChunkManager.ChunkObserver observer;
        private static List<Vector3> route;
        private static int next;
        private static int crumbsUsed;
        private static Phase phase;
        private static Vector3i crate;
        private static bool hasCrate;
        private static float startedAt, nextLog, waitUntil, nextBusyLog;
        private static string askedFor;         // the shortage the drone has already said it cannot fill (said once, until it changes or is filled)
        private static int trips, stacks;

        /// <summary>Called every game tick: records where each driven carrier has been, and flies a tender.</summary>
        public static void Tick()
        {
            Record();
            Fly();
        }

        public static void Clear()
        {
            Stop("the world is closing");
            Crumbs.Clear();
            hasCrate = false;
        }

        private static void Record()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            foreach (var id in CarrierDrive.States.Keys)
            {
                var v = world.GetEntity(id) as EntityVehicle;
                if (v == null)
                {
                    continue;
                }

                List<Vector3> list;
                if (!Crumbs.TryGetValue(id, out list))
                {
                    list = new List<Vector3>();
                    Crumbs[id] = list;
                }

                if (list.Count == 0 || (list[list.Count - 1] - v.position).sqrMagnitude >= Spacing * Spacing)
                {
                    if (list.Count >= MaxCrumbs)
                    {
                        list.RemoveRange(0, MaxCrumbs / 4);
                    }

                    list.Add(v.position);
                }
            }
        }

        /// <summary>A vehicle with no recorded tunnel line (not a bore carrier): the drone flies straight to it and takes everything, and it keeps nothing back for a machine.</summary>
        private static bool Plain()
        {
            List<Vector3> list;
            return !Crumbs.TryGetValue(carrier.entityId, out list) || list.Count < 2;
        }

        /// <summary>The vehicle the player looks at (within 20 m, closest to the line of sight), else the nearest within 6 m, becomes the one the tender serves. Its storage then works like the carrier's.</summary>
        public static string SetVehicle(EntityPlayerLocal who)
        {
            if (who == null)
            {
                return "No player.";
            }

            var world = GameManager.Instance.World;
            var look = who.cameraTransform != null ? who.cameraTransform.forward : who.GetLookVector();
            EntityVehicle best = null;
            var bestDot = 0.97f;
            EntityVehicle near = null;
            foreach (var e in world.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v == null || v.IsDead() || v.bag == null)
                {
                    continue;
                }

                var d = v.position - who.position;
                if (d.magnitude <= 6f && (near == null || d.sqrMagnitude < (near.position - who.position).sqrMagnitude))
                {
                    near = v;
                }

                var to = (v.position + Vector3.up - who.getHeadPosition());
                if (to.magnitude <= 20f && Vector3.Dot(to.normalized, look.normalized) > bestDot)
                {
                    bestDot = Vector3.Dot(to.normalized, look.normalized);
                    best = v;
                }
            }

            var pick = best ?? near;
            if (pick == null)
            {
                return "No vehicle with storage in sight (look at it within 20 m, or stand within 6 m).";
            }

            chosenId = pick.entityId;
            return "Tender vehicle: " + pick.EntityName + " " + pick.entityId + " (" + pick.bag.ItemGrid.Length + " slots). Set the crate and start: tbm drone tender";
        }

        public static string ClearVehicle()
        {
            chosenId = 0;
            return "Tender vehicle cleared: the carrier with the newest recorded route is used.";
        }

        public static string Status()
        {
            var s = Active ? "A tender run is on (" + phase + ", waypoint " + next + " of " + (route != null ? route.Count : 0) + ", " + trips + " trips, " + stacks + " stacks moved). " : "No tender run. ";
            s += chosenId != 0 ? "Chosen vehicle " + chosenId + ". " : "";
            s += hasCrate ? "Crate at " + crate + ". " : "No crate set (aim at one, tbm drone tender crate). ";
            s += "Lining reserve " + Reserve + ", sets off at " + FullPercent + "% full" + (carrier != null && carrier.bag != null ? " (carrier now " + Percent() + "%)" : "") + ". ";
            foreach (var kv in Crumbs)
            {
                s += "Carrier " + kv.Key + ": " + kv.Value.Count + " crumbs. ";
            }

            return s;
        }

        /// <summary>The storage crate the player is aiming at becomes the drop-off.</summary>
        public static string SetCrate(EntityPlayerLocal who)
        {
            if (who == null || !who.HitInfo.bHitValid)
            {
                return "Aim at the storage crate first (within reach).";
            }

            var pos = who.HitInfo.hit.blockPos;
            if (StorageAt(GameManager.Instance.World, pos) == null)
            {
                return "That block (" + pos + ") is not a storage crate.";
            }

            crate = pos;
            hasCrate = true;
            return null;
        }

        internal static TEFeatureStorage StorageAt(World world, Vector3i pos)
        {
            var te = world.GetTileEntity(pos) as TileEntityComposite;
            return te != null ? te.GetFeature<TEFeatureStorage>() : null;
        }

        private static Vector3 CratePoint()
        {
            return new Vector3(crate.x + 0.5f, crate.y + 1.6f, crate.z + 0.5f);
        }

        public static string Start(EntityPlayerLocal who)
        {
            if (Active)
            {
                return "A tender run is already on (tbm drone tender stop).";
            }

            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "The tender spike runs on the server only.";
            }

            if (DroneLane.Active || SurveyFlight.Flying)
            {
                return "The drone is busy with a lane or a survey.";
            }

            var world = GameManager.Instance.World;
            if (!hasCrate || StorageAt(world, crate) == null)
            {
                return "Set the drop-off first: aim at a storage crate and run tbm drone tender crate.";
            }

            var d = Fleet.Drone(who);
            if (d == null)
            {
                return "No drone of yours in the loaded world.";
            }

            EntityVehicle best = null;
            if (chosenId != 0)
            {
                best = world.GetEntity(chosenId) as EntityVehicle;
                if (best == null || best.IsDead() || best.bag == null)
                {
                    return "The chosen vehicle is gone (tbm drone tender vehicle clear, or choose another).";
                }
            }

            foreach (var kv in Crumbs)
            {
                var v = world.GetEntity(kv.Key) as EntityVehicle;
                if (chosenId == 0 && v != null && kv.Value.Count >= 2 && (best == null || (v.position - who.position).sqrMagnitude < (best.position - who.position).sqrMagnitude))
                {
                    best = v;
                }
            }

            if (best == null)
            {
                return "No carrier route recorded yet. Crumbs are laid only while a carrier digs, in this session: start a bore first, or pick a vehicle (tbm drone tender vehicle).";
            }

            drone = d;
            carrier = best;
            owner = who;
            trips = stacks = 0;
            drone.SentryMode();            // order Stay: the game does not pull it back to its owner
            drone.SetState(EntityDrone.State.NoClip); // its own AI does nothing in this state
            drone.setNoClip(true);
            observer = GameManager.Instance.AddChunkObserver(drone.position, false, ViewDim, -1);
            startedAt = Time.time;
            nextLog = Time.time + 3f;
            Active = true;
            if (drone.bag != null && HoldsNonSupplies())
            {
                phase = Phase.ToCrate; // it still holds a load: put that in the crate first
                BuildRoute(false);
            }
            else
            {
                waitUntil = 0f;
                if ((drone.position - CratePoint()).magnitude > 6f)
                {
                    phase = Phase.ToCrate; // park at the crate first: that is where it waits and where it fetches from
                    route = new List<Vector3> { CratePoint() };
                    next = 0;
                }
                else
                {
                    phase = Phase.Idle; // goes when the carrier is full enough or short of something
                    route = new List<Vector3>();
                }
            }

            Tbm.Log.Out($"Tender: drone {drone.entityId} at {drone.position}, {(Plain() ? "plain vehicle" : "carrier")} {carrier.entityId} at {carrier.position}, crate {crate}, lining reserve {Reserve}, first leg {phase} with {route.Count} waypoints");
            return null;
        }

        public static void Stop(string why)
        {
            if (!Active)
            {
                return;
            }

            Active = false;
            if (observer != null)
            {
                GameManager.Instance.RemoveChunkObserver(observer);
                observer = null;
            }

            if (drone != null && !drone.IsDead())
            {
                drone.setNoClip(false);
                drone.SentryMode(); // stay where it is
            }

            Tbm.Log.Out($"Tender ended ({why}): {trips} trips, {stacks} stacks moved, {Time.time - startedAt:0} s, drone at {(drone != null ? drone.position : Vector3.zero)}");
        }

        private static int Nearest(List<Vector3> list, Vector3 to)
        {
            var at = 0;
            for (var i = 1; i < list.Count; i++)
            {
                if ((list[i] - to).sqrMagnitude < (list[at] - to).sqrMagnitude)
                {
                    at = i;
                }
            }

            return at;
        }

        /// <summary>The leg's waypoints: out joins the carrier's line at the crumb nearest the drone and follows it to the carrier; back follows it from the carrier's end to the crumb nearest the crate.</summary>
        private static void BuildRoute(bool toCarrier)
        {
            if (Plain())
            {
                // no tunnel line: straight there (the drone is in no-clip, so terrain does not stop it)
                route = new List<Vector3> { toCarrier ? carrier.position : CratePoint() };
                crumbsUsed = 0;
                next = 0;
                return;
            }

            var crumbs = Crumbs[carrier.entityId];
            if (toCarrier)
            {
                var at = Nearest(crumbs, drone.position);
                route = crumbs.GetRange(at, crumbs.Count - at);
                crumbsUsed = crumbs.Count;
                route.Add(carrier.position);
            }
            else
            {
                var point = CratePoint();
                var at = Nearest(crumbs, point);
                route = new List<Vector3>();
                for (var i = crumbs.Count - 1; i >= at; i--)
                {
                    route.Add(crumbs[i]);
                }

                route.Add(point);
            }

            next = 0;
        }

        private static void Fly()
        {
            if (!Active)
            {
                return;
            }

            var world = GameManager.Instance.World;
            if (world == null || drone == null || drone.IsDead())
            {
                Stop("the drone is gone");
                return;
            }

            if (carrier == null || carrier.IsDead() || world.GetEntity(carrier.entityId) == null)
            {
                Stop("the carrier is gone");
                return;
            }

            if (TbmKey.BackspacePressed())
            {
                Stop("stopped");
                return;
            }

            observer.SetPosition(drone.position);

            Vector3 target;
            if (phase == Phase.Idle)
            {
                // parked at the crate: the carrier's bag can be looked at from here, so there is no flight until it is worth one
                if (Time.time >= waitUntil)
                {
                    waitUntil = Time.time + 5f;
                    var supplies = HoldsSupplies();
                    var what = supplies ? null : CarrierWaitingFor();
                    if (what == null)
                    {
                        askedFor = null;
                    }
                    else if (FetchFromCrate(world, what))
                    {
                        supplies = true;
                    }
                    else if (askedFor != what)
                    {
                        askedFor = what;
                        Speak("The carrier is out of " + what + " and the crate has none. Put some in the crate or in the drone's storage.");
                    }

                    if (supplies || Ready())
                    {
                        phase = Phase.ToCarrier;
                        BuildRoute(true);
                        Tbm.Log.Out($"Tender: off to the carrier, {(supplies ? "it has supplies to deliver" : "it is " + Percent() + "% full")} ({route.Count} waypoints)");
                    }
                    else if (Time.time >= nextBusyLog)
                    {
                        nextBusyLog = Time.time + 15f;
                        Tbm.Log.Out($"Tender: waiting at the crate, the carrier is {Percent()}% full (needs {FullPercent}% and something to take)");
                    }
                }

                return;
            }

            if (phase == Phase.Waiting)
            {
                if (Time.time >= waitUntil)
                {
                    ArriveAtCarrier();
                    return;
                }

                target = carrier.position; // keep up with the machine while it digs on
                if ((target - drone.position).magnitude < Hand * 0.6f)
                {
                    return;
                }
            }
            else
            {
                if (phase == Phase.ToCarrier && Plain())
                {
                    route[route.Count - 1] = carrier.position; // a driven vehicle moves: aim at where it is now
                }
                else if (phase == Phase.ToCarrier)
                {
                    // the carrier digs on while the drone flies: follow the newer crumbs, and aim the last waypoint at the machine itself
                    var crumbs = Crumbs[carrier.entityId];
                    if (crumbsUsed > crumbs.Count)
                    {
                        crumbsUsed = crumbs.Count;
                    }

                    while (crumbsUsed < crumbs.Count)
                    {
                        route.Insert(route.Count - 1, crumbs[crumbsUsed++]);
                    }

                    route[route.Count - 1] = carrier.position;
                }

                if (next >= route.Count)
                {
                    if (phase == Phase.ToCarrier)
                    {
                        ArriveAtCarrier();
                    }
                    else
                    {
                        Deposit(world);
                    }

                    return;
                }

                target = route[next];
            }

            var to = target - drone.position;
            var step = Speed * Time.deltaTime;
            if (to.magnitude <= Mathf.Max(step, Arrive))
            {
                drone.motion = Vector3.zero;
                drone.SetPosition(target);
                if (phase != Phase.Waiting)
                {
                    next++;
                }
            }
            else
            {
                var dir = to.normalized;
                drone.RotateTo(new Vector3(dir.x, 0f, dir.z));
                drone.motion = Vector3.zero;
                drone.SetPosition(drone.position + dir * step);
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 3f;
                Tbm.Log.Out($"Tender: {phase}, waypoint {next} of {(route != null ? route.Count : 0)}, drone at {drone.position}, {(drone.position - carrier.position).magnitude:0} m from the carrier");
            }
        }

        // ---- at the carrier: take what the machine does not need ----

        private static void ArriveAtCarrier()
        {
            if ((drone.position - carrier.position).magnitude > Hand)
            {
                phase = Phase.ToCarrier; // the machine moved on while the drone flew: join the line again
                BuildRoute(true);
                return;
            }

            var gave = DeliverSupplies();
            if (!Active)
            {
                return;
            }

            if (gave == 0 && Ready() && TakeFromCarrier()) // what was just delivered is not taken back
            {
                phase = Phase.ToCrate;
                BuildRoute(false);
                Tbm.Log.Out($"Tender: loaded, flying to the crate ({route.Count} waypoints)");
            }
            else
            {
                // supplies only, or nothing worth taking yet: back to the crate to wait there
                phase = Phase.ToCrate;
                BuildRoute(false);
                Tbm.Log.Out(gave > 0 ? "Tender: supplies delivered, back to the crate" : "Tender: nothing to deliver or take, back to the crate");
            }
        }

        /// <summary>What the drone holds that the machine builds with (wood, torches, ladders, ...) goes into the carrier's bag. Returns the stacks moved; stops the run if the carrier has no room for them.</summary>
        private static int DeliverSupplies()
        {
            var grid = drone.bag.ItemGrid;
            var moved = 0;
            var left = 0;
            for (var i = 0; i < grid.Length; i++)
            {
                var s = grid[i];
                if (s == null || s.IsEmpty() || grid.IsSlotLocked(i) || !(IsSupply(s) || IsStock(s)))
                {
                    continue;
                }

                var label = s.count + " x " + s.itemValue.ItemClass.GetItemName();
                if (Put(carrier.bag.ItemGrid, s.Clone()))
                {
                    drone.bag.SetSlot(i, ItemStack.Empty.Clone());
                    moved++;
                    Tbm.Log.Out("Tender: delivered " + label + " to the carrier");
                }
                else
                {
                    left++;
                    Tbm.Log.Out("Tender: the carrier has no room for " + label);
                }
            }

            if (moved > 0)
            {
                carrier.SetBagModified();
            }

            if (left > 0)
            {
                Stop("the carrier's storage is full, " + left + " supply stacks still in the drone");
            }

            return moved;
        }

        private static bool IsSupply(ItemStack s)
        {
            var cls = s.itemValue.ItemClass;
            if (cls == null)
            {
                return false;
            }

            var name = cls.GetItemName();
            ItemValue raw;
            int units;
            if (BoringJobs.BundleInfo(s.itemValue, out raw, out units) && raw != null && raw.ItemClass != null)
            {
                return IsHeld(name) || IsHeld(raw.ItemClass.GetItemName());
            }

            return IsHeld(name);
        }

        /// <summary>Lining stock (cobblestones, clay, small rocks, concrete mix, or a bundle of them). The drone carries it out as a load, but what is in its bag when it sits idle at the crate was put there by the player, for the carrier.</summary>
        private static bool IsStock(ItemStack s)
        {
            if (Plain())
            {
                return false;
            }

            var cls = s.itemValue.ItemClass;
            if (cls == null)
            {
                return false;
            }

            var name = cls.GetItemName();
            ItemValue raw;
            int units;
            if (BoringJobs.BundleInfo(s.itemValue, out raw, out units) && raw != null && raw.ItemClass != null)
            {
                name = raw.ItemClass.GetItemName();
            }

            return Array.IndexOf(ReserveItems, name) >= 0;
        }

        private static bool HoldsNonSupplies()
        {
            var grid = drone.bag.ItemGrid;
            for (var i = 0; i < grid.Length; i++)
            {
                var s = grid[i];
                if (s != null && !s.IsEmpty() && !grid.IsSlotLocked(i) && !IsSupply(s) && !IsStock(s))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HoldsSupplies()
        {
            var grid = drone.bag.ItemGrid;
            for (var i = 0; i < grid.Length; i++)
            {
                var s = grid[i];
                if (s != null && !s.IsEmpty() && !grid.IsSlotLocked(i) && (IsSupply(s) || IsStock(s)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Moves the takeable stacks (see Takeable) from the carrier's bag to the drone's. Returns true if anything moved.</summary>
        private static bool TakeFromCarrier()
        {
            var grid = carrier.bag.ItemGrid;
            var any = false;
            for (var i = 0; i < grid.Length; i++)
            {
                var s = grid[i];
                if (s == null || s.IsEmpty() || grid.IsSlotLocked(i))
                {
                    continue; // a locked slot is the player's: left alone
                }

                var n = Takeable(s);
                if (n <= 0)
                {
                    continue;
                }

                var part = new ItemStack(s.itemValue.Clone(), n);
                var itemName = s.itemValue.ItemClass.GetItemName(); // before the slot is cleared: a cleared stack has no item class
                var label = n + " x " + itemName;
                var fitted = Put(drone.bag.ItemGrid, part);
                var added = fitted ? n : Mathf.Max(0, n - part.count);
                if (added > 0)
                {
                    s.count -= added;
                    carrier.bag.SetSlot(i, s.count <= 0 ? ItemStack.Empty.Clone() : s);
                    any = true;
                    Tbm.Log.Out("Tender: took " + added + " x " + itemName);
                }

                if (!fitted)
                {
                    Tbm.Log.Out("Tender: the drone's storage is full at " + label);
                    break;
                }
            }

            if (any)
            {
                carrier.SetBagModified();
                // the drone has few slots: pack loose stone and the like into bundles, if its owner has read the bundle recipes
                if (BoringJobs.BundleUp(drone.bag, owner))
                {
                    Tbm.Log.Out("Tender: packed the load into bundles");
                }
            }

            return any;
        }

        // ---- the carrier reports a shortage: fetch it from the crate ----

        /// <summary>What the carrier's job is waiting for (its own words, e.g. "torches (1)"), or null.</summary>
        private static string CarrierWaitingFor()
        {
            foreach (var j in BoringJobs.All)
            {
                if (j.CarrierId == carrier.entityId && !string.IsNullOrEmpty(j.WaitingFor))
                {
                    return j.WaitingFor;
                }
            }

            return null;
        }

        /// <summary>The ways to cover a shortage, as sets of items that go together (clay needs rock beside it), best first. Matched on the shortage text the machine reports.</summary>
        private static List<string[]> Alternatives(string what)
        {
            var w = what.ToLowerInvariant();
            var list = new List<string[]>();
            if (w.Contains("torch"))
            {
                list.Add(new[] { "meleeToolTorch" });
            }
            else if (w.Contains("pipe"))
            {
                list.Add(new[] { "resourceMetalPipe" });
            }
            else if (w.Contains("ladder") || w.Contains("hatch"))
            {
                if (w.Contains("ladder"))
                {
                    list.Add(new[] { "ladderWood" });
                    list.Add(new[] { "ladderMetal" });
                    list.Add(new[] { "ladderSteel" });
                }

                list.Add(new[] { "resourceWood" });
                list.Add(new[] { "resourceForgedIron" });
            }
            else if (w.Contains("concrete"))
            {
                list.Add(new[] { "resourceConcreteMix" });
            }
            else if (w.Contains("cobblestone"))
            {
                // "?" = a priority list, not a set: load cobblestones first, then clay, then small rocks, as far as the drone's storage goes
                list.Add(new[] { "?resourceCobblestones", "?resourceClayLump", "?resourceRockSmall" });
            }
            else if (w.Contains("steel"))
            {
                list.Add(new[] { "resourceForgedSteel" });
            }
            else if (w.Contains("wood"))
            {
                list.Add(new[] { "resourceWood" });
            }

            return list;
        }

        /// <summary>How much of a shortage one trip brings: all the crate has, as far as it fits in the drone's storage. A small batch ran out again before the drone was back.</summary>
        private static int Batch(string item)
        {
            return int.MaxValue / 2;
        }

        /// <summary>The raw item name of a stack: itself, or what a bundle packs. Units is how many raw items one of the stack's items stands for.</summary>
        private static string RawName(ItemStack s, out int units)
        {
            units = 1;
            var cls = s.itemValue.ItemClass;
            if (cls == null)
            {
                return null;
            }

            ItemValue raw;
            int per;
            if (BoringJobs.BundleInfo(s.itemValue, out raw, out per) && raw != null && raw.ItemClass != null && per > 0)
            {
                units = per;
                return raw.ItemClass.GetItemName();
            }

            return cls.GetItemName();
        }

        /// <summary>Takes a batch of what the carrier is short of out of the crate into the drone's bag (the first alternative the crate can cover completely). False if the crate has none, or is open.</summary>
        private static bool FetchFromCrate(World world, string what)
        {
            var storage = StorageAt(world, crate);
            if (storage == null || storage.Parent.IsUserAccessing())
            {
                return false;
            }

            var grid = storage.ItemGrid;
            foreach (var alt in Alternatives(what))
            {
                var ordered = alt[0].StartsWith("?");
                var covered = !ordered;
                for (var k = 0; k < alt.Length; k++)
                {
                    var item = alt[k].TrimStart('?');
                    var found = false;
                    for (var i = 0; i < grid.Length && !found; i++)
                    {
                        int u;
                        found = !grid[i].IsEmpty() && !grid.IsSlotLocked(i) && RawName(grid[i], out u) == item;
                    }

                    covered = ordered ? covered || found : covered && found;
                }

                if (!covered)
                {
                    continue;
                }

                var any = false;
                var full = false;
                foreach (var name in alt)
                {
                    var item = name.TrimStart('?');
                    if (full)
                    {
                        break; // the drone's storage is full: the lower priorities stay in the crate
                    }

                    var want = Batch(item);
                    if (Array.IndexOf(ReserveItems, item) >= 0)
                    {
                        // lining stone is only primed: top the carrier up to the reserve, no more (stone above the reserve is what the drone takes back out)
                        want = Reserve - BoringJobs.CountWithBundles(carrier.bag, ItemClass.GetItem(item));
                        if (want <= 0)
                        {
                            continue;
                        }
                    }

                    for (var i = 0; i < grid.Length && want > 0; i++)
                    {
                        var s = grid[i];
                        int u;
                        if (s.IsEmpty() || grid.IsSlotLocked(i) || RawName(s, out u) != item)
                        {
                            continue;
                        }

                        var n = Mathf.Min(s.count, Mathf.Max(1, want / u));
                        var part = new ItemStack(s.itemValue.Clone(), n);
                        if (!Put(drone.bag.ItemGrid, part))
                        {
                            Tbm.Log.Out("Tender: the drone's storage is full, took no more " + item);
                            full = true;
                            break;
                        }

                        s.count -= n;
                        if (s.count <= 0)
                        {
                            s.Clear();
                        }

                        want -= n * u;
                        any = true;
                        Tbm.Log.Out("Tender: took " + n + " x " + part.itemValue.ItemClass.GetItemName() + " from the crate for the carrier (" + what + ")");
                    }
                }

                if (any)
                {
                    storage.Parent.SetModified();
                    storage.Parent.NotifyListeners();
                    return true;
                }
            }

            return false;
        }

        /// <summary>The drone's own "can't do it" cue (a vanilla recording: the drone has no custom speech) and a message to its owner.</summary>
        private static void Speak(string text)
        {
            Tbm.Log.Out("Tender: " + text);
            try
            {
                drone.playVO("drone_takefail");
            }
            catch (Exception e)
            {
                Tbm.Log.Out("Tender: the drone's voice cue failed: " + e.Message);
            }

            if (owner != null)
            {
                BoringJobs.Notify(owner.entityId, text);
            }
        }

        private static int Percent()
        {
            var grid = carrier.bag.ItemGrid;
            if (grid.Length == 0)
            {
                return 0;
            }

            var used = 0;
            for (var i = 0; i < grid.Length; i++)
            {
                if (!grid[i].IsEmpty() || grid.IsSlotLocked(i))
                {
                    used++; // a locked empty slot cannot be filled, so it counts as taken
                }
            }

            return used * 100 / grid.Length;
        }

        /// <summary>Lining stone piling up: a bundled stack of stone takes one slot, so slots alone never show it. True when the stone above the reserve would fill at least FullPercent of the drone's storage (counted in stacks of the raw item) and is at least 1000.</summary>
        private static bool HasSurplus()
        {
            var slots = drone != null && drone.bag != null ? drone.bag.ItemGrid.Length : 0;
            var needSlots = Mathf.Max(1, Mathf.CeilToInt(slots * FullPercent / 100f));
            foreach (var name in ReserveItems)
            {
                var item = ItemClass.GetItem(name);
                var spare = BoringJobs.CountWithBundles(carrier.bag, item) - Reserve;
                if (spare < 1000)
                {
                    continue;
                }

                var stack = Mathf.Max(1, item.ItemClass.Stacknumber.Value);
                if (spare / stack >= needSlots)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The carrier's storage is full enough and holds something the drone may take.</summary>
        private static bool Ready()
        {
            if (Locked())
            {
                return false;
            }

            if (Percent() < FullPercent && !HasSurplus())
            {
                return false;
            }

            var grid = carrier.bag.ItemGrid;
            for (var i = 0; i < grid.Length; i++)
            {
                var s = grid[i];
                if (s != null && !s.IsEmpty() && !grid.IsSlotLocked(i) && Takeable(s) > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Like ItemStackGrid.AddItem (whole stack or nothing; merges into a stack with room, else the first empty slot), but never touches a slot the player has locked. True if it went in.</summary>
        internal static bool Put(ItemStackGrid grid, ItemStack add)
        {
            if (!add.CanMoveTo(grid.StackLocation))
            {
                return false;
            }

            for (var i = 0; i < grid.Length; i++)
            {
                if (!grid.IsSlotLocked(i) && grid[i].CanStackWith(add))
                {
                    grid[i].count += add.count;
                    add.count = 0;
                    return true;
                }
            }

            for (var i = 0; i < grid.Length; i++)
            {
                if (!grid.IsSlotLocked(i) && grid[i].IsEmpty())
                {
                    grid[i].Set(add.itemValue.Clone(), add.count);
                    return true;
                }
            }

            return false;
        }

        /// <summary>The vehicle's storage is open in a player's window (or the vehicle is being collected): leave it alone.</summary>
        private static bool Locked()
        {
            return LockManager.Instance != null && LockManager.Instance.IsLockedServer(carrier, 0);
        }

        private static bool IsHeld(string name)
        {
            if (Plain())
            {
                return false; // not a machine: nothing is kept back
            }

            return Array.IndexOf(Held, name) >= 0 || name.StartsWith("ladder") || name.StartsWith("tbm") || BoringJobs.IsHatchName(name);
        }

        /// <summary>How many items of this stack may leave the carrier: none of what the machine builds with, the lining stock above the reserve, everything else.</summary>
        private static int Takeable(ItemStack s)
        {
            var cls = s.itemValue.ItemClass;
            if (cls == null)
            {
                return 0;
            }

            var name = cls.GetItemName();
            var rawName = name;
            var per = 1;
            ItemValue raw;
            int units;
            if (BoringJobs.BundleInfo(s.itemValue, out raw, out units) && raw != null && raw.ItemClass != null && units > 0)
            {
                rawName = raw.ItemClass.GetItemName(); // a bundle counts as what it packs
                per = units;
            }

            if (IsHeld(name) || IsHeld(rawName))
            {
                return 0;
            }

            if (Plain() || Array.IndexOf(ReserveItems, rawName) < 0)
            {
                return s.count;
            }

            var total = BoringJobs.CountWithBundles(carrier.bag, ItemClass.GetItem(rawName));
            var spare = total - Reserve;
            return spare <= 0 ? 0 : Mathf.Min(s.count, spare / per);
        }

        // ---- at the crate ----

        private static void Deposit(World world)
        {
            var storage = StorageAt(world, crate);
            if (storage == null)
            {
                Stop("the crate is gone");
                return;
            }

            if (storage.Parent.IsUserAccessing())
            {
                if (Time.time >= nextBusyLog)
                {
                    nextBusyLog = Time.time + 5f;
                    Tbm.Log.Out("Tender: the crate is open, waiting for it to be closed");
                }

                return;
            }

            var from = drone.bag.ItemGrid;
            var left = 0;
            var put = 0;
            for (var i = 0; i < from.Length; i++)
            {
                var s = from[i];
                if (s == null || s.IsEmpty() || from.IsSlotLocked(i))
                {
                    continue;
                }

                if (IsSupply(s))
                {
                    continue; // supplies are the machine's, not the crate's
                }

                var label = s.count + " x " + s.itemValue.ItemClass.GetItemName();
                if (Put(storage.ItemGrid, s.Clone()))
                {
                    drone.bag.SetSlot(i, ItemStack.Empty.Clone());
                    stacks++;
                    put++;
                    Tbm.Log.Out("Tender: put " + label + " in the crate");
                }
                else
                {
                    left++;
                    Tbm.Log.Out("Tender: the crate has no room for " + label);
                }
            }

            storage.Parent.SetModified();
            storage.Parent.NotifyListeners();
            if (left > 0)
            {
                Stop("the crate is full, " + left + " stacks still in the drone");
                return;
            }

            if (put > 0)
            {
                trips++;
            }

            phase = Phase.Idle;
            waitUntil = 0f;
            Tbm.Log.Out($"Tender: at the crate (trips {trips}), waiting for work");
        }
    }
}

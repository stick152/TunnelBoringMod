using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Platform;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The camp keeps up with the work: it moves when the section being worked is far from it or another leg is staked, and it has on site the machines the stage of the work wants.
    /// Machines are only moved or taken away while they are parked where the camp left them, empty and with nobody in them. The trial machines are single player, so a dedicated server gets none.
    /// </summary>
    internal static partial class Camp
    {
        /// <summary>The mark on a camp machine's item: it is on loan, so it cannot be picked up.</summary>
        internal const string Loan = "tbmCamp";

        private const float Warning = 5f;         // from the warning to the move
        private const float ForceAfter = 10f;     // how long an open camp container holds the move before it is shut
        private const float ParkedWithin = 4f;    // a machine further than this from its space has been driven off

        private sealed class Parked
        {
            public string Class;
            public int Id;        // -1: it was destroyed or lost, and is not replaced until the camp moves
            public Vector3 At;
            public float Yaw;
            public bool Seated;    // set on the ground since it was last put somewhere (not saved: a load does it again)
        }

        private static readonly List<Parked> parked = new List<Parked>();
        private static int campQuarter, campSide = 1;
        private static float moveAt = -1f, heldSince = -1f;
        private static WorksiteSection moveFor;   // what the warning was given for: the move goes through even if the drones have gone on meanwhile
        private static bool moveNewLeg, moveOut;
        private static ChunkManager.ChunkObserver oldGround;
        private static WorksiteMath.Stage stage = WorksiteMath.Stage.Clear, nextStage = WorksiteMath.Stage.Clear;
        private static float stageSince;
        private static bool toldNoPark;

        private static string VehicleLine()
        {
            return parked.Count == 0 ? "" : " Machines: " + string.Join(", ", parked.Select(p => Label(p.Class) + (p.Id < 0 ? " (lost)" : "")).ToArray()) + ".";
        }

        private static string Label(string cls)
        {
            return Localization.Get(cls);
        }

        private static bool Earthworks(World world, int x, int z)
        {
            var ws = Worksites.Current;
            return ws != null && WorksiteBuild.Regrades(world, ws, x, z, MaxStep);
        }

        /// <summary>Whether the fill or cut beside the strip will reach the camp.</summary>
        private static bool InTheWay(World world)
        {
            return placed.Any(c => Loaded(world, c.x, c.z) && Earthworks(world, c.x, c.z));
        }

        private static void Follow(World world)
        {
            var ws = Worksites.Current;
            if (ws != null && siteKey.Length == 0 && Loaded(world, placed[0].x, placed[0].z))
            {
                // a camp put up before camps kept their worksite
                siteKey = ws.Key;
                campQuarter = world.GetBlock(placed[0]).rotation % 4;
                Save();
            }

            var sec = ws == null ? null : Worksites.Active();
            var newLeg = ws != null && siteKey.Length > 0 && ws.Key != siteKey;
            if (newLeg && sec == null && ws.Sections.Count > 0)
            {
                sec = ws.Sections[0];
            }

            var truck = placed[0];
            var warned = moveAt >= 0f && ws != null && ws.Sections.Contains(moveFor);
            var inTheWay = ws != null && InTheWay(world);
            if (inTheWay && sec == null && ws.Sections.Count > 0)
            {
                sec = ws.Sections[0];
            }

            if (warned)
            {
                sec = moveFor;
                newLeg = moveNewLeg;
                inTheWay = moveOut;
            }
            else if (sec == null || (!newLeg && !inTheWay && (Worksites.Clearing || !CampMath.Follows(sec.Stage) || sec.Index <= At(ws, truck) || !CampMath.TooFar(truck.x, truck.z, sec.Centre.x, sec.Centre.z))))
            {
                StopMoving();
                return;
            }

            // the old camp has to be loaded to carry its contents over
            if (oldGround == null && !placed.All(c => Loaded(world, c.x, c.z)))
            {
                oldGround = GameManager.Instance.AddChunkObserver(truck.ToVector3(), false, 3, -1);
            }

            if (!placed.All(c => Loaded(world, c.x, c.z) && (world.GetTileEntity(c) != null || !IsCampStore(world.GetBlock(c).Block.GetBlockName()))))
            {
                return;
            }

            var cells = new List<Vector3i>();
            int quarter, side;
            bool allLoaded;
            if (!Find(world, ws, sec, cells, out quarter, out side, out allLoaded)
                || (!newLeg && !inTheWay && CampMath.TooFar(cells[0].x, cells[0].z, sec.Centre.x, sec.Centre.z)))
            {
                if ((inTheWay || newLeg) && allLoaded && !toldNoRoom)
                {
                    toldNoRoom = true;
                    Say(inTheWay ? "The earthworks will bury the camp and there is no flat, clear spot outside them." : "The camp has no flat, clear spot by " + ws.Name + ". Clear one beside the start.");
                }

                if (warned)
                {
                    Tbm.Log.Out($"Camp: the move to section {sec.Index + 1} is off, no spot now (all loaded: {allLoaded})");
                }

                moveAt = -1f;
                return;
            }

            if (!warned)
            {
                moveAt = Time.time + Warning;
                moveFor = sec;
                moveNewLeg = newLeg;
                moveOut = inTheWay;
                Say((inTheWay ? "The camp moves out of the way of the earthworks in " : "The camp moves up to the work in ") + Warning.ToString("0") + " seconds.");
                return;
            }

            if (Time.time < moveAt)
            {
                return;
            }

            var open = placed.Select(c => Tender.StorageAt(world, c)).Where(s => s != null && Tender.InUse(s)).ToList();
            if (open.Count > 0)
            {
                if (heldSince < 0f)
                {
                    heldSince = Time.time;
                    Say("Close the camp's containers: the camp is waiting to move.");
                }
                else if (Time.time - heldSince > ForceAfter)
                {
                    foreach (var s in open)
                    {
                        LockManager.Instance.ForceUnlockLockTarget(s);
                    }
                }

                return;
            }

            Move(world, ws, quarter, side, cells);
            StopMoving();
        }

        /// <summary>Sets a machine upright with its wheels, as they sit under its weight, on the ground below them. False when the ground there is not ready.</summary>
        private static bool Seat(World world, EntityVehicle ev, Parked p)
        {
            var chunk = world.GetChunkFromWorldPos(World.worldToBlockPos(ev.position)) as Chunk;
            if (chunk == null || !chunk.IsCollisionMeshGenerated || !chunk.IsDisplayed || ev.wheels.Length == 0)
            {
                return false;
            }

            var body = ev.PhysicsTransform;
            var turn = Quaternion.Euler(0f, p.Yaw, 0f);
            var sum = 0f;
            foreach (var w in ev.wheels)
            {
                var c = w.wheelC;
                var scale = c.transform.lossyScale.y;
                var at = body.InverseTransformPoint(c.transform.TransformPoint(c.center));   // from the vehicle, whichever way up it is now
                var bottom = at.y - (c.radius + c.suspensionDistance * (1f - c.suspensionSpring.targetPosition)) * scale;
                var over = ev.position - Origin.position + turn * new Vector3(at.x, 0f, at.z);
                RaycastHit hit;
                if (!Physics.Raycast(over + Vector3.up * 4f, Vector3.down, out hit, 40f, 1073807360))   // the game's own ground mask
                {
                    return false;
                }

                sum += hit.point.y - bottom;
            }

            var to = new Vector3(ev.position.x, sum / ev.wheels.Length + Origin.position.y, ev.position.z);
            Tbm.Log.Out($"Camp: {p.Class} set on the ground at y {to.y:0.00} from {ev.position.y:0.00} (up {body.up.y:0.00})");
            ev.RBActive = false;
            ev.SetPosition(to);
            ev.SetRotation(new Vector3(0f, p.Yaw, 0f));
            ev.ModelTransform.rotation = turn;
            body.rotation = turn;
            ev.vehicleRB.rotation = turn;
            return true;
        }

        private const float OnSite = 40f;   // the flatbed's storage counts while it is no further than this from the base crate

        /// <summary>The camp's flatbed when it is on site with nobody in it: drones use its storage with the crates. Driven off, it takes its load with it.</summary>
        internal static EntityVehicle Truckbed(World world)
        {
            var p = Standing ? parked.Find(q => q.Class == CampMath.Flatbed && q.Id >= 0) : null;
            var ev = p == null ? null : Find(world, p);
            if (ev == null || ev.HasDriver || ev.bag?.ItemGrid == null)
            {
                return null;
            }

            float dx = ev.position.x - placed[0].x, dz = ev.position.z - placed[0].z;
            return dx * dx + dz * dz <= OnSite * OnSite ? ev : null;
        }

        /// <summary>The section of the leg the camp stands by. The camp only moves up from there: leaving a spot reopens its side slopes, and following the drones back to them would bring the camp back and forth for ever.</summary>
        private static int At(Worksite ws, Vector3i camp)
        {
            var at = ws.Sections.Where(s => !s.Outer).OrderBy(s => (s.Centre.x - camp.x) * (s.Centre.x - camp.x) + (s.Centre.z - camp.z) * (s.Centre.z - camp.z)).FirstOrDefault();
            return at == null ? -1 : at.Index;
        }

        private static void StopMoving()
        {
            moveAt = heldSince = -1f;
            if (oldGround != null && GameManager.Instance != null)
            {
                GameManager.Instance.RemoveChunkObserver(oldGround);
            }

            oldGround = null;
        }

        private static void Move(World world, Worksite ws, int quarter, int side, List<Vector3i> cells)
        {
            var old = new List<Vector3i>(placed);
            var based = Lumber.HasBase && old.Contains(Lumber.BaseCrate);
            if (!PutBlocks(world, quarter, cells))
            {
                return;
            }

            // a new leg starts over with what its first stage needs
            if (ws.Key != siteKey)
            {
                stage = nextStage = WorksiteMath.Stage.Clear;
                SendOff(world, CampMath.Wanted(stage));
            }

            // what is in the crates goes along, locked slots and all
            for (var i = 0; i < old.Count && i < cells.Count; i++)
            {
                var from = Tender.StorageAt(world, old[i]);
                var to = Tender.StorageAt(world, cells[i]);
                if (from == null)
                {
                    continue;
                }

                if (to == null)
                {
                    Tbm.Log.Warning($"Camp: no container at {cells[i]} to carry into, the one at {old[i]} is left standing");
                    old.RemoveAt(i);
                    cells.RemoveAt(i--);
                    continue;
                }

                to.ItemGrid.CopyFrom(from.ItemGrid, false);
                var g = from.ItemGrid;
                var left = false;
                for (var k = 0; k < g.Length; k++)
                {
                    // an old camp's truck holds more than a crate does
                    if (k >= to.ItemGrid.Length && !g[k].IsEmpty()
                        && !cells.Any(at => Tender.StorageAt(world, at) is TEFeatureStorage other && Tender.Put(other.ItemGrid, new ItemStack(g[k].itemValue.Clone(), g[k].count))))
                    {
                        left = true;
                        continue;
                    }

                    g[k].Set(ItemValue.None.Clone(), 0);
                }

                if (left)
                {
                    Tbm.Log.Warning($"Camp: not all of {old[i]} fits the new crates, it is left standing");
                    old.RemoveAt(i);
                    cells.RemoveAt(i--);
                }
            }

            ClearBlocks(world, old);
            Worksites.Reopen(old);
            siteKey = ws.Key;
            campQuarter = quarter;
            campSide = side;
            if (based)
            {
                Lumber.SetBaseAt(placed[0]);
            }

            MoveVehicles(world, ws);
            Save();
            Tbm.Log.Out($"Camp moved from {old[0]} to {placed[0]}");
            Say("The camp is at " + placed[0].x + ", " + placed[0].z + " now.");
        }

        private static void Vehicles(World world)
        {
            if (GameManager.IsDedicatedServer || moveAt >= 0f)
            {
                return;
            }

            var ws = Worksites.Current;
            if (ws == null || ws.Key != siteKey)
            {
                return;
            }

            var sec = Worksites.Active();
            var now = Worksites.Clearing ? WorksiteMath.Stage.Clear : sec != null ? sec.Stage : stage;
            if (now != nextStage)
            {
                nextStage = now;
                stageSince = Time.time;
            }
            else if (now != stage && Time.time - stageSince > 10f)
            {
                stage = now;
                toldNoPark = false;
                Save();
            }

            // the game leaves a vehicle nobody is in asleep where it was put, in the air too. It is not woken to fall (an excavator ended up standing on end):
            // it is set on the ground where it stands, upright, and one found tipped over is set up again
            foreach (var p in parked)
            {
                var ev = p.Id < 0 ? null : Find(world, p);
                if (ev != null && !ev.HasDriver && (!p.Seated || ev.PhysicsTransform.up.y < 0.8f))
                {
                    p.Seated = Seat(world, ev, p);
                }
            }

            foreach (var p in parked)
            {
                // a space the earthworks will reach is given up once the paving's height is known
                var ev = p.Id < 0 ? null : Find(world, p);
                Vector3 to;
                float turn;
                bool loaded;
                if (ev != null && !ev.HasDriver && AtItsSpace(ev.position, p) && Earthworks(world, Mathf.FloorToInt(p.At.x), Mathf.FloorToInt(p.At.z))
                    && FindPark(world, ws, out to, out turn, out loaded))
                {
                    ev.SetPosition(to);
                    ev.SetRotation(new Vector3(0f, turn, 0f));
                    p.At = to;
                    p.Yaw = turn;
                    p.Seated = false;
                    Save();
                }
            }

            // a finished leg keeps only the truck; until then a machine, once delivered, stays
            var wanted = CampMath.Wanted(ws.Registered ? WorksiteMath.Stage.Done : stage);
            if (ws.Registered)
            {
                SendOff(world, wanted);
            }

            foreach (var p in parked)
            {
                if (p.Id >= 0 && Find(world, p) == null && Unloaded(p) == null && Loaded(world, Mathf.FloorToInt(p.At.x), Mathf.FloorToInt(p.At.z)))
                {
                    p.Id = -1;
                    Tbm.Log.Out($"Camp: the {p.Class} is gone");
                    Save();
                }
            }

            foreach (var cls in wanted)
            {
                if (parked.Any(p => p.Class == cls))
                {
                    continue;
                }

                // a camp machine nobody has on record (left behind earlier) is taken back before another is delivered
                var loose = world.Entities.list.OfType<EntityVehicle>().FirstOrDefault(v => EntityClass.list[v.entityClass].entityClassName == cls
                    && v.GetVehicle().itemValue.HasMetadata(Loan) && !parked.Any(q => q.Id == v.entityId));
                Vector3 at;
                float yaw;
                bool allLoaded;
                if (FindPark(world, ws, out at, out yaw, out allLoaded))
                {
                    if (loose == null)
                    {
                        Deliver(world, cls, at, yaw);
                        continue;
                    }

                    if (!loose.HasDriver && Empty(loose))
                    {
                        loose.SetPosition(at);
                        loose.SetRotation(new Vector3(0f, yaw, 0f));
                    }
                    else
                    {
                        at = loose.position;
                    }

                    parked.Add(new Parked { Class = cls, Id = loose.entityId, At = at, Yaw = yaw });
                    Save();
                    Tbm.Log.Out($"Camp: {cls} taken back, at {at}");
                }
                else if (allLoaded && !toldNoPark)
                {
                    toldNoPark = true;
                    Say("No flat, clear space by the camp to park the " + Label(cls) + ".");
                }
            }
        }

        /// <summary>Takes away the parked, empty machines that are not in <paramref name="keep"/>.</summary>
        private static void SendOff(World world, string[] keep)
        {
            foreach (var p in parked.ToList())
            {
                if (!keep.Contains(p.Class) && (p.Id < 0 || TakeAway(world, p)))
                {
                    parked.Remove(p);
                    Save();
                }
            }
        }

        /// <summary>A level, clear space by the camp that no other camp machine has.</summary>
        private static bool FindPark(World world, Worksite ws, out Vector3 at, out float yaw, out bool allLoaded)
        {
            var truck = placed[0];
            var lines = Lines(ws);
            allLoaded = true;
            yaw = campQuarter * 90f;
            foreach (var (along, across) in CampMath.Parks())
            {
                int ox, oz;
                CampMath.Offset(campQuarter, campSide, along, across, out ox, out oz);
                int x = truck.x + ox, z = truck.z + oz;
                if (parked.Any(p => Mathf.Abs(p.At.x - x) < 6f && Mathf.Abs(p.At.z - z) < 6f))
                {
                    continue;
                }

                var ground = new Dictionary<long, int>();
                bool loaded;
                if (Clear(world, lines, campQuarter, campSide, x, z, -CampMath.ParkAlong, CampMath.ParkAlong, -CampMath.ParkAcross, CampMath.ParkAcross, ground, out loaded)
                    && !world.Entities.list.Any(e => (e is EntityVehicle || e is EntityPlayer) && Mathf.Abs(e.position.x - x) < 6f && Mathf.Abs(e.position.z - z) < 6f))
                {
                    at = new Vector3(x + 0.5f, ground.Values.Max() + 1.25f, z + 0.5f);
                    return true;
                }

                allLoaded &= loaded;
            }

            at = Vector3.zero;
            return false;
        }

        private static void Deliver(World world, string cls, Vector3 at, float yaw)
        {
            var item = ItemClass.GetItem(cls + "Placeable");
            if (item.IsEmpty() || !VehicleManager.CanAddMoreVehicles())
            {
                return;
            }

            var ev = EntityFactory.CreateEntity(EntityClass.FromString(cls), at, new Vector3(0f, yaw, 0f)) as EntityVehicle;
            if (ev == null)
            {
                Tbm.Log.Warning("Camp: no vehicle named " + cls);
                return;
            }

            var value = item.Clone();
            value.SetMetadata(Loan, 1);
            ev.SetSpawnerSource(EnumSpawnerSource.StaticSpawner);
            ev.GetVehicle().SetItemValue(value);
            ev.SetOwner(PlatformManager.InternalLocalUserIdentifier);
            world.SpawnEntityInWorld(ev);
            ev.AddMaxFuel();
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendPackage(NetPackageManager.GetPackage<NetPackageVehicleCount>().Setup());
            parked.Add(new Parked { Class = cls, Id = ev.entityId, At = at, Yaw = yaw });
            Save();
            Tbm.Log.Out($"Camp: {cls} delivered at {at.x:0}, {at.y:0}, {at.z:0}");
            Say("Delivered to the camp: " + Label(cls) + ".");
        }

        /// <summary>The machine, when it is in the world. An id can change over a reload, so the loan mark finds it again.</summary>
        private static EntityVehicle Find(World world, Parked p)
        {
            var ev = world.GetEntity(p.Id) as EntityVehicle;
            if (ev != null && EntityClass.list[ev.entityClass].entityClassName == p.Class)
            {
                return ev;
            }

            ev = world.Entities.list.OfType<EntityVehicle>().FirstOrDefault(v => EntityClass.list[v.entityClass].entityClassName == p.Class && v.GetVehicle().itemValue.HasMetadata(Loan));
            if (ev != null)
            {
                p.Id = ev.entityId;
            }

            return ev;
        }

        /// <summary>The machine's record while the game has it put away with its chunk.</summary>
        private static EntityCreationData Unloaded(Parked p)
        {
            return VehicleManager.Instance?.vehiclesUnloaded.Find(e => e.id == p.Id);
        }

        private static bool Empty(EntityVehicle ev)
        {
            var g = ev.bag?.ItemGrid;
            if (g == null)
            {
                return true;
            }

            for (var i = 0; i < g.Length; i++)
            {
                if (!g[i].IsEmpty())
                {
                    return false;
                }
            }

            return true;
        }

        private static bool AtItsSpace(Vector3 now, Parked p)
        {
            return Mathf.Abs(now.x - p.At.x) < ParkedWithin && Mathf.Abs(now.z - p.At.z) < ParkedWithin;
        }

        /// <summary>Takes a machine off site if it is parked, empty and nobody is in it.</summary>
        private static bool TakeAway(World world, Parked p)
        {
            var ev = Find(world, p);
            var why = ev == null ? "it is not loaded" : ev.HasDriver ? "someone is in it" : !AtItsSpace(ev.position, p) ? $"it is at {ev.position}, its space is {p.At}" : !Empty(ev) ? "it is carrying something" : null;
            if (why != null)
            {
                Tbm.Log.Out($"Camp: {p.Class} left: {why}");
                return false;
            }

            Tbm.Log.Out($"Camp: {p.Class} taken off site");
            world.RemoveEntity(ev.entityId, EnumRemoveEntityReason.Despawned);
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendPackage(NetPackageManager.GetPackage<NetPackageVehicleCount>().Setup());
            return true;
        }

        private static void MoveVehicles(World world, Worksite ws)
        {
            toldNoPark = false;
            parked.RemoveAll(p => p.Id < 0);   // lost ones are replaced at a new camp
            var wanted = parked.ToList();
            parked.Clear();
            foreach (var p in wanted)
            {
                var ev = Find(world, p);
                var away = ev == null ? Unloaded(p) : null;
                var isParked = ev != null ? !ev.HasDriver && AtItsSpace(ev.position, p) : away != null && AtItsSpace(away.pos, p);
                Vector3 at;
                float yaw;
                bool allLoaded;
                if (isParked && FindPark(world, ws, out at, out yaw, out allLoaded))
                {
                    if (ev != null)
                    {
                        ev.SetPosition(at);
                        ev.SetRotation(new Vector3(0f, yaw, 0f));
                    }
                    else
                    {
                        away.pos = at;
                        away.rot = new Vector3(0f, yaw, 0f);
                    }

                    p.At = at;
                    p.Yaw = yaw;
                    p.Seated = false;
                }

                // one that was driven off stays where it is, and stays the camp's: no second one is delivered
                parked.Add(p);
            }
        }

        /// <summary>The camp is being taken down: its parked, empty machines go with it. Says which stay; they are still the camp's, for another try or the next camp.</summary>
        private static string RemoveVehicles(World world)
        {
            var left = new List<string>();
            foreach (var p in parked.ToList())
            {
                // wherever it is, one that is empty and unoccupied goes: the camp is leaving
                var ev = p.Id < 0 ? null : Find(world, p);
                if (ev != null)
                {
                    p.At = ev.position;
                }

                if (p.Id < 0 || TakeAway(world, p))
                {
                    parked.Remove(p);
                }
                else
                {
                    left.Add(Label(p.Class));
                }
            }

            return left.Count == 0 ? "" : " Left where they are (in use, loaded with something or away): " + string.Join(", ", left.ToArray()) + ". Empty them, get out, and run tbm camp remove again.";
        }

        private static void SaveState(List<string> lines)
        {
            var ci = CultureInfo.InvariantCulture;
            lines.Add("site|" + siteKey.Replace('|', '/') + "|" + campQuarter + "|" + campSide + "|" + stage);
            foreach (var p in parked)
            {
                lines.Add("v|" + p.Class + "|" + p.Id + "|" + p.At.x.ToString("R", ci) + "|" + p.At.y.ToString("R", ci) + "|" + p.At.z.ToString("R", ci) + "|" + p.Yaw.ToString("R", ci));
            }
        }

        private static bool LoadState(string[] p)
        {
            var ci = CultureInfo.InvariantCulture;
            if (p.Length == 5 && p[0] == "site")
            {
                siteKey = p[1];
                int.TryParse(p[2], out campQuarter);
                int.TryParse(p[3], out campSide);
                System.Enum.TryParse(p[4], out stage);
                nextStage = stage;
                return true;
            }

            if (p.Length != 7 || p[0] != "v")
            {
                return false;
            }

            int id;
            float x, y, z, yaw;
            if (int.TryParse(p[2], out id) && float.TryParse(p[3], NumberStyles.Float, ci, out x) && float.TryParse(p[4], NumberStyles.Float, ci, out y)
                && float.TryParse(p[5], NumberStyles.Float, ci, out z) && float.TryParse(p[6], NumberStyles.Float, ci, out yaw))
            {
                parked.Add(new Parked { Class = p[1], Id = id, At = new Vector3(x, y, z), Yaw = yaw });
            }

            return true;
        }

        private static void ForgetState()
        {
            StopMoving();
            parked.Clear();
            siteKey = "";
            stage = nextStage = WorksiteMath.Stage.Clear;
            campSide = 1;
            campQuarter = 0;
            toldNoPark = false;
        }
    }

    /// <summary>A machine on loan to a camp cannot be picked up and carried off.</summary>
    [HarmonyLib.HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.OnEntityActivated))]
    internal static class CampLoanPatch
    {
        public static bool Prefix(EntityVehicle __instance, EntityActivationCommand _command, EntityPlayerLocal _playerFocusing)
        {
            if (_command.commandId.ToString() != "take" || !__instance.GetVehicle().itemValue.HasMetadata(Camp.Loan))
            {
                return true;
            }

            GameManager.ShowTooltip(_playerFocusing, "This machine is on loan to the worksite camp: it cannot be picked up.", string.Empty, "ui_denied");
            return false;
        }
    }
}

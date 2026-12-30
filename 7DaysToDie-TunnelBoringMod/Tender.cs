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
    /// Server only. Crumbs exist only for this session; the drop-off crate is kept in the save folder.
    /// What it leaves in the carrier: wood, forged iron and steel, pipe, torches, ladders, hatches, springs and mechanical parts (frames, ladders, doors, torches), and a
    /// reserve of the lining stock (cobblestones, clay, small rocks, concrete mix; bundles counted) so the lining never runs short. Everything else goes.
    /// </summary>
    public static class Tender
    {

        /// <summary>Units of each lining material (loose and bundled) left in the carrier.</summary>
        public static int Reserve = 1500;

        /// <summary>The drone only sets off for the carrier when its storage is at least this percent full (slots in use) and holds something it may take.</summary>
        public static int FullPercent = 50;

        private const float Spacing = 2.5f;     // metres between crumbs
        private const int MaxCrumbs = 6000;

        // kept in the carrier whatever the amount: the machine builds with these
        internal static readonly string[] Held =
        {
            "resourceWood", "resourceForgedSteel", "resourceForgedIron", "resourceMetalPipe", "meleeToolTorch", "resourceSpring", "resourceMechanicalParts"
        };

        // the lining stock: taken only above Reserve
        internal static readonly string[] ReserveItems = { "resourceCobblestones", "resourceClayLump", "resourceRockSmall", "resourceConcreteMix" };

        internal static readonly Dictionary<int, List<Vector3>> Crumbs = new Dictionary<int, List<Vector3>>();

        private static int chosenId;            // a vehicle the player picked (tbm drone tender vehicle); 0 = the carrier with the newest recorded route
        internal static Vector3i crate;         // the drop-off, shared by every tender job
        internal static bool hasCrate;

        /// <summary>Called every game tick: records where each driven carrier has been. The flying is done by each <see cref="TenderJob"/> (Fleet.Tick).</summary>
        public static void Tick()
        {
            Record();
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
            var s = "";
            var n = 0;
            foreach (var j in Fleet.Jobs())
            {
                var t = j as TenderJob;
                if (t != null && !t.Finished)
                {
                    n++;
                    s += "Tender run, drone " + t.Drone.entityId + ": " + t.Status + ". ";
                }
            }

            if (n == 0)
            {
                s = "No tender run. ";
            }

            s += chosenId != 0 ? "Chosen vehicle " + chosenId + ". " : "";
            s += hasCrate ? "Crate at " + crate + ". " : "No crate set (aim at one, tbm drone tender crate). ";
            s += "Lining reserve " + Reserve + ", sets off at " + FullPercent + "% full. ";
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
            SaveCrate();
            return null;
        }

        private static string CratePath()
        {
            return System.IO.Path.Combine(Tbm.SaveDir, "TunnelBoringMod.tendercrate.txt");
        }

        private static void SaveCrate()
        {
            try
            {
                System.IO.File.WriteAllText(CratePath(), crate.x + "|" + crate.y + "|" + crate.z);
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Tender crate file: " + ex.Message);
            }
        }

        /// <summary>A save's world has loaded: the tender drop-off is the crate that was set before (kept in the save folder), if any.</summary>
        internal static void LoadCrate()
        {
            hasCrate = false;
            try
            {
                var path = CratePath();
                if (!System.IO.File.Exists(path))
                {
                    return;
                }

                var p = System.IO.File.ReadAllText(path).Trim().Split('|');
                int x, y, z;
                if (p.Length == 3 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out z))
                {
                    crate = new Vector3i(x, y, z);
                    hasCrate = true;
                    Tbm.Log.Out($"Tender crate restored at {crate}");
                }
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Tender crate file: " + ex.Message);
            }
        }

        /// <summary>A test aid: puts wood into the storage of every vehicle a tender serves.</summary>
        internal static string FillTest(int n)
        {
            var said = "";
            foreach (var j in Fleet.Jobs())
            {
                var t = j as TenderJob;
                if (t != null && !t.Finished && t.Carrier.bag != null)
                {
                    var ok = Put(t.Carrier.bag.ItemGrid, new ItemStack(ItemClass.GetItem("resourceWood"), n));
                    t.Carrier.SetBagModified();
                    said += "Vehicle " + t.Carrier.entityId + (ok ? " has " + n + " more wood. " : " has no room. ");
                }
            }

            return said == "" ? "No tender run." : said;
        }

        /// <summary>A test aid: the drop-off is a given crate (the lumber base crate).</summary>
        internal static string SetCrateAt(Vector3i? pos)
        {
            if (pos == null || StorageAt(GameManager.Instance.World, pos.Value) == null)
            {
                return "No lumber base crate set (tbm lumber crate).";
            }

            crate = pos.Value;
            hasCrate = true;
            SaveCrate();
            return null;
        }

        /// <summary>Whether a player has this crate open: leave it alone, or their window and ours overwrite each other. The server's lock covers joined players; the open flag is only ever set on the machine whose window it is.</summary>
        internal static bool InUse(TEFeatureStorage storage)
        {
            return storage.Parent.IsUserAccessing() || (LockManager.Instance != null && LockManager.Instance.IsLockedServer(storage, 0));
        }

        internal static TEFeatureStorage StorageAt(World world, Vector3i pos)
        {
            var te = world.GetTileEntity(pos) as TileEntityComposite;
            return te != null ? te.GetFeature<TEFeatureStorage>() : null;
        }

        internal static Vector3 CratePoint()
        {
            return new Vector3(crate.x + 0.5f, crate.y + 1.6f, crate.z + 0.5f);
        }

        /// <summary>True while any drone is on a tender run.</summary>
        public static bool Active { get { return Fleet.Any<TenderJob>(); } }

        /// <summary>Starts a tender run on the picked (or nearest) drone, serving the chosen vehicle or the carrier with the newest recorded route. One tender per vehicle.</summary>
        public static string Start(EntityPlayerLocal who)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "The tender spike runs on the server only.";
            }

            if (SurveyFlight.Flying)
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

            foreach (var j in Fleet.Jobs())
            {
                var t = j as TenderJob;
                if (t != null && !t.Finished && t.Carrier == best)
                {
                    return "Drone " + t.Drone.entityId + " already tends that vehicle (tbm drone tender stop).";
                }
            }

            return Fleet.Assign(new TenderJob(who, d, best));
        }

        /// <summary>Ends every tender run.</summary>
        public static void Stop(string why)
        {
            Fleet.StopAll<TenderJob>(why);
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
    }
}

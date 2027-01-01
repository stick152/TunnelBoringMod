using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The camp at a staked worksite (Documentation/Worksites.md, "Camp"): the drones' base crate, a folding table for the laptop and two more crates (and a farm truck to drive, see CampFollow), set beside the start of the leg.
    /// It is the server's, like the worksite. It goes up when the ground there is loaded. It stays where it is until it is removed, and it is only removed while empty.
    /// </summary>
    internal static partial class Camp
    {
        private const string Truck = "tbmCampTruck";   // the static storage truck of camps put up before the drivable one
        private const string Desk = "tbmCampTable";   // laminate top on a metal frame; two ends make the folding table for the laptop
        private const string Crate = "tbmCampCrate";
        private const string OldDesk = "restaurantTableEnd", OldCrate = "cntWoodWritableCrate";   // what camps were built of before

        private const int MaxStep = 1;   // earthworks that change the ground by more than this are in the way
        private const float MaxSpread = 1f;   // from the lowest to the highest ground under the camp, or under a parked machine

        private static readonly List<Vector3i> placed = new List<Vector3i>();   // the truck first
        private static Worksite pending;
        private static float nextAt;
        private static bool toldNoRoom;
        private static string siteKey = "";   // the worksite the camp stands at

        internal static bool Standing { get { return placed.Count > 0; } }

        /// <summary>Where the camp's blocks are (the truck first), and whether a block is one of them.</summary>
        internal static IEnumerable<Vector3i> Cells { get { return placed; } }
        internal static bool Holds(Vector3i at) { return placed.Contains(at); }

        /// <summary>A leg has been staked: its camp goes up as soon as the ground by its start is loaded, unless a camp is up already.</summary>
        internal static void Staked(Worksite ws)
        {
            pending = Standing ? null : ws;
            nextAt = 0f;
            toldNoRoom = false;
        }

        /// <summary>The worksite is gone: a camp not yet up is not wanted any more. One that is up stays.</summary>
        internal static void Cancel()
        {
            pending = null;
        }

        /// <summary>A line for the Worksites tab.</summary>
        internal static string Line()
        {
            if (Standing)
            {
                return "Camp: at " + placed[0].x + ", " + placed[0].z + "." + VehicleLine();
            }

            if (Tbm.Joined)
            {
                return "The camp is the server's: see the Worksites tab.";
            }

            return pending == null ? "Camp: none." : toldNoRoom ? "Camp: no flat, clear spot by the start yet." : "Camp: goes up when someone is near the start of the leg.";
        }

        public static void Tick()
        {
            if (Tbm.Joined || Time.time < nextAt)
            {
                return;
            }

            nextAt = Time.time + 2f;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            // a camp whose base crate was broken or carried off is no camp any more
            if (Standing && Loaded(world, placed[0].x, placed[0].z) && !IsCampStore(world.GetBlock(placed[0]).Block.GetBlockName()))
            {
                Tbm.Log.Out($"Camp: the base crate at {placed[0]} is gone");
                placed.Clear();
                Save();
            }

            if (pending != null && !Standing)
            {
                TryPlace(world, pending);
            }

            if (Standing)
            {
                Follow(world);
                Vehicles(world);
            }
        }

        /// <summary>The camp's own blocks. They are marked as terrain decorations so that they sit on the ground, and whatever clears plants and decorations has to leave them.</summary>
        internal static bool IsCampBlock(Block block)
        {
            var name = block.GetBlockName();
            return name == Crate || name == Desk || name == Truck;
        }

        private static bool IsCampStore(string name)
        {
            return name == Crate || name == OldCrate || name == Truck;
        }

        private static bool Loaded(World world, int x, int z)
        {
            return world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) != null;
        }

        /// <summary>The lines a camp must keep off: the staked sections' centre lines, and every leg of the plan when it is here to ask.</summary>
        private static List<float[]> Lines(Worksite ws)
        {
            var list = new List<float[]>();
            foreach (var s in ws.Sections.FindAll(x => !x.Outer))   // the tree tiles round a runway are not ground the camp has to keep off
            {
                var r = s.Yaw * Mathf.Deg2Rad;
                float dx = Mathf.Sin(r) * s.Length / 2f, dz = Mathf.Cos(r) * s.Length / 2f;
                list.Add(new[] { s.Centre.x - dx, s.Centre.z - dz, s.Centre.x + dx, s.Centre.z + dz, s.Width / 2f });
            }

            var plan = ProjectRecords.AllPlans.Find(p => p.Id == ws.PlanId);
            if (plan != null && plan.Chain != null)
            {
                foreach (var leg in plan.Chain.Legs)
                {
                    var a = plan.Chain.NodeById(leg.From);
                    var b = plan.Chain.NodeById(leg.To);
                    if (a != null && b != null)
                    {
                        list.Add(new[] { (float)a.At.X, (float)a.At.Z, (float)b.At.X, (float)b.At.Z, ws.Width / 2f });
                    }
                }
            }

            return list;
        }

        private static void TryPlace(World world, Worksite ws)
        {
            if (ws.Src == null || ws.Sections.Count == 0)
            {
                pending = null;
                return;
            }

            var cells = new List<Vector3i>();
            int quarter, side;
            bool allLoaded;
            if (Find(world, ws, Worksites.Active() ?? ws.Sections[0], cells, out quarter, out side, out allLoaded))
            {
                Place(world, ws, quarter, side, cells);
                return;
            }

            if (allLoaded && !toldNoRoom)
            {
                toldNoRoom = true;
                Say("No flat, clear spot for the camp by the start of " + ws.Name + ". Clear one beside it.");
            }
        }

        /// <summary>A place for the camp by the start of a section: the truck's quarter turn, the side of the leg, and the cells of everything in it.</summary>
        private static bool Find(World world, Worksite ws, WorksiteSection sec, List<Vector3i> cells, out int quarter, out int side, out bool allLoaded)
        {
            var ci = CultureInfo.InvariantCulture;
            var heading = sec.Yaw;
            var rad = heading * Mathf.Deg2Rad;
            float ux = Mathf.Sin(rad), uz = Mathf.Cos(rad);
            var sx = sec.Centre.x - ux * sec.Length / 2f;
            var sz = sec.Centre.z - uz * sec.Length / 2f;
            float ax, az, ex, ez;
            if (ws.Tunnel && float.TryParse(ws.Src[2], NumberStyles.Float, ci, out ax) && float.TryParse(ws.Src[3], NumberStyles.Float, ci, out az)
                && float.TryParse(ws.Src[4], NumberStyles.Float, ci, out ex) && float.TryParse(ws.Src[5], NumberStyles.Float, ci, out ez))
            {
                // at a portal: its point, heading towards the other end (the portal box may face either way)
                if (sec.Index > 0)
                {
                    float t = ax, u = az;
                    ax = ex; az = ez; ex = t; ez = u;
                }

                sx = ax;
                sz = az;
                if ((ex - sx) * ux + (ez - sz) * uz < 0f)
                {
                    ux = -ux;
                    uz = -uz;
                    heading += 180f;
                }
            }

            quarter = CampMath.Quarter(heading);
            side = 1;
            var lines = Lines(ws);
            allLoaded = true;
            foreach (var spot in CampMath.Spots(ws.Width))
            {
                var tx = Mathf.FloorToInt(sx + ux * spot.Along + uz * spot.Across);
                var tz = Mathf.FloorToInt(sz + uz * spot.Along - ux * spot.Across);
                bool loaded;
                if (Fits(world, lines, quarter, spot.Side, tx, tz, cells, out loaded))
                {
                    side = spot.Side;
                    return true;
                }

                allLoaded &= loaded;
            }

            return false;
        }

        /// <summary>Whether the whole camp can stand with its truck here: level ground with nothing on it but grass, dry, off the strips, outside traders and claims, nobody standing there.</summary>
        private static bool Fits(World world, List<float[]> lines, int quarter, int side, int tx, int tz, List<Vector3i> into, out bool loaded)
        {
            into.Clear();
            var ground = new Dictionary<long, int>();
            if (!Clear(world, lines, quarter, side, tx, tz, CampMath.AlongMin, CampMath.AlongMax, CampMath.AcrossMin, CampMath.AcrossMax, ground, out loaded))
            {
                return false;
            }

            foreach (var p in world.Players.list)
            {
                if (Mathf.Abs(p.position.x - tx) < 7f && Mathf.Abs(p.position.z - tz) < 7f)
                {
                    return false;
                }
            }

            foreach (var item in CampMath.Layout)
            {
                int ox, oz;
                CampMath.Offset(quarter, side, item.Along, item.Across, out ox, out oz);
                into.Add(new Vector3i(tx + ox, ground[Key(tx + ox, tz + oz)] + 1, tz + oz));
            }

            return true;
        }

        private static long Key(int x, int z)
        {
            return ((long)x << 32) ^ (uint)z;
        }

        /// <summary>Whether a rectangle of cells round a point is level ground (the surface itself, not the block heights) with nothing on it but grass, dry, off the strips, outside traders and other players' claims; fills in each cell's ground height.</summary>
        private static bool Clear(World world, List<float[]> lines, int quarter, int side, int tx, int tz, int alongMin, int alongMax, int acrossMin, int acrossMax, Dictionary<long, int> ground, out bool loaded)
        {
            loaded = true;
            var player = world.GetPrimaryPlayer();
            var owner = player != null ? GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(player.entityId) : null;
            float low = float.MaxValue, high = float.MinValue;
            for (var a = alongMin; a <= alongMax; a++)
            {
                for (var c = acrossMin; c <= acrossMax; c++)
                {
                    int ox, oz;
                    CampMath.Offset(quarter, side, a, c, out ox, out oz);
                    int x = tx + ox, z = tz + oz;
                    if (!Loaded(world, x, z))
                    {
                        loaded = false;
                        return false;
                    }

                    foreach (var l in lines)
                    {
                        if (CampMath.Distance(x + 0.5f, z + 0.5f, l[0], l[1], l[2], l[3]) < l[4] + CampMath.Gap)
                        {
                            return false;
                        }
                    }

                    int top;
                    var surface = Runway.SurfaceOf(world, x, z, out top);
                    if (surface < 0 || Earthworks(world, x, z))
                    {
                        return false;
                    }

                    var height = Runway.NaturalHeight(world, x, z, surface);
                    low = Mathf.Min(low, height);
                    high = Mathf.Max(high, height);
                    if (high - low > MaxSpread)
                    {
                        return false;
                    }

                    var over = new Vector3i(x, surface + 1, z);
                    if (world.IsWater(over) || world.IsWithinTraderArea(over) || world.GetLandClaimOwner(over, owner) == EnumLandClaimOwner.Other)
                    {
                        return false;
                    }

                    for (var y = surface + 1; y <= surface + 4; y++)
                    {
                        var bv = world.GetBlock(x, y, z);
                        if (!bv.isair && !(bv.Block.IsPlant() && !(bv.Block is BlockModelTree)))
                        {
                            return false;
                        }
                    }

                    ground[Key(x, z)] = surface;
                }
            }

            return true;
        }

        private static void Place(World world, Worksite ws, int quarter, int side, List<Vector3i> cells)
        {
            if (!PutBlocks(world, quarter, cells))
            {
                pending = null;
                return;
            }

            pending = null;
            siteKey = ws.Key;
            campQuarter = quarter;
            campSide = side;
            MoveVehicles(world, ws);   // machines still parked from a camp that was lost come to this one
            Save();
            var had = Lumber.HasBase;
            var old = Lumber.BaseCrate;
            var why = Lumber.SetBaseAt(placed[0]);
            Tbm.Log.Out($"Camp placed at {placed[0]}: {why}");
            Say("Camp set up at " + placed[0].x + ", " + placed[0].z + ". The crate nearest the strip is " + (had ? "now " : "") + "the base crate: load it with tools and supplies. Put one of an item in another camp crate, or in the parked flatbed, and drones add to it there." + (had ? " Your old base crate at " + old.x + ", " + old.z + " keeps what is in it." : ""));
        }

        /// <summary>Sets the camp's blocks at these cells (the truck first) and remembers them.</summary>
        private static bool PutBlocks(World world, int quarter, List<Vector3i> cells)
        {
            var values = new List<BlockValue>();
            foreach (var item in CampMath.Layout)
            {
                var name = item.Kind == CampMath.Kind.Desk ? Desk : Crate;
                var bv = Block.GetBlockValue(name);
                if (bv.isair)
                {
                    Tbm.Log.Warning("Camp: no block named " + name);
                    return false;
                }

                bv.rotation = (byte)((quarter + item.Turn) % 4);
                values.Add(bv);
            }

            placed.Clear();
            for (var i = 0; i < cells.Count; i++)
            {
                world.SetBlockRPC(cells[i], values[i]);
                placed.Add(cells[i]);
            }

            return true;
        }

        /// <summary>Takes the camp down when everything in it is empty and closed; says why not otherwise.</summary>
        internal static string Remove()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (Tbm.Joined || world == null)
            {
                return "Only the host can remove the camp.";
            }

            if (!Standing)
            {
                pending = null;
                var still = RemoveVehicles(world);
                Save();
                return "No camp." + still;
            }

            foreach (var at in placed)
            {
                if (!Loaded(world, at.x, at.z))
                {
                    return "Go nearer the camp first.";
                }

                var te = world.GetTileEntity(at) as TileEntityComposite;
                var storage = te != null ? te.GetFeature<TEFeatureStorage>() : null;
                if (storage == null)
                {
                    continue;
                }

                if (Tender.InUse(storage))
                {
                    return "Close the camp's containers first.";
                }

                var g = storage.ItemGrid;
                for (var i = 0; i < g.Length; i++)
                {
                    if (g[i] != null && !g[i].IsEmpty())
                    {
                        return "Empty the camp's containers first (something is at " + at.x + ", " + at.z + ").";
                    }
                }
            }

            var kept = RemoveVehicles(world);
            ClearBlocks(world, placed);
            Worksites.Reopen(placed);
            placed.Clear();
            pending = null;
            Save();
            return "Camp removed." + kept;
        }

        private static void ClearBlocks(World world, List<Vector3i> cells)
        {
            foreach (var at in cells)
            {
                var name = world.GetBlock(at).Block.GetBlockName();
                if (IsCampStore(name) || name == Desk || name == OldDesk)
                {
                    world.SetBlockRPC(at, BlockValue.Air);
                }
            }
        }

        internal static void Say(string text)
        {
            Tbm.Log.Out("Camp: " + text);
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            // everyone on the server: the camp is shared, and a dedicated server has no player of its own
            foreach (var player in world.Players.list)
            {
                GameManager.ShowTooltipMP(player, text);
            }
        }

        private static string FilePath()
        {
            return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.camp.txt");
        }

        private static void Save()
        {
            try
            {
                var lines = new List<string>();
                foreach (var p in placed)
                {
                    lines.Add(p.x + "|" + p.y + "|" + p.z);
                }

                SaveState(lines);
                File.WriteAllLines(FilePath(), lines.ToArray());
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Camp file: " + ex.Message);
            }
        }

        internal static void WorldLoaded()
        {
            Forget();
            if (Tbm.Joined)
            {
                return;
            }

            try
            {
                if (!File.Exists(FilePath()))
                {
                    return;
                }

                foreach (var line in File.ReadAllLines(FilePath()))
                {
                    var p = line.Split('|');
                    int x, y, z;
                    if (LoadState(p))
                    {
                        continue;
                    }

                    if (p.Length == 3 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out z))
                    {
                        placed.Add(new Vector3i(x, y, z));
                    }
                }
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Camp file: " + ex.Message);
            }
        }

        internal static void Forget()
        {
            placed.Clear();
            pending = null;
            toldNoRoom = false;
            ForgetState();
        }
    }
}

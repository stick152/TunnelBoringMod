using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The camp at a staked worksite (Documentation/Worksites.md, "Camp"): a farm truck that is the drones' base crate, a folding table for the laptop and two crates, set beside the start of the leg.
    /// It is the server's, like the worksite. It goes up when the ground there is loaded. It stays where it is until it is removed, and it is only removed while empty.
    /// </summary>
    internal static class Camp
    {
        private const string Truck = "tbmCampTruck";
        private const string Desk = "restaurantTableEnd";   // laminate top on a metal frame; two ends make the folding table for the laptop
        private const string Crate = "cntWoodWritableCrate";

        private const int MaxStep = 1;   // how far the ground under the camp may rise or fall from the truck's

        private static readonly List<Vector3i> placed = new List<Vector3i>();   // the truck first
        private static Worksite pending;
        private static float nextAt;
        private static bool toldNoRoom;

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
                return "Camp: truck at " + placed[0].x + ", " + placed[0].z + ".";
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

            // a truck that was broken or carried off is no camp any more
            if (Standing && Loaded(world, placed[0].x, placed[0].z) && world.GetBlock(placed[0]).Block.GetBlockName() != Truck)
            {
                Tbm.Log.Out($"Camp: the truck at {placed[0]} is gone");
                placed.Clear();
                Save();
            }

            if (pending != null && !Standing)
            {
                TryPlace(world, pending);
            }
        }

        private static bool Loaded(World world, int x, int z)
        {
            return world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) != null;
        }

        /// <summary>The lines a camp must keep off: the staked sections' centre lines, and every leg of the plan when it is here to ask.</summary>
        private static List<float[]> Lines(Worksite ws)
        {
            var list = new List<float[]>();
            foreach (var s in ws.Sections)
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
            var ci = CultureInfo.InvariantCulture;
            float sx, sz;
            if (ws.Src == null || ws.Sections.Count == 0 || !float.TryParse(ws.Src[2], NumberStyles.Float, ci, out sx) || !float.TryParse(ws.Src[3], NumberStyles.Float, ci, out sz))
            {
                pending = null;
                return;
            }

            // the leg's heading at its start (a tunnel's portal box may face either way, so it is turned towards the far end)
            var heading = ws.Sections[0].Yaw;
            var rad = heading * Mathf.Deg2Rad;
            float ux = Mathf.Sin(rad), uz = Mathf.Cos(rad);
            float ex, ez;
            if (ws.Tunnel && float.TryParse(ws.Src[4], NumberStyles.Float, ci, out ex) && float.TryParse(ws.Src[5], NumberStyles.Float, ci, out ez) && (ex - sx) * ux + (ez - sz) * uz < 0f)
            {
                ux = -ux;
                uz = -uz;
                heading += 180f;
            }

            var quarter = CampMath.Quarter(heading);
            var lines = Lines(ws);
            var allLoaded = true;
            var cells = new List<Vector3i>();
            foreach (var spot in CampMath.Spots(ws.Width))
            {
                var tx = Mathf.FloorToInt(sx + ux * spot.Along + uz * spot.Across);
                var tz = Mathf.FloorToInt(sz + uz * spot.Along - ux * spot.Across);
                bool loaded;
                if (Fits(world, lines, quarter, spot.Side, tx, tz, cells, out loaded))
                {
                    Place(world, quarter, cells);
                    return;
                }

                allLoaded &= loaded;
            }

            if (allLoaded && !toldNoRoom)
            {
                toldNoRoom = true;
                Say("No flat, clear spot for the camp by the start of " + ws.Name + ". Clear one beside it.");
            }
        }

        /// <summary>Whether the whole camp can stand with its truck here: level ground with nothing on it but grass, dry, off the strips, outside traders and claims, nobody standing there.</summary>
        private static bool Fits(World world, List<float[]> lines, int quarter, int side, int tx, int tz, List<Vector3i> into, out bool loaded)
        {
            loaded = true;
            into.Clear();
            var player = world.GetPrimaryPlayer();
            var owner = player != null ? GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(player.entityId) : null;
            var truckY = int.MinValue;
            var ground = new Dictionary<long, int>();
            for (var a = CampMath.AlongMin; a <= CampMath.AlongMax; a++)
            {
                for (var c = CampMath.AcrossMin; c <= CampMath.AcrossMax; c++)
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
                    if (surface < 0)
                    {
                        return false;
                    }

                    if (truckY == int.MinValue)
                    {
                        truckY = surface;
                    }

                    if (Mathf.Abs(surface - truckY) > MaxStep)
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

                    ground[((long)x << 32) ^ (uint)z] = surface;
                }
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
                into.Add(new Vector3i(tx + ox, ground[((long)(tx + ox) << 32) ^ (uint)(tz + oz)] + 1, tz + oz));
            }

            return true;
        }

        private static void Place(World world, int quarter, List<Vector3i> cells)
        {
            var values = new List<BlockValue>();
            foreach (var item in CampMath.Layout)
            {
                var name = item.Kind == CampMath.Kind.Truck ? Truck : item.Kind == CampMath.Kind.Desk ? Desk : Crate;
                var bv = Block.GetBlockValue(name);
                if (bv.isair)
                {
                    Tbm.Log.Warning("Camp: no block named " + name);
                    pending = null;
                    return;
                }

                bv.rotation = (byte)((quarter + item.Turn) % 4);
                values.Add(bv);
            }

            for (var i = 0; i < cells.Count; i++)
            {
                world.SetBlockRPC(cells[i], values[i]);
                placed.Add(cells[i]);
            }

            pending = null;
            Save();
            var had = Lumber.HasBase;
            var old = Lumber.BaseCrate;
            var why = Lumber.SetBaseAt(placed[0]);
            Tbm.Log.Out($"Camp placed, truck at {placed[0]}: {why}");
            Say("Camp set up at " + placed[0].x + ", " + placed[0].z + ". The truck is " + (had ? "now " : "") + "the base crate: load it with tools and supplies. Put one of an item in a camp crate and drones add to it there." + (had ? " Your old base crate at " + old.x + ", " + old.z + " keeps what is in it." : ""));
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
                return "No camp.";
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

            foreach (var at in placed)
            {
                var name = world.GetBlock(at).Block.GetBlockName();
                if (name == Truck || name == Desk || name == Crate)
                {
                    world.SetBlockRPC(at, BlockValue.Air);
                }
            }

            placed.Clear();
            pending = null;
            Save();
            return "Camp removed.";
        }

        private static void Say(string text)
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
        }
    }
}

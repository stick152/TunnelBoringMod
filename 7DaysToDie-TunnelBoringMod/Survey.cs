using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    public enum HazardKind { Void = 1, Structure = 2, Water = 3, Ore = 4 }

    /// <summary>
    /// A survey of the ground along a plan: what lies under the route that the machine should know about. Basic (tier 1) finds voids (caves and
    /// tunnels) and built structures (other tunnels, tracks, prefab basements); deep (tier 2) adds water and ore. It reads the voxels, so it only
    /// sees chunks that are loaded: the stretch beyond them is counted as unreadable (the survey flight, later, is what loads them). Host and single
    /// player only. First slice: kept in memory for the session, free of charge, not yet used by the proposals except to report what they cross.
    /// </summary>
    public static class Survey
    {
        public static int AvailableTier = 2; // the deepest survey on offer: 1 basic (voids, structures), 2 deep (adds water and ore); a progression or cost gate will lower it
        public static bool Charge = true;  // a survey is paid for in items (tbm survey cost off: free, for testing)
        public const int HalfWidth = 14;   // the strip surveyed either side of the line from START to END
        private const int FloorY = 4;      // the bedrock layers are below this

        public sealed class Run
        {
            public int Y0, Y1;
            public HazardKind Kind;
        }

        public static string PlanName = "";
        public static string PlanId = "";
        public static ulong Time;          // the world time the survey was read
        private static string followed = ""; // the plan whose file was last looked for
        public static int Tier;
        public static int Version;
        public static int Columns, Unreadable;
        public static readonly Dictionary<Vector3i, List<Run>> Hazards = new Dictionary<Vector3i, List<Run>>(); // (x, 0, z) -> what lies in that column
        public static readonly int[] Counts = new int[5];

        public static bool Has { get { return Hazards.Count > 0 || Columns > 0; } }

        public static void Clear()
        {
            followed = ""; // the next Follow looks for the file again
            if (Has)
            {
                Hazards.Clear();
                Columns = Unreadable = 0;
                Tier = 0;
                PlanName = "";
                PlanId = "";
                Array.Clear(Counts, 0, Counts.Length);
                Version++;
            }
        }

        /// <summary>What a survey of a plan costs: paper for the sheets (one per 50 m of the line, at least one) and, for the deep survey, gunpowder for the charges (one per 100 m, at least one).</summary>
        public static void Cost(Plan plan, int tier, out int paper, out int powder)
        {
            double dx = plan.End.x - plan.Start.x, dz = plan.End.z - plan.Start.z;
            var len = Math.Sqrt(dx * dx + dz * dz);
            paper = Math.Max(1, (int)Math.Ceiling(len / 50.0));
            powder = tier >= 2 ? Math.Max(1, (int)Math.Ceiling(len / 100.0)) : 0;
        }

        public static string CostText(int paper, int powder)
        {
            return paper + " paper" + (powder > 0 ? " and " + powder + " gunpowder" : "");
        }

        public static bool CanAfford(EntityPlayerLocal player, int paper, int powder)
        {
            return !Charge || (BoringJobs.PlayerHolds(player, ItemClass.GetItem("resourcePaper")) >= paper
                && (powder == 0 || BoringJobs.PlayerHolds(player, ItemClass.GetItem("resourceGunPowder")) >= powder));
        }

        /// <summary>Take the cost from the toolbelt and the bag (bundles of the item count and are unpacked as needed).</summary>
        public static void Pay(EntityPlayerLocal player, int paper, int powder)
        {
            if (Charge)
            {
                BoringJobs.TakeFromPlayer(player, ItemClass.GetItem("resourcePaper"), paper);
                BoringJobs.TakeFromPlayer(player, ItemClass.GetItem("resourceGunPowder"), powder);
            }
        }

        /// <summary>Read the strip around the line from the plan's START to its END. Returns a line for the player.</summary>
        public static string Read(Plan plan, int tier)
        {
            var world = GameManager.Instance.World;
            if (world == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "The survey needs the host's world.";
            }

            Hazards.Clear();
            Array.Clear(Counts, 0, Counts.Length);
            Columns = Unreadable = 0;
            PlanName = plan.Name;
            PlanId = plan.Id;
            followed = plan.Id;
            Time = world.worldTime;
            Tier = tier;

            double ax = plan.Start.x + 0.5, az = plan.Start.z + 0.5, bx = plan.End.x + 0.5, bz = plan.End.z + 0.5;
            var len = Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
            if (len < 1)
            {
                return "START and END are on the same spot.";
            }

            var ux = (bx - ax) / len;
            var uz = (bz - az) / len;
            var minX = (int)Math.Floor(Math.Min(ax, bx) - HalfWidth);
            var maxX = (int)Math.Ceiling(Math.Max(ax, bx) + HalfWidth);
            var minZ = (int)Math.Floor(Math.Min(az, bz) - HalfWidth);
            var maxZ = (int)Math.Ceiling(Math.Max(az, bz) + HalfWidth);
            for (var x = minX; x <= maxX; x++)
            {
                for (var z = minZ; z <= maxZ; z++)
                {
                    var along = (x + 0.5 - ax) * ux + (z + 0.5 - az) * uz;
                    var across = -(x + 0.5 - ax) * uz + (z + 0.5 - az) * ux;
                    if (along < -HalfWidth || along > len + HalfWidth || Math.Abs(across) > HalfWidth)
                    {
                        continue;
                    }

                    Columns++;
                    if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) == null)
                    {
                        Unreadable++;
                        continue;
                    }

                    ReadColumn(world, x, z, tier);
                }
            }

            Version++;
            var readable = Columns - Unreadable;
            var text = plan.Name + " surveyed (" + (tier >= 2 ? "deep" : "basic") + "): " + readable + " of " + Columns + " columns read"
                + (Unreadable > 0 ? " (" + (100 * Unreadable / Math.Max(1, Columns)) + "% out of reach, not loaded)" : "")
                + ". Voids " + Counts[(int)HazardKind.Void] + ", structures " + Counts[(int)HazardKind.Structure];
            if (tier >= 2)
            {
                text += ", water " + Counts[(int)HazardKind.Water] + ", ore " + Counts[(int)HazardKind.Ore];
            }

            Log.Out($"[{TunnelBoringModApi.ModId}] Survey: {text}");
            Save();
            return text + ".";
        }

        // ---- kept with the save game: one file per plan, next to the project records ----

        private static string FileFor(string planId)
        {
            return Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.survey." + planId + ".txt");
        }

        private static void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("H\t").Append(PlanId).Append('\t').Append(PlanName).Append('\t').Append(Tier).Append('\t').Append(Columns).Append('\t').Append(Unreadable)
                    .Append('\t').Append(Time).Append('\t').Append(Counts[1]).Append(',').Append(Counts[2]).Append(',').Append(Counts[3]).Append(',').Append(Counts[4]).Append('\n');
                foreach (var kv in Hazards)
                {
                    sb.Append("C\t").Append(kv.Key.x).Append('\t').Append(kv.Key.z);
                    foreach (var r in kv.Value)
                    {
                        sb.Append('\t').Append((int)r.Kind).Append(':').Append(r.Y0).Append('-').Append(r.Y1);
                    }

                    sb.Append('\n');
                }

                File.WriteAllText(FileFor(PlanId), sb.ToString(), Encoding.UTF8);
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Survey not saved: {e.Message}");
            }
        }

        /// <summary>Keep the survey in memory the one of the plan on show: load its file when the plan changes, drop the survey of another plan.</summary>
        public static void Follow(Plan plan)
        {
            var id = plan != null ? plan.Id : "";
            if (id == followed)
            {
                return;
            }

            Clear();
            followed = id;
            if (plan == null)
            {
                return;
            }

            try
            {
                var path = FileFor(plan.Id);
                if (!File.Exists(path))
                {
                    return;
                }

                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var f = line.Split('\t');
                    if (f[0] == "H" && f.Length >= 8)
                    {
                        PlanId = f[1];
                        PlanName = f[2];
                        Tier = int.Parse(f[3]);
                        Columns = int.Parse(f[4]);
                        Unreadable = int.Parse(f[5]);
                        Time = ulong.Parse(f[6]);
                        var counts = f[7].Split(',');
                        for (var i = 0; i < 4 && i < counts.Length; i++)
                        {
                            Counts[i + 1] = int.Parse(counts[i]);
                        }
                    }
                    else if (f[0] == "C" && f.Length >= 4)
                    {
                        var runs = new List<Run>();
                        for (var i = 3; i < f.Length; i++)
                        {
                            var kind = f[i].Split(':');
                            var span = kind[1].Split('-');
                            runs.Add(new Run { Kind = (HazardKind)int.Parse(kind[0]), Y0 = int.Parse(span[0]), Y1 = int.Parse(span[1]) });
                        }

                        Hazards[new Vector3i(int.Parse(f[1]), 0, int.Parse(f[2]))] = runs;
                    }
                }

                Version++;
                Log.Out($"[{TunnelBoringModApi.ModId}] Survey of {plan.Name} loaded: {Hazards.Count} columns with something in them");
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Survey file for {plan.Name} not read: {e.Message}");
                Clear();
                followed = id;
            }
        }

        /// <summary>A plan is gone: its survey goes with it.</summary>
        public static void Forget(Plan plan)
        {
            try
            {
                File.Delete(FileFor(plan.Id));
            }
            catch (Exception)
            {
            }

            if (PlanId == plan.Id)
            {
                Clear();
            }

            followed = "";
        }

        /// <summary>How long ago the survey was read, in game days (the ground changes: caves are dug, tunnels bored), for the survey card.</summary>
        public static string AgeText()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || Time == 0)
            {
                return "";
            }

            var then = GameUtils.WorldTimeToDays(Time);
            var now = GameUtils.WorldTimeToDays(world.worldTime);
            return now <= then ? "read today (day " + then + ")" : "read day " + then + ", " + (now - then) + (now - then == 1 ? " day" : " days") + " ago";
        }

        private static void ReadColumn(World world, int x, int z, int tier)
        {
            var top = (int)world.GetHeightAt(x + 0.5f, z + 0.5f);
            List<Run> runs = null;
            Run open = null;
            for (var y = FloorY; y <= top; y++)
            {
                var p = new Vector3i(x, y, z);
                var bv = world.GetBlock(p);
                HazardKind kind = 0;
                if (bv.isair)
                {
                    kind = world.IsWater(p) && tier >= 2 ? HazardKind.Water : HazardKind.Void; // air under the ground surface is a void: a cave, or a tunnel
                }
                else if (BoringJobs.IsStructure(bv))
                {
                    kind = HazardKind.Structure;
                }
                else if (tier >= 2 && bv.Block.shape != null && bv.Block.shape.IsTerrain() && bv.Block.GetBlockName().StartsWith("terrOre"))
                {
                    kind = HazardKind.Ore;
                }
                else if (tier >= 2 && world.IsWater(p))
                {
                    kind = HazardKind.Water;
                }

                if (kind == 0)
                {
                    open = null;
                    continue;
                }

                if (open != null && open.Kind == kind && open.Y1 == y - 1)
                {
                    open.Y1 = y;
                }
                else
                {
                    open = new Run { Y0 = y, Y1 = y, Kind = kind };
                    if (runs == null)
                    {
                        runs = new List<Run>();
                    }

                    runs.Add(open);
                }

                Counts[(int)kind]++;
            }

            if (runs != null)
            {
                Hazards[new Vector3i(x, 0, z)] = runs;
            }
        }

        /// <summary>What a column holds, as text for the cursor line, or null.</summary>
        public static string Describe(int x, int z)
        {
            List<Run> runs;
            if (!Hazards.TryGetValue(new Vector3i(x, 0, z), out runs))
            {
                return null;
            }

            var text = "";
            foreach (var r in runs)
            {
                text += (text.Length > 0 ? ", " : "") + Name(r.Kind) + " y " + r.Y0 + (r.Y1 > r.Y0 ? "-" + r.Y1 : "");
            }

            return "Survey: " + text;
        }

        public static string Name(HazardKind k)
        {
            switch (k)
            {
                case HazardKind.Void: return "void";
                case HazardKind.Structure: return "structure";
                case HazardKind.Water: return "water";
                default: return "ore";
            }
        }

        public static Color32 ColorOf(HazardKind k)
        {
            switch (k)
            {
                case HazardKind.Void: return new Color32(255, 140, 40, 255);
                case HazardKind.Structure: return new Color32(255, 70, 200, 255);
                case HazardKind.Water: return new Color32(60, 120, 255, 255);
                default: return new Color32(255, 230, 60, 255);
            }
        }

        /// <summary>The strongest hazard in a column (a structure beats water beats a void beats ore), for the plan view.</summary>
        public static HazardKind Strongest(List<Run> runs)
        {
            var best = HazardKind.Ore;
            var rank = 0;
            foreach (var r in runs)
            {
                var k = r.Kind == HazardKind.Structure ? 4 : r.Kind == HazardKind.Water ? 3 : r.Kind == HazardKind.Void ? 2 : 1;
                if (k > rank)
                {
                    rank = k;
                    best = r.Kind;
                }
            }

            return best;
        }

        /// <summary>How bad a route is against the survey: each tunnel cell (three columns wide, the tunnel's height) that lies in a structure counts 100 (the carrier stops at one), in water 10, in a void 3. 0 is clear.</summary>
        public static int Score(List<Vector3i> cells, int height)
        {
            var score = 0;
            if (Hazards.Count == 0)
            {
                return 0;
            }

            foreach (var c in cells)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        List<Run> runs;
                        if (!Hazards.TryGetValue(new Vector3i(c.x + dx, 0, c.z + dz), out runs))
                        {
                            continue;
                        }

                        foreach (var r in runs)
                        {
                            if (r.Y1 >= c.y && r.Y0 < c.y + height)
                            {
                                score += r.Kind == HazardKind.Structure ? 100 : r.Kind == HazardKind.Water ? 10 : r.Kind == HazardKind.Void ? 3 : 0;
                            }
                        }
                    }
                }
            }

            return score;
        }

        /// <summary>How many ore voxels the tunnel cuts through (three columns wide, the tunnel's height; each voxel counted once).</summary>
        public static int OreIn(List<Vector3i> cells, int height)
        {
            var seen = new HashSet<Vector3i>();
            foreach (var c in cells)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        List<Run> runs;
                        if (!Hazards.TryGetValue(new Vector3i(c.x + dx, 0, c.z + dz), out runs))
                        {
                            continue;
                        }

                        foreach (var r in runs)
                        {
                            if (r.Kind != HazardKind.Ore)
                            {
                                continue;
                            }

                            for (var y = Math.Max(r.Y0, c.y); y <= Math.Min(r.Y1, c.y + height - 1); y++)
                            {
                                seen.Add(new Vector3i(c.x + dx, y, c.z + dz));
                            }
                        }
                    }
                }
            }

            return seen.Count;
        }

        /// <summary>The hazards a route's tunnel crosses: for each, the first chainage (metres along the route) and what it is. Cells are the floor-centres, the tunnel is height cells tall.</summary>
        public static string Crosses(List<Vector3i> cells, int height, int halfWidth)
        {
            if (!Has || Hazards.Count == 0 || cells.Count == 0)
            {
                return "";
            }

            var seen = new Dictionary<HazardKind, int>();
            for (var i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                for (var dx = -halfWidth; dx <= halfWidth; dx++)
                {
                    for (var dz = -halfWidth; dz <= halfWidth; dz++)
                    {
                        List<Run> runs;
                        if (!Hazards.TryGetValue(new Vector3i(c.x + dx, 0, c.z + dz), out runs))
                        {
                            continue;
                        }

                        foreach (var r in runs)
                        {
                            if (r.Y1 >= c.y && r.Y0 < c.y + height && !seen.ContainsKey(r.Kind))
                            {
                                seen[r.Kind] = i + 1;
                            }
                        }
                    }
                }
            }

            var text = "";
            foreach (var kv in seen)
            {
                text += (text.Length > 0 ? ", " : "") + Name(kv.Key) + " at " + kv.Value + " m";
            }

            return text.Length > 0 ? "  Crosses: " + text + "." : "";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The ground-reading side of runway plans (a <see cref="Plan"/> of kind "runway": start, end and width, laid out on the terminal map anywhere, before anything is built).
    /// A runway plan is read in two ways, like any plan:
    /// on foot, by standing in each survey spot (a marker on the centre line every 20 m, floating in the world and drawn on the map) for a few seconds, which reads the ground round it and lays a pair of
    /// free stakes (construction cones) on the strip's edges abeam it; or by the drone's survey flight along the plan (its ground cells are copied here as it flies).
    /// The build is a separate, deliberate step that needs every cell of the site read; it asks the game to load the whole site and builds when it is in (<see cref="Build"/>).
    /// Kept per save in <c>TunnelBoringMod.runwayreads.txt</c>.
    /// </summary>
    internal static class RunwayLayouts
    {
        public static float StandSeconds = 8f;   // how long to stand in a spot
        private const string StakeBlock = "coneConstruction";

        internal struct LayoutInfo
        {
            public Plan Plan;
            public float X0, Z0, X1, Z1, Width, Length, Heading, Fraction;
            public string Label { get { return Plan.Name; } }
        }

        private sealed class State
        {
            public string Key = "";                       // the end points and width the reads below are for
            public HashSet<long> Read = new HashSet<long>();   // site cells read
            public HashSet<int> Done = new HashSet<int>();     // spots stood in
            public HashSet<int> Staked = new HashSet<int>();   // stakes laid (two for each spot: 2 n and 2 n + 1)
            public List<int[]> Cones = new List<int[]>();      // where each cone stands (x, y, z), so it can be picked up again
            public List<long> Cells;                      // the site's cells
            public List<float[]> Spots;
        }

        private static readonly List<int[]> orphans = new List<int[]>(); // cones of plans that were moved or deleted, waiting for their ground to load so they can be picked up
        private static Dictionary<string, State> states;
        private static string loadedFrom;
        private static bool dirty;
        private static float nextRead;

        /// <summary>The spot the player is standing in now (for the map's read-out), or empty.</summary>
        public static string StandingText { get { return GateMarkers.SpotStanding; } }

        private static string PathFor()
        {
            return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.runwayreads.txt");
        }

        private static Dictionary<string, State> All()
        {
            var path = PathFor();
            if (states != null && loadedFrom == path)
            {
                return states;
            }

            states = new Dictionary<string, State>();
            loadedFrom = path;
            try
            {
                if (File.Exists(path))
                {
                    orphans.Clear();
                    foreach (var line in File.ReadAllLines(path))
                    {
                        if (line.StartsWith("#"))
                        {
                            orphans.AddRange(ParseCones(line.Substring(1).Trim()));
                            continue;
                        }

                        var f = line.Split(' ');
                        if (f.Length < 5)
                        {
                            continue;
                        }

                        var st = new State { Key = f[1] };
                        foreach (var c in Items(f[2]))
                        {
                            var xz = c.Split(':');
                            st.Read.Add(LayoutMath.Key(int.Parse(xz[0], CultureInfo.InvariantCulture), int.Parse(xz[1], CultureInfo.InvariantCulture)));
                        }

                        foreach (var d in Items(f[3]))
                        {
                            st.Done.Add(int.Parse(d, CultureInfo.InvariantCulture));
                        }

                        foreach (var d in Items(f[4]))
                        {
                            st.Staked.Add(int.Parse(d, CultureInfo.InvariantCulture));
                        }

                        if (f.Length > 5)
                        {
                            st.Cones.AddRange(ParseCones(f[5]));
                        }

                        states[f[0]] = st;
                    }
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not read the runway reads file: {e.Message}");
            }

            return states;
        }

        private static List<int[]> ParseCones(string field)
        {
            var list = new List<int[]>();
            foreach (var c in Items(field))
            {
                var v = c.Split(':');
                int x, y, z;
                if (v.Length == 3 && int.TryParse(v[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x) && int.TryParse(v[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out y) && int.TryParse(v[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out z))
                {
                    list.Add(new[] { x, y, z });
                }
            }

            return list;
        }

        private static string ConesText(List<int[]> cones)
        {
            var items = new List<string>();
            foreach (var c in cones)
            {
                items.Add(c[0] + ":" + c[1] + ":" + c[2]);
            }

            return Join(items);
        }

        private static IEnumerable<string> Items(string field)
        {
            return field == "-" || field.Length == 0 ? new string[0] : field.Split(',');
        }

        private static string Join(IEnumerable<string> items)
        {
            var text = string.Join(",", new List<string>(items).ToArray());
            return text.Length == 0 ? "-" : text;
        }

        private static void Save()
        {
            try
            {
                var lines = new List<string>();
                foreach (var kv in All())
                {
                    var cells = new List<string>();
                    foreach (var k in kv.Value.Read)
                    {
                        cells.Add((int)(k >> 32) + ":" + (int)(k & 0xFFFFFFFFL));
                    }

                    var done = new List<string>();
                    foreach (var d in kv.Value.Done)
                    {
                        done.Add(d.ToString(CultureInfo.InvariantCulture));
                    }

                    var staked = new List<string>();
                    foreach (var d in kv.Value.Staked)
                    {
                        staked.Add(d.ToString(CultureInfo.InvariantCulture));
                    }

                    lines.Add(kv.Key + " " + kv.Value.Key + " " + Join(cells) + " " + Join(done) + " " + Join(staked) + " " + ConesText(kv.Value.Cones));
                }

                if (orphans.Count > 0)
                {
                    lines.Add("# " + ConesText(orphans));
                }

                File.WriteAllLines(PathFor(), lines.ToArray());
                dirty = false;
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not save the runway reads file: {e.Message}");
            }
        }

        private static float Width(Plan p)
        {
            return p.Width > 0f ? p.Width : Runway.DefaultWidth;
        }

        /// <summary>What has been read for this plan; started again (and the site and spots worked out) when its end points or width have moved.</summary>
        private static State Of(Plan p)
        {
            var key = p.Start.x + "," + p.Start.z + "," + p.End.x + "," + p.End.z + "," + Width(p).ToString("0.##", CultureInfo.InvariantCulture);
            State st;
            if (!All().TryGetValue(p.Id, out st) || st.Key != key)
            {
                if (st != null)
                {
                    orphans.AddRange(st.Cones); // an end was moved: the old stakes are no longer on the strip
                }

                st = new State { Key = key };
                All()[p.Id] = st;
                dirty = true;
            }

            if (st.Cells == null)
            {
                st.Cells = LayoutMath.SiteCells(p.Start.x + 0.5f, p.Start.z + 0.5f, p.End.x + 0.5f, p.End.z + 0.5f, Width(p));
                st.Spots = LayoutMath.Spots(p.Start.x + 0.5f, p.Start.z + 0.5f, p.End.x + 0.5f, p.End.z + 0.5f);
            }

            return st;
        }

        /// <summary>Whether this plan is a runway that is laid out and not built yet.</summary>
        public static bool Open(Plan p)
        {
            return p != null && p.IsRunway && p.HasEnd && p.Status != "built";
        }

        public static LayoutInfo Info(Plan p)
        {
            float heading, length;
            LayoutMath.Geometry(p.Start.x + 0.5f, p.Start.z + 0.5f, p.End.x + 0.5f, p.End.z + 0.5f, out heading, out length);
            var st = Of(p);
            return new LayoutInfo
            {
                Plan = p, X0 = p.Start.x + 0.5f, Z0 = p.Start.z + 0.5f, X1 = p.End.x + 0.5f, Z1 = p.End.z + 0.5f, Width = Width(p), Length = length, Heading = heading,
                Fraction = LayoutMath.Fraction(st.Cells, k => st.Read.Contains(k))
            };
        }

        /// <summary>The runway plans laid out and not built yet.</summary>
        public static List<LayoutInfo> List()
        {
            var list = new List<LayoutInfo>();
            foreach (var p in ProjectRecords.AllPlans)
            {
                if (Open(p))
                {
                    list.Add(Info(p));
                }
            }

            return list;
        }

        /// <summary>Whether a cell (8 x 8 blocks, by cell numbers) of the plan's site has been read, for drawing its outline solid or dashed.</summary>
        public static bool CellRead(Plan p, int gx, int gz)
        {
            return Of(p).Read.Contains(LayoutMath.Key(gx, gz));
        }

        /// <summary>The plan's survey spots: where, and whether each has been stood in.</summary>
        public static List<KeyValuePair<Vector2, bool>> SpotsOf(Plan p)
        {
            var st = Of(p);
            var list = new List<KeyValuePair<Vector2, bool>>();
            for (var i = 0; i < st.Spots.Count; i++)
            {
                list.Add(new KeyValuePair<Vector2, bool>(new Vector2(st.Spots[i][0], st.Spots[i][1]), st.Done.Contains(i)));
            }

            return list;
        }

        /// <summary>Null when a runway between these points is allowed, else what is wrong (the length only: any ground will do to lay it out).</summary>
        public static string Problem(Vector3i start, Vector3i end)
        {
            float heading, length;
            LayoutMath.Geometry(start.x + 0.5f, start.z + 0.5f, end.x + 0.5f, end.z + 0.5f, out heading, out length);
            var problem = LayoutMath.LengthProblem(length);
            return problem == null ? null : "The runway is " + length.ToString("0") + " m long, " + problem + " (30 to 1000 m).";
        }

        // ---- the build ----

        private static Plan pending;
        private static float pendingUntil, pendingNext;
        private static readonly List<ChunkManager.ChunkObserver> holders = new List<ChunkManager.ChunkObserver>();

        /// <summary>The build step: only when every cell of the site has been read. It asks the game to load the whole site (it is longer than what loads round you) and builds as soon as it is in, for up to three minutes; the plan is marked built.</summary>
        public static string Build(Plan p)
        {
            if (!Open(p))
            {
                return p != null && p.Status == "built" ? p.Name + " is built already." : "That is not a runway with both ends placed.";
            }

            var info = Info(p);
            if (info.Fraction < 1f)
            {
                var msg = p.Name + " is " + Mathf.FloorToInt(info.Fraction * 100f) + " % read. Stand in the markers, or survey it with the drone, first.";
                Tbm.Log.Out("Runway build of " + p.Name + " refused: " + msg);
                return msg;
            }

            var site = RunwaySite.Check(info.X0, info.Z0, info.X1, info.Z1, info.Width, 0f);
            if (site.Problem != null)
            {
                var msg = p.Name + " cannot be built: " + site.Problem + " They are marked on the map and in the world. Move the runway or clear them (trees are not the problem; buildings, poles and signs are).";
                Tbm.Log.Out("Runway build of " + p.Name + " refused: " + site.Problem);
                return msg;
            }

            Release();
            var spots = LayoutMath.Spots(info.X0, info.Z0, info.X1, info.Z1);
            for (var i = 0; i < spots.Count; i += 2)
            {
                holders.Add(GameManager.Instance.AddChunkObserver(new Vector3(spots[i][0], 64f, spots[i][1]), false, 4, -1));
            }

            holders.Add(GameManager.Instance.AddChunkObserver(new Vector3(spots[spots.Count - 1][0], 64f, spots[spots.Count - 1][1]), false, 4, -1));
            pending = p;
            pendingUntil = Time.time + 180f;
            pendingNext = Time.time + 3f;
            Tbm.Log.Out("Runway build of " + p.Name + " asked: loading the site, " + holders.Count + " chunk holders");
            return "Loading the ground of " + p.Name + ". It is built as soon as it is all in (up to three minutes: stay within sight of it).";
        }

        private static readonly HashSet<long> siteLoaded = new HashSet<long>();
        private static float siteLoadedFraction;

        /// <summary>Whether this plan's build is waiting for the ground to load (it builds as soon as all of it is in).</summary>
        public static bool Building(Plan p)
        {
            return pending != null && p != null && pending.Id == p.Id;
        }

        /// <summary>How much of the site has loaded while the build waits, 0 to 1.</summary>
        public static float LoadedFraction { get { return siteLoadedFraction; } }

        /// <summary>Whether a cell (8 x 8 blocks, by cell numbers) of the site being built has loaded.</summary>
        public static bool CellLoaded(int gx, int gz)
        {
            return siteLoaded.Contains(LayoutMath.Key(gx, gz));
        }

        private static void CountLoaded(Plan p, World world)
        {
            var st = Of(p);
            siteLoaded.Clear();
            foreach (var key in st.Cells)
            {
                int x = ((int)(key >> 32) << 3) + 4, z = ((int)(key & 0xFFFFFFFFL) << 3) + 4;
                if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) != null)
                {
                    siteLoaded.Add(key);
                }
            }

            siteLoadedFraction = st.Cells.Count == 0 ? 0f : (float)siteLoaded.Count / st.Cells.Count;
        }

        private static void Release()
        {
            if (holders.Count > 0 && GameManager.Instance != null)
            {
                foreach (var h in holders)
                {
                    GameManager.Instance.RemoveChunkObserver(h);
                }
            }

            holders.Clear();
        }

        private static void Tell(string text)
        {
            Tbm.Log.Out("Runway: " + text);
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() as EntityPlayerLocal : null;
            if (me != null)
            {
                GameManager.ShowTooltip(me, text);
            }
        }

        private static bool Matches(Plan p, float x, float z)
        {
            var dx = p.Start.x + 0.5f - x;
            var dz = p.Start.z + 0.5f - z;
            return dx * dx + dz * dz <= 9f; // the strip starts at the plan's START
        }

        /// <summary>The number of the built strip this plan made, or -1 when it has none.</summary>
        public static int StripOf(Plan p)
        {
            foreach (var s in Runway.List())
            {
                if (Matches(p, s.X, s.Z))
                {
                    return s.Id;
                }
            }

            return -1;
        }

        /// <summary>A strip starting at x, z was undone: the built plan that made it is a draft again (what was read is kept).</summary>
        public static void StripGone(float x, float z)
        {
            foreach (var p in ProjectRecords.AllPlans)
            {
                if (p.IsRunway && p.Status == "built" && Matches(p, x, z))
                {
                    ProjectRecords.ReopenPlan(p);
                }
            }
        }

        private static void TryPending()
        {
            if (pending == null || Time.time < pendingNext)
            {
                return;
            }

            pendingNext = Time.time + 3f;
            var p = pending;
            if (!Open(p))
            {
                pending = null;
                Release();
                return;
            }

            var info = Info(p);
            var w = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (w != null)
            {
                CountLoaded(p, w);
            }

            var made = Runway.BuildBetween(info.X0, info.Z0, info.X1, info.Z1, info.Width);
            var waiting = made.Contains("not loaded");
            if (waiting && Time.time < pendingUntil)
            {
                return;
            }

            pending = null;
            siteLoaded.Clear();
            siteLoadedFraction = 0f;
            Release();
            if (made.StartsWith("Runway #"))
            {
                var st = Of(p);
                orphans.AddRange(st.Cones); // the strip is there now: the cones outlining it are picked up
                st.Cones.Clear();
                st.Staked.Clear(); // so a reopened plan (strip undone) lays its outline again
                dirty = true;
                ProjectRecords.MarkPlanBuilt(p);
            }

            Tell(waiting ? p.Name + " could not be built: the ground did not all load in time. " + made : made);
        }

        // ---- reading: standing in the spots, the survey flight, the stakes ----

        /// <summary>A survey spot of this plan has been stood in for long enough (called by the marker).</summary>
        internal static void SpotRead(string planId, int spot)
        {
            var p = ProjectRecords.AllPlans.Find(x => x.Id == planId);
            if (Open(p) && spot >= 0 && spot < Of(p).Spots.Count && !Of(p).Done.Contains(spot))
            {
                Complete(p, Of(p), spot);
            }
        }

        private static void Complete(Plan p, State st, int spot)
        {
            st.Done.Add(spot);
            foreach (var k in LayoutMath.CellsWithin(st.Cells, st.Spots[spot][0], st.Spots[spot][1], LayoutMath.ReadRadius))
            {
                st.Read.Add(k);
            }

            dirty = true;
            nextRead = 0f;
            var info = Info(p);
            Tell(p.Name + ": spot " + (spot + 1) + " of " + st.Spots.Count + " read (" + Mathf.FloorToInt(info.Fraction * 100f) + " %)" + (info.Fraction >= 1f ? ". All read: right click the runway on the map and choose Build it." : ""));
        }

        /// <summary>Every two seconds: the survey on show for a runway plan gives its ground to the cells here; stakes are laid for the spots read; the markers follow; a waiting build is tried.</summary>
        public static void Tick()
        {
            TryPending();
            if (Time.time < nextRead)
            {
                return;
            }

            nextRead = Time.time + 2f;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            var live = new HashSet<string>();
            foreach (var p in ProjectRecords.AllPlans)
            {
                live.Add(p.Id);
                if (!Open(p))
                {
                    continue;
                }

                // a runway the drones built records the strip but not the plan: a plan whose strip stands is built
                var dx = p.End.x - p.Start.x;
                var dz = p.End.z - p.Start.z;
                var length = Mathf.Sqrt((float)dx * dx + (float)dz * dz);
                if (Runway.List().Exists(s => Matches(p, s.X, s.Z) && Mathf.Abs(s.Length - length) < 3f))
                {
                    ProjectRecords.MarkPlanBuilt(p);
                    Tbm.Log.Out($"Runway plan {p.Name}: its strip stands, recorded as built");
                    continue;
                }

                var st = Of(p);
                if (Survey.Has && Survey.HasFor(p))
                {
                    int h;
                    foreach (var key in st.Cells)
                    {
                        if (!st.Read.Contains(key) && Survey.GroundAt((int)(key >> 32) << 3, (int)(key & 0xFFFFFFFFL) << 3, out h))
                        {
                            st.Read.Add(key);
                            dirty = true;
                        }
                    }
                }

                if (st.Done.Count < st.Spots.Count && Info(p).Fraction >= 1f)
                {
                    // the survey flight (or the survey tool's stations) read all of it: no spot is left to stand in, and the stakes are laid for every spot
                    for (var i = 0; i < st.Spots.Count; i++)
                    {
                        st.Done.Add(i);
                    }

                    dirty = true;
                    Tell(p.Name + " is fully read. Right click the runway on the map and choose Build it.");
                }

                PlaceStakes(p, st, world);
            }

            foreach (var id in new List<string>(All().Keys))
            {
                if (!live.Contains(id))
                {
                    orphans.AddRange(All()[id].Cones); // the plan was deleted
                    All().Remove(id);
                    dirty = true;
                }
            }

            PickUpOrphans(world);
            SyncSpots(world);
            if (dirty)
            {
                Save();
            }
        }

        /// <summary>Takes up the cones left by plans that were moved or deleted, wherever their ground is loaded (the rest wait). Only a block that is still a construction cone is touched.</summary>
        private static void PickUpOrphans(World world)
        {
            if (orphans.Count == 0 || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            var changes = new List<BlockChangeInfo>();
            for (var i = orphans.Count - 1; i >= 0; i--)
            {
                var c = orphans[i];
                if (world.GetChunkFromWorldPos(new Vector3i(c[0], 64, c[2])) == null)
                {
                    continue;
                }

                var at = new Vector3i(c[0], c[1], c[2]);
                var here = world.GetBlock(at);
                if (!here.isair && here.Block != null && here.Block.GetBlockName() == StakeBlock)
                {
                    changes.Add(new BlockChangeInfo(at, BlockValue.Air, MarchingCubes.DensityAir));
                }

                orphans.RemoveAt(i);
                dirty = true;
            }

            if (changes.Count > 0)
            {
                GameManager.Instance.SetBlocksRPC(changes);
                Tbm.Log.Out("Runway: picked up " + changes.Count + " stake" + (changes.Count == 1 ? "" : "s") + " left by a moved or deleted plan");
            }
        }

        /// <summary>The free stakes: a construction cone on each edge of the strip abeam every spot read, laid when the ground there is loaded.</summary>
        private static void PlaceStakes(Plan p, State st, World world)
        {
            var cone = Block.GetBlockValue(StakeBlock);
            if (cone.isair || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            var changes = new List<BlockChangeInfo>();
            var laid = new List<int>();
            var width = Width(p);
            foreach (var spot in st.Done)
            {
                if (spot >= st.Spots.Count)
                {
                    continue;
                }

                var edges = LayoutMath.Stakes(p.Start.x + 0.5f, p.Start.z + 0.5f, p.End.x + 0.5f, p.End.z + 0.5f, width, st.Spots[spot][0], st.Spots[spot][1]);
                for (var side = 0; side < 2; side++)
                {
                    var id = spot * 2 + side;
                    if (st.Staked.Contains(id))
                    {
                        continue;
                    }

                    int x = Mathf.FloorToInt(edges[side * 2]), z = Mathf.FloorToInt(edges[side * 2 + 1]);
                    if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) == null)
                    {
                        continue;
                    }

                    int top;
                    var ground = Runway.SurfaceOf(world, x, z, out top);
                    if (ground < 0)
                    {
                        continue;
                    }

                    var at = new Vector3i(x, ground + 1, z);
                    var here = world.GetBlock(at);
                    if (here.isair || (here.Block.shape != null && !here.Block.shape.IsTerrain() && here.Block.GetBlockName() != StakeBlock))
                    {
                        changes.Add(new BlockChangeInfo(at, cone, MarchingCubes.DensityAir));
                        st.Cones.Add(new[] { at.x, at.y, at.z });
                    }

                    laid.Add(id);
                }
            }

            if (changes.Count > 0)
            {
                GameManager.Instance.SetBlocksRPC(changes);
            }

            foreach (var id in laid)
            {
                st.Staked.Add(id);
                dirty = true;
            }
        }
        /// <summary>The survey chain to show now: the unread spots of the plan on the map (when it is an open runway), drawn by <see cref="GateMarkers"/> exactly as the survey tool draws a plan's ground markers.</summary>
        private static void SyncSpots(World world)
        {
            var me = world.GetPrimaryPlayer();
            if (me == null)
            {
                return;
            }

            var wanted = new List<GateMarkers.SpotWant>();
            var p = ProjectRecords.ActivePlan;
            if (Open(p))
            {
                var st = Of(p);
                for (var i = 0; i < st.Spots.Count; i++)
                {
                    if (!st.Done.Contains(i))
                    {
                        wanted.Add(new GateMarkers.SpotWant { Plan = p.Id, Name = p.Name, Index = i, Count = st.Spots.Count, X = st.Spots[i][0], Z = st.Spots[i][1] });
                    }
                }
            }

            GateMarkers.SyncSpots(wanted, me.position);
        }
    }
}

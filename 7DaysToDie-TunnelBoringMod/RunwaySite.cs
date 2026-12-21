using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Checks a runway site for things the build cannot clear (buildings, poles, signs, billboards) the moment its two ends are placed, not when Build is pressed. The answer comes from what the
    /// mod has already seen: every chunk that has been loaded near the player has its structures remembered (kept in the save, so a walk, a survey flight or a drive is enough), and where a chunk
    /// was visited or surveyed but not scanned by us, the game's list of points of interest stands in. Chunks nowhere in that are called unchecked, never clear.
    /// </summary>
    internal static class RunwaySite
    {
        private struct Col
        {
            public int X, Z;          // the 2 x 2 block cell's corner
            public float Top, Stand;  // world y of its highest structure block and how far it stands above its ground
            public string Name;
        }

        private sealed class ChunkMem
        {
            public readonly List<Col> Cols = new List<Col>();
            public float Seen;        // realtime of the last scan (not saved: a loaded save counts as old)
        }

        public sealed class Report
        {
            public SiteMath.Frame Frame;
            public float Level;       // the strip's level the fans are measured from
            public readonly Dictionary<SiteMath.Zone, HashSet<long>> Chunks = new Dictionary<SiteMath.Zone, HashSet<long>>();
            public readonly HashSet<long> Unchecked = new HashSet<long>();
            public readonly HashSet<SiteMath.Zone> Blocked = new HashSet<SiteMath.Zone>();
            public List<SiteMath.Blocker> Blockers = new List<SiteMath.Blocker>();
            public float Made;

            public bool IsBlocked(SiteMath.Zone z)
            {
                return Blocked.Contains(z);
            }

            /// <summary>The share (0 to 1) of the chunks a zone touches that nothing has been seen of yet.</summary>
            public float UncheckedShare(SiteMath.Zone z)
            {
                HashSet<long> set;
                if (!Chunks.TryGetValue(z, out set) || set.Count == 0)
                {
                    return 0f;
                }

                var n = 0;
                foreach (var k in set)
                {
                    if (Unchecked.Contains(k))
                    {
                        n++;
                    }
                }

                return (float)n / set.Count;
            }

            /// <summary>Null when nothing blocks the runway, else which zones have trouble and with what.</summary>
            public string Problem
            {
                get
                {
                    if (Blockers.Count == 0)
                    {
                        return null;
                    }

                    var text = "";
                    var shown = 0;
                    foreach (var b in Blockers)
                    {
                        if (shown++ >= 3)
                        {
                            text += ", and " + (Blockers.Count - 3) + " more";
                            break;
                        }

                        text += (text == "" ? "" : ", ") + b.Name + " (" + b.Stand.ToString("0") + " m, " + SiteMath.Name(b.Zone) + (b.Poi ? ", a POI" : "") + ") at " + b.X.ToString("0") + " " + b.Z.ToString("0");
                    }

                    return Blockers.Count + " thing" + (Blockers.Count == 1 ? "" : "s") + " in the way that cannot be cleared: " + text + ".";
                }
            }

            /// <summary>One line on how much of the site has been checked.</summary>
            public string CoverageText
            {
                get
                {
                    var total = 0;
                    var open = 0;
                    var seen = new HashSet<long>();
                    foreach (var kv in Chunks)
                    {
                        foreach (var k in kv.Value)
                        {
                            if (seen.Add(k))
                            {
                                total++;
                                if (Unchecked.Contains(k))
                                {
                                    open++;
                                }
                            }
                        }
                    }

                    return open == 0 ? "All of the site checked." : (100 * (total - open) / Math.Max(total, 1)) + " % of the site checked; the rest has not been seen yet (walk, drive or fly over it).";
                }
            }
        }

        private static Dictionary<long, ChunkMem> mem = new Dictionary<long, ChunkMem>();
        private static string memPath;
        private static bool dirty;
        private static float nextSave;

        private static string PathFor()
        {
            return Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.structures.txt");
        }

        private static void EnsureLoaded()
        {
            string path;
            try
            {
                path = PathFor();
            }
            catch (Exception)
            {
                return;
            }

            if (path == memPath)
            {
                return;
            }

            memPath = path;
            mem = new Dictionary<long, ChunkMem>();
            reports.Clear();
            pois = null;
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var parts = line.Split(' ');
                    int cx, cz;
                    if (parts.Length < 2 || !int.TryParse(parts[0], out cx) || !int.TryParse(parts[1], out cz))
                    {
                        continue;
                    }

                    var m = new ChunkMem { Seen = -1000f };
                    for (var i = 2; i < parts.Length; i++)
                    {
                        var f = parts[i].Split(':');
                        int x, z;
                        float top, stand;
                        if (f.Length == 5 && int.TryParse(f[0], out x) && int.TryParse(f[1], out z) && float.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out top) && float.TryParse(f[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out stand))
                        {
                            m.Cols.Add(new Col { X = x, Z = z, Top = top, Stand = stand, Name = f[4] });
                        }
                    }

                    mem[LayoutMath.Key(cx, cz)] = m;
                }

                Tbm.Log.Out($"Structure memory: {mem.Count} chunks read from the save");
            }
            catch (Exception e)
            {
                Tbm.Log.Out("Structure memory could not be read: " + e.Message);
            }
        }

        private static void Save()
        {
            dirty = false;
            try
            {
                var sb = new StringBuilder();
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                foreach (var kv in mem)
                {
                    sb.Append((int)(kv.Key >> 32)).Append(' ').Append((int)(kv.Key & 0xFFFFFFFFL));
                    foreach (var c in kv.Value.Cols)
                    {
                        sb.Append(' ').Append(c.X).Append(':').Append(c.Z).Append(':').Append(c.Top.ToString("0.#", ci)).Append(':').Append(c.Stand.ToString("0.#", ci)).Append(':').Append(c.Name);
                    }

                    sb.Append('\n');
                }

                File.WriteAllText(memPath, sb.ToString());
            }
            catch (Exception e)
            {
                Tbm.Log.Out("Structure memory could not be saved: " + e.Message);
            }
        }

        // ---- reading chunks ----

        /// <summary>Reads the structures of a loaded chunk into memory: each 2 x 2 block cell keeps its highest thing that stands at least <see cref="SiteMath.MinStructure"/> above its ground and is neither tree, plant nor terrain. False when the chunk is not loaded (or not ready).</summary>
        private static bool Scan(World world, int cx, int cz)
        {
            var chunk = world.GetChunkSync(cx, cz) as Chunk;
            if (chunk == null || chunk.NeedsDecoration)
            {
                return false;
            }

            var m = new ChunkMem { Seen = Time.realtimeSinceStartup };
            for (var i = 0; i < 8; i++)
            {
                for (var j = 0; j < 8; j++)
                {
                    var best = new Col { Top = float.MinValue };
                    for (var a = 0; a < 2; a++)
                    {
                        for (var b = 0; b < 2; b++)
                        {
                            int x = cx * 16 + i * 2 + a, z = cz * 16 + j * 2 + b;
                            string name;
                            if (DroneAvoid.TopKind(world, x, z, out name) != 'S')
                            {
                                continue;
                            }

                            int top;
                            var ground = Runway.SurfaceOf(world, x, z, out top);
                            if (ground < 0 || top - ground < SiteMath.MinStructure)
                            {
                                continue;
                            }

                            var t = DroneAvoid.RealTop(world, x, z) + 1f;
                            if (t > best.Top)
                            {
                                best = new Col { X = cx * 16 + i * 2, Z = cz * 16 + j * 2, Top = t, Stand = t - ground - 1f, Name = string.IsNullOrEmpty(name) ? "structure" : name.Replace(' ', '_').Replace(':', '_') };
                            }
                        }
                    }

                    if (best.Top > float.MinValue)
                    {
                        m.Cols.Add(best);
                    }
                }
            }

            mem[LayoutMath.Key(cx, cz)] = m;
            dirty = true;
            return true;
        }

        private static readonly HashSet<long> interest = new HashSet<long>();
        private static float placingUntil;
        private static Report placingReport;

        /// <summary>Every two seconds (from <see cref="Runway.Tick"/>): reads loaded chunks that are new, or old and wanted (the chunks of laid-out runways and of the strip being placed are looked at again often, so a demolished building clears the alarm), within a few milliseconds; refreshes the reports and the in-game markers.</summary>
        public static void Tick()
        {
            EnsureLoaded();
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null || memPath == null)
            {
                return;
            }

            interest.Clear();
            foreach (var r in Sites())
            {
                foreach (var set in r.Chunks.Values)
                {
                    interest.UnionWith(set);
                }
            }

            if (placingReport != null && Time.realtimeSinceStartup < placingUntil)
            {
                foreach (var set in placingReport.Chunks.Values)
                {
                    interest.UnionWith(set);
                }
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var now = Time.realtimeSinceStartup;
            int pcx = Mathf.FloorToInt(me.position.x / 16f), pcz = Mathf.FloorToInt(me.position.z / 16f);
            var wanted = new List<long>();
            foreach (var k in interest)
            {
                ChunkMem m;
                if (!mem.TryGetValue(k, out m) || now - m.Seen > 10f)
                {
                    wanted.Add(k);
                }
            }

            for (var dx = -10; dx <= 10; dx++)
            {
                for (var dz = -10; dz <= 10; dz++)
                {
                    var k = LayoutMath.Key(pcx + dx, pcz + dz);
                    ChunkMem m;
                    if (!interest.Contains(k) && (!mem.TryGetValue(k, out m) || now - m.Seen > 300f))
                    {
                        wanted.Add(k);
                    }
                }
            }

            var scanned = 0;
            foreach (var k in wanted)
            {
                if (clock.ElapsedMilliseconds >= 8)
                {
                    break;
                }

                if (Scan(world, (int)(k >> 32), (int)(k & 0xFFFFFFFFL)))
                {
                    scanned++;
                }
            }

            if (dirty && now >= nextSave)
            {
                nextSave = now + 30f;
                Save();
            }

            SyncMarks(world);
        }

        // ---- the check ----

        private static readonly Dictionary<string, Report> reports = new Dictionary<string, Report>();
        private static List<PrefabInstance> pois;
        private static float poisAt;

        private static void LoadPois()
        {
            if (pois != null && Time.realtimeSinceStartup - poisAt < 120f)
            {
                return;
            }

            pois = new List<PrefabInstance>();
            poisAt = Time.realtimeSinceStartup;
            try
            {
                var deco = GameManager.Instance.GetDynamicPrefabDecorator();
                if (deco != null)
                {
                    deco.GetPOIPrefabs(pois);
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Out("POI list not read: " + e.Message);
            }
        }

        private static bool Visited(World world, long chunk)
        {
            var me = world.GetPrimaryPlayer();
            var db = me != null && me.ChunkObserver != null ? me.ChunkObserver.mapDatabase : null;
            int cx = (int)(chunk >> 32), cz = (int)(chunk & 0xFFFFFFFFL);
            return (db != null && db.Contains(WorldChunkCache.MakeChunkKey(cx, cz))) || (Survey.Has && Survey.IsCovered(cx * 16 + 8, cz * 16 + 8));
        }

        /// <summary>The check of a strip from (x0, z0) to (x1, z1): which zones have something in them that cannot be cleared, and which chunks of the site have not been seen. Kept for <paramref name="maxAge"/> seconds when asked again for the same strip.</summary>
        public static Report Check(float x0, float z0, float x1, float z1, float width, float maxAge = 1f)
        {
            EnsureLoaded();
            var key = Mathf.RoundToInt(x0 * 2f) + "," + Mathf.RoundToInt(z0 * 2f) + "," + Mathf.RoundToInt(x1 * 2f) + "," + Mathf.RoundToInt(z1 * 2f) + "," + Mathf.RoundToInt(width);
            Report old;
            if (reports.TryGetValue(key, out old) && Time.realtimeSinceStartup - old.Made < maxAge)
            {
                return old;
            }

            var world = GameManager.Instance.World;
            var f = SiteMath.MakeFrame(x0, z0, x1, z1, width);
            var rep = new Report { Frame = f, Made = Time.realtimeSinceStartup };
            foreach (var kv in SiteMath.ChunksOf(f))
            {
                rep.Chunks[kv.Key] = kv.Value;
            }

            rep.Level = world.GetHeightAt(x0, z0) + 0.5f;
            LoadPois();
            var hits = new List<SiteMath.Hit>();
            var all = new HashSet<long>();
            foreach (var set in rep.Chunks.Values)
            {
                all.UnionWith(set);
            }

            var fallback = new HashSet<long>();
            foreach (var k in all)
            {
                ChunkMem m;
                if (mem.TryGetValue(k, out m))
                {
                    foreach (var c in m.Cols)
                    {
                        Consider(rep, hits, c.X + 1f, c.Z + 1f, c.Top, c.Stand, c.Name, false);
                    }
                }
                else if (Visited(world, k))
                {
                    fallback.Add(k);
                }
                else
                {
                    rep.Unchecked.Add(k);
                }
            }

            if (fallback.Count > 0 && pois != null)
            {
                foreach (var p in pois)
                {
                    PoiHits(rep, hits, p, fallback);
                }
            }

            rep.Blockers = SiteMath.Cluster(hits);
            foreach (var b in rep.Blockers)
            {
                rep.Blocked.UnionWith(b.Zones);
            }

            if (reports.Count > 40)
            {
                reports.Clear();
            }

            reports[key] = rep;
            return rep;
        }

        private static void Consider(Report rep, List<SiteMath.Hit> hits, float x, float z, float top, float stand, string name, bool poi)
        {
            float outDist, edgeDist;
            var zone = SiteMath.Classify(rep.Frame, x, z, out outDist, out edgeDist);
            if (zone == SiteMath.Zone.None)
            {
                return;
            }

            var allowed = SiteMath.Allowed(rep.Frame, zone, outDist, edgeDist);
            var height = zone == SiteMath.Zone.FanStart || zone == SiteMath.Zone.FanEnd ? top - rep.Level : stand;
            if (zone == SiteMath.Zone.Strip || height > allowed)
            {
                hits.Add(new SiteMath.Hit { X = x, Z = z, Top = top, Stand = stand, Zone = zone, Name = name, Poi = poi });
            }
        }

        /// <summary>The points of interest that lie in chunks nothing of ours has scanned: their bounding boxes count as structures (the box is the whole lot, so this errs on the side of caution).</summary>
        private static void PoiHits(Report rep, List<SiteMath.Hit> hits, PrefabInstance p, HashSet<long> chunks)
        {
            var pos = p.boundingBoxPosition;
            var size = p.boundingBoxSize;
            var top = pos.y + size.y;
            var name = p.prefab != null && !string.IsNullOrEmpty(p.prefab.PrefabName) ? p.prefab.PrefabName : "poi";
            for (var x = pos.x; x < pos.x + size.x; x += 2)
            {
                for (var z = pos.z; z < pos.z + size.z; z += 2)
                {
                    if (chunks.Contains(LayoutMath.Key(x >> 4, z >> 4)))
                    {
                        Consider(rep, hits, x + 1f, z + 1f, top, size.y, name, true);
                    }
                }
            }
        }

        /// <summary>The check for the strip being placed on the map; also asks for its chunks to be read while the player is about.</summary>
        public static Report Placing(float x0, float z0, float x1, float z1, float width)
        {
            var r = Check(x0, z0, x1, z1, width, 0.25f);
            placingReport = r;
            placingUntil = Time.realtimeSinceStartup + 4f;
            return r;
        }

        /// <summary>The check of a built strip (its start to its far end).</summary>
        internal static Report Check(Runway.RunwayInfo rw, float maxAge = 1.5f)
        {
            var h = rw.Heading * Mathf.Deg2Rad;
            return Check(rw.X, rw.Z, rw.X + Mathf.Sin(h) * rw.Length, rw.Z + Mathf.Cos(h) * rw.Length, rw.Width, maxAge);
        }

        /// <summary>The reports of every runway: laid out and not built, and built.</summary>
        private static List<Report> Sites()
        {
            var list = new List<Report>();
            foreach (var lo in RunwayLayouts.List())
            {
                list.Add(Check(lo.X0, lo.Z0, lo.X1, lo.Z1, lo.Width, 1.5f));
            }

            foreach (var rw in Runway.List())
            {
                list.Add(Check(rw));
            }

            return list;
        }

        /// <summary>The airport plan whose obstructions are asked to be highlighted in the world (null: none). Set from the plan's menu on the terminal map.</summary>
        public static Plan HighlightPlan;

        /// <summary>The blockers to mark in the world: only those of the strip being placed, and of the plan asked to be highlighted. Everything else stays unmarked.</summary>
        private static List<SiteMath.Blocker> WorldBlockers()
        {
            var list = new List<SiteMath.Blocker>();
            if (placingReport != null && Time.realtimeSinceStartup < placingUntil)
            {
                list.AddRange(placingReport.Blockers);
            }

            var hp = HighlightPlan;
            if (hp != null)
            {
                foreach (var lo in RunwayLayouts.List())
                {
                    if (lo.Plan == hp)
                    {
                        list.AddRange(Check(lo.X0, lo.Z0, lo.X1, lo.Z1, lo.Width, 1.5f).Blockers);
                    }
                }

                var id = RunwayLayouts.StripOf(hp);
                foreach (var rw in Runway.List())
                {
                    if (rw.Id == id)
                    {
                        list.AddRange(Check(rw).Blockers);
                    }
                }
            }

            return list;
        }

        /// <summary>The blockers to show on the terminal map: those of every runway (laid out or built), and of the strip being placed.</summary>
        public static List<SiteMath.Blocker> MarkedBlockers()
        {
            var list = new List<SiteMath.Blocker>();
            foreach (var r in Sites())
            {
                list.AddRange(r.Blockers);
            }

            if (placingReport != null && Time.realtimeSinceStartup < placingUntil)
            {
                list.AddRange(placingReport.Blockers);
            }

            return list;
        }

        // ---- the yellow exclamation marks in the world ----

        private static readonly Dictionary<string, NavObject> marks = new Dictionary<string, NavObject>();

        /// <summary>The columns (x, z) that carry an obstruction marker now: where the lumberjack drones look for trees to clear first.</summary>
        public static List<Vector2i> MarkedColumns()
        {
            var list = new List<Vector2i>();
            foreach (var key in marks.Keys)
            {
                var p = key.Split('_');
                int x, z;
                if (p.Length == 2 && int.TryParse(p[0], out x) && int.TryParse(p[1], out z))
                {
                    list.Add(new Vector2i(x, z));
                }
            }

            return list;
        }
        private static NavObjectManager marksOwner;
        private const string MarkClass = "tbmBlocker";
        private const int MaxMarks = 40;

        private static void SyncMarks(World world)
        {
            var mgr = NavObjectManager.Instance;
            if (mgr != marksOwner)
            {
                marks.Clear();
                marksOwner = mgr;
            }

            if (mgr == null)
            {
                return;
            }

            var wanted = new Dictionary<string, SiteMath.Blocker>();
            foreach (var b in WorldBlockers())
            {
                if (wanted.Count >= MaxMarks)
                {
                    break;
                }

                wanted[Mathf.FloorToInt(b.X) + "_" + Mathf.FloorToInt(b.Z)] = b;
            }

            foreach (var key in new List<string>(marks.Keys))
            {
                if (!wanted.ContainsKey(key))
                {
                    mgr.UnRegisterNavObject(marks[key]);
                    marks.Remove(key);
                }
            }

            foreach (var kv in wanted)
            {
                if (!marks.ContainsKey(kv.Key))
                {
                    var b = kv.Value;
                    var nav = mgr.RegisterNavObject(MarkClass, new Vector3(b.X + 0.5f, b.Top + 2f, b.Z + 0.5f));
                    nav.name = "Runway blocker";
                    nav.IsActive = true;
                    marks[kv.Key] = nav;
                    Tbm.Log.Out($"Runway blocker marked: {b.Name} {b.Stand:0} m{(b.Poi ? " (POI)" : "")} at {b.X:0} {b.Z:0}, in the {SiteMath.Name(b.Zone)}");
                }
            }
        }
    }
}

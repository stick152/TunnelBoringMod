using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The runway tool: levels a strip of ground in front of the player (cut where it is high, fill where it is low), clears what stands on and beside it, and paves it with the game's
    /// asphalt terrain block. Instant and free for now (a first slice: <c>tbm runway [length] [width]</c>), undone with <c>tbm runway undo</c> from a journal like the digger's.
    /// The autopilot reads the strips back (<see cref="TryGround"/>): the terrain generator's height, which it normally flies by, no longer holds where the ground was moved.
    /// </summary>
    internal static class Runway
    {
        private const string Fill = "terrDirt";
        private const string Paving = "terrAsphalt";
        internal const int JournalBase = 900000000; // runway journals share the undo journal's files, in a range of their own
        private const int Batch = 2000;
        public const float DefaultLength = 80f, DefaultWidth = 9f;

        private sealed class Strip
        {
            public int Id;
            public float X, Z, Heading, Length, Width;
            public string Name = "";  // the airport's name (the beacon), empty until it is named
            public bool Home;         // the airport flights come back to when they did not start from a runway; at most one
            public float Base, Slope; // the paving's level at the start (a cell index) and its rise per metre along the strip
            public int Level { get { return RunwayMath.LevelAt(Base, Slope, 0f); } }
        }

        private static string Label(Strip s)
        {
            return string.IsNullOrEmpty(s.Name) ? "Runway #" + s.Id : s.Name + " (#" + s.Id + ")";
        }

        /// <summary>A read-only copy of one strip, for the laptop and the map (they never touch <see cref="Strip"/> itself).</summary>
        internal struct RunwayInfo
        {
            public int Id;
            public string Label, Name;
            public float X, Z, Heading, Length, Width;
            public int Level;
            public bool Home;
        }

        /// <summary>Every strip of this save, as copies. Empty when there are none.</summary>
        internal static List<RunwayInfo> List()
        {
            var list = new List<RunwayInfo>();
            foreach (var s in All())
            {
                list.Add(new RunwayInfo
                {
                    Id = s.Id, Label = Label(s), Name = s.Name ?? "", X = s.X, Z = s.Z, Heading = s.Heading,
                    Length = s.Length, Width = s.Width, Level = s.Level, Home = s.Home
                });
            }

            return list;
        }

        private static List<Strip> strips;
        private static string loadedFrom;

        private static string PathFor()
        {
            return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.runways.txt");
        }

        private static readonly List<Strip> mirrored = new List<Strip>(); // a joined game: the server's strips, as last sent
        private static bool hasMirror;

        private static List<Strip> All()
        {
            if (Tbm.Joined)
            {
                return mirrored;
            }

            var path = PathFor();
            if (strips != null && loadedFrom == path)
            {
                return strips;
            }

            strips = new List<Strip>();
            loadedFrom = path;
            try
            {
                if (File.Exists(path))
                {
                    foreach (var line in File.ReadAllLines(path))
                    {
                        var strip = Parse(line);
                        if (strip != null)
                        {
                            strips.Add(strip);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not read the runways file: {e.Message}");
            }

            return strips;
        }

        private static Strip Parse(string line)
        {
            var f = line.Split(' ');
            if (f.Length < 7)
            {
                return null;
            }

            return new Strip
            {
                Id = int.Parse(f[0], CultureInfo.InvariantCulture),
                X = float.Parse(f[1], CultureInfo.InvariantCulture),
                Z = float.Parse(f[2], CultureInfo.InvariantCulture),
                Heading = float.Parse(f[3], CultureInfo.InvariantCulture),
                Length = float.Parse(f[4], CultureInfo.InvariantCulture),
                Width = float.Parse(f[5], CultureInfo.InvariantCulture),
                Base = float.Parse(f[6], CultureInfo.InvariantCulture),
                Slope = f.Length > 7 ? float.Parse(f[7], CultureInfo.InvariantCulture) : 0f,
                Home = f.Length > 8 && f[8] == "1",
                Name = f.Length > 9 ? Uri.UnescapeDataString(f[9]) : ""
            };
        }

        /// <summary>Every strip as a line of the runways file (also what a joined player is sent).</summary>
        internal static string[] Lines()
        {
            var lines = new List<string>();
            foreach (var s in All())
            {
                lines.Add(string.Join(" ", new[]
                {
                    s.Id.ToString(CultureInfo.InvariantCulture), s.X.ToString("0.##", CultureInfo.InvariantCulture), s.Z.ToString("0.##", CultureInfo.InvariantCulture),
                    s.Heading.ToString("0.##", CultureInfo.InvariantCulture), s.Length.ToString("0.##", CultureInfo.InvariantCulture), s.Width.ToString("0.##", CultureInfo.InvariantCulture),
                    s.Base.ToString("0.###", CultureInfo.InvariantCulture), s.Slope.ToString("0.#####", CultureInfo.InvariantCulture),
                    s.Home ? "1" : "0", Uri.EscapeDataString(s.Name ?? "")
                }));
            }

            return lines.ToArray();
        }

        /// <summary>The server's strips have arrived. One that is gone turns its plan back into a draft here too.</summary>
        internal static void Mirror(string[] lines)
        {
            var before = new List<Strip>(mirrored);
            mirrored.Clear();
            foreach (var line in lines)
            {
                var strip = Parse(line);
                if (strip != null)
                {
                    mirrored.Add(strip);
                }
            }

            if (hasMirror)
            {
                foreach (var old in before)
                {
                    if (mirrored.FindIndex(s => s.Id == old.Id) < 0)
                    {
                        RunwayLayouts.StripGone(old.X, old.Z);
                    }
                }
            }

            hasMirror = true;
            Tbm.Log.Out($"Runways from the server: {mirrored.Count}");
        }

        internal static void ClearMirror()
        {
            mirrored.Clear();
            hasMirror = false;
        }

        /// <summary>A joined player's order, run on the server.</summary>
        internal static string Ordered(List<string> words)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || words.Count < 2 || words.Count > 16)
            {
                return "The server could not read that order.";
            }

            switch (words[1])
            {
                case "home":
                case "name":
                    return Beacon(words[1], words);
                case "undo":
                    return words.Count > 2 ? Undo(world, words[2]) : "Which runway?";
                case "repair":
                    return words.Count > 2 ? Repair(world, words[2]) : "Which runway?";
                default:
                    return "The server does not take that runway order.";
            }
        }

        private static void Save()
        {
            if (Tbm.Joined)
            {
                return; // the server's file is the only one
            }

            try
            {
                File.WriteAllLines(PathFor(), Lines());
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not save the runways file: {e.Message}");
            }
        }

        /// <summary>The paved surface height at a point when it is on a runway (the terrain generator's own height there is the ground as it was before).</summary>
        public static bool TryGround(float x, float z, out float y)
        {
            y = 0f;
            var list = All();
            for (var i = 0; i < list.Count; i++)
            {
                var s = list[i];
                var r = s.Heading * Mathf.Deg2Rad;
                float ax = Mathf.Sin(r), az = Mathf.Cos(r);
                float dx = x - s.X, dz = z - s.Z;
                var along = dx * ax + dz * az;
                var across = dx * az - dz * ax;
                if (along >= 0f && along < s.Length && Mathf.Abs(across) <= s.Width / 2f)
                {
                    y = RunwayMath.LevelAt(s.Base, s.Slope, along) + 0.5f; // the generator's height reads about half a block over the top terrain cell
                    return true;
                }
            }

            return false;
        }

        /// <summary>One way of landing on a strip: the touchdown point, the heading to land on, the roll left after it, and the point on the extended centre line (the fix) to line up at before turning in.</summary>
        public struct Approach
        {
            public float TX, TZ, Heading, Roll, FixX, FixZ;
            public float SX, SZ, SHeading, Length; // the strip itself: its start, its heading and its length, for the circuit
            public bool FromStart;                 // this approach is from the strip's start end
            public float Displace;                 // how far in the touchdown point is moved past TouchMargin so the glide path clears the trees in this strip end's lane
        }

        /// <summary>
        /// The airport to fly back to: the departed one (<paramref name="departed"/>, the strip last stood on: the amber one on the compass), else the strip the flight started beside (within
        /// 150 m of any part of it), else the home airport, else the one nearest the aircraft. False when there are no runways.
        /// </summary>
        public static bool Airport(int departed, float startX, float startZ, float nowX, float nowZ, out RunwayInfo to)
        {
            to = default(RunwayInfo);
            var best = float.MaxValue;
            foreach (var s in List())
            {
                var r = s.Heading * Mathf.Deg2Rad;
                var cx = s.X + Mathf.Sin(r) * s.Length / 2f;
                var cz = s.Z + Mathf.Cos(r) * s.Length / 2f;
                var fromStart = RunwayMath.DistanceToStrip(s.X, s.Z, s.Heading, s.Length, startX, startZ);
                var fromNow = Mathf.Sqrt((cx - nowX) * (cx - nowX) + (cz - nowZ) * (cz - nowZ));
                var score = s.Id == departed ? -300000f : fromStart < 150f ? fromStart - 200000f : s.Home ? -100000f : fromNow;
                if (score < best)
                {
                    best = score;
                    to = s;
                }
            }

            return best < float.MaxValue;
        }

        public const float TouchMargin = 8f, FixDistance = 130f;

        /// <summary>The ways of landing on the runways (each strip from both ends) whose touchdown point is within <paramref name="within"/> metres of a point.</summary>
        public static List<Approach> Approaches(float x, float z, float within)
        {
            var found = new List<Approach>();
            foreach (var s in All())
            {
                for (var end = 0; end < 2; end++)
                {
                    var h = s.Heading + (end == 0 ? 0f : 180f);
                    var r = h * Mathf.Deg2Rad;
                    float dx = Mathf.Sin(r), dz = Mathf.Cos(r);
                    // along the strip's own heading the start is the near end; from the other end the strip is walked backwards
                    var displace = Displacement(s, end);
                    var along = end == 0 ? TouchMargin + displace : s.Length - TouchMargin - displace;
                    var sr = s.Heading * Mathf.Deg2Rad;
                    var tx = s.X + Mathf.Sin(sr) * along;
                    var tz = s.Z + Mathf.Cos(sr) * along;
                    if ((tx - x) * (tx - x) + (tz - z) * (tz - z) > within * within)
                    {
                        continue;
                    }

                    found.Add(new Approach { TX = tx, TZ = tz, Heading = h, Roll = s.Length - TouchMargin - displace, Displace = displace, FixX = tx - dx * FixDistance, FixZ = tz - dz * FixDistance, SX = s.X, SZ = s.Z, SHeading = s.Heading, Length = s.Length, FromStart = end == 0 });
                }
            }

            return found;
        }

        internal static int SurfaceOf(World world, int x, int z, out int top)
        {
            return Surface(world, x, z, out top);
        }

        /// <summary>The top terrain cell of a column (what the ground is, under plants, trees and the like) and the highest block of anything; -1 when the column is not loaded or has no terrain.</summary>
        private static int Surface(World world, int x, int z, out int top)
        {
            top = 0;
            if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) == null)
            {
                return -1;
            }

            top = world.GetHeight(x, z);
            for (var y = top; y > 0 && top - y < 80; y--)
            {
                var b = world.GetBlock(new Vector3i(x, y, z));
                if (!b.isair && b.Block.shape != null && b.Block.shape.IsTerrain())
                {
                    return y;
                }
            }

            return -1;
        }

        /// <summary>The trees, buildings and rises that poke through the lane past one end of a strip (end 0 the start end, 1 the far end), nearest the end first. <paramref name="unloaded"/> of <paramref name="total"/> columns were not loaded to read.</summary>
        private static List<ObstacleMath.Obstacle> ScanLane(World world, Strip s, int end, out int unloaded, out int total)
        {
            var h = s.Heading * Mathf.Deg2Rad;
            float fx = Mathf.Sin(h), fz = Mathf.Cos(h);
            var outX = end == 0 ? -fx : fx;
            var outZ = end == 0 ? -fz : fz;
            var ex = end == 0 ? s.X : s.X + fx * s.Length;
            var ez = end == 0 ? s.Z : s.Z + fz * s.Length;
            var level = RunwayMath.LevelAt(s.Base, s.Slope, end == 0 ? 0f : s.Length) + 0.5f; // the strip's surface at that end
            var cells = new List<ObstacleMath.Cell>();
            unloaded = 0;
            total = 0;
            for (var d = 0f; d <= ObstacleMath.LaneLength; d += 1f)
            {
                var half = ObstacleMath.HalfWidth(s.Width, d);
                for (var a = -half; a <= half; a += 1f)
                {
                    var x = ex + outX * d + outZ * a;
                    var z = ez + outZ * d - outX * a; // right of the way out: (z, -x)
                    total++;
                    if (world.GetChunkFromWorldPos(new Vector3i(Mathf.FloorToInt(x), 64, Mathf.FloorToInt(z))) == null)
                    {
                        unloaded++;
                        continue;
                    }

                    var height = DroneAvoid.RealTop(world, Mathf.FloorToInt(x), Mathf.FloorToInt(z)) + 1f - level;
                    char surface;
                    var ceiling = ObstacleMath.Ceiling(d, s.Length, out surface);
                    var limit = Mathf.Max(ceiling, ObstacleMath.Ignore);
                    if (height <= limit)
                    {
                        continue;
                    }

                    var stand = height - (world.GetHeightAt(x, z) - level);
                    var topName = "";
                    var kind = stand < 2f ? 'G' : DroneAvoid.TopKind(world, Mathf.FloorToInt(x), Mathf.FloorToInt(z), out topName);
                    cells.Add(new ObstacleMath.Cell { X = x, Z = z, Y = DroneAvoid.RealTop(world, Mathf.FloorToInt(x), Mathf.FloorToInt(z)) + 1f, Out = d, Across = a, Height = height, Stand = stand, Excess = height - ceiling, Surface = surface, Kind = kind, Name = topName });
                }
            }

            return ObstacleMath.Group(cells);
        }

        private static readonly Dictionary<int, float> displaced = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> displacedNext = new Dictionary<int, float>();

        /// <summary>How far in the touchdown point of a landing at one end of a strip is moved so the glide path clears the tall things in that lane (see <see cref="ObstacleMath.Displacement"/>): worked out from the lane scan, kept, and looked at again every minute (every 15 s while part of the lane is still loading in).</summary>
        private static float Displacement(Strip s, int end)
        {
            var key = s.Id * 2 + end;
            float value, next;
            displaced.TryGetValue(key, out value);
            displacedNext.TryGetValue(key, out next);
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || Time.time < next)
            {
                return value;
            }

            Watch(s);
            int unloaded, total;
            var found = ScanLane(world, s, end, out unloaded, out total);
            var now = ObstacleMath.Displacement(found);
            if (unloaded > 0)
            {
                now = Mathf.Max(now, value); // what is not loaded yet cannot take it back
            }

            displacedNext[key] = Time.time + (unloaded > 0 ? 15f : 60f);
            if (!displaced.ContainsKey(key) || Mathf.Abs(now - value) > 0.1f)
            {
                Tbm.Log.Out($"Runway {Label(s)}, {(end == 0 ? "start" : "far")} end: touchdown point moved {now:0} m in for the trees in the lane ({found.Count} things poke through it, {(100 * (total - unloaded)) / Mathf.Max(total, 1)} % of it loaded)");
            }

            displaced[key] = now;
            lanes[key] = found;
            return now;
        }

        public const float PatternStep = 1f;

        /// <summary>Every tree or building standing more than <see cref="ObstacleMath.SafeTree"/> above the strip anywhere in the pattern area (190 m before the start, 190 m past the end, 150 m to each side), one for each top. The lanes list what is in the way of a landing or take-off; this is everything the circuit could meet.</summary>
        private static List<ObstacleMath.Obstacle> ScanPattern(World world, Strip s, out int unloaded, out int total)
        {
            var h = s.Heading * Mathf.Deg2Rad;
            float fx = Mathf.Sin(h), fz = Mathf.Cos(h);
            var cells = new List<ObstacleMath.Cell>();
            unloaded = 0;
            total = 0;
            for (var along = -ObstacleMath.PatternBack; along <= s.Length + ObstacleMath.PatternBeyond; along += PatternStep)
            {
                var level = RunwayMath.LevelAt(s.Base, s.Slope, Mathf.Clamp(along, 0f, s.Length)) + 0.5f;
                for (var across = -ObstacleMath.PatternSide; across <= ObstacleMath.PatternSide; across += PatternStep)
                {
                    var x = s.X + fx * along + fz * across;
                    var z = s.Z + fz * along - fx * across;
                    total++;
                    int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
                    if (world.GetChunkFromWorldPos(new Vector3i(ix, 64, iz)) == null)
                    {
                        unloaded++;
                        continue;
                    }

                    var top = DroneAvoid.RealTop(world, ix, iz) + 1f;
                    var height = top - level;
                    if (height <= ObstacleMath.SafeTree)
                    {
                        continue;
                    }

                    var stand = height - (world.GetHeightAt(x, z) - level);
                    if (stand < ObstacleMath.MinTree)
                    {
                        continue; // rising ground, not a tree
                    }

                    string pName;
                    var pKind = DroneAvoid.TopKind(world, ix, iz, out pName);
                    if (pKind == 'G')
                    {
                        continue; // ground, not something to fell or mark
                    }

                    cells.Add(new ObstacleMath.Cell { X = x, Z = z, Y = top, Out = along, Across = across, Height = height, Stand = stand, Excess = height - ObstacleMath.SafeTree, Surface = 'P', Kind = pKind, Name = pName });
                }
            }

            return ObstacleMath.Group(cells);
        }

        /// <summary>Whether the thing is still there: the top of its column (or a neighbour within 2 m, a crown being a few blocks wide) still reaches within 2 m of where it was read. Checked every two seconds against the ground itself, not the minute-old scan, so a felled tree loses its marker as it falls. A column that is not loaded counts as still there.</summary>
        private static bool Standing(World world, ObstacleMath.Obstacle o)
        {
            int x = Mathf.FloorToInt(o.X), z = Mathf.FloorToInt(o.Z);
            if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) == null)
            {
                return true;
            }

            foreach (var d in new[] { new Vector2Int(0, 0), new Vector2Int(2, 0), new Vector2Int(-2, 0), new Vector2Int(0, 2), new Vector2Int(0, -2) })
            {
                if (DroneAvoid.RealTop(world, x + d.x, z + d.y) + 1f >= o.Y - 2f)
                {
                    return true;
                }
            }

            return false;
        }

        private static readonly Dictionary<int, List<ObstacleMath.Obstacle>> patterns = new Dictionary<int, List<ObstacleMath.Obstacle>>();
        private static readonly Dictionary<int, float> patternsNext = new Dictionary<int, float>();

        private static readonly Dictionary<int, List<ObstacleMath.Obstacle>> lanes = new Dictionary<int, List<ObstacleMath.Obstacle>>();
        private static readonly Dictionary<string, NavObject> marks = new Dictionary<string, NavObject>();
        private static NavObjectManager marksOwner;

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
        internal static bool MarkAll { get { return markAll; } }
        private static bool markAll; // console "tbm runway mark": every strip within 500 m; normally only the strip asked for on the terminal map
        private static float nextMarks;
        private const string MarkClass = "quest_resource"; // the tutorial's floating amber marker: on the screen at any distance, nothing on the map or the compass

        /// <summary>Keeps a floating marker over each tree or building standing in the lanes of the strips near the player (the scan's list, looked at again as it is rescanned: a felled tree loses its marker), twice a second at most. Strips far away are not scanned for this (it would hold their chunks loaded); their markers stay.</summary>
        private static void SyncMarks()
        {
            var mgr = NavObjectManager.Instance;
            if (mgr != marksOwner)
            {
                marks.Clear(); // a different world: the old markers went with it
                marksOwner = mgr;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (mgr == null || me == null)
            {
                return;
            }

            var wanted = new Dictionary<string, ObstacleMath.Obstacle>();
            var only = RunwaySite.HighlightPlan != null ? RunwayLayouts.StripOf(RunwaySite.HighlightPlan) : -1;
            if (markAll || only >= 0)
            {
                foreach (var s in All())
                {
                    if (!markAll && s.Id != only)
                    {
                        continue;
                    }

                    var r = s.Heading * Mathf.Deg2Rad;
                    var cx = s.X + Mathf.Sin(r) * s.Length / 2f;
                    var cz = s.Z + Mathf.Cos(r) * s.Length / 2f;
                    var near = (cx - me.position.x) * (cx - me.position.x) + (cz - me.position.z) * (cz - me.position.z) < 500f * 500f;
                    if (near)
                    {
                        Watch(s);
                        float next;
                        patternsNext.TryGetValue(s.Id, out next);
                        if (Time.time >= next)
                        {
                            int unl, tot;
                            var clock = System.Diagnostics.Stopwatch.StartNew();
                            var trees = ScanPattern(world, s, out unl, out tot);
                            clock.Stop();
                            patternsNext[s.Id] = Time.time + (unl > 0 ? 15f : 60f);
                            List<ObstacleMath.Obstacle> before;
                            if (!patterns.TryGetValue(s.Id, out before) || before.Count != trees.Count)
                            {
                                Tbm.Log.Out($"Runway {Label(s)}: {trees.Count} trees or buildings stand more than {ObstacleMath.SafeTree:0} m above it in the pattern area ({(100 * (tot - unl)) / Mathf.Max(tot, 1)} % of it loaded, scan took {clock.ElapsedMilliseconds} ms)");
                            }

                            patterns[s.Id] = trees;
                        }
                    }

                    List<ObstacleMath.Obstacle> inPattern;
                    if (patterns.TryGetValue(s.Id, out inPattern))
                    {
                        foreach (var o in inPattern)
                        {
                            if (Standing(world, o))
                            {
                                wanted[Mathf.FloorToInt(o.X) + "_" + Mathf.FloorToInt(o.Z)] = o;
                            }
                        }
                    }

                    for (var end = 0; end < 2; end++)
                    {
                        if (near)
                        {
                            Displacement(s, end); // keeps the lane scanned
                        }

                        List<ObstacleMath.Obstacle> list;
                        if (!lanes.TryGetValue(s.Id * 2 + end, out list))
                        {
                            continue;
                        }

                        foreach (var o in list)
                        {
                            if (o.Kind != 'G' && o.Stand >= ObstacleMath.MinTree && Standing(world, o))
                            {
                                wanted[Mathf.FloorToInt(o.X) + "_" + Mathf.FloorToInt(o.Z)] = o;
                            }
                        }
                    }
                }
            }

            foreach (var pos in Worksites.TreesToMark(world, me.position))
            {
                var top = DroneAvoid.RealTop(world, pos.x, pos.z) + 1f;
                wanted[pos.x + "_" + pos.z] = new ObstacleMath.Obstacle { X = pos.x, Z = pos.z, Y = top, Stand = top - pos.y, Kind = 'T' };
            }

            foreach (var key in new List<string>(marks.Keys))
            {
                if (!wanted.ContainsKey(key))
                {
                    mgr.UnRegisterNavObject(marks[key]);
                    marks.Remove(key);
                    Tbm.Log.Out($"Obstruction marker {key} removed: it is gone (or markers are off)");
                }
            }

            foreach (var kv in wanted)
            {
                if (!marks.ContainsKey(kv.Key))
                {
                    var o = kv.Value;
                    var nav = mgr.RegisterNavObject(MarkClass, new Vector3(o.X + 0.5f, o.Y + 0.5f, o.Z + 0.5f));
                    nav.name = "Obstruction";
                    nav.IsActive = true;
                    marks[kv.Key] = nav;
                    Tbm.Log.Out($"Marked {(o.Kind == 'S' ? "a STRUCTURE " + o.Name : "a tree")} ({o.Stand:0} m tall) at {o.X:0} {o.Z:0}, {o.Out:0} m out from a strip end");
                }
            }
        }

        private static readonly List<ChunkManager.ChunkObserver> watchers = new List<ChunkManager.ChunkObserver>();
        private static float watchUntil;

        /// <summary>Asks the game to load the ground of both lanes of a strip (the first run of the 13:19 scan could read only 53 % and 25 % of them: only chunks near the player are loaded), and keeps them for two minutes.</summary>
        private static void Watch(Strip s)
        {
            if (Tbm.Joined)
            {
                return; // the server decides what a joined game holds
            }

            if (watchers.Count > 0)
            {
                watchUntil = Time.time + 120f;
                return;
            }

            // the two lanes and the whole pattern area round the strip (both sides: the circuit is flown on whichever is clearer)
            var h = s.Heading * Mathf.Deg2Rad;
            float fx = Mathf.Sin(h), fz = Mathf.Cos(h);
            foreach (var along in new[] { -190f, -100f, s.Length / 2f, s.Length + 100f, s.Length + 190f })
            {
                foreach (var across in new[] { -100f, 0f, 100f })
                {
                    watchers.Add(GameManager.Instance.AddChunkObserver(new Vector3(s.X + fx * along + fz * across, 64f, s.Z + fz * along - fx * across), false, 6, -1));
                }
            }

            watchUntil = Time.time + 120f;
        }

        /// <summary>Every frame: lets go of the lanes' chunks when the two minutes are up.</summary>
        public static void Tick()
        {
            RunwayLoading.Tick();
            if (Time.time >= nextMarks)
            {
                nextMarks = Time.time + 2f;
                try
                {
                    RunwayLayouts.Tick();
                    RunwaySite.Tick();
                    SyncMarks();
                }
                catch (System.Exception e)
                {
                    Tbm.Log.Out("Obstruction markers: " + e.GetType().Name + " " + e.Message);
                    nextMarks = Time.time + 30f;
                }
            }

            if (watchers.Count > 0 && Time.time > watchUntil)
            {
                foreach (var w in watchers)
                {
                    GameManager.Instance.RemoveChunkObserver(w);
                }

                watchers.Clear();
            }
        }

        /// <summary>The report of <c>tbm runway profile [number]</c>: every 10 m along a strip, the paving's level and the top terrain cell now at seven places across it (the falloff's outer edge, the margin's, the strip's edge, the centre line and the same on the right), as heights relative to the paving. Zero is level with it. Also in the log.</summary>
        private static string Profile(World world, string which)
        {
            int id;
            var only = int.TryParse(which, out id);
            var text = "";
            foreach (var s in All())
            {
                if (only && s.Id != id)
                {
                    continue;
                }

                var h = s.Heading * Mathf.Deg2Rad;
                float ax = Mathf.Sin(h), az = Mathf.Cos(h), rx = az, rz = -ax;
                var offs = new[] { -(s.Width / 2f + RunwayMath.Margin + RunwayMath.FalloffWidth), -(s.Width / 2f + RunwayMath.Margin), -s.Width / 2f, 0f, s.Width / 2f, s.Width / 2f + RunwayMath.Margin, s.Width / 2f + RunwayMath.Margin + RunwayMath.FalloffWidth };
                var head = Label(s) + ": heights of the top terrain cell relative to the paving (0 = level), across at " + string.Join(" ", System.Array.ConvertAll(offs, o => o.ToString("0.#"))) + " m from the centre line (left of the heading first)";
                text += (text == "" ? "" : "\n") + head;
                Tbm.Log.Out("Runway profile: " + head);
                for (var along = -20f; along <= s.Length + 20f; along += 10f)
                {
                    var level = RunwayMath.LevelAt(s.Base, s.Slope, Mathf.Clamp(along, 0f, s.Length));
                    var line = along.ToString("0").PadLeft(4) + " m  paving y " + level + " :";
                    foreach (var o in offs)
                    {
                        int x = Mathf.FloorToInt(s.X + ax * along + rx * o), z = Mathf.FloorToInt(s.Z + az * along + rz * o);
                        int top;
                        var surf = Surface(world, x, z, out top);
                        line += " " + (surf < 0 ? "  ?" : (surf - level).ToString("+0;-0;0").PadLeft(3));
                    }

                    text += "\n" + line;
                    Tbm.Log.Out("Runway profile: " + line);
                }

                // the surface as it is drawn (a ray down onto the terrain mesh, so densities count, not only whole cells): metres over the paving's own surface, every 3 m across, every 20 m along; a tree or rock hit shows as a spike
                var fineHead = Label(s) + ": drawn surface minus the paving surface, metres, across from -24 to +24 m in 3 m steps (left of the heading first)";
                text += "\n" + fineHead;
                Tbm.Log.Out("Runway profile: " + fineHead);
                for (var along = 0f; along <= s.Length; along += 20f)
                {
                    var paveY = s.Base + s.Slope * along + 0.5f;
                    var fine = along.ToString("0").PadLeft(4) + " m :";
                    for (var o = -24f; o <= 24.01f; o += 3f)
                    {
                        float fx = s.X + ax * along + rx * o, fz = s.Z + az * along + rz * o;
                        if (world.GetChunkFromWorldPos(new Vector3i(Mathf.FloorToInt(fx), 64, Mathf.FloorToInt(fz))) == null)
                        {
                            fine += "    ?";
                            continue;
                        }

                        RaycastHit hit;
                        if (Physics.Raycast(new Vector3(fx, paveY + 40f, fz) - Origin.position, Vector3.down, out hit, 80f))
                        {
                            fine += " " + (hit.point.y + Origin.position.y - paveY).ToString("+0.0;-0.0;0.0").PadLeft(4);
                        }
                        else
                        {
                            fine += "    -";
                        }
                    }

                    text += "\n" + fine;
                    Tbm.Log.Out("Runway profile: " + fine);
                }
            }

            return text == "" ? "No such runway." : text;
        }

        /// <summary>The report of <c>tbm runway obstacles [number]</c>: what stands in the approach and departure lane past each end of each strip (or of one strip).</summary>
        private static string Obstacles(World world, string which)
        {
            var list = All();
            int id;
            var only = int.TryParse(which, out id);
            var text = "";
            foreach (var s in list)
            {
                if (only && s.Id != id)
                {
                    continue;
                }

                Watch(s);
                for (var end = 0; end < 2; end++)
                {
                    int unloaded, total;
                    var found = ScanLane(world, s, end, out unloaded, out total);
                    var inHeading = Mathf.Repeat(s.Heading + (end == 0 ? 0f : 180f), 360f);
                    var outHeading = Mathf.Repeat(inHeading + 180f, 360f);
                    text += (text == "" ? "" : "\n") + Label(s) + ", " + (end == 0 ? "start" : "far") + " end: landing on heading " + inHeading.ToString("0") + " comes in over this lane, taking off on heading " + outHeading.ToString("0") + " leaves over it. " +
                        "Lane " + ObstacleMath.LaneLength.ToString("0") + " m long, " + (100 * (total - unloaded) / Mathf.Max(total, 1)) + " % of it loaded to read" + (unloaded > 0 ? " (the rest is being loaded: run this again in half a minute)" : "") + ".";
                    if (found.Count == 0)
                    {
                        text += (unloaded == total ? " Nothing read: fly or walk nearer, the chunks are not loaded." : " Clear.");
                        continue;
                    }

                    var shown = 0;
                    foreach (var o in found)
                    {
                        if (shown++ >= 20)
                        {
                            text += "\n    ... and " + (found.Count - 20) + " more further out";
                            break;
                        }

                        var kind = o.Kind == 'G' || o.Stand < 2f ? "rising ground" : o.Kind == 'T' ? "tree " + o.Stand.ToString("0") + " m tall (can be felled)" : o.Kind == 'V' ? "plant " + o.Name + " (cleared with the trees)" : "STRUCTURE " + o.Stand.ToString("0") + " m tall, " + o.Name + " (cannot be felled)";
                        text += "\n    " + o.Out.ToString("0") + " m out, " + Mathf.Abs(o.Across).ToString("0") + " m " + (o.Across < 0f ? "left" : "right") + " of the line (looking out): " + o.Height.ToString("0.0") + " m over the strip, " + kind +
                            ", " + o.Excess.ToString("0.0") + " m through the " + (o.Surface == 'A' ? "approach" : "departure") + " surface, at " + o.X.ToString("0") + " " + o.Z.ToString("0");
                    }

                    var fixedCount = found.FindAll(q => q.Kind == 'S').Count;
                    text += "\n    " + found.Count + " obstacle" + (found.Count == 1 ? "" : "s") + " in this lane" + (fixedCount > 0 ? ", " + fixedCount + " of them structures that cannot be felled" : "") + ".";
                }
            }

            return text == "" ? "No such runway. tbm runway list shows them." : text;
        }

        public static string Command(List<string> p)
        {
            var world = GameManager.Instance.World;
            var player = world == null ? null : world.GetPrimaryPlayer();
            if (player == null)
            {
                return "No player.";
            }

            if (Tbm.Joined && p.Count > 1 && (p[1] == "home" || p[1] == "name" || (p.Count > 2 && (p[1] == "undo" || p[1] == "repair"))))
            {
                return SharedNet.OrderStrip(p);
            }

            // the markers are drawn by this game alone, so a joined player turns them on without the host
            var local = p.Count > 1 && (p[1].ToLowerInvariant() == "mark" || p[1].ToLowerInvariant() == "marks");
            if (!local && !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "The runway tool works on the host's world.";
            }

            var verb = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (verb == "between" && p.Count >= 6)
            {
                float bx0, bz0, bx1, bz1, bw = 9f;
                if (float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out bx0) && float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out bz0)
                    && float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out bx1) && float.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out bz1))
                {
                    if (p.Count > 6)
                    {
                        float.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out bw);
                    }

                    var bdx = bx1 - bx0;
                    var bdz = bz1 - bz0;
                    return RunwayLoading.Build(bx0, bz0, Mathf.Atan2(bdx, bdz) * Mathf.Rad2Deg, Mathf.Sqrt(bdx * bdx + bdz * bdz), () => BuildBetween(bx0, bz0, bx1, bz1, bw));
                }
            }

            if (verb == "rails" && p.Count >= 3)
            {
                RoadBuild.Rails = p[2] != "off";
                return "Guard rails along built roads are " + (RoadBuild.Rails ? "on (default)." : "off.");
            }

            if (verb == "hold" && p.Count >= 3)
            {
                RoadBuild.HoldEnabled = p[2] != "off";
                return "The stability check is " + (RoadBuild.HoldEnabled ? "held while cells are set (default)." : "NOT held while cells are set (a test setting).");
            }

            if (verb == "undo")
            {
                return Undo(world, p.Count > 2 ? p[2] : "");
            }

            if (verb == "repair")
            {
                return Repair(world, p.Count > 2 ? p[2] : "");
            }

            if (verb == "name" || verb == "home")
            {
                return Beacon(verb, p);
            }

            if (verb == "obstacles" || verb == "obstructions")
            {
                return Obstacles(world, p.Count > 2 ? p[2] : "");
            }

            if (verb == "profile")
            {
                return Profile(world, p.Count > 2 ? p[2] : "");
            }

            if (verb == "mark" || verb == "marks")
            {
                markAll = !(p.Count > 2 && p[2].ToLowerInvariant() == "off");
                nextMarks = 0f;
                return markAll ? "Obstruction markers on: a floating amber marker over each tree or building 5 m or taller standing in a strip's approach or departure lane, for strips within 500 m. It scans each minute, so a felled tree loses its marker. tbm runway mark off hides them again. They are off by default: the airport menu on the terminal map has Highlight obstructions for one airport." : "Obstruction markers off.";
            }

            if (verb == "list")
            {
                var list = All();
                if (list.Count == 0)
                {
                    return "No runways yet. tbm runway [length] [width] builds one in front of you.";
                }

                var text = "Runways:";
                foreach (var s in list)
                {
                    text += "\n  " + (s.Home ? "[HOME] " : "") + "#" + s.Id + (string.IsNullOrEmpty(s.Name) ? "" : " " + s.Name) + " from " + s.X.ToString("0") + " " + s.Z.ToString("0") + ", heading " + s.Heading.ToString("0") + ", " + s.Length.ToString("0") + " x " + s.Width.ToString("0") + " m, paved at y " + s.Level + " at the start, " + (s.Slope * 100f).ToString("0.0") + " % along it";
                }

                return text;
            }

            var carrier = player.AttachedToEntity;
            var at = carrier != null ? carrier.position : player.position;
            var heading = carrier != null ? carrier.transform.eulerAngles.y : player.rotation.y;

            if (verb == "probe")
            {
                int top;
                var surface = Surface(world, Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z), out top);
                float paved;
                var ph = world.GetHeight(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z));
                var pb = world.GetBlock(new Vector3i(Mathf.FloorToInt(at.x), ph, Mathf.FloorToInt(at.z)));
                var treeNote = " Highest block there: " + (pb.isair ? "air" : pb.Block.GetBlockName() + (pb.ischild ? " (child, parent " + pb.parenty + " y)" : "")) + " at y " + ph + "; counted to the model's top: " + DroneAvoid.RealTop(world, Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z)).ToString("0") + ".";
                // the cells themselves, top down: the height map can disagree with them
                int cx = Mathf.FloorToInt(at.x), cz = Mathf.FloorToInt(at.z);
                var cells = " Column (y block density):";
                for (var y = ph + 6; y >= ph - 6 && y > 0; y--)
                {
                    var cb = world.GetBlock(new Vector3i(cx, y, cz));
                    cells += " " + y + " " + (cb.isair ? "air" : cb.Block.GetBlockName()) + " " + world.GetDensity(cx, y, cz) + ";";
                }

                return "Here (" + at.x.ToString("0.0") + " " + at.z.ToString("0.0") + "): top terrain cell y " + surface + ", highest block y " + top + ", the generator's height " + world.GetHeightAt(at.x, at.z).ToString("0.00")
                    + (TryGround(at.x, at.z, out paved) ? ", on a runway (read as " + paved.ToString("0.0") + ")" : ", not on a runway") + ", you are at y " + at.y.ToString("0.0") + ". Heading " + heading.ToString("0") + "." + treeNote + cells;
            }

            float length = DefaultLength, width = DefaultWidth;
            if (verb != "" && (!float.TryParse(verb, NumberStyles.Float, CultureInfo.InvariantCulture, out length) || length < 30f || length > 1000f))
            {
                return "Usage: tbm runway [length 30-1000, default 80] [width 5-21, default 9] [most grade 0-3 percent, default 1.5; 0 is dead flat], tbm runway undo [number], tbm runway list, tbm runway obstacles [number], tbm runway mark [off], tbm runway probe, tbm runway name [number] text, tbm runway home [number].";
            }

            if (p.Count > 2 && (!float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out width) || width < 5f || width > 21f))
            {
                return "The width is 5 to 21 metres.";
            }

            float slopePercent = RunwayMath.DefaultSlope * 100f;
            if (p.Count > 3 && (!float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out slopePercent) || slopePercent < 0f || slopePercent > RunwayMath.MostSlope * 100f))
            {
                return "The most grade is 0 (dead flat) to " + (RunwayMath.MostSlope * 100f).ToString("0") + " percent.";
            }

            return RunwayLoading.Build(at.x, at.z, heading, length, () => Build(world, player, at.x, at.z, heading, length, width, slopePercent / 100f, RunwayMath.FalloffWidth));
        }

        /// <summary>The airport beacon: <c>tbm runway name [number] text</c> names a runway (the last one built when no number is given; "tbm runway name 2" with no text clears the name), <c>tbm runway home [number]</c> makes it the home airport (the one flights return to when they did not start from a runway).</summary>
        private static string Beacon(string verb, List<string> p)
        {
            var list = All();
            if (list.Count == 0)
            {
                return "No runways yet.";
            }

            var rest = p.GetRange(2, p.Count - 2);
            Strip target = list[list.Count - 1];
            int number;
            if (rest.Count > 0 && int.TryParse(rest[0], out number))
            {
                target = list.Find(s => s.Id == number);
                rest.RemoveAt(0);
                if (target == null)
                {
                    return "No runway #" + number + ".";
                }
            }

            if (verb == "home")
            {
                foreach (var s in list)
                {
                    s.Home = s == target;
                }

                Save();
                return Label(target) + " is the home airport now: flights that did not start from a runway come back here.";
            }

            var name = string.Join(" ", rest.ToArray()).Trim();
            if (name.Length > 40)
            {
                return "Keep the name to 40 characters.";
            }

            target.Name = name;
            Save();
            return name == "" ? "Runway #" + target.Id + " has no name now." : "Runway #" + target.Id + " is called " + name + ".";
        }

        /// <summary>Builds a strip from one point to another (the map's two clicks): the heading and length come from the points, the width is given. Refuses when the length is outside 30 to 1000 m or a structure (a building, pole, sign, billboard: things the tool will not clear) stands on the strip or in either lane; trees are cleared as always.</summary>
        internal static string BuildBetween(float x0, float z0, float x1, float z1, float width)
        {
            var world = GameManager.Instance.World;
            var player = world == null ? null : world.GetPrimaryPlayer();
            if (player == null)
            {
                return "No player.";
            }

            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "The runway tool works on the host's world.";
            }

            float dx = x1 - x0, dz = z1 - z0;
            var length = Mathf.Sqrt(dx * dx + dz * dz);
            if (length < 30f || length > 1000f)
            {
                return "The runway is " + length.ToString("0") + " m long: it has to be 30 to 1000 m.";
            }

            var heading = Mathf.Repeat(Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, 360f);
            var blocked = Blocked(world, x0, z0, heading, length, width);
            if (blocked != null)
            {
                return blocked;
            }

            return Build(world, player, x0, z0, heading, length, width, RunwayMath.DefaultSlope, RunwayMath.FalloffWidth);
        }

        /// <summary>What the tool will not clear, standing where a strip would go: structures on the strip and its 3 m margin, and in the approach and departure lanes beyond both ends (read against the ground at the start, as the paving level is not known yet). Null when there are none. Columns that are not loaded are not read: the build itself refuses those.</summary>
        private static string Blocked(World world, float sx, float sz, float heading, float length, float width)
        {
            var found = new Dictionary<string, int>();
            string first = null;
            foreach (var c in RunwayMath.Footprint(sx, sz, heading, length, width))
            {
                int top;
                var ground = Surface(world, c.X, c.Z, out top);
                if (ground < 0 || top - ground < 2)
                {
                    continue;
                }

                string name;
                if (DroneAvoid.TopKind(world, c.X, c.Z, out name) == 'S')
                {
                    int n;
                    found.TryGetValue(name, out n);
                    found[name] = n + 1;
                    first = first ?? c.X + " " + c.Z;
                }
            }

            var text = "";
            foreach (var kv in found)
            {
                text += (text == "" ? "" : ", ") + kv.Key + " (" + kv.Value + " columns)";
            }

            if (text != "")
            {
                Tbm.Log.Out($"Runway placement refused: structures at the site, first at {first}: {text}");
                return "A structure stands on the strip or within 3 m of it (first at " + first + "): " + text + ". The tool does not clear buildings, poles, signs or billboards. Move or shorten the strip.";
            }

            var probe = new Strip { Id = 0, X = sx, Z = sz, Heading = heading, Length = length, Width = width, Base = world.GetHeightAt(sx, sz), Slope = 0f };
            for (var end = 0; end < 2; end++)
            {
                int unloaded, total;
                foreach (var o in ScanLane(world, probe, end, out unloaded, out total))
                {
                    if (o.Kind == 'S' && o.Excess > 0f)
                    {
                        return "A structure stands in the " + (end == 0 ? "start" : "far") + " end's approach and departure lane, " + o.Out.ToString("0") + " m out at " + o.X.ToString("0") + " " + o.Z.ToString("0") + ": " + o.Name + ", " + o.Stand.ToString("0") + " m tall. It cannot be felled. Move or shorten the strip, or move that end.";
                    }
                }
            }

            return null;
        }

        /// <summary>A strip number a worksite has set aside for the runway it is building (its undo journal is kept under it); the magic builder skips it.</summary>
        internal static int Reserved;

        /// <summary>The number the next strip gets: one past the highest, and past the one a worksite holds.</summary>
        internal static int NextId()
        {
            var id = Math.Max(1, Reserved + 1);
            foreach (var s in All())
            {
                id = Math.Max(id, s.Id + 1);
            }

            return id;
        }

        /// <summary>Records a strip that a worksite built (its journal is already under <paramref name="id"/>), so the rest of the mod sees it: the plan reads as built, undo works.</summary>
        internal static void Register(int id, float x, float z, float heading, float length, float width, float baseLevel, float slope)
        {
            All().RemoveAll(s => s.Id == id);
            All().Add(new Strip { Id = id, X = x, Z = z, Heading = heading, Length = length, Width = width, Base = baseLevel, Slope = slope });
            Save();
            if (Reserved == id)
            {
                Reserved = 0;
            }
        }

        private static string Build(World world, EntityPlayer player, float sx, float sz, float heading, float length, float width, float maxSlope, float falloff = 0f)
        {
            var cols = RunwayMath.Footprint(sx, sz, heading, length, width, falloff);
            var surfaces = new Dictionary<long, int>();
            var tops = new Dictionary<long, int>();
            var onStrip = new List<int>();
            var stripAlong = new List<float>();
            int unloaded = 0, wet = 0;
            var farUnloaded = new List<RunwayMath.Column>(); // not loaded, out in the falloff: only matter if the falloff turns out to reach them
            foreach (var c in cols)
            {
                int top;
                var s = Surface(world, c.X, c.Z, out top);
                if (s < 0)
                {
                    if (falloff > 0f && !c.OnStrip && c.Dist > RunwayMath.Margin + 2f)
                    {
                        farUnloaded.Add(c);
                    }
                    else
                    {
                        unloaded++;
                    }

                    continue;
                }

                if (world.IsWater(new Vector3i(c.X, s + 1, c.Z)) || world.IsWater(new Vector3i(c.X, s, c.Z)))
                {
                    if (c.OnStrip)
                    {
                        wet++;
                    }
                }

                surfaces[Key(c.X, c.Z)] = s;
                tops[Key(c.X, c.Z)] = top;
                if (c.OnStrip)
                {
                    onStrip.Add(s);
                    stripAlong.Add(c.Along);
                }
            }

            if (unloaded > 0)
            {
                return "Part of the strip (" + unloaded + " columns) is not loaded: stand nearer, or aim along loaded ground.";
            }

            if (wet > 0)
            {
                return "Water on the strip (" + wet + " columns): pick dry ground.";
            }

            float baseLevel, slope;
            RunwayMath.Profile(stripAlong, onStrip, maxSlope, out baseLevel, out slope);
            var level = RunwayMath.LevelAt(baseLevel, slope, 0f);
            var deep = 0;
            foreach (var c in cols)
            {
                if (c.OnStrip && RunwayMath.TooDeep(surfaces[Key(c.X, c.Z)], RunwayMath.LevelAt(baseLevel, slope, c.Along)))
                {
                    deep++;
                }
            }

            if (deep > 0)
            {
                return "The ground is too uneven here: " + deep + " columns need more than " + RunwayMath.MaxCut + " blocks of cutting or filling to reach the paving (grade up to " + (maxSlope * 100f).ToString("0.0") + " %). Try another spot or heading, or allow more grade.";
            }

            // the falloff is as wide as the ground beside the strip needs for a gentle slope (12 to 40 m): how far off the paving's level it is at the margin's edge decides
            var natural = new Dictionary<long, float>(); // the ground's own height in each column, with its fraction (from the density of the top cell)
            foreach (var c in cols)
            {
                long k = Key(c.X, c.Z);
                if (surfaces.ContainsKey(k))
                {
                    natural[k] = NaturalHeight(world, c.X, c.Z, surfaces[k]);
                }
            }

            var fall = 0f;
            if (falloff > 0f)
            {
                var delta = 0f;
                foreach (var c in cols)
                {
                    float nat;
                    if (!c.OnStrip && c.Dist <= RunwayMath.Margin + 2f && natural.TryGetValue(Key(c.X, c.Z), out nat))
                    {
                        delta = Mathf.Max(delta, Mathf.Abs(RunwayMath.OnGrid(baseLevel + slope * c.Edge, slope) - nat));
                    }
                }

                fall = RunwayMath.FalloffFor(delta, falloff);
                cols = cols.FindAll(c => c.OnStrip || c.Dist <= RunwayMath.Margin + fall);
                var reach = 0;
                foreach (var c in farUnloaded)
                {
                    if (c.Dist <= RunwayMath.Margin + fall)
                    {
                        reach++;
                    }
                }

                if (reach > 0)
                {
                    return "Part of the strip's surroundings (" + reach + " columns, the ground beside it needs a falloff " + fall.ToString("0") + " m wide) is not loaded: stand nearer, or aim along loaded ground.";
                }

                Tbm.Log.Out($"Runway falloff: ground beside the strip is up to {delta:0.0} blocks off the paving, so the falloff is {fall:0} m wide ({RunwayMath.FalloffSlope * 100f:0} % average slope)");
            }

            var owner = GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(player.entityId);
            var dirt = Block.GetBlockValue(Fill);
            var asphalt = Block.GetBlockValue(Paving);
            if (dirt.isair || asphalt.isair)
            {
                return "The blocks " + Fill + " / " + Paving + " were not found in this game.";
            }

            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            int protectedCols = 0, cut = 0, filled = 0, cleared = 0;
            foreach (var c in cols)
            {
                var key = Key(c.X, c.Z);
                var surface = surfaces[key];
                var top = tops[key];
                var here = c.OnStrip ? RunwayMath.LevelAt(baseLevel, slope, c.Along) : 0; // the paving's top cell in this column
                var probe = new Vector3i(c.X, c.OnStrip ? here : surface + 1, c.Z);
                if (world.IsWithinTraderArea(probe) || (owner != null && !world.CanPlaceBlockAt(probe, owner)))
                {
                    if (c.OnStrip)
                    {
                        protectedCols++;
                    }

                    continue; // a column in a trader area or a land claim is left alone (on the strip itself that stops the whole job)
                }

                if (!c.OnStrip && fall > 0f)
                {
                    // the shoulder and falloff: the ground blends from the paving's height back to the natural height; structures, water and the like are left as they are
                    string standing;
                    if ((top - surface >= 2 && DroneAvoid.TopKind(world, c.X, c.Z, out standing) == 'S') || world.IsWater(new Vector3i(c.X, surface + 1, c.Z)) || world.IsWater(new Vector3i(c.X, surface, c.Z)))
                    {
                        continue;
                    }

                    var nat = natural[key];
                    var target = RunwayMath.FalloffSurface(nat, RunwayMath.OnGrid(baseLevel + slope * c.Edge, slope), c.Dist, fall);
                    int tcell;
                    sbyte topDensity, overDensity;
                    RunwayMath.Densities(target, out tcell, out topDensity, out overDensity);
                    if (Mathf.Abs(target - nat) >= 0.03f)
                    {
                        var topBlock = world.GetBlock(new Vector3i(c.X, surface, c.Z));
                        if (tcell > surface)
                        {
                            for (var y = surface; y < tcell; y++)
                            {
                                var fc = new Vector3i(c.X, y, c.Z);
                                changes[fc] = new BlockChangeInfo(fc, dirt, MarchingCubes.DensityTerrain);
                                if (y > surface)
                                {
                                    filled++;
                                }
                            }
                        }

                        var tc = new Vector3i(c.X, tcell, c.Z);
                        var keep = world.GetBlock(tc);
                        // the new top keeps the ground's own surface block (so the slope looks like the ground it blends into, not a patch of bare dirt)
                        var topValue = tcell > surface ? (topBlock.isair ? dirt : topBlock) : (keep.isair ? dirt : keep);
                        changes[tc] = new BlockChangeInfo(tc, topValue, topDensity);
                        var over = new Vector3i(c.X, tcell + 1, c.Z);
                        changes[over] = new BlockChangeInfo(over, BlockValue.Air, overDensity);
                        for (var y = tcell + 2; y <= Math.Max(top, surface); y++)
                        {
                            var cell = new Vector3i(c.X, y, c.Z);
                            if (!world.GetBlock(cell).isair)
                            {
                                changes[cell] = new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir);
                                if (y <= surface)
                                {
                                    cut++;
                                }
                                else
                                {
                                    cleared++;
                                }
                            }
                        }

                        continue;
                    }
                }

                if (!c.OnStrip)
                {
                    for (var y = surface + 1; y <= top; y++)
                    {
                        var cell = new Vector3i(c.X, y, c.Z);
                        var b = world.GetBlock(cell);
                        if (!b.isair && !(b.Block.shape != null && b.Block.shape.IsTerrain()))
                        {
                            changes[cell] = new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir);
                            cleared++;
                        }
                    }

                    continue;
                }

                int fillFrom, fillTo, clearFrom, clearTo;
                RunwayMath.Needs(surface, here, top, out fillFrom, out fillTo, out clearFrom, out clearTo);
                // the old top cell holds a part-filled density: fill from it, so no soft pocket is left under the paving
                for (var y = surface; surface < here && y <= fillTo; y++)
                {
                    if (y > surface)
                    {
                        filled++;
                    }

                    changes[new Vector3i(c.X, y, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, y, c.Z), dirt, MarchingCubes.DensityTerrain);
                }

                // the paving's top two cells carry the exact height (a smooth grade, not block steps)
                int paveCell;
                sbyte paveDensity, airDensity;
                RunwayMath.Densities(RunwayMath.OnGrid(baseLevel + slope * c.Along, slope), out paveCell, out paveDensity, out airDensity);
                changes[new Vector3i(c.X, here, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here, c.Z), asphalt, paveDensity);
                // the cell under it is paving too: where the surface sits low in the top cell, the mesh takes its texture from the cell below, and that was dirt (it showed as grass)
                changes[new Vector3i(c.X, here - 1, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here - 1, c.Z), asphalt, MarchingCubes.DensityTerrain);
                changes[new Vector3i(c.X, here + 1, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here + 1, c.Z), BlockValue.Air, airDensity);
                for (var y = clearFrom + 1; y <= clearTo; y++)
                {
                    var cell = new Vector3i(c.X, y, c.Z);
                    if (!world.GetBlock(cell).isair)
                    {
                        changes[cell] = new BlockChangeInfo(cell, BlockValue.Air, MarchingCubes.DensityAir);
                        if (y <= surface)
                        {
                            cut++;
                        }
                        else
                        {
                            cleared++;
                        }
                    }
                }
            }

            if (protectedCols > 0)
            {
                return "Part of the strip (" + protectedCols + " columns) is in a trader area or a land claim: nothing was changed.";
            }

            var id = NextId();
            var list = new List<BlockChangeInfo>(changes.Values);
            UndoJournal.Record(world, JournalBase + id, list);
            RoadBuild.Apply(list, "runway #" + id); // holds the game's stability check while the cells are set (see RoadBuild.Apply)
            UndoJournal.SaveDirty();
            All().Add(new Strip { Id = id, X = sx, Z = sz, Heading = heading, Length = length, Width = width, Base = baseLevel, Slope = slope });
            Save();
            Tbm.Log.Out($"Runway #{id}: {length:0} x {width:0} m from {sx:0} {sz:0}, heading {heading:0}, paved from y {level} at {slope * 100f:0.0} %; {filled} blocks filled, {cut} cut, {cleared} cleared, {list.Count} changed");
            return "Runway #" + id + " built: " + length.ToString("0") + " x " + width.ToString("0") + " m, paved from y " + level + " rising " + (slope * 100f).ToString("0.0") + " % along it (" + (RunwayMath.LevelAt(baseLevel, slope, length) - level) + " blocks over its length). " + filled + " blocks filled, " + cut + " cut, " + cleared + " cleared (trees and the like). tbm runway undo puts the ground back.";
        }

        /// <summary>The ground's own height in a column as <see cref="RunwayMath.Densities"/> takes it (the surface parameter): the top terrain cell plus how far into it the surface reaches, from the densities of that cell and the one over it, so that writing it back reproduces the same surface.</summary>
        internal static float NaturalHeight(World world, int x, int z, int surfaceCell)
        {
            return RunwayMath.SurfaceFrom(surfaceCell, world.GetDensity(x, surfaceCell, z), world.GetDensity(x, surfaceCell + 1, z));
        }

        private static long Key(int x, int z)
        {
            return ((long)x << 32) ^ (uint)z;
        }

        /// <summary>Undoes one built strip by its number (the map's "Undo the strip" row).</summary>
        internal static string UndoStrip(int id)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (Tbm.Joined)
            {
                return SharedNet.OrderStrip(new List<string> { "runway", "undo", id.ToString() });
            }

            return world == null ? "No world." : Undo(world, id.ToString());
        }

        /// <summary>Repairs one built strip by its number (the map's "Repair the surface" row).</summary>
        internal static string RepairStrip(int id)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (Tbm.Joined)
            {
                return SharedNet.OrderStrip(new List<string> { "runway", "repair", id.ToString() });
            }

            return world == null ? "No world." : Repair(world, id.ToString());
        }

        /// <summary>Sets every cell the build placed again (in the loaded ground), which also breaks the top soil of the strip's columns: a strip built before that was done shows grass through the paving.</summary>
        private static string Repair(World world, string which)
        {
            var list = All();
            int wanted;
            var target = int.TryParse(which, out wanted) ? list.Find(s => s.Id == wanted) : list.Count > 0 ? list[list.Count - 1] : null;
            if (target == null)
            {
                return "No runway" + (which.Length > 0 ? " #" + which : "") + " to repair.";
            }

            var fix = new List<BlockChangeInfo>();
            var unloaded = 0;
            foreach (var kv in UndoJournal.Get(JournalBase + target.Id))
            {
                if (world.GetChunkFromWorldPos(kv.Key) == null)
                {
                    unloaded++;
                    continue;
                }

                fix.Add(new BlockChangeInfo(kv.Key, new BlockValue(kv.Value.PlacedRaw), kv.Value.PlacedDensity));
            }

            fix.Sort((a, b) => a.blockValueRef.BlockPosition.y.CompareTo(b.blockValueRef.BlockPosition.y));
            RoadBuild.Apply(fix, "runway repair #" + target.Id);
            Tbm.Log.Out($"Runway #{target.Id} repaired: {fix.Count} cells set again, {unloaded} not loaded");
            return "Runway #" + target.Id + " repaired: " + fix.Count + " cells set again" + (unloaded > 0 ? ", " + unloaded + " not loaded (stand along the whole strip and repair again)" : "") + ".";
        }

        private static string Undo(World world, string which)
        {
            var list = All();
            if (list.Count == 0)
            {
                return "No runway to undo.";
            }

            Strip target = null;
            int wanted;
            if (int.TryParse(which, out wanted))
            {
                target = list.Find(s => s.Id == wanted);
            }
            else
            {
                target = list[list.Count - 1];
            }

            if (target == null)
            {
                return "No runway #" + which + ".";
            }

            var map = UndoJournal.Get(JournalBase + target.Id);
            var cells = new List<KeyValuePair<Vector3i, UndoJournal.Entry>>(map);
            cells.Sort((x, y) => x.Key.y.CompareTo(y.Key.y)); // bottom up: the ground comes back first, then what stood on it
            int restored = 0, changedSince = 0, unloaded = 0;
            var batch = new List<BlockChangeInfo>();
            var handled = new List<Vector3i>();
            string firstUnloaded = null;
            foreach (var kv in cells)
            {
                var pos = kv.Key;
                if (world.GetChunkFromWorldPos(pos) == null)
                {
                    unloaded++;
                    if (firstUnloaded == null)
                    {
                        firstUnloaded = pos.x + ", " + pos.z;
                    }

                    continue;
                }

                handled.Add(pos);
                if (world.GetBlock(pos).rawData != kv.Value.PlacedRaw)
                {
                    changedSince++;
                    continue;
                }

                var bv = new BlockValue(kv.Value.OldRaw);
                bv.damage = kv.Value.OldDamage;
                batch.Add(new BlockChangeInfo(pos, bv, kv.Value.OldDensity));
                restored++;
            }

            RoadBuild.Apply(batch, "runway undo #" + target.Id, false);

            if (unloaded > 0)
            {
                // part of the strip's ground is not loaded: what could be put back is put back and dropped from the journal, and the strip and the rest of the journal stay for the next try
                // (undoing it all at once, as this did, lost the journal of a strip whose ground was not near: 2026-12-17)
                foreach (var pos in handled)
                {
                    map.Remove(pos);
                }

                UndoJournal.MarkDirty(JournalBase + target.Id);
                UndoJournal.SaveDirty();
                Tbm.Log.Out($"Runway #{target.Id} undone in part: {restored} blocks restored, {changedSince} changed since, {unloaded} not loaded (kept)");
                return "Runway #" + target.Id + ": " + restored + " blocks put back, " + unloaded + " cells not loaded, so the strip stays. Go to " + firstUnloaded + " (or along the strip) and undo again.";
            }

            list.Remove(target);
            Save();
            UndoJournal.Discard(JournalBase + target.Id);
            RunwayLayouts.StripGone(target.X, target.Z); // its plan becomes a draft again, whichever way the strip was undone
            Tbm.Log.Out($"Runway #{target.Id} undone: {restored} blocks restored, {changedSince} changed since, {unloaded} not loaded");
            return "Runway #" + target.Id + " undone: " + restored + " blocks put back" + (changedSince > 0 ? ", " + changedSince + " left as they are (changed since)" : "") + (unloaded > 0 ? ", " + unloaded + " not loaded (left as they are)" : "") + ".";
        }
    }
}

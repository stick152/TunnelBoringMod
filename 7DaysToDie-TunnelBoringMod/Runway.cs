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
        private const int JournalBase = 900000000; // runway journals share the undo journal's files, in a range of their own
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

        private static List<Strip> strips;
        private static string loadedFrom;

        private static string PathFor()
        {
            return Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.runways.txt");
        }

        private static List<Strip> All()
        {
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
                        var f = line.Split(' ');
                        if (f.Length >= 7)
                        {
                            strips.Add(new Strip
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
                            });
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

        private static void Save()
        {
            try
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

                File.WriteAllLines(PathFor(), lines.ToArray());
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

        /// <summary>The airport to fly back to: the runway the flight started from (its middle within 150 m of <paramref name="startX"/>, <paramref name="startZ"/>), else the one nearest the aircraft. False when there are no runways.</summary>
        public static bool Airport(float startX, float startZ, float nowX, float nowZ, out float x, out float z, out string name)
        {
            x = z = 0f;
            name = "";
            var best = float.MaxValue;
            foreach (var s in All())
            {
                var r = s.Heading * Mathf.Deg2Rad;
                var cx = s.X + Mathf.Sin(r) * s.Length / 2f;
                var cz = s.Z + Mathf.Cos(r) * s.Length / 2f;
                var fromStart = Mathf.Sqrt((cx - startX) * (cx - startX) + (cz - startZ) * (cz - startZ));
                var fromNow = Mathf.Sqrt((cx - nowX) * (cx - nowX) + (cz - nowZ) * (cz - nowZ));
                var score = fromStart < 150f ? fromStart - 200000f : s.Home ? -100000f : fromNow; // the one it took off from wins, then the home airport, then the nearest
                if (score < best)
                {
                    best = score;
                    x = cx;
                    z = cz;
                    name = Label(s);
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
            for (var d = 0f; d <= ObstacleMath.LaneLength; d += 2f)
            {
                var half = ObstacleMath.HalfWidth(s.Width, d);
                for (var a = -half; a <= half; a += 2f)
                {
                    var x = ex + outX * d + outZ * a;
                    var z = ez + outZ * d - outX * a; // right of the way out: (z, -x)
                    total++;
                    if (world.GetChunkFromWorldPos(new Vector3i(Mathf.FloorToInt(x), 64, Mathf.FloorToInt(z))) == null)
                    {
                        unloaded++;
                        continue;
                    }

                    var height = world.GetHeight(Mathf.FloorToInt(x), Mathf.FloorToInt(z)) + 1f - level;
                    char surface;
                    var ceiling = ObstacleMath.Ceiling(d, s.Length, out surface);
                    var limit = Mathf.Max(ceiling, ObstacleMath.Ignore);
                    if (height <= limit)
                    {
                        continue;
                    }

                    var stand = height - (world.GetHeightAt(x, z) - level);
                    cells.Add(new ObstacleMath.Cell { X = x, Z = z, Out = d, Across = a, Height = height, Stand = stand, Excess = height - ceiling, Surface = surface });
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
            return now;
        }

        private static readonly List<ChunkManager.ChunkObserver> watchers = new List<ChunkManager.ChunkObserver>();
        private static float watchUntil;

        /// <summary>Asks the game to load the ground of both lanes of a strip (the first run of the 13:19 scan could read only 53 % and 25 % of them: only chunks near the player are loaded), and keeps them for two minutes.</summary>
        private static void Watch(Strip s)
        {
            if (watchers.Count > 0)
            {
                watchUntil = Time.time + 120f;
                return;
            }

            var h = s.Heading * Mathf.Deg2Rad;
            float fx = Mathf.Sin(h), fz = Mathf.Cos(h);
            for (var end = 0; end < 2; end++)
            {
                var ox = end == 0 ? -fx : fx;
                var oz = end == 0 ? -fz : fz;
                var ex = end == 0 ? s.X : s.X + fx * s.Length;
                var ez = end == 0 ? s.Z : s.Z + fz * s.Length;
                foreach (var d in new[] { 60f, 190f })
                {
                    watchers.Add(GameManager.Instance.AddChunkObserver(new Vector3(ex + ox * d, 64f, ez + oz * d), false, 6, -1));
                }
            }

            watchUntil = Time.time + 120f;
        }

        /// <summary>Every frame: lets go of the lanes' chunks when the two minutes are up.</summary>
        public static void Tick()
        {
            if (watchers.Count > 0 && Time.time > watchUntil)
            {
                foreach (var w in watchers)
                {
                    GameManager.Instance.RemoveChunkObserver(w);
                }

                watchers.Clear();
            }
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

                        var kind = o.Stand < 2f ? "rising ground" : "tree or building " + o.Stand.ToString("0") + " m tall";
                        text += "\n    " + o.Out.ToString("0") + " m out, " + Mathf.Abs(o.Across).ToString("0") + " m " + (o.Across < 0f ? "left" : "right") + " of the line (looking out): " + o.Height.ToString("0.0") + " m over the strip, " + kind +
                            ", " + o.Excess.ToString("0.0") + " m through the " + (o.Surface == 'A' ? "approach" : "departure") + " surface, at " + o.X.ToString("0") + " " + o.Z.ToString("0");
                    }

                    text += "\n    " + found.Count + " obstacle" + (found.Count == 1 ? "" : "s") + " in this lane.";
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

            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "The runway tool works on the host's world.";
            }

            var verb = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (verb == "undo")
            {
                return Undo(world, p.Count > 2 ? p[2] : "");
            }

            if (verb == "name" || verb == "home")
            {
                return Beacon(verb, p);
            }

            if (verb == "obstacles" || verb == "obstructions")
            {
                return Obstacles(world, p.Count > 2 ? p[2] : "");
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
                return "Here (" + at.x.ToString("0.0") + " " + at.z.ToString("0.0") + "): top terrain cell y " + surface + ", highest block y " + top + ", the generator's height " + world.GetHeightAt(at.x, at.z).ToString("0.00")
                    + (TryGround(at.x, at.z, out paved) ? ", on a runway (read as " + paved.ToString("0.0") + ")" : ", not on a runway") + ", you are at y " + at.y.ToString("0.0") + ". Heading " + heading.ToString("0") + ".";
            }

            float length = DefaultLength, width = DefaultWidth;
            if (verb != "" && (!float.TryParse(verb, NumberStyles.Float, CultureInfo.InvariantCulture, out length) || length < 30f || length > 200f))
            {
                return "Usage: tbm runway [length 30-200, default 80] [width 5-21, default 9] [most grade 0-3 percent, default 1.5; 0 is dead flat], tbm runway undo [number], tbm runway list, tbm runway obstacles [number], tbm runway probe, tbm runway name [number] text, tbm runway home [number].";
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

            return Build(world, player, at.x, at.z, heading, length, width, slopePercent / 100f);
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

        private static string Build(World world, EntityPlayer player, float sx, float sz, float heading, float length, float width, float maxSlope)
        {
            var cols = RunwayMath.Footprint(sx, sz, heading, length, width);
            var surfaces = new Dictionary<long, int>();
            var tops = new Dictionary<long, int>();
            var onStrip = new List<int>();
            var stripAlong = new List<float>();
            int unloaded = 0, wet = 0;
            foreach (var c in cols)
            {
                int top;
                var s = Surface(world, c.X, c.Z, out top);
                if (s < 0)
                {
                    unloaded++;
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
                RunwayMath.Densities(baseLevel + slope * c.Along, out paveCell, out paveDensity, out airDensity);
                changes[new Vector3i(c.X, here, c.Z)] = new BlockChangeInfo(new Vector3i(c.X, here, c.Z), asphalt, paveDensity);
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

            var id = 1;
            foreach (var s in All())
            {
                id = Math.Max(id, s.Id + 1);
            }

            var list = new List<BlockChangeInfo>(changes.Values);
            UndoJournal.Record(world, JournalBase + id, list);
            for (var i = 0; i < list.Count; i += Batch)
            {
                GameManager.Instance.SetBlocksRPC(list.GetRange(i, Math.Min(Batch, list.Count - i)));
            }

            UndoJournal.SaveDirty();
            All().Add(new Strip { Id = id, X = sx, Z = sz, Heading = heading, Length = length, Width = width, Base = baseLevel, Slope = slope });
            Save();
            Tbm.Log.Out($"Runway #{id}: {length:0} x {width:0} m from {sx:0} {sz:0}, heading {heading:0}, paved from y {level} at {slope * 100f:0.0} %; {filled} blocks filled, {cut} cut, {cleared} cleared, {list.Count} changed");
            return "Runway #" + id + " built: " + length.ToString("0") + " x " + width.ToString("0") + " m, paved from y " + level + " rising " + (slope * 100f).ToString("0.0") + " % along it (" + (RunwayMath.LevelAt(baseLevel, slope, length) - level) + " blocks over its length). " + filled + " blocks filled, " + cut + " cut, " + cleared + " cleared (trees and the like). tbm runway undo puts the ground back.";
        }

        private static long Key(int x, int z)
        {
            return ((long)x << 32) ^ (uint)z;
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
            foreach (var kv in cells)
            {
                var pos = kv.Key;
                if (world.GetChunkFromWorldPos(pos) == null)
                {
                    unloaded++;
                    continue;
                }

                if (world.GetBlock(pos).rawData != kv.Value.PlacedRaw)
                {
                    changedSince++;
                    continue;
                }

                var bv = new BlockValue(kv.Value.OldRaw);
                bv.damage = kv.Value.OldDamage;
                batch.Add(new BlockChangeInfo(pos, bv, kv.Value.OldDensity));
                restored++;
                if (batch.Count >= Batch)
                {
                    GameManager.Instance.SetBlocksRPC(batch);
                    batch = new List<BlockChangeInfo>();
                }
            }

            if (batch.Count > 0)
            {
                GameManager.Instance.SetBlocksRPC(batch);
            }

            list.Remove(target);
            Save();
            UndoJournal.Discard(JournalBase + target.Id);
            Tbm.Log.Out($"Runway #{target.Id} undone: {restored} blocks restored, {changedSince} changed since, {unloaded} not loaded");
            return "Runway #" + target.Id + " undone: " + restored + " blocks put back" + (changedSince > 0 ? ", " + changedSince + " left as they are (changed since)" : "") + (unloaded > 0 ? ", " + unloaded + " not loaded (left as they are)" : "") + ".";
        }
    }
}

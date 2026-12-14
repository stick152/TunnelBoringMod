using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TunnelBoringMod
{
    public enum SegmentKind { Go, Turn, Slope }

    /// <summary>Go directions: absolute compass headings, Forward (keep heading), or vertical.</summary>
    public enum GoDir { Forward, North, NorthEast, East, SouthEast, South, SouthWest, West, NorthWest, Up, Down, Manhole, ManholeDown }

    /// <summary>A doorway and hallway out of a shaft level, on one compass side of the shaft.</summary>
    public sealed class ShaftExit
    {
        public int Side;         // 0 N (+Z), 1 E (+X), 2 S (-Z), 3 W (-X): the same numbering as BoreJob.ManholeFace
        public int Hall;         // metres of hallway (0 = the minimum, BoreProgram.MinHallway)
        public int Door;         // 0 none, 1 wood, 2 iron, 3 steel (vault door)
        public int Lining = -1;  // -1 the shaft's lining, 0 none, 1 cobblestone, 2 concrete

        public ShaftExit Copy()
        {
            return new ShaftExit { Side = Side, Hall = Hall, Door = Door, Lining = Lining };
        }
    }

    /// <summary>A station in a shaft: a platform at Depth metres from where the shaft starts (below it for a down shaft, above for an up shaft), with exits on chosen sides.</summary>
    public sealed class ShaftLevel
    {
        public int Depth;
        public int Layer;        // set by the shaft scan only (not written to a program): the layer the level sits on
        public bool Bottom;      // the last level, at the far end of the shaft (bedrock or the surface, or the set length): written YB, Depth is then 0
        public readonly List<ShaftExit> Exits = new List<ShaftExit>();

        public ShaftExit ExitOn(int side)
        {
            return Exits.Find(e => e.Side == side);
        }

        public ShaftLevel Copy()
        {
            var l = new ShaftLevel { Depth = Depth, Bottom = Bottom };
            foreach (var e in Exits)
            {
                l.Exits.Add(e.Copy());
            }

            return l;
        }
    }

    /// <summary>One step of a boring program. Length 0 means "until a stop condition ends it".</summary>
    public sealed class Segment
    {
        /// <summary>Manhole: the levels the shaft serves besides the tunnel it leaves from, shallowest first (empty = none).</summary>
        public readonly List<ShaftLevel> Levels = new List<ShaftLevel>();

        /// <summary>A copy that shares nothing with this segment.</summary>
        public Segment Copy()
        {
            var s = new Segment
            {
                Kind = Kind, Dir = Dir, Left = Left, Angle = Angle, Radius = Radius,
                Ascend = Ascend, Rise = Rise, Run = Run, Length = Length, Breach = Breach,
                ManSide = ManSide, ManHall = ManHall, ManDoor = ManDoor, ManLining = ManLining, Disabled = Disabled,
            };
            foreach (var l in Levels)
            {
                s.Levels.Add(l.Copy());
            }

            return s;
        }

        public SegmentKind Kind;
        public GoDir Dir;            // Go
        public bool Left;            // Turn
        public int Angle;            // Turn, degrees
        public int Radius;           // Turn, metres
        public bool Ascend;          // Slope
        public int Rise = 1;         // Slope: rise per Run metres of horizontal travel
        public int Run = 4;
        public int Length;           // Go: metres; Slope: horizontal metres; 0 = until stopped
        public int ManSide;          // Manhole: which side of the tunnel the shaft goes: 0 auto, 1 left, 2 right
        public int ManHall;          // Manhole: metres of hallway between the tunnel and the shaft (0 = the minimum, BoreProgram.MinHallway)
        public int ManDoor;          // Manhole: a door at the tunnel end of the hallway: 0 none, 1 wood, 2 iron, 3 steel (vault door)
        public int ManLining = -1;   // Manhole: -1 the job's default, 0 none, 1 cobblestone, 2 concrete

        public bool Breach;          // Slope: an open cut where the rock over the roof is thin, and a climb goes on to the surface (the token ends in b)
        public bool Disabled;        // switched off: kept in the program text (a ~ prefix) but skipped by the walker, the estimates and the supply counts

        public bool Unlimited => Length == 0 && Kind != SegmentKind.Turn;

        /// <summary>A manhole (M / MD): drilled by its own shaft job, so even "M*" (to the surface / bedrock) ends and may be followed.</summary>
        public bool IsManhole => Kind == SegmentKind.Go && (Dir == GoDir.Manhole || Dir == GoDir.ManholeDown);
    }

    /// <summary>
    /// A boring program: an ordered list of segments, written as text, e.g. "N1000 NE500 D5 L90/8 F50 D1:4x*".
    /// Tokens: compass go (N NE E SE S SW W NW + metres or *), F (forward), U/D (vertical metres or *),
    /// L/R degrees/radius (turn relative to the current heading), U/D rise:run x metres-or-* (slope).
    /// </summary>
    public sealed class BoreProgram
    {
        public const int MaxSegments = 160;
        public const int MinHallway = 3;
        public const int MaxHallway = 24;
        public const int MaxTextLength = 2000;
        public const int MaxLevels = 8;
        public const int MinLevelGap = 4;      // a station is a 3-high chamber: levels (and the first one from the start) are at least this far apart
        public const int MaxLevelDepth = 255;
        public static readonly string SideLetters = "NESW";
        private const int MinRadius = 3;
        private const int MaxRadius = 64;

        /// <summary>Allowed slope grades are 1:run for these runs, gentlest first (1:8 about 7 degrees, 1:1 is 45 degrees).</summary>
        public static readonly int[] GradeRuns = { 8, 6, 4, 3, 2, 1 };

        /// <summary>The TBM is a big machine: it may climb at most 1 m per 3 m of horizontal travel (about 18 degrees). Diving may go to 1:1.</summary>
        public const int MaxAscentRun = 3;

        public static bool IsGrade(int rise, int run, bool ascend)
        {
            return rise == 1 && Array.IndexOf(GradeRuns, run) >= 0 && (!ascend || run >= MaxAscentRun);
        }

        /// <summary>Pull a slope back to a legal grade (used by the window so values never go illegal).</summary>
        public static void ClampAscent(Segment s)
        {
            if (s.Kind != SegmentKind.Slope)
            {
                return;
            }

            s.Rise = 1;
            if (Array.IndexOf(GradeRuns, s.Run) < 0)
            {
                s.Run = 4;
            }

            if (s.Ascend && s.Run < MaxAscentRun)
            {
                s.Run = MaxAscentRun;
            }

            if (s.Length > 0 && s.Length % s.Run != 0)
            {
                s.Length = Math.Max(1, (int)Math.Round(s.Length / (double)s.Run)) * s.Run; // whole runs only: the rail slope pieces are one run long
            }
        }

        private static readonly Regex SlopeRx = new Regex(@"^([UD])(\d+):(\d+)(?:x(\d+|\*))?(b)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex TurnRx = new Regex(@"^([LR])(\d+)/(\d+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ManRx = new Regex(@"^(MD|MU|M)(\d+|\*)((?::[A-Za-z0-9\-]+)*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        // Shaft levels, as manhole options: ":Y12" opens a level 12 m from the start, ":XN6DWC" adds an exit to it (side N E S W, hallway metres, door DW DI DS, lining S C -; all but the side optional)
        private static readonly Regex LevelRx = new Regex(@"^Y(\d+|B)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ExitRx = new Regex(@"^X([NESW])(\d*)(DW|DI|DS)?(S|C|-)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex GoRx = new Regex(@"^(NE|NW|SE|SW|N|E|S|W|F|U|D|MD|MU|M)(\d+|\*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public readonly List<Segment> Segments = new List<Segment>();

        public bool HasEnabled
        {
            get
            {
                foreach (var s in Segments)
                {
                    if (!s.Disabled)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public static bool TryParse(string text, out BoreProgram program, out string error)
        {
            program = null;
            error = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                error = "empty program";
                return false;
            }

            if (text.Length > MaxTextLength)
            {
                error = "program text too long";
                return false;
            }

            var result = new BoreProgram();
            foreach (var token in text.Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var blocked = false;
                foreach (var earlier in result.Segments)
                {
                    blocked = blocked || (earlier.Unlimited && !earlier.IsManhole && earlier.Kind != SegmentKind.Slope && !earlier.Disabled); // a slope without a length ends at bedrock or the surface and the program carries on
                }

                if (blocked)
                {
                    error = "nothing can follow an until-stopped segment (before '" + token + "')";
                    return false;
                }

                if (result.Segments.Count >= MaxSegments)
                {
                    error = "too many segments (max " + MaxSegments + ")";
                    return false;
                }

                var off = token.StartsWith("~");
                if (!TryParseToken(off ? token.Substring(1) : token, out var seg, out error))
                {
                    return false;
                }

                seg.Disabled = off;

                result.Segments.Add(seg);
            }

            program = result;
            return true;
        }

        private static bool TryParseToken(string token, out Segment seg, out string error)
        {
            seg = null;
            error = null;

            var m = SlopeRx.Match(token);
            if (m.Success)
            {
                var rise = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                var run = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                var ascending = char.ToUpperInvariant(m.Groups[1].Value[0]) == 'U';
                if (rise != 1 || Array.IndexOf(GradeRuns, run) < 0)
                {
                    error = "bad slope '" + token + "': the grade must be one of 1:8 1:6 1:4 1:3 1:2 1:1";
                    return false;
                }

                if (ascending && run < MaxAscentRun)
                {
                    error = "'" + token + "' climbs too steeply: the TBM climbs at most 1:" + MaxAscentRun + " (use a manhole M for vertical shafts)";
                    return false;
                }

                seg = new Segment
                {
                    Kind = SegmentKind.Slope,
                    Ascend = char.ToUpperInvariant(m.Groups[1].Value[0]) == 'U',
                    Rise = rise,
                    Run = run,
                    Length = m.Groups[4].Success ? ParseLength(m.Groups[4].Value) : 0,
                    Breach = m.Groups[5].Success,
                };
                if (m.Groups[4].Success && m.Groups[4].Value != "*" && seg.Length < 1)
                {
                    error = "slope length must be at least 1 in '" + token + "'";
                    return false;
                }

                if (seg.Length > 0 && seg.Length % run != 0)
                {
                    error = "'" + token + "': a slope must be a whole number of runs long (a multiple of " + run + " m for 1:" + run + ") so rail pieces fit";
                    return false;
                }

                return true;
            }

            m = TurnRx.Match(token);
            if (m.Success)
            {
                var angle = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                var radius = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                if (angle < 1 || angle > 180 || radius < MinRadius || radius > MaxRadius)
                {
                    error = "bad turn '" + token + "' (angle 1-180, radius " + MinRadius + "-" + MaxRadius + ")";
                    return false;
                }

                seg = new Segment
                {
                    Kind = SegmentKind.Turn,
                    Left = char.ToUpperInvariant(m.Groups[1].Value[0]) == 'L',
                    Angle = angle,
                    Radius = radius,
                };
                return true;
            }

            m = ManRx.Match(token);
            if (m.Success)
            {
                var mlen = ParseLength(m.Groups[2].Value);
                if (m.Groups[2].Value != "*" && mlen < 1)
                {
                    error = "length must be at least 1 in '" + token + "' (use * for until stopped)";
                    return false;
                }

                seg = new Segment { Kind = SegmentKind.Go, Dir = DirFromCode(m.Groups[1].Value), Length = mlen };
                bool sideSet = false, hallSet = false, liningSet = false, doorSet = false;
                foreach (var opt in m.Groups[3].Value.Split(new[] { ':' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var o = opt.ToUpperInvariant();
                    int hall;
                    if ((o == "L" || o == "R" || o == "A") && !sideSet)
                    {
                        seg.ManSide = o == "L" ? 1 : o == "R" ? 2 : 0;
                        sideSet = true;
                    }
                    else if ((o == "DW" || o == "DI" || o == "DS" || o == "D-") && !doorSet)
                    {
                        seg.ManDoor = o == "DW" ? 1 : o == "DI" ? 2 : o == "DS" ? 3 : 0;
                        doorSet = true;
                    }
                    else if ((o == "S" || o == "C" || o == "-") && !liningSet)
                    {
                        seg.ManLining = o == "S" ? 1 : o == "C" ? 2 : 0;
                        liningSet = true;
                    }
                    else if (LevelRx.IsMatch(o))
                    {
                        var bottom = LevelRx.Match(o).Groups[1].Value.Equals("B", StringComparison.OrdinalIgnoreCase);
                        var depth = bottom ? 0 : int.Parse(LevelRx.Match(o).Groups[1].Value, CultureInfo.InvariantCulture);
                        var previous = seg.Levels.Count > 0 ? seg.Levels[seg.Levels.Count - 1].Depth : 0;
                        if (seg.Levels.Count > 0 && seg.Levels[seg.Levels.Count - 1].Bottom)
                        {
                            error = "nothing can follow the bottom level (:YB) in '" + token + "'";
                            return false;
                        }

                        if (seg.Levels.Count >= MaxLevels)
                        {
                            error = "too many levels in '" + token + "' (max " + MaxLevels + ")";
                            return false;
                        }

                        if (bottom)
                        {
                            if (mlen > 0 && mlen < previous + MinLevelGap)
                            {
                                error = "the bottom level (:YB) in '" + token + "' needs the shaft to be at least " + MinLevelGap + " m longer than the level above";
                                return false;
                            }

                            seg.Levels.Add(new ShaftLevel { Bottom = true });
                            continue;
                        }

                        if (depth > MaxLevelDepth || depth < previous + MinLevelGap || mlen > 0 && depth > mlen)
                        {
                            error = "bad level ':" + opt + "' in '" + token + "': levels go shallowest first, at least " + MinLevelGap + " m apart and from the start, within the shaft's length and " + MaxLevelDepth + " m";
                            return false;
                        }

                        seg.Levels.Add(new ShaftLevel { Depth = depth });
                    }
                    else if (ExitRx.IsMatch(o))
                    {
                        var xm = ExitRx.Match(o);
                        if (seg.Levels.Count == 0)
                        {
                            error = "exit ':" + opt + "' in '" + token + "' needs a level before it (:Y<metres>)";
                            return false;
                        }

                        var level = seg.Levels[seg.Levels.Count - 1];
                        var exit = new ShaftExit { Side = SideLetters.IndexOf(char.ToUpperInvariant(xm.Groups[1].Value[0])) };
                        if (level.ExitOn(exit.Side) != null)
                        {
                            error = "two exits on the same side in '" + token + "'";
                            return false;
                        }

                        if (xm.Groups[2].Length > 0)
                        {
                            int.TryParse(xm.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out hall);
                            if (hall != 0 && (hall < MinHallway || hall > MaxHallway))
                            {
                                error = "hallway length must be " + MinHallway + "-" + MaxHallway + " in '" + token + "'";
                                return false;
                            }

                            exit.Hall = hall;
                        }

                        if (xm.Groups[3].Success)
                        {
                            var d = xm.Groups[3].Value.ToUpperInvariant();
                            exit.Door = d == "DW" ? 1 : d == "DI" ? 2 : 3;
                        }

                        if (xm.Groups[4].Success)
                        {
                            var l = xm.Groups[4].Value.ToUpperInvariant();
                            exit.Lining = l == "S" ? 1 : l == "C" ? 2 : 0;
                        }

                        level.Exits.Add(exit);
                    }
                    else if (int.TryParse(o, NumberStyles.None, CultureInfo.InvariantCulture, out hall) && !hallSet)
                    {
                        if (hall != 0 && (hall < MinHallway || hall > MaxHallway))
                        {
                            error = "hallway length must be " + MinHallway + "-" + MaxHallway + " in '" + token + "'";
                            return false;
                        }

                        seg.ManHall = hall;
                        hallSet = true;
                    }
                    else
                    {
                        error = "bad manhole option ':" + opt + "' in '" + token + "' (side L R A, hallway " + MinHallway + "-" + MaxHallway + ", lining s c -, door dw di ds)";
                        return false;
                    }
                }

                return true;
            }

            m = GoRx.Match(token);
            if (m.Success)
            {
                var length = ParseLength(m.Groups[2].Value);
                if (m.Groups[2].Value != "*" && length < 1)
                {
                    error = "length must be at least 1 in '" + token + "' (use * for until stopped)";
                    return false;
                }

                var dir = DirFromCode(m.Groups[1].Value);
                if (dir == GoDir.Up || dir == GoDir.Down)
                {
                    error = "'" + token + "': the TBM does not dig vertical shafts; use a manhole (M up, MD down) or a slope like D1:4x*";
                    return false;
                }

                seg = new Segment { Kind = SegmentKind.Go, Dir = dir, Length = length };
                return true;
            }

            error = "unrecognised token '" + token + "'";
            return false;
        }

        private static int ParseLength(string s)
        {
            return s == "*" ? 0 : int.Parse(s, CultureInfo.InvariantCulture);
        }

        private static GoDir DirFromCode(string c)
        {
            switch (c.ToUpperInvariant())
            {
                case "N": return GoDir.North;
                case "NE": return GoDir.NorthEast;
                case "E": return GoDir.East;
                case "SE": return GoDir.SouthEast;
                case "S": return GoDir.South;
                case "SW": return GoDir.SouthWest;
                case "W": return GoDir.West;
                case "NW": return GoDir.NorthWest;
                case "U": return GoDir.Up;
                case "D": return GoDir.Down;
                case "M":
                case "MU": return GoDir.Manhole;
                case "MD": return GoDir.ManholeDown;
                default: return GoDir.Forward;
            }
        }

        private static string CodeFromDir(GoDir d)
        {
            switch (d)
            {
                case GoDir.North: return "N";
                case GoDir.NorthEast: return "NE";
                case GoDir.East: return "E";
                case GoDir.SouthEast: return "SE";
                case GoDir.South: return "S";
                case GoDir.SouthWest: return "SW";
                case GoDir.West: return "W";
                case GoDir.NorthWest: return "NW";
                case GoDir.Up: return "U";
                case GoDir.Down: return "D";
                case GoDir.Manhole: return "M";
                case GoDir.ManholeDown: return "MD";
                default: return "F";
            }
        }

        private static string Len(int length)
        {
            return length == 0 ? "*" : length.ToString(CultureInfo.InvariantCulture);
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            foreach (var s in Segments)
            {
                if (sb.Length > 0)
                {
                    sb.Append(' ');
                }

                if (s.Disabled)
                {
                    sb.Append('~');
                }

                switch (s.Kind)
                {
                    case SegmentKind.Go:
                        sb.Append(CodeFromDir(s.Dir)).Append(Len(s.Length));
                        if (s.IsManhole)
                        {
                            if (s.ManSide != 0)
                            {
                                sb.Append(s.ManSide == 1 ? ":L" : ":R");
                            }

                            if (s.ManHall > 0)
                            {
                                sb.Append(':').Append(s.ManHall);
                            }

                            if (s.ManDoor != 0)
                            {
                                sb.Append(s.ManDoor == 1 ? ":dw" : s.ManDoor == 2 ? ":di" : ":ds");
                            }

                            if (s.ManLining >= 0)
                            {
                                sb.Append(s.ManLining == 1 ? ":s" : s.ManLining == 2 ? ":c" : ":-");
                            }

                            foreach (var level in s.Levels)
                            {
                                if (level.Bottom)
                                {
                                    sb.Append(":YB");
                                }
                                else
                                {
                                    sb.Append(":Y").Append(level.Depth);
                                }

                                foreach (var x in level.Exits)
                                {
                                    sb.Append(":X").Append(SideLetters[x.Side & 3]);
                                    if (x.Hall > 0)
                                    {
                                        sb.Append(x.Hall);
                                    }

                                    if (x.Door != 0)
                                    {
                                        sb.Append(x.Door == 1 ? "dw" : x.Door == 2 ? "di" : "ds");
                                    }

                                    if (x.Lining >= 0)
                                    {
                                        sb.Append(x.Lining == 1 ? "s" : x.Lining == 2 ? "c" : "-");
                                    }
                                }
                            }
                        }

                        break;
                    case SegmentKind.Turn:
                        sb.Append(s.Left ? 'L' : 'R').Append(s.Angle).Append('/').Append(s.Radius);
                        break;
                    default:
                        sb.Append(s.Ascend ? 'U' : 'D').Append(s.Rise).Append(':').Append(s.Run).Append('x').Append(Len(s.Length));
                        if (s.Breach)
                        {
                            sb.Append('b');
                        }

                        break;
                }
            }

            return sb.ToString();
        }
    }

    /// <summary>Built-in programs the console can cycle through.</summary>
    public static class BorePresets
    {
        public struct Preset
        {
            public string Name;
            public string Text;
        }

        public static readonly Preset[] All =
        {
            new Preset { Name = "Straight 100 m (facing)", Text = "F100" },
            new Preset { Name = "North 1000 m", Text = "N1000" },
            new Preset { Name = "Descend 1:4 to bedrock", Text = "F5 D1:4x*" },
            new Preset { Name = "Manhole down to bedrock", Text = "MD*" },
            new Preset { Name = "Left 90 curve (r8), then 50 m", Text = "L90/8 F50" },
            new Preset { Name = "Right 90 curve (r8), then 50 m", Text = "R90/8 F50" },
            // Showpieces: a slope cannot bend, so each quarter turn is a straight 1:4 (or 1:3) leg followed by a flat 90 degree curve. Checked for self-crossings with 5+ m of rock between levels.
            new Preset { Name = "Descending spiral (3 turns, 36 m down)", Text = "D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8 D1:4x12 R90/8" },
            new Preset { Name = "Ascending spiral (2 turns, 32 m up)", Text = "U1:3x12 L90/8 U1:3x12 L90/8 U1:3x12 L90/8 U1:3x12 L90/8 U1:3x12 L90/8 U1:3x12 L90/8 U1:3x12 L90/8 U1:3x12 L90/8" },
            new Preset { Name = "Cloverleaf (4 leaves, 32 m down)", Text = "D1:2x16 R270/8 D1:2x16 R270/8 D1:2x16 R270/8 D1:2x16 R270/8" },
        };
    }
}

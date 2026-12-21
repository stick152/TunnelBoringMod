using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>One slice of a worksite: an oriented box on the ground and what was measured in it.</summary>
    internal sealed class WorksiteSection
    {
        public int Index;
        public float Along0, Along1;
        public Vector3 Centre;           // middle of the footprint on the ground (y is looked up when drawn)
        public float Yaw, Length, Width;
        public int Trees;                // standing trees found in the box by the last full read
        public bool Known;               // every chunk of the box was loaded for that read
        public float ReadAt = -1000f;    // Time.time of the last full read
        public List<Vector3i> TreePos = new List<Vector3i>();   // those trees' parent blocks, for the workers
        public bool Stale;               // a tree was felled or the list ran dry: read again at once
        public bool Working;             // a drone job is clearing it now (the box is amber)
        public ChunkManager.ChunkObserver Observer;   // keeps the box loaded while a job works it
        public bool ClearDone { get { return WorksiteMath.ClearDone(Trees, Known); } }
    }

    /// <summary>A worksite: a runway plan's footprint cut into sections (Documentation/Worksites.md, slice W1).</summary>
    internal sealed class Worksite
    {
        public string PlanId, Name;
        public SiteMath.Frame Frame;
        public float Width;               // the footprint's width: the strip plus the margin that is cleared on each side
        public readonly List<WorksiteSection> Sections = new List<WorksiteSection>();
    }

    /// <summary>
    /// Slice W1 of the worksite plan: the active runway plan is cut into sections, each drawn as a stake box (green: work to do, blue: cleared) and each read from the world, never credited: the
    /// clear count is the standing trees now in the box. The read is spread over frames. Nothing changes in the world, no worker uses it yet; <c>tbm worksite show|hide|status|section</c>.
    /// </summary>
    internal static class Worksites
    {
        private const double ReadMs = 2.0;       // the most a frame spends on reading
        private const float ReadEvery = 10f;     // seconds between full reads of a section
        private static Worksite current;
        public static float SectionLength = WorksiteMath.SectionLength;
        public static int PickSection;   // the Worksites tab's choice: 0 = the next section that needs clearing
        public static int PickDrones = 2;

        // the read in progress
        private static int reading = -1;
        private static int x0, z0, nx, nz, cursor, trees;
        private static bool allLoaded;
        private static HashSet<Vector3i> seen = new HashSet<Vector3i>();
        private static int nextSection;
        private static List<Vector3i> building = new List<Vector3i>();

        public static Worksite Current { get { return current; } }

        /// <summary>Stakes out a runway plan: the sections, and a box for each.</summary>
        public static string Show(Plan plan)
        {
            if (plan == null || !plan.IsRunway || !plan.HasEnd)
            {
                return "Pick a runway plan with a start and an end first.";
            }

            return Show(plan.Id, plan.Name, plan.Start.x, plan.Start.z, plan.End.x, plan.End.z, plan.Width > 0f ? plan.Width : Runway.DefaultWidth);
        }

        /// <summary>Stakes a strip between two points, whatever plan it comes from (the plan's own numbers, or the console's <c>tbm worksite test</c>).</summary>
        public static string Show(string id, string name, float sx, float sz, float ex, float ez, float width)
        {
            Hide();
            var f = SiteMath.MakeFrame(sx, sz, ex, ez, width);
            var ws = new Worksite { PlanId = id, Name = name, Frame = f, Width = f.Width + 2f * RunwayMath.Margin };
            foreach (var s in WorksiteMath.Split(-RunwayMath.Margin, f.Length + RunwayMath.Margin, SectionLength))
            {
                var mid = s.Middle;
                ws.Sections.Add(new WorksiteSection
                {
                    Index = s.Index,
                    Along0 = s.Along0,
                    Along1 = s.Along1,
                    Centre = new Vector3(f.X0 + f.Ux * mid, 0f, f.Z0 + f.Uz * mid),
                    Yaw = f.Heading,
                    Length = s.Length,
                    Width = ws.Width
                });
            }

            current = ws;
            reading = -1;
            nextSection = 0;
            Draw();
            Tbm.Log.Out($"Worksite {name}: {ws.Sections.Count} sections of about {SectionLength:0} m, footprint {ws.Width:0} m wide, strip {f.Length:0} m long heading {f.Heading:0}");
            return "Staked " + name + " in " + ws.Sections.Count + " sections (" + ws.Width.ToString("0") + " m wide). Reading the trees in each (tbm worksite status).";
        }

        public static void Hide()
        {
            if (current != null)
            {
                foreach (var j in new List<DroneJob>(Fleet.Jobs()))
                {
                    var lj = j as LumberJob;
                    if (lj != null && lj.Section != null && !lj.Finished)
                    {
                        lj.Stop("worksite removed");
                    }
                }

                foreach (var sec in current.Sections)
                {
                    DropObserver(sec);
                }
            }

            StakeBoxes.RemoveKeys("ws:");
            current = null;
            reading = -1;
        }

        public static string Status()
        {
            if (current == null)
            {
                return "No worksite staked. tbm worksite show [plan id] (default: the active runway plan).";
            }

            var s = new StringBuilder();
            s.Append(current.Name + ": " + current.Sections.Count + " sections of about " + SectionLength.ToString("0") + " m\n");
            foreach (var sec in current.Sections)
            {
                s.Append("Section " + (sec.Index + 1) + " (" + Mathf.RoundToInt(sec.Along0) + " to " + Mathf.RoundToInt(sec.Along1) + " m): " + StageText(sec) + "\n");
            }

            return s.ToString().TrimEnd('\n');
        }

        public static string StageText(WorksiteSection sec)
        {
            if (sec.ReadAt < 0f)
            {
                return "clear: not read yet";
            }

            return "clear: " + (sec.ClearDone ? "done" : sec.Known ? sec.Trees + " trees left" : sec.Trees + "+ trees left (part of the box is not loaded)");
        }

        /// <summary>The state colour of a box: 2 (blue) when the section is cleared, 1 (amber) while a drone clears it, else 0 (green, staked).</summary>
        private static int StateOf(WorksiteSection s)
        {
            return s.ClearDone ? 2 : s.Working ? 1 : 0;
        }

        private static void DropObserver(WorksiteSection sec)
        {
            if (sec.Observer != null && GameManager.Instance != null)
            {
                GameManager.Instance.RemoveChunkObserver(sec.Observer);
            }

            sec.Observer = null;
        }

        private static int JobCount(WorksiteSection sec)
        {
            var n = 0;
            foreach (var j in Fleet.Jobs())
            {
                var lj = j as LumberJob;
                if (lj != null && lj.Section == sec && !lj.Finished)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>The section a drone goes to next: not cleared, other than <paramref name="not"/>, the one with the fewest drones on it (the earlier one on a tie); null when none needs work.</summary>
        internal static WorksiteSection NextSection(WorksiteSection not)
        {
            if (current == null)
            {
                return null;
            }

            WorksiteSection best = null;
            var bestN = int.MaxValue;
            foreach (var s in current.Sections)
            {
                if (s == not || s.ClearDone)
                {
                    continue;
                }

                var n = JobCount(s);
                if (n < bestN)
                {
                    best = s;
                    bestN = n;
                }
            }

            return best;
        }

        /// <summary>Keeps the section loaded while a job works it.</summary>
        internal static void Attach(WorksiteSection sec)
        {
            if (sec.Observer == null)
            {
                var dim = Mathf.Clamp(Mathf.CeilToInt((sec.Length * 0.5f) / 16f) + 1, 4, 8);
                sec.Observer = GameManager.Instance.AddChunkObserver(sec.Centre, false, dim, -1);
            }

            sec.Stale = true;
        }

        private static bool HasJob(WorksiteSection sec)
        {
            foreach (var j in Fleet.Jobs())
            {
                var lj = j as LumberJob;
                if (lj != null && lj.Section == sec && !lj.Finished)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Slice W2: sends lumberjack drones to clear a section. <paramref name="number"/> is the section's number (1 to n), or 0 for the first one that is not cleared and not being worked. The section's
        /// chunks are kept loaded while any drone works it. Returns a message for the player, or null when the drones are out.
        /// </summary>
        public static string StartClear(EntityPlayerLocal who, int number, int most)
        {
            if (current == null)
            {
                return "No worksite staked. Stake a runway plan first (tbm worksite show).";
            }

            if (who == null)
            {
                return "No player.";
            }

            WorksiteSection only = null;
            if (number >= 1 && number <= current.Sections.Count)
            {
                only = current.Sections[number - 1];
                if (only.ClearDone)
                {
                    return "Section " + number + " is already cleared.";
                }
            }
            else if (number > 0)
            {
                return "There is no section " + number + " (1 to " + current.Sections.Count + ").";
            }
            else if (NextSection(null) == null)
            {
                return "Every section is cleared.";
            }

            var free = SurveySwarm.FreeDrones(who);
            if (free.Count == 0)
            {
                return "No drone of yours is free.";
            }

            var focus = only != null ? only.Centre : current.Sections[0].Centre;
            free.Sort((a, b) => (a.position - focus).sqrMagnitude.CompareTo((b.position - focus).sqrMagnitude));
            var n = Mathf.Min(most <= 0 ? 1 : most, free.Count);
            var started = 0;
            var last = "";
            for (var i = 0; i < n; i++)
            {
                // a whole worksite: each drone takes the section with the fewest drones on it, and goes on to the next one that needs it by itself
                var sec = only ?? NextSection(null);
                if (sec == null)
                {
                    break;
                }

                var why = Fleet.Assign(new LumberJob(who, free[i], sec, only == null));
                if (why != null)
                {
                    last = why;
                }
                else
                {
                    started++;
                    Attach(sec);
                    sec.Working = true;
                }
            }

            if (started == 0)
            {
                return last == "" ? "No drone started." : last;
            }

            Draw();
            return null;
        }

        /// <summary>Stops the drones clearing worksite sections (all of them, or only one section's).</summary>
        public static int StopClear(int number)
        {
            var n = 0;
            foreach (var j in new List<DroneJob>(Fleet.Jobs()))
            {
                var lj = j as LumberJob;
                if (lj != null && lj.Section != null && !lj.Finished && (number <= 0 || lj.Section.Index == number - 1))
                {
                    lj.Stop("stopped");
                    n++;
                }
            }

            return n;
        }

        /// <summary>The nearest standing, unclaimed tree of the section's last read (felled ones are dropped from the list); zero when none. An empty list asks for a fresh read.</summary>
        internal static Vector3i NextTree(World world, WorksiteSection sec, Vector3 from)
        {
            var best = Vector3i.zero;
            var bestD = float.MaxValue;
            var standing = 0;
            for (var i = sec.TreePos.Count - 1; i >= 0; i--)
            {
                var pos = sec.TreePos[i];
                var bv = world.GetBlock(pos);
                if (bv.isair || !(bv.Block is BlockModelTree) || bv.damage >= bv.Block.MaxDamage)
                {
                    sec.TreePos.RemoveAt(i);
                    continue;
                }

                standing++;
                if (Lumber.IsClaimed(pos))
                {
                    continue;
                }

                var d = new Vector2(pos.x + 0.5f - from.x, pos.z + 0.5f - from.z).sqrMagnitude;
                if (d < bestD)
                {
                    bestD = d;
                    best = pos;
                }
            }

            if (standing == 0)
            {
                sec.Stale = true;
            }

            return best;
        }

        private static void Draw()
        {
            if (current == null)
            {
                return;
            }

            foreach (var s in current.Sections)
            {
                StakeBoxes.Put("ws:" + current.PlanId + ":" + s.Index, s.Centre, s.Yaw, s.Length, s.Width, StateOf(s));
            }
        }

        public static void Tick()
        {
            if (current == null)
            {
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            var redraw = false;
            foreach (var sec in current.Sections)
            {
                var busy = HasJob(sec);
                if (busy != sec.Working)
                {
                    sec.Working = busy;
                    redraw = true;
                    if (!busy)
                    {
                        DropObserver(sec);
                        sec.Stale = true;   // the last tree went down after the last read
                    }
                }
            }

            if (redraw)
            {
                Draw();
            }

            if (reading < 0)
            {
                // the next section whose read is old enough (or that a job asked to have read again)
                for (var k = 0; k < current.Sections.Count; k++)
                {
                    var i = (nextSection + k) % current.Sections.Count;
                    var cand = current.Sections[i];
                    // a section read clear is not read again (trees do not grow back); one being worked is read often, the rest rarely
                    if (cand.Stale || (!cand.ClearDone && Time.time - cand.ReadAt >= (cand.Working ? ReadEvery : ReadEvery * 3f)))
                    {
                        Begin(i);
                        break;
                    }
                }
            }

            if (reading >= 0)
            {
                Read(world);
            }
        }

        private static void Begin(int i)
        {
            var sec = current.Sections[i];
            var f = current.Frame;
            var half = (sec.Length + current.Width) * 0.5f;   // a radius that holds the box whatever its heading
            x0 = Mathf.FloorToInt(sec.Centre.x - half);
            z0 = Mathf.FloorToInt(sec.Centre.z - half);
            nx = Mathf.CeilToInt(half * 2f) + 1;
            nz = nx;
            cursor = 0;
            trees = 0;
            building = new List<Vector3i>();
            sec.Stale = false;
            allLoaded = true;
            seen.Clear();
            reading = i;
            nextSection = i + 1;
        }

        private static void Read(World world)
        {
            var sec = current.Sections[reading];
            var f = current.Frame;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var halfW = current.Width / 2f;
            var total = nx * nz;
            while (cursor < total)
            {
                var x = x0 + cursor % nx;
                var z = z0 + cursor / nx;
                cursor++;
                var along = SiteMath.Along(f, x + 0.5f, z + 0.5f);
                var across = SiteMath.Across(f, x + 0.5f, z + 0.5f);
                if (along >= sec.Along0 && along < sec.Along1 && System.Math.Abs(across) <= halfW)
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) == null)
                    {
                        allLoaded = false;
                    }
                    else
                    {
                        Vector3i pos;
                        if (Lumber.TreeAt(world, x, z, 1, out pos) && seen.Add(pos))
                        {
                            trees++;
                            building.Add(pos);
                        }
                    }
                }

                if ((cursor & 63) == 0 && clock.Elapsed.TotalMilliseconds > ReadMs)
                {
                    return;
                }
            }

            var wasDone = sec.ClearDone;
            sec.Trees = trees;
            sec.TreePos = building;
            // a section read clear in full stays clear when its chunks unload and a later read can only see part of it (trees do not grow back by themselves)
            sec.Known = allLoaded || (wasDone && trees == 0);
            sec.ReadAt = Time.time;
            reading = -1;
            if (sec.ClearDone != wasDone)
            {
                Draw();
            }

            Tbm.Log.Out($"Worksite {current.Name} section {sec.Index + 1}: {StageText(sec)}");
        }
    }
}

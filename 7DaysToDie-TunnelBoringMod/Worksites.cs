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

        // the read in progress
        private static int reading = -1;
        private static int x0, z0, nx, nz, cursor, trees;
        private static bool allLoaded;
        private static HashSet<Vector3i> seen = new HashSet<Vector3i>();
        private static int nextSection;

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

        /// <summary>The state colour of a box: 2 (blue) when the section is cleared, else 0 (green, staked).</summary>
        private static int StateOf(WorksiteSection s)
        {
            return s.ClearDone ? 2 : 0;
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

            if (reading < 0)
            {
                // the next section whose read is old enough
                for (var k = 0; k < current.Sections.Count; k++)
                {
                    var i = (nextSection + k) % current.Sections.Count;
                    if (Time.time - current.Sections[i].ReadAt >= ReadEvery)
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
            sec.Known = allLoaded;
            sec.ReadAt = Time.time;
            reading = -1;
            if (sec.ClearDone != wasDone || sec.ReadAt < 0f)
            {
                Draw();
            }

            Tbm.Log.Out($"Worksite {current.Name} section {sec.Index + 1}: {StageText(sec)}");
        }
    }
}

using System;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>What the terminal map, the apps and the readouts share: the route colours, a project's extent, and the short texts that describe a plan, a carrier and a survey.</summary>
    internal static class MapShared
    {
        /// <summary>One colour per route within a project, cycled.</summary>
        internal static readonly Color32[] Palette =
        {
            new Color32(255, 190, 40, 255), new Color32(96, 190, 255, 255), new Color32(255, 100, 100, 255),
            new Color32(120, 220, 120, 255), new Color32(220, 130, 240, 255), new Color32(80, 230, 220, 255),
        };

        internal static readonly Color32 VoidColor = new Color32(150, 144, 130, 130);
        internal static readonly Color32 TickColor = new Color32(255, 255, 255, 255);
        /// <summary>The colour of route slot <paramref name="slot"/>: <paramref name="off"/> as is, or the colour blind route set.</summary>
        internal static Color32 RouteTone(int slot, Color32 off)
        {
            var c = FieldbookCore.Palette.Route(slot);
            return c == null ? off : new Color32((byte)c[0], (byte)c[1], (byte)c[2], 255);
        }

        internal static Color32 StartColor { get { return Toned(FieldbookCore.Tone.Good, new Color32(80, 200, 80, 255)); } }

        /// <summary>The colour for a meaning: <paramref name="off"/> as is, or the colour blind palette's colour.</summary>
        internal static Color32 Toned(FieldbookCore.Tone tone, Color32 off)
        {
            if (!FieldbookCore.Palette.Active)
            {
                return off;
            }

            var c = FieldbookCore.Palette.Rgb(tone, FieldbookCore.Palette.Mode);
            return new Color32((byte)c[0], (byte)c[1], (byte)c[2], 255);
        }

        private static readonly string[] Compass = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>The middle of a project's recorded work and how many metres across it is (with a margin). False if nothing is recorded.</summary>
        public static bool ProjectBounds(Project project, out float x, out float z, out float extent)
        {
            x = z = extent = 0f;
            if (project == null)
            {
                return false;
            }

            double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
            Action<Vector3i> see = c =>
            {
                minX = Math.Min(minX, c.x);
                maxX = Math.Max(maxX, c.x);
                minZ = Math.Min(minZ, c.z);
                maxZ = Math.Max(maxZ, c.z);
            };
            foreach (var plan in ProjectRecords.PlansOf(project))
            {
                foreach (var node in plan.Chain.Nodes) // a project with only plans still has somewhere to show
                {
                    see(new Vector3i(node.At.X, node.At.Y, node.At.Z));
                }

                foreach (var leg in plan.Chain.Legs)
                {
                    foreach (var v in leg.Vias)
                    {
                        see(new Vector3i(v.X, v.Y, v.Z));
                    }
                }
            }

            foreach (var s in ProjectRecords.Sections)
            {
                if (s.Void || !ProjectRecords.SectionInProject(s, project))
                {
                    continue;
                }

                see(s.Start);
                see(s.End);
                foreach (var p in s.Points)
                {
                    see(p);
                }
            }

            if (minX > maxX)
            {
                return false;
            }

            x = (float)((minX + maxX) / 2.0 + 0.5);
            z = (float)((minZ + maxZ) / 2.0 + 0.5);
            extent = (float)(Math.Max(maxX - minX, maxZ - minZ) + 40); // metres across, with a margin
            return true;
        }

        /// <summary>A straight line between two places: its length, compass heading, the ground at both ends and the overall rise.</summary>
        public static string Describe(string name, Vector3i a, Vector3i b)
        {
            double dx = b.x - a.x, dz = b.z - a.z;
            var dist = Math.Sqrt(dx * dx + dz * dz);
            var bearing = ((int)Math.Round(Math.Atan2(dx, dz) * 180.0 / Math.PI / 45.0) % 8 + 8) % 8;
            var grade = dist > 0 ? (b.y - a.y) / dist * 100.0 : 0.0;
            return name + ": " + dist.ToString("0") + " m " + Compass[bearing] + " as the crow flies, ground " + a.y + " to " + b.y + " (" + (grade >= 0 ? "+" : "") + grade.ToString("0") + "% overall)";
        }

        /// <summary>One line of what a carrier is doing: boring (with its progress), stopped or blocked, or idle.</summary>
        public static string CarrierStatus(EntityVehicle v, bool full)
        {
            float progress;
            var pos = new Vector3i(v.position);
            var live = BoringJobs.DescribeLive(v.entityId, pos, out progress);
            if (live.Length > 0)
            {
                return full ? live.Replace("\n", "  ") : live.Substring(0, Math.Max(0, live.IndexOf(' ') < 0 ? live.Length : live.IndexOf(' ')));
            }

            var halted = BoringJobs.DescribeHalted(v.entityId, pos);
            if (halted.Length > 0)
            {
                return full ? halted : halted.StartsWith("Blocked") ? "BLOCKED" : "STOPPED";
            }

            return "IDLE";
        }

        /// <summary>The survey's card: what was read, how old it is, and the count of each hazard and ore (an ore the filter leaves out is greyed).</summary>
        public static string SurveyCardText()
        {
            var from = System.Diagnostics.Stopwatch.GetTimestamp();
            var text = CardText();
            SurveyPerf.Add(SurveyPerf.Part.Card, from);
            return text;
        }

        private static string CardText()
        {
            if (!Survey.Has)
            {
                return "";
            }

            var s = new StringBuilder("[ffc828]Survey[-] (" + (Survey.Tier >= 2 ? "deep" : "basic") + ")");
            var age = Survey.AgeText();
            if (age.Length > 0)
            {
                s.Append("\n" + age);
            }

            var plan = SurveyFlight.Flying ? ProjectRecords.Plans.Find(p => p.Id == Survey.PlanId) : ProjectRecords.ActivePlan;
            if (plan != null && plan.Surveyable)
            {
                int chunks, missing;
                Survey.Chunks(plan, out chunks, out missing);
                if (plan.IsSite)
                {
                    int siteTier, siteColumns;
                    ulong siteTime;
                    Survey.Summary(plan, out siteTier, out siteColumns, out siteTime);
                    s.Append("\n" + plan.Name + ": " + siteColumns + " of " + (int)(Math.PI * plan.SiteRadius * plan.SiteRadius) + " columns read");
                }
                else
                {
                    s.Append("\n" + plan.Name + ": " + (chunks - missing) * 256 + " of " + chunks * 256 + " columns read");
                }
            }
            else
            {
                s.Append("\n" + Survey.Covered.Count * 256 + " columns read in all (every plan)");
            }

            // the counts are those of the plan's own corridor when it has been read, else of the whole survey
            int[] counts = Survey.Counts, ores = Survey.OreCounts;
            if (plan != null && plan.Surveyable)
            {
                int[] c, o;
                if (Survey.CorridorCounts(plan, out c, out o))
                {
                    counts = c;
                    ores = o;
                }
                else
                {
                    counts = new int[5]; // nothing of this plan's ground is read yet: nothing found
                    ores = new int[6];
                }
            }

            HazardLine(s, HazardKind.Void, counts);
            HazardLine(s, HazardKind.Structure, counts);
            if (Survey.Tier >= 2)
            {
                HazardLine(s, HazardKind.Water, counts);
                for (var i = 0; i < Survey.OreNames.Length; i++)
                {
                    if (ores[i] > 0)
                    {
                        var oc = Survey.OreColor(i);
                        var on = Survey.OreFilter < 0 || Survey.OreFilter == i;
                        var hex = on ? oc.r.ToString("x2") + oc.g.ToString("x2") + oc.b.ToString("x2") : "606060";
                        s.Append("\n[" + hex + "]" + (Survey.OreFilter == i ? "> " : "") + Survey.OreNames[i] + "[-]  " + ores[i]);
                    }
                }
            }

            return s.ToString();
        }

        /// <summary>The current leg's survey checklist: what its mode needs, what is read of it, and whether it is ready to build.</summary>
        public static string SurveyChecklistText(Plan plan)
        {
            if (plan == null || !plan.Surveyable)
            {
                return "";
            }

            double basic, deep;
            Survey.Fractions(plan, out basic, out deep);
            var what = plan.IsArea ? "area" : plan.IsSite ? "site" : plan.Kind;
            var items = SurveySpec.For(what, basic, deep, plan.Purpose);
            var s = new StringBuilder("[ffc828]Needed for a " + what + ((plan.IsSite || plan.IsArea) && plan.Purpose.Length > 0 ? " (" + plan.Purpose + ")" : "") + "[-]");
            foreach (var i in items)
            {
                var col = i.Met ? FieldbookCore.Palette.Tag(FieldbookCore.Tone.Good, "50e050") : i.Required ? FieldbookCore.Palette.Tag(FieldbookCore.Tone.Bad, "ff6a50") : "a0a0a0";
                s.Append("\n[" + col + "]" + (i.Met ? "[x] " : "[ ] ") + i.Label + (i.Required ? "" : " (optional)") + "[-]  " + SurveySpec.Bar(i.Have, 10) + " " + Math.Round(100 * i.Have) + "%");
            }

            s.Append(SurveySpec.Ready(items) ? "\n[" + FieldbookCore.Palette.Tag(FieldbookCore.Tone.Good, "50e050") + "]Survey is enough to build.[-]" : "\n[" + FieldbookCore.Palette.Tag(FieldbookCore.Tone.Bad, "ff6a50") + "]Survey more before building.[-]");
            return s.ToString();
        }

        private static void HazardLine(StringBuilder s, HazardKind k, int[] counts)
        {
            var c = Survey.ColorOf(k);
            var hex = Survey.KindShown(k) ? c.r.ToString("x2") + c.g.ToString("x2") + c.b.ToString("x2") : "606060"; // left out by the ore filter
            s.Append("\n[" + hex + "]" + Survey.Name(k) + "[-]  " + counts[(int)k]);
        }
    }
}

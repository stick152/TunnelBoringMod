using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>One stretch of a worked-out road: all road or all tunnel, its corners rounded, the pins kept as points of it.</summary>
    internal sealed class RoadRun
    {
        public bool Tunnel;
        public double Length;
        public List<RoadPoint> Shaped;
    }

    /// <summary>One of the routes PLAN ROUTE works out for a road (cheapest, shortest, flattest, along the existing roads): what it is made of, what it comes to, and where it runs.</summary>
    internal sealed class RoadAlt
    {
        public string Name;
        public RoadResult Found;
        public RoadCostWeights Searched;                          // the prices it was searched with
        public List<RoadPoint> Pins;
        public readonly List<RoadRun> Runs = new List<RoadRun>();
        public readonly List<RoadPoint> Shown = new List<RoadPoint>();   // the whole line, for drawing on the map
        public readonly RoadCostBreakdown Breakdown = new RoadCostBreakdown();
        public double Length, RoadLength, TunnelLength, Reused;
        public double Price;                                      // under the standard prices, the part on existing roads at their reduced share
        public int Tight;
    }

    /// <summary>The routes the last PLAN ROUTE worked out for one plan's leg, and how to put the plan back to how it was to lay another of them.</summary>
    internal static class RoadAlts
    {
        public static string PlanId;
        public static int LegIndex;
        public static List<string> Snapshot;             // the plan's chain before any route was laid
        public static string AppliedSig;                 // the chain after the route on show was laid: another change to the plan stops the switching
        public static readonly List<RoadAlt> Alts = new List<RoadAlt>();
        public static int Active;
        public static RoadCostWeights Standard;

        /// <summary>The plan's chain as the switching sees it: nodes, modes, widths and vias; not the status or program of a leg, which change as it is dug.</summary>
        public static string Sig(Plan plan)
        {
            var parts = new List<string>();
            foreach (var line in plan.Chain.ToLines(plan.Id))
            {
                var f = line.Split('\t');
                if (f[0] == "PL" && f.Length >= 10)
                {
                    f[6] = f[7] = f[8] = "";
                }

                parts.Add(string.Join("\t", f));
            }

            return string.Join("\n", parts.ToArray());
        }

        public static bool For(Plan plan)
        {
            return plan != null && Alts.Count > 0 && PlanId == plan.Id;
        }

        public static int CountFor(Plan plan)
        {
            return For(plan) ? Alts.Count : 0;
        }

        public static void Clear()
        {
            PlanId = null;
            Snapshot = null;
            AppliedSig = null;
            Alts.Clear();
            Active = 0;
        }

        public static Color32 ColorOf(string name)
        {
            switch (name)
            {
                case "Shortest": return MapShared.RouteTone(0, new Color32(255, 150, 40, 255));
                case "Direct": return MapShared.RouteTone(1, new Color32(255, 100, 140, 255));
                case "Flattest": return MapShared.RouteTone(2, new Color32(190, 140, 255, 255));
                case "Roads": return MapShared.RouteTone(3, new Color32(255, 220, 60, 255));
                default: return MapShared.RouteTone(4, new Color32(120, 230, 255, 255));
            }
        }
    }
}

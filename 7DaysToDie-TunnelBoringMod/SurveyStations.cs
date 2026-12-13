using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Placed survey stations (a stand-in seismic set): each reads a disc round itself into the survey of the plan it stands by, after a read time. Kept in memory and registered as
    /// the blocks load (like the shaft diggers); what a station has read is in the survey file, not here. Server only; the timer runs in real seconds and a read in progress is lost
    /// on a reload. Not done: power draw, a record that lets the map show where stations stand, tiers of set (radius, GPR or seismic), other players.
    /// </summary>
    public static class SurveyStations
    {
        private static int radius = 24;
        private static float overlap = 0.25f;

        /// <summary>Metres a station reads round itself (a stand-in for the tier of the set; the settings change it, 4 to 64).</summary>
        public static int Radius { get { return radius; } set { radius = Mathf.Clamp(value, 4, 64); } }

        /// <summary>The fraction of a disc's diameter that neighbouring discs along the lane read twice (0 to 0.9).</summary>
        public static float Overlap { get { return overlap; } set { overlap = Mathf.Clamp(value, 0f, 0.9f); } }

        /// <summary>Metres between the stations of a lane at the radius and overlap now set.</summary>
        public static float Spacing { get { return GateMath.StationSpacing(radius, overlap); } }

        public const float ReadSeconds = 20f;
        public const float PlanReach = 200f; // a station reads for the nearest plan lane within this many metres

        public sealed class Station
        {
            public Vector3i Pos;
            public bool Reading;
            public bool Done;
            public float ReadyAt;
            public string PlanId = "";
        }

        private static readonly List<Station> All = new List<Station>();

        public static IList<Station> List { get { return All; } }

        public static Station At(Vector3i pos)
        {
            return All.Find(s => s.Pos == pos);
        }

        public static Station Register(Vector3i pos)
        {
            var s = At(pos);
            if (s == null)
            {
                s = new Station { Pos = pos };
                All.Add(s);
                Tbm.Log.Out($"Survey station registered at {pos}");
            }

            return s;
        }

        public static void Unregister(Vector3i pos)
        {
            All.RemoveAll(s => s.Pos == pos);
        }

        /// <summary>The plan whose START-END line passes nearest to the point, within PlanReach, else the active plan.</summary>
        public static Plan PlanNear(Vector3 p)
        {
            Plan best = null;
            var bestD = PlanReach;
            foreach (var plan in ProjectRecords.Plans)
            {
                if (!plan.HasEnd)
                {
                    continue;
                }

                var d = DistanceToLine(p, plan.Start, plan.End);
                if (d < bestD)
                {
                    bestD = d;
                    best = plan;
                }
            }

            return best ?? ProjectRecords.ActivePlan;
        }

        private static float DistanceToLine(Vector3 p, Vector3i a, Vector3i b)
        {
            var ax = (float)a.x;
            var az = (float)a.z;
            var dx = b.x - ax;
            var dz = b.z - az;
            var len2 = dx * dx + dz * dz;
            var t = len2 <= 0f ? 0f : Mathf.Clamp01(((p.x - ax) * dx + (p.z - az) * dz) / len2);
            var cx = ax + t * dx - p.x;
            var cz = az + t * dz - p.z;
            return Mathf.Sqrt(cx * cx + cz * cz);
        }

        /// <summary>The player used the station: start its read (paying the survey charge when that is on). Returns what to tell the player.</summary>
        public static string Start(Vector3i pos, EntityPlayerLocal player)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "Survey stations only work on the host for now.";
            }

            var s = Register(pos);
            if (s.Reading)
            {
                return "The station is reading: " + Mathf.Max(0, Mathf.CeilToInt(s.ReadyAt - Time.time)) + " s left.";
            }

            var plan = PlanNear(pos.ToVector3());
            if (plan == null)
            {
                return "No plan near this station: make one on the map first.";
            }

            if (!Survey.CanAfford(player, 0, 1))
            {
                return "The station needs " + Survey.CostText(0, 1) + " for its charge.";
            }

            Survey.Pay(player, 0, 1);
            s.Reading = true;
            s.Done = false;
            s.PlanId = plan.Id;
            s.ReadyAt = Time.time + ReadSeconds;
            return "Station reading for " + plan.Name + ": " + (int)ReadSeconds + " s, " + Radius + " m round.";
        }

        public static void Tick()
        {
            if (All.Count == 0)
            {
                return;
            }

            foreach (var s in All)
            {
                if (!s.Reading || Time.time < s.ReadyAt)
                {
                    continue;
                }

                s.Reading = false;
                var plan = ProjectRecords.Plans.Find(p => p.Id == s.PlanId);
                var player = GameManager.Instance?.World?.GetPrimaryPlayer();
                string text;
                if (plan == null)
                {
                    text = "The plan this station read for is gone.";
                }
                else
                {
                    text = "Station at " + s.Pos.x + ", " + s.Pos.z + " (" + plan.Name + "): " + Survey.ReadDisc(plan, s.Pos.ToVector3() + new Vector3(0.5f, 0f, 0.5f), Radius, 2, Instrument.Surface | Instrument.Seismic);
                    s.Done = true;
                }

                if (player != null)
                {
                    GameManager.ShowTooltip(player, text);
                }
            }
        }
    }
}

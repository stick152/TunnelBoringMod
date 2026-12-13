using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The START and END of the plan being surveyed on the compass (and the game's on-screen and map markers): START green and END red, as on the terminal map. These are nav objects
    /// of our own classes (Mod/Config/nav_objects.xml), not waypoints, so they add nothing to the player's waypoint list or save. Follows the active plan.
    /// </summary>
    internal static class SurveyMarks
    {
        private const string StartClass = "tbmSurveyStart";
        private const string EndClass = "tbmSurveyEnd";
        private static NavObject start, end;
        private static Vector3 startAt, endAt;
        private static float nextAt;
        public static bool Enabled = true;

        public static void Tick()
        {
            if (Time.time < nextAt)
            {
                return;
            }

            nextAt = Time.time + 0.5f;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || world.GetPrimaryPlayer() == null || NavObjectManager.Instance == null)
            {
                Clear();
                return;
            }

            var plan = Enabled ? ProjectRecords.ActivePlan : null;
            if (plan == null)
            {
                Clear();
                return;
            }

            var sp = new Vector3(plan.Start.x + 0.5f, plan.Start.y, plan.Start.z + 0.5f);
            var ep = new Vector3(plan.End.x + 0.5f, plan.End.y, plan.End.z + 0.5f);
            Vector3 first, last;
            if (GateMarkers.ChainEnds(out first, out last))
            {
                // the gates run a little past START and END (whole chunks) and to one side: the compass shows the first and last gate
                sp = new Vector3(first.x, plan.Start.y, first.z);
                ep = new Vector3(last.x, plan.End.y, last.z);
            }

            Sync(ref start, ref startAt, StartClass, "SURVEY START", sp, true);
            Sync(ref end, ref endAt, EndClass, "SURVEY END", ep, plan.HasEnd);
        }

        private static void Sync(ref NavObject nav, ref Vector3 at, string cls, string name, Vector3 pos, bool wanted)
        {
            if (nav != null && (!wanted || (pos - at).sqrMagnitude > 0.01f))
            {
                NavObjectManager.Instance.UnRegisterNavObject(nav);
                nav = null;
            }

            if (nav == null && wanted)
            {
                nav = NavObjectManager.Instance.RegisterNavObject(cls, pos, "ui_game_symbol_map_waypoint_set");
                if (nav == null)
                {
                    return;
                }

                nav.name = name;
                nav.IsActive = true; // on the compass, not only on the map
                at = pos;
                Tbm.Log.Out($"Compass: {name} at {pos.x:0} {pos.z:0}");
            }
        }

        public static void Clear()
        {
            if (start != null && NavObjectManager.Instance != null)
            {
                NavObjectManager.Instance.UnRegisterNavObject(start);
            }

            if (end != null && NavObjectManager.Instance != null)
            {
                NavObjectManager.Instance.UnRegisterNavObject(end);
            }

            start = null;
            end = null;
        }
    }
}

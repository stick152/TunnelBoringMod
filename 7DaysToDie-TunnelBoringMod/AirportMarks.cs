using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Every airport (runway strip) on the compass, at any distance: white, and the departed or active one in amber, so the way back can always be found. The active one is the runway
    /// whose pattern the autopilot is flying, else the last one the player stood or taxied on, else the home airport. Nav objects of our own classes (Mod/Config/nav_objects.xml) with
    /// our own icon (Mod/UIAtlases), on the compass only.
    /// </summary>
    internal static class AirportMarks
    {
        private const string Class = "tbmAirport";
        private const string ActiveClass = "tbmAirportActive";
        private const string Icon = "ui_game_symbol_tbm_airport";

        private sealed class Mark
        {
            public NavObject Nav;
            public bool Active;
            public Vector3 At;
        }

        private static readonly Dictionary<int, Mark> marks = new Dictionary<int, Mark>();
        private static NavObjectManager owner;
        private static int lastOn; // the strip last stood on; 0 when none yet in this world
        private static int shownActive;
        private static float nextAt;

        /// <summary>The strip last stood on in this world, 0 when none yet: where a flight departed from.</summary>
        public static int Departed => lastOn;

        public static void Tick()
        {
            if (Time.time < nextAt)
            {
                return;
            }

            nextAt = Time.time + 0.5f;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            var mgr = NavObjectManager.Instance;
            if (mgr != owner)
            {
                marks.Clear(); // a different world: the old markers went with it
                lastOn = 0;
                shownActive = 0;
                owner = mgr;
            }

            if (me == null || mgr == null)
            {
                lastOn = 0;
                return;
            }

            var strips = Runway.List();
            var active = Active(world, me, strips);
            foreach (var s in strips)
            {
                var r = s.Heading * Mathf.Deg2Rad;
                var at = new Vector3(s.X + Mathf.Sin(r) * s.Length / 2f, s.Level + 1f, s.Z + Mathf.Cos(r) * s.Length / 2f);
                var isActive = s.Id == active;
                Mark mark;
                if (marks.TryGetValue(s.Id, out mark) && (mark.Active != isActive || (mark.At - at).sqrMagnitude > 0.01f))
                {
                    mgr.UnRegisterNavObject(mark.Nav);
                    marks.Remove(s.Id);
                    mark = null;
                }

                if (mark == null)
                {
                    var nav = mgr.RegisterNavObject(isActive ? ActiveClass : Class, at, Icon);
                    if (nav == null)
                    {
                        continue;
                    }

                    nav.IsActive = true; // on the compass
                    mark = marks[s.Id] = new Mark { Nav = nav, Active = isActive, At = at };
                }

                mark.Nav.name = s.Label;
            }

            foreach (var id in new List<int>(marks.Keys))
            {
                if (strips.FindIndex(s => s.Id == id) < 0)
                {
                    mgr.UnRegisterNavObject(marks[id].Nav);
                    marks.Remove(id);
                }
            }

            if (active != shownActive)
            {
                shownActive = active;
                var i = strips.FindIndex(s => s.Id == active);
                Tbm.Log.Out($"Compass: {strips.Count} airports, amber on {(i < 0 ? "none" : strips[i].Label)}");
            }
        }

        /// <summary>The id of the airport to show in amber, 0 for none.</summary>
        private static int Active(World world, EntityPlayerLocal me, List<Runway.RunwayInfo> strips)
        {
            var pos = me.AttachedToEntity != null ? me.AttachedToEntity.position : me.position;
            var onGround = pos.y - GyroAuto.StripLevel(world, pos.x, pos.z) < 3f;
            var home = 0;
            foreach (var s in strips)
            {
                if (s.Home)
                {
                    home = s.Id;
                }

                var r = s.Heading * Mathf.Deg2Rad;
                float ax = Mathf.Sin(r), az = Mathf.Cos(r), dx = pos.x - s.X, dz = pos.z - s.Z;
                var along = dx * ax + dz * az;
                if (onGround && along > -5f && along < s.Length + 5f && Mathf.Abs(dx * az - dz * ax) < s.Width / 2f + 8f)
                {
                    lastOn = s.Id;
                }
            }

            Runway.Approach a;
            if (GyroAuto.PatternInUse(out a))
            {
                var i = strips.FindIndex(s => Mathf.Abs(s.X - a.SX) < 1f && Mathf.Abs(s.Z - a.SZ) < 1f);
                if (i >= 0)
                {
                    return strips[i].Id;
                }
            }

            return strips.FindIndex(s => s.Id == lastOn) >= 0 ? lastOn : home;
        }
    }
}

using System.Collections.Generic;
using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The payload of <c>Laptop.Open("map", ...)</c>: where to centre the terminal map and how many metres across to show.</summary>
    internal sealed class MapTarget
    {
        public float X, Z, Extent;
    }

    /// <summary>The Map app of the laptop: the terminal map (its own class) in its window, kept in step with the window being shown, hidden or closed.</summary>
    internal sealed class MapApp : LaptopAppUi
    {
        private static MapApp active;
        private TerminalMap map;
        private bool mapWasShown;

        /// <summary>The terminal map of the laptop that is built (null before that).</summary>
        public static TerminalMap TerminalNow => active != null ? active.map : null;

        public override LaptopApp App => TbmApps.Map;

        /// <summary>The terminal map itself (null until the laptop window is built).</summary>
        public TerminalMap Terminal => map;

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            map = new TerminalMap(host.Controller, host.Xui, host.CloseLaptop);
            active = this;
        }

        /// <summary>Centres the terminal map on a place (it is brought to the front by the laptop).</summary>
        public static void CenterOn(float x, float z, float extent)
        {
            if (active != null && active.map != null)
            {
                active.map.CenterOn(x, z, extent);
            }
        }

        /// <summary>Shows the terminal map app centred on a place, <paramref name="extent"/> metres across.</summary>
        public static bool ShowAt(float x, float z, float extent)
        {
            if (active == null || active.map == null)
            {
                return false;
            }

            active.map.CenterOn(x, z, extent);
            LaptopWindows.Show(TbmApps.Map.Index);
            return true;
        }

        public override void Update()
        {
            if (map == null)
            {
                return;
            }

            var shown = LaptopWindows.Open[TbmApps.Map.Index] && !LaptopWindows.Min[TbmApps.Map.Index];
            if (shown && !mapWasShown)
            {
                map.Opened();
            }
            else if (!LaptopWindows.Open[TbmApps.Map.Index] && mapWasShown)
            {
                map.Closed(); // a plan being placed is dropped
            }

            mapWasShown = shown || (LaptopWindows.Open[TbmApps.Map.Index] && mapWasShown);
            if (shown)
            {
                map.Update();
            }

            Laptop.ZoomBlocked = shown && map.Hovered; // the terminal map zooms itself with the wheel
        }

        /// <summary>Each runway of this save, for the Everything list: GO TO opens the map centred on it.</summary>
        public override void AddItems(List<LaptopItem> all)
        {
            var me = host.Player;
            foreach (var rw in Runway.List())
            {
                var away = me != null ? Mathf.RoundToInt(Vector2.Distance(new Vector2(rw.X, rw.Z), new Vector2(me.position.x, me.position.z))) + " m away, " : "";
                all.Add(new LaptopItem
                {
                    App = TbmApps.Map, Data = rw.Id,
                    Text = "[ffc828]" + (rw.Home ? "Home airport " : "Runway ") + rw.Label + "[-]  " + away + Mathf.RoundToInt(rw.Length) + " x " + Mathf.RoundToInt(rw.Width) + " m, heading " + Mathf.RoundToInt(rw.Heading),
                    Find = "runway airport airstrip " + rw.Label + (rw.Home ? " home" : "")
                });
            }
        }

        public override void GoTo(LaptopItem it)
        {
            if (it.App == TbmApps.Map && it.Data is int)
            {
                var id = (int)it.Data;
                foreach (var rw in Runway.List())
                {
                    if (rw.Id == id)
                    {
                        var r = rw.Heading * Mathf.Deg2Rad;
                        CenterOn(rw.X + Mathf.Sin(r) * rw.Length / 2f, rw.Z + Mathf.Cos(r) * rw.Length / 2f, Mathf.Max(300f, rw.Length * 3f));
                    }
                }
            }
        }

        public override bool Binding(string name, ref string value)
        {
            switch (name)
            {
                case "tbmmapctx":
                    value = map != null && map.MenuOpen ? "true" : "false";
                    return true;
                case "tbmmapcursor":
                    value = map != null ? map.CursorText : "";
                    return true;
                case "tbmmapread":
                    value = map != null ? map.ReadText : "";
                    return true;
                case "tbmmapplansel":
                    value = map != null ? map.PlanSelText : "";
                    return true;
                case "tbmmaproutesel":
                    value = map != null ? map.RouteSelText : "";
                    return true;
                case "tbmmapsurveytog":
                    value = map != null && map.SurveyToggleShown ? "true" : "false";
                    return true;
                case "tbmmapsurveychk":
                    value = Survey.Hidden ? "[ ] SURVEY" : "[x] SURVEY";
                    return true;
                case "tbmmaplegend":
                    value = map != null ? map.LegendText : "";
                    return true;
                case "tbmmapstatus":
                    value = map != null ? map.StatusText : "";
                    return true;
            }

            return false;
        }
    }
}

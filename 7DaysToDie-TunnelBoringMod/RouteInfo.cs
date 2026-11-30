using System;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Data readout on the plan view: the map's cursor line says which route is under the cursor (its chainage, floor, ground and cover),
    /// and which route a TBM pin is nearest to. It is the game's own cursor label, so it works with the mouse and the controller cursor alike.
    /// </summary>
    public static class RouteInfo
    {
        private const string PinPrefix = "TBM ";

        private struct Hit
        {
            public string Alignment;
            public int Chain;
            public Vector3i Cell;
            public double Distance;
            public int Height;
        }

        /// <summary>The recorded cell nearest to a point of the ground, within a distance.</summary>
        private static bool Nearest(double x, double z, double within, out Hit hit)
        {
            hit = new Hit { Distance = within };
            var found = false;
            foreach (var s in ProjectRecords.Sections)
            {
                if (s.Void)
                {
                    continue;
                }

                var n = s.Points.Count > 0 ? s.Points.Count : Math.Max(0, s.To - s.From);
                for (var i = 0; i < n; i++)
                {
                    Vector3i c;
                    if (s.Points.Count > 0)
                    {
                        c = s.Points[i];
                    }
                    else
                    {
                        var t = (i + 1f) / n;
                        c = new Vector3i(Mathf.RoundToInt(Mathf.Lerp(s.Start.x, s.End.x, t)), Mathf.RoundToInt(Mathf.Lerp(s.Start.y, s.End.y, t)), Mathf.RoundToInt(Mathf.Lerp(s.Start.z, s.End.z, t)));
                    }

                    var d = Math.Sqrt((c.x + 0.5 - x) * (c.x + 0.5 - x) + (c.z + 0.5 - z) * (c.z + 0.5 - z));
                    if (d < hit.Distance)
                    {
                        hit = new Hit { Alignment = s.Alignment, Chain = s.From + i + 1, Cell = c, Distance = d, Height = s.Height > 0 ? s.Height : 3 };
                        found = true;
                    }
                }
            }

            return found;
        }

        private static string Describe(Hit h)
        {
            var world = GameManager.Instance.World;
            var ground = world != null ? world.GetHeightAt(h.Cell.x, h.Cell.z) : 0f;
            var roof = h.Cell.y + h.Height;
            return h.Alignment + " " + ProjectRecords.Chain(h.Chain) + "   floor " + h.Cell.y + "  ground " + ground.ToString("0") + "  cover " + (ground - roof).ToString("0") + " m";
        }

        private static readonly string[] Compass = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>How long the plan is as the crow flies, which way, and the overall rise of the ground between its ends.</summary>
        private static string PlanText(Plan plan)
        {
            if (!plan.HasEnd)
            {
                return "start of " + plan.Name + " (the next point from the map menu is its end)";
            }

            return Describe(plan.Name, plan.Start, plan.End);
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

        public static Plan Hovered; // the plan whose START or END the cursor is on, if any

        public static void Tick(XUiC_MapArea area)
        {
            Hovered = null;
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer || (ProjectRecords.Sections.Count == 0 && ProjectRecords.Plans.Count == 0 && !RoutePreview.Has) || !area.bMouseOverMap && area.closestMouseOverNavObject == null)
            {
                return;
            }

            var cursor = area.xui.playerUI.CursorController.GetScreenPosition();
            var at = area.screenPosToWorldPos((Vector3)cursor, false);

            var pin = area.closestMouseOverNavObject;
            // a plan point (drawn on the plan layer): within a few pixels of the cursor
            var pointReach = 9.0 * area.zoomScale / RouteMap.PixelsPerMetre;
            foreach (var pl in ProjectRecords.Plans)
            {
                var isStart = Math.Abs(at.x - (pl.Start.x + 0.5)) <= pointReach && Math.Abs(at.z - (pl.Start.z + 0.5)) <= pointReach;
                var isEnd = pl.HasEnd && Math.Abs(at.x - (pl.End.x + 0.5)) <= pointReach && Math.Abs(at.z - (pl.End.z + 0.5)) <= pointReach;
                if (isStart || isEnd)
                {
                    Hovered = pl;
                    area.uiLblCursorPos.Text = pl.Name + (isStart ? " START   " : " END   ") + PlanText(pl);
                    area.uiLblCursorPos.IsVisible = true;
                    return;
                }
            }

            if (pin != null && pin.name != null && pin.name.StartsWith(PinPrefix))
            {
                var p = pin.GetPosition() + Origin.position; // nav object positions are relative to the floating origin
                var text = pin.name + "   " + Mathf.RoundToInt(p.x) + ", " + Mathf.RoundToInt(p.z);
                if (Nearest(p.x, p.z, 400, out var near))
                {
                    text += "   " + near.Distance.ToString("0") + " m from " + Describe(near);
                }
                else
                {
                    text += "   no route within 400 m";
                }

                area.uiLblCursorPos.Text = text;
                area.uiLblCursorPos.IsVisible = true;
                return;
            }

            var found = Survey.Hazards.Count > 0 ? Survey.Describe((int)Math.Floor(at.x), (int)Math.Floor(at.z)) : null;
            if (found != null)
            {
                area.uiLblCursorPos.Text = found;
                area.uiLblCursorPos.IsVisible = true;
                return;
            }

            // ten screen pixels of reach, whatever the zoom
            var reach = 10.0 * area.zoomScale / RouteMap.PixelsPerMetre;
            for (var i = 0; i < RoutePreview.Nodes.Count; i++)
            {
                var n = RoutePreview.Nodes[i];
                if (Math.Sqrt((n.Cell.x + 0.5 - at.x) * (n.Cell.x + 0.5 - at.x) + (n.Cell.z + 0.5 - at.z) * (n.Cell.z + 0.5 - at.z)) <= Math.Max(2.0, reach))
                {
                    area.uiLblCursorPos.Text = (RoutePreview.Proposal ? RoutePreview.ActiveName + " node " : "Node ") + (i + 1) + " of " + RoutePreview.Nodes.Count + ": " + n.Text + " ends here   " + ProjectRecords.Chain(n.Index + 1) + "   floor " + n.Cell.y;
                    area.uiLblCursorPos.IsVisible = true;
                    return;
                }
            }

            if (Nearest(at.x, at.z, Math.Max(2.0, reach), out var hit))
            {
                area.uiLblCursorPos.Text = Describe(hit);
                area.uiLblCursorPos.IsVisible = true;
            }
        }
    }
}

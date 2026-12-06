using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The route map (see Documentation/Design.md): the tunnel alignments drawn on the game's own map (the M key), so panning, zooming,
    /// the mouse, the keyboard, the controller and waypoints all work as the player already knows them. The routes are one transparent
    /// texture laid under the map's icons and kept in step with the map's pan and zoom. It is drawn from the project records (the cells
    /// each section bored) on the host and in single player; a remote client has no records and sees the plain map.
    /// </summary>
    public static class RouteMap
    {
        public const float PixelsPerMetre = 2.1190476f; // the map's own world to screen factor at zoom 1 (XUiC_MapArea.worldPosToScreenPos)
        private const int MaxSide = 2040;
        private const int Pad = 8;

        private static GameObject root;
        private static UITexture widget;
        private static Texture2D texture;
        private static Color32[] px;
        private static int texW, texH, mpp = 1;
        private static double originX, originZ;
        private static string signature = "";
        private static float nextRedraw;
        private static int penLevel;
        private static float nextCheck;

        // Opening the map on a project: the centre and zoom are applied by the first update after the map shows.
        private static bool pending;
        private static float pendingX, pendingZ, pendingZoom;

        /// <summary>One colour per route within a project, cycled.</summary>
        private static readonly Color32[] Palette =
        {
            new Color32(255, 190, 40, 255), new Color32(96, 190, 255, 255), new Color32(255, 100, 100, 255),
            new Color32(120, 220, 120, 255), new Color32(220, 130, 240, 255), new Color32(80, 230, 220, 255),
        };

        private static readonly Color32 VoidColor = new Color32(150, 144, 130, 130);
        private static readonly Color32 TickColor = new Color32(255, 255, 255, 255);
        private static readonly Color32 StartColor = new Color32(80, 200, 80, 255);

        /// <summary>Open the game's map centred on a project's works, zoomed to show them all. False when the project has nothing recorded.</summary>
        /// <summary>The middle of a project's recorded work and how many metres across it is (with a margin). False if nothing is recorded.</summary>
        public static bool ProjectBounds(Project project, out float x, out float z, out float extent)
        {
            x = z = extent = 0f;
            if (project == null)
            {
                return false;
            }

            double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
            foreach (var s in ProjectRecords.Sections)
            {
                if (s.Void || !ProjectRecords.SectionInProject(s, project))
                {
                    continue;
                }

                Action<Vector3i> see = c =>
                {
                    minX = Math.Min(minX, c.x);
                    maxX = Math.Max(maxX, c.x);
                    minZ = Math.Min(minZ, c.z);
                    maxZ = Math.Max(maxZ, c.z);
                };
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

        public static bool OpenAt(XUi xui, Project project)
        {
            float x, z, extent;
            if (xui == null || !ProjectBounds(project, out x, out z, out extent))
            {
                return false;
            }

            pendingX = x;
            pendingZ = z;
            pendingZoom = (float)Math.Max(0.7, Math.Min(6.15, extent * PixelsPerMetre / 560.0));
            pending = true;
            xui.playerUI.windowManager.Close(XUiC_TbmUnit.Group);
            XUiC_WindowSelector.OpenSelectorAndWindow(xui.playerUI.entityPlayer, "map"); // the way the game opens it: the paging bar and the map together
            return true;
        }

        /// <summary>Called after every update of the game's map area.</summary>
        public static void Tick(XUiC_MapArea area)
        {
            try
            {
                if (area == null || area.windowGroup == null || !area.windowGroup.isShowing || area.transformSpritesParent == null)
                {
                    TbmMode.LaptopMap = false;
                    RouteProfile.Close(); // the map closed: it opens on the plan again
                    Corners.Hide();
                    CarrierMarks.Hide();
                    PlacementMode.Cancel();
                    return;
                }

                if (!TbmMode.Active)
                {
                    // not riding a carrier (or holding the laptop): the map is the game's own
                    RouteProfile.Close();
                    PlacementMode.Cancel();
                    Hide();
                    Corners.Hide();
                    CarrierMarks.Hide();
                    return;
                }

                Survey.Follow(ProjectRecords.ActivePlan ?? ProjectRecords.Plans.FindLast(p => p.HasEnd));
                Corners.Tick(area);

                // The game draws its map once when it opens; while a carrier digs, redraw it now and then so the fog lifts as the player moves
                if (Time.time >= nextRedraw && (BoringJobs.AnyRunning || SurveyFlight.Flying))
                {
                    nextRedraw = Time.time + 2f;
                    area.bShouldRedrawMap = true;
                }

                RouteProfile.Keys(area);
                if (RouteProfile.Active)
                {
                    CarrierMarks.Hide();
                    Hide();
                    PlacementMode.Hide();
                    RouteProfile.Show(area);
                    return;
                }

                RouteInfo.Tick(area);
                CarrierMarks.Tick(area);
                PlacementMode.Tick(area);

                if (pending)
                {
                    pending = false;
                    area.PositionMapAt(new Vector3(pendingX, 0f, pendingZ));
                    area.zoomScale = area.targetZoomScale = pendingZoom;
                }

                if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                {
                    Hide();
                    return;
                }

                if (Time.time >= nextCheck)
                {
                    nextCheck = Time.time + 1f;
                    RoutePreview.Refresh();
                    Rebuild(area);
                }

                if (root == null || widget == null || texture == null || !root.activeSelf)
                {
                    return;
                }

                // keep the picture on the ground it shows: the same mapping the map uses for its own icons
                var k = PixelsPerMetre / area.zoomScale;
                var centreX = originX + texW * mpp / 2.0;
                var centreZ = originZ + texH * mpp / 2.0;
                widget.width = Math.Max(1, (int)Math.Round(texW * mpp * k));
                widget.height = Math.Max(1, (int)Math.Round(texH * mpp * k));
                root.transform.localPosition = new Vector3(
                    (float)((centreX - area.mapMiddlePosPixel.x) * k + area.cTexMiddle.x),
                    (float)((centreZ - area.mapMiddlePosPixel.y) * k - area.cTexMiddle.y), 0f);
            }
            catch (Exception ex)
            {
                if (nextCheck < Time.time + 5f)
                {
                    nextCheck = Time.time + 30f;
                    Log.Warning($"[{TunnelBoringModApi.ModId}] Route map: {ex}");
                }
            }
        }

        /// <summary>Repaint the plan layer on the next check (after the profile mode, or when the records changed).</summary>
        public static void Invalidate()
        {
            signature = "";
        }

        private static void PlanMarker(int x, int y, Color32 colour)
        {
            Pen(x, y, 11, new Color32(18, 16, 14, 255));
            Pen(x, y, 9, colour);
            Pen(x, y, 3, new Color32(18, 16, 14, 255));
        }

        private static void Hide()
        {
            if (root != null && root.activeSelf)
            {
                root.SetActive(false);
                signature = ""; // hidden: the next time it shows it must be repainted and switched on again
                nextCheck = 0f;
            }
        }

        private static void Rebuild(XUiC_MapArea area)
        {
            var current = ProjectRecords.Current; // loads the records of this save game
            if (!RoutePreview.Has && ProjectRecords.Plans.Count == 0 && (current == null || ProjectRecords.Sections.Count == 0))
            {
                Hide();
                return;
            }

            // The line weight follows the zoom: a 1 m cell must stay visible when the map is zoomed out.
            var level = area.zoomScale <= 1.6f ? 1 : area.zoomScale <= 3.2f ? 2 : 3;
            var points = 0;
            var voids = 0;
            foreach (var s in ProjectRecords.Sections)
            {
                points += s.Points.Count + 2;
                voids += s.Void ? 1 : 0;
            }

            var sig = ProjectRecords.Sections.Count + "/" + points + "/" + voids + "/" + ProjectRecords.Alignments.Count + "/" + level + "/" + RoutePreview.Version + "/" + Survey.Version + "/" + (SurveyFlight.Flying ? (int)(SurveyFlight.Along / 40) : -1) + "/" + ProjectRecords.Shafts.Count + ProjectRecords.Shafts.FindAll(x => x.Void).Count + "/" + ProjectRecords.Plans.Count + ProjectRecords.Plans.FindAll(x => x.HasEnd).Count;
            if (sig == signature && root != null && texture != null)
            {
                return;
            }

            signature = sig;
            penLevel = level;
            Paint();
            if (root == null)
            {
                root = new GameObject("TunnelBoringModRoutes");
                root.layer = area.transformSpritesParent.gameObject.layer;
                root.transform.SetParent(area.transformSpritesParent, false);
                widget = root.AddComponent<UITexture>();
                widget.depth = 0;
            }

            root.SetActive(true);
            widget.mainTexture = texture;
        }

        private static void Plot(int x, int y, Color32 c)
        {
            if (x >= 0 && y >= 0 && x < texW && y < texH)
            {
                px[y * texW + x] = c;
            }
        }

        private static void Pen(int x, int y, int r, Color32 c)
        {
            for (var dy = 0; dy < r; dy++)
            {
                for (var dx = 0; dx < r; dx++)
                {
                    Plot(x + dx - (r - 1) / 2, y + dy - (r - 1) / 2, c);
                }
            }
        }

        private static void Line(int x0, int y0, int x1, int y1, int r, Color32 c, bool dashed)
        {
            var dx = Math.Abs(x1 - x0);
            var dy = -Math.Abs(y1 - y0);
            var sx = x0 < x1 ? 1 : -1;
            var sy = y0 < y1 ? 1 : -1;
            var err = dx + dy;
            var n = 0;
            while (true)
            {
                if (!dashed || (n / 2) % 2 == 0)
                {
                    Pen(x0, y0, r, c);
                }

                n++;
                if (x0 == x1 && y0 == y1)
                {
                    break;
                }

                var e2 = 2 * err;
                if (e2 >= dy)
                {
                    err += dy;
                    x0 += sx;
                }

                if (e2 <= dx)
                {
                    err += dx;
                    y0 += sy;
                }
            }
        }

        /// <summary>Draw every project's routes into the texture (transparent where there is nothing), sized to just hold them.</summary>
        private static void Paint()
        {
            int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
            Action<Vector3i> see = c =>
            {
                minX = Math.Min(minX, c.x);
                maxX = Math.Max(maxX, c.x);
                minZ = Math.Min(minZ, c.z);
                maxZ = Math.Max(maxZ, c.z);
            };
            foreach (var s in ProjectRecords.Sections)
            {
                see(s.Start);
                see(s.End);
                foreach (var p in s.Points)
                {
                    see(p);
                }
            }

            foreach (var c in RoutePreview.Cells)
            {
                see(c);
            }

            foreach (var alt in RoutePreview.Alts)
            {
                foreach (var c in alt.Cells)
                {
                    see(c);
                }
            }

            foreach (var key in Survey.Hazards.Keys)
            {
                see(key);
            }

            var boxPlan = Survey.Has || SurveyFlight.Flying ? ProjectRecords.Plans.Find(p => p.Id == Survey.PlanId && p.HasEnd) : null;
            int bx0 = 0, bx1 = 0, bz0 = 0, bz1 = 0;
            if (boxPlan != null)
            {
                Survey.Box(boxPlan, out bx0, out bx1, out bz0, out bz1);
                see(new Vector3i(bx0, 0, bz0));
                see(new Vector3i(bx1, 0, bz1));
            }

            foreach (var sh in ProjectRecords.Shafts)
            {
                see(sh.Tunnel);
                see(sh.Centre);
            }

            foreach (var pl in ProjectRecords.Plans)
            {
                see(pl.Start);
                if (pl.HasEnd)
                {
                    see(pl.End);
                }
            }

            if (minX > maxX)
            {
                minX = maxX = minZ = maxZ = 0;
            }

            mpp = Math.Max(1, (Math.Max(maxX - minX, maxZ - minZ) + 2 * Pad * 2) / MaxSide + 1);
            var w = (maxX - minX + 1) / mpp + 2 * Pad + 1;
            var h = (maxZ - minZ + 1) / mpp + 2 * Pad + 1;
            if (texture == null || texture.width != w || texture.height != h)
            {
                if (texture != null)
                {
                    UnityEngine.Object.Destroy(texture);
                }

                texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.RouteMap" };
                px = new Color32[w * h];
            }

            texW = w;
            texH = h;
            originX = minX - Pad * mpp;
            originZ = minZ - Pad * mpp;
            var clear = new Color32(0, 0, 0, 0);
            for (var i = 0; i < px.Length; i++)
            {
                px[i] = clear;
            }

            // colour index of each alignment within its project
            var index = new Dictionary<string, int>();
            var perProject = new Dictionary<string, int>();
            foreach (var a in ProjectRecords.Alignments)
            {
                int n;
                perProject.TryGetValue(a.Project, out n);
                index[a.Id] = n;
                perProject[a.Project] = n + 1;
            }

            Func<Vector3i, int> X = c => (c.x - (int)originX) / mpp;
            Func<Vector3i, int> Y = c => (c.z - (int)originZ) / mpp;
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var s in ProjectRecords.Sections)
                {
                    if (s.Void != (pass == 0))
                    {
                        continue;
                    }

                    int ci;
                    index.TryGetValue(s.Alignment, out ci);
                    var color = s.Void ? VoidColor : Palette[ci % Palette.Length];
                    var x0 = X(s.Start);
                    var y0 = Y(s.Start);
                    if (s.Points.Count == 0)
                    {
                        Line(x0, y0, X(s.End), Y(s.End), penLevel, color, true); // recorded before the map: a straight guess
                        continue;
                    }

                    foreach (var p in s.Points)
                    {
                        Line(x0, y0, X(p), Y(p), penLevel, color, s.Void);
                        x0 = X(p);
                        y0 = Y(p);
                    }
                }
            }

            // chainage: a small mark every 10 m, a bigger one every 50 m (fewer as the map zooms out)
            foreach (var s in ProjectRecords.Sections)
            {
                if (s.Void)
                {
                    continue;
                }

                for (var k = 0; k < s.Points.Count; k++)
                {
                    var chain = s.From + k + 1;
                    if (chain % 50 == 0 && penLevel <= 2)
                    {
                        Pen(X(s.Points[k]), Y(s.Points[k]), 5, TickColor);
                    }
                    else if (chain % 10 == 0 && penLevel == 1)
                    {
                        Pen(X(s.Points[k]), Y(s.Points[k]), 3, TickColor);
                    }
                }
            }

            // the first cell of each route
            var seen = new HashSet<string>();
            foreach (var s in ProjectRecords.Sections)
            {
                if (!s.Void && s.From == 0 && seen.Add(s.Alignment))
                {
                    Pen(X(s.Start), Y(s.Start), 7, StartColor);
                }
            }

            // the survey: a dot on each column that holds something under the ground (structure, water, void, ore)
            foreach (var kv in Survey.Hazards)
            {
                Color32 hc;
                if (Survey.ColumnColor(kv.Value, out hc))
                {
                    hc.a = 200;
                    Pen(X(kv.Key), Y(kv.Key), 1, hc);
                }
            }

            // the survey region: its box, and during a flight the lanes (read so far bright, to come dim) and where the player is
            if (boxPlan != null)
            {
                var edge = new Color32(120, 200, 255, 255);
                Line(X(new Vector3i(bx0, 0, bz0)), Y(new Vector3i(bx0, 0, bz0)), X(new Vector3i(bx1, 0, bz0)), Y(new Vector3i(bx1, 0, bz0)), penLevel, edge, false);
                Line(X(new Vector3i(bx1, 0, bz0)), Y(new Vector3i(bx1, 0, bz0)), X(new Vector3i(bx1, 0, bz1)), Y(new Vector3i(bx1, 0, bz1)), penLevel, edge, false);
                Line(X(new Vector3i(bx1, 0, bz1)), Y(new Vector3i(bx1, 0, bz1)), X(new Vector3i(bx0, 0, bz1)), Y(new Vector3i(bx0, 0, bz1)), penLevel, edge, false);
                Line(X(new Vector3i(bx0, 0, bz1)), Y(new Vector3i(bx0, 0, bz1)), X(new Vector3i(bx0, 0, bz0)), Y(new Vector3i(bx0, 0, bz0)), penLevel, edge, false);
                if (SurveyFlight.Flying)
                {
                    var length = Survey.PathLength;
                    var done = new Color32(120, 255, 160, 255);
                    var todo = new Color32(120, 200, 255, 110);
                    double px0, pz0;
                    Survey.PathPoint(0, out px0, out pz0);
                    for (double a = 16; a < length + 16; a += 16)
                    {
                        double px1, pz1;
                        Survey.PathPoint(a, out px1, out pz1);
                        var from = new Vector3i((int)px0, 0, (int)pz0);
                        var to = new Vector3i((int)px1, 0, (int)pz1);
                        var over = a <= SurveyFlight.Along || Survey.IsCovered(to.x, to.z); // flown, or surveyed before
                        Line(X(from), Y(from), X(to), Y(to), penLevel, over ? done : todo, !over);
                        px0 = px1;
                        pz0 = pz1;
                    }

                    double fx, fz;
                    Survey.PathPoint(SurveyFlight.Along, out fx, out fz);
                    var here = new Vector3i((int)fx, 0, (int)fz);
                    Pen(X(here), Y(here), 9, new Color32(255, 255, 255, 255));
                    Pen(X(here), Y(here), 5, new Color32(60, 160, 255, 255));
                }
            }

            // manhole shafts: a line from the tunnel to the shaft and a teal ring where it is
            foreach (var sh in ProjectRecords.Shafts)
            {
                if (sh.Void)
                {
                    continue;
                }

                var teal = new Color32(70, 210, 200, 255);
                Line(X(sh.Tunnel), Y(sh.Tunnel), X(sh.Centre), Y(sh.Centre), penLevel, teal, false);
                Pen(X(sh.Centre), Y(sh.Centre), 7, teal);
                Pen(X(sh.Centre), Y(sh.Centre), 3, new Color32(18, 16, 14, 255));
            }

            // a plan's guide: a dashed amber line from its START to its END (the route between them is what the proposals will fill in)
            foreach (var pl in ProjectRecords.Plans)
            {
                if (pl.HasEnd)
                {
                    Line(X(pl.Start), Y(pl.Start), X(pl.End), Y(pl.End), penLevel, new Color32(255, 190, 40, 255), true);
                }
            }

            // the plan points: START green, END red, each with a dark centre (hovering one names the plan)
            foreach (var pl in ProjectRecords.Plans)
            {
                PlanMarker(X(pl.Start), Y(pl.Start), new Color32(90, 230, 110, 255));
                if (pl.HasEnd)
                {
                    PlanMarker(X(pl.End), Y(pl.End), new Color32(240, 70, 60, 255));
                }
            }

            // the dry run: the program on the carrier's queue, walked from where it stands, dashed and pale
            if (RoutePreview.Has)
            {
                // the other proposals, fainter, each in its own colour, under the one chosen
                for (var ai = 0; ai < RoutePreview.Alts.Count; ai++)
                {
                    if (ai == RoutePreview.Active)
                    {
                        continue;
                    }

                    var other = RoutePreview.Alts[ai];
                    var faint = RoutePreview.ColorOf(other.Name);
                    faint.a = 150;
                    var ox = X(other.Start);
                    var oy = Y(other.Start);
                    var oat = 0;
                    foreach (var c in other.Cells)
                    {
                        if ((oat++ / 2) % 3 == 0)
                        {
                            Line(ox, oy, X(c), Y(c), penLevel, faint, false);
                        }

                        ox = X(c);
                        oy = Y(c);
                    }

                    if (other.Cells.Count > 0)
                    {
                        Pen(ox, oy, 5, faint);
                    }
                }

                var ghost = RoutePreview.Proposal ? RoutePreview.ColorOf(RoutePreview.ActiveName) : new Color32(120, 230, 255, 255);
                var gx = X(RoutePreview.Start);
                var gy = Y(RoutePreview.Start);
                var at = 0;
                foreach (var c in RoutePreview.Cells)
                {
                    // each step is one cell, so the dashes are counted in cells across the whole line: four metres drawn, four left out
                    if ((at++ / 4) % 2 == 0)
                    {
                        Line(gx, gy, X(c), Y(c), penLevel, ghost, false);
                    }

                    gx = X(c);
                    gy = Y(c);
                }

                // task nodes: a white square with a dark centre where each segment ends
                foreach (var n in RoutePreview.Nodes)
                {
                    Pen(X(n.Cell), Y(n.Cell), 7, new Color32(255, 255, 255, 255));
                    Pen(X(n.Cell), Y(n.Cell), 3, new Color32(18, 16, 14, 255));
                }

                Pen(X(RoutePreview.Start), Y(RoutePreview.Start), 7, ghost);
                Pen(gx, gy, 7, new Color32(255, 120, 120, 255)); // where it would end
            }

            texture.SetPixels32(px);
            texture.Apply();
        }
    }

    /// <summary>Hooks the game's map area so the routes follow its pan and zoom.</summary>
    [HarmonyPatch(typeof(XUiC_MapArea), "Update")]
    public static class RouteMapPatch
    {
        public static void Postfix(XUiC_MapArea __instance)
        {
            RouteMap.Tick(__instance);
        }
    }
}

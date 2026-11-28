using System;
using System.Collections.Generic;
using System.Reflection;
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
        private const float PixelsPerMetre = 2.1190476f; // the map's own world to screen factor at zoom 1 (XUiC_MapArea.worldPosToScreenPos)
        private const int MaxSide = 2040;
        private const int Pad = 8;

        private static GameObject root;
        private static UITexture widget;
        private static Texture2D texture;
        private static Color32[] px;
        private static int texW, texH, mpp = 1;
        private static double originX, originZ;
        private static string signature = "";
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
        public static bool OpenAt(XUi xui, Project project)
        {
            if (project == null || xui == null)
            {
                return false;
            }

            double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
            foreach (var s in ProjectRecords.Sections)
            {
                if (s.Void || !s.Alignment.StartsWith(project.Code + "-"))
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

            pendingX = (float)((minX + maxX) / 2.0 + 0.5);
            pendingZ = (float)((minZ + maxZ) / 2.0 + 0.5);
            var extent = Math.Max(maxX - minX, maxZ - minZ) + 40; // metres across, with a margin
            pendingZoom = (float)Math.Max(0.7, Math.Min(6.15, extent * PixelsPerMetre / 560.0));
            pending = true;
            xui.playerUI.windowManager.Close("tbmWindow");
            xui.playerUI.windowManager.Open("map", true);
            return true;
        }

        /// <summary>Called after every update of the game's map area.</summary>
        public static void Tick(XUiC_MapArea area)
        {
            try
            {
                if (area == null || area.windowGroup == null || !area.windowGroup.isShowing || area.transformSpritesParent == null)
                {
                    if (profile)
                    {
                        profile = false; // the map closed: it opens on the plan again
                        if (profRoot != null)
                        {
                            profRoot.SetActive(false);
                        }
                    }

                    return;
                }

                if (Input.GetKeyDown(KeyCode.F8) && !PopupOpen(area))
                {
                    ToggleProfile(area);
                }

                if (profile)
                {
                    Hide();
                    ShowProfile(area);
                    return;
                }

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

        // ---- profile mode (spike) ----
        // The map view is moved to a blank corner of the world map where a profile image sits: east is chainage, north is elevation (stretched).
        private const int Exag = 4;
        private const int Margin = 150;
        private const int Length = 500;
        private static bool profile;
        private static Vector2 savedMid;
        private static float savedZoom;
        private static GameObject profRoot;
        private static UITexture profWidget;
        private static Texture2D profTex;
        private static double profX0, profZ0;
        private static int profW, profH;
        private static readonly MethodInfo CursorToWorld = AccessTools.Method(typeof(XUiC_MapArea), "screenPosToWorldPos");

        private static bool PopupOpen(XUiC_MapArea area)
        {
            var w = area.xui.GetWindow("mapAreaEnterWaypointName");
            return w != null && w.IsVisible;
        }

        private static void ToggleProfile(XUiC_MapArea area)
        {
            var world = GameManager.Instance.World;
            if (profile)
            {
                profile = false;
                if (profRoot != null)
                {
                    profRoot.SetActive(false);
                }

                area.PositionMapAt(new Vector3(savedMid.x, 0f, savedMid.y));
                area.mapMiddlePosPixel = savedMid;
                area.zoomScale = area.targetZoomScale = savedZoom;
                signature = ""; // repaint the plan layer
                return;
            }

            var player = area.xui.playerUI.entityPlayer;
            if (world == null || player == null)
            {
                return;
            }

            savedMid = area.mapMiddlePosPixel;
            savedZoom = area.targetZoomScale;
            var corner = world.ClampToValidWorldPosForMap(new Vector2(-1e7f, -1e7f));
            profX0 = corner.x + 100;
            profZ0 = corner.y + 100;

            // the natural ground along a line east from the player, from the world heightmap (no chunk needs to be loaded)
            var x0 = Mathf.FloorToInt(player.position.x);
            var z0 = Mathf.FloorToInt(player.position.z);
            var surface = new float[Length + 1];
            var top = 0f;
            for (var i = 0; i <= Length; i++)
            {
                surface[i] = world.GetHeightAt(x0 + i, z0);
                top = Mathf.Max(top, surface[i]);
            }

            profW = Length + 2 * Margin;
            profH = Math.Min(2000, (int)(top * Exag) + 2 * Margin);
            if (profTex == null || profTex.width != profW || profTex.height != profH)
            {
                if (profTex != null)
                {
                    UnityEngine.Object.Destroy(profTex);
                }

                profTex = new Texture2D(profW, profH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.Profile" };
            }

            var buf = new Color32[profW * profH];
            var sky = new Color32(34, 36, 42, 255);
            var rock = new Color32(96, 78, 58, 255);
            var bed = new Color32(70, 70, 76, 255);
            var line = new Color32(240, 236, 220, 255);
            var gridc = new Color32(52, 54, 62, 255);
            for (var i = 0; i < buf.Length; i++)
            {
                buf[i] = sky;
            }

            var floorY = Mathf.Max(6f, surface[0] - 12f);
            var roofY = floorY + 4f;
            for (var c = 0; c <= Length; c++)
            {
                var px = Margin + c;
                var ys = Margin + (int)(surface[c] * Exag);
                for (var py = Margin; py < ys && py < profH; py++)
                {
                    var e = (py - Margin) / (float)Exag;
                    var thin = surface[c] - roofY < 3f;
                    buf[py * profW + px] = e < 3f ? bed : (e >= floorY && e <= roofY ? new Color32(20, 18, 16, 255) : (thin && e > roofY ? new Color32(150, 60, 50, 255) : rock));
                }

                if (ys >= 0 && ys < profH)
                {
                    buf[ys * profW + px] = line;
                }

                var fy = Margin + (int)(floorY * Exag);
                var ry = Margin + (int)(roofY * Exag);
                buf[fy * profW + px] = new Color32(255, 190, 40, 255);
                buf[ry * profW + px] = new Color32(255, 190, 40, 255);
            }

            // grid: every 10 m of elevation, every 50 m of chainage
            for (var e = 0; e * Exag + Margin < profH; e += 10)
            {
                for (var px = Margin; px <= Margin + Length; px += 2)
                {
                    buf[(Margin + e * Exag) * profW + px] = gridc;
                }
            }

            for (var c = 0; c <= Length; c += 50)
            {
                for (var py = Margin; py < profH - Margin / 2; py += 2)
                {
                    buf[py * profW + Margin + c] = gridc;
                }
            }

            profTex.SetPixels32(buf);
            profTex.Apply();
            profile = true;
            area.PositionMapAt(new Vector3((float)(profX0 + profW / 2.0), 0f, (float)(profZ0 + profH / 2.0)));
            area.zoomScale = area.targetZoomScale = 2.5f;
            Log.Out($"[{TunnelBoringModApi.ModId}] Profile spike: corner {corner.x},{corner.y}, image {profW}x{profH}, top {top:0.0} m, start surface {surface[0]:0.0} m");
        }

        private static void ShowProfile(XUiC_MapArea area)
        {
            if (profRoot == null)
            {
                profRoot = new GameObject("TunnelBoringModProfile");
                profRoot.layer = area.transformSpritesParent.gameObject.layer;
                profRoot.transform.SetParent(area.transformSpritesParent, false);
                profWidget = profRoot.AddComponent<UITexture>();
                profWidget.depth = 0;
            }

            profRoot.SetActive(true);
            profWidget.mainTexture = profTex;
            var k = PixelsPerMetre / area.zoomScale;
            profWidget.width = Math.Max(1, (int)Math.Round(profW * k));
            profWidget.height = Math.Max(1, (int)Math.Round(profH * k));
            var cx = profX0 + profW / 2.0;
            var cz = profZ0 + profH / 2.0;
            profRoot.transform.localPosition = new Vector3(
                (float)((cx - area.mapMiddlePosPixel.x) * k + area.cTexMiddle.x),
                (float)((cz - area.mapMiddlePosPixel.y) * k - area.cTexMiddle.y), 0f);

            // the readout under the cursor: chainage and elevation, not world coordinates
            var cursor = area.xui.playerUI.CursorController.GetScreenPosition();
            var at = (Vector3)CursorToWorld.Invoke(area, new object[] { (Vector3)cursor, false });
            var chain = at.x - (profX0 + Margin);
            var elev = (at.z - (profZ0 + Margin)) / Exag;
            area.uiLblCursorPos.Text = "chainage " + chain.ToString("0") + " m   elevation " + elev.ToString("0.0") + " m   (x" + Exag + " vertical)";
        }

        private static void Hide()
        {
            if (root != null && root.activeSelf)
            {
                root.SetActive(false);
            }
        }

        private static void Rebuild(XUiC_MapArea area)
        {
            var current = ProjectRecords.Current; // loads the records of this save game
            if (current == null || ProjectRecords.Sections.Count == 0)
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

            var sig = ProjectRecords.Sections.Count + "/" + points + "/" + voids + "/" + ProjectRecords.Alignments.Count + "/" + level;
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

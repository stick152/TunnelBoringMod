using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The route profile (long section), shown by the game's own map: while it is on, the map view sits in a blank corner of the world map
    /// where a profile image is laid out, east for chainage along the route and north for elevation (stretched), so the map's pan, zoom,
    /// mouse, keyboard and controller work on it. It draws the ground (from the chunk where one is loaded, else from the world heightmap),
    /// the bedrock layer, the floor and roof the machine cut, the cover over the roof (thin cover in red) and the grade of each slope.
    /// F8 turns it on and off; F9 steps to the next route.
    /// </summary>
    public static class RouteProfile
    {
        private const int BedrockTop = 3;     // the mod stays above y=3
        private const int TunnelHeight = 3;   // roof above the recorded floor cell (the stamp is 3 or 4 high; the size is not in the records yet)
        private const int MarginL = 120, MarginR = 120, MarginB = 110, MarginT = 120;
        private const int TextScale = 3;

        private static bool active;
        private static string alignId = "";
        private static Vector2 savedMid;
        private static float savedZoom;
        private static GameObject root;
        private static UITexture widget;
        private static Texture2D texture;
        private static double x0, z0;         // world position of the image's bottom-left corner
        private static int w, h, exag = 4, mpp = 1, length;
        private static float[] surface = new float[0];
        private static int[] floor = new int[0];
        private static bool[] has = new bool[0];
        private static readonly MethodInfo CursorToWorld = AccessTools.Method(typeof(XUiC_MapArea), "screenPosToWorldPos");

        public static bool Active { get { return active; } }

        private static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
        {
            { '0', "111101101101111" }, { '1', "010110010010111" }, { '2', "111001111100111" }, { '3', "111001111001111" },
            { '4', "101101111001001" }, { '5', "111100111001111" }, { '6', "111100111101111" }, { '7', "111001001010010" },
            { '8', "111101111101111" }, { '9', "111101111001111" }, { '+', "000010111010000" }, { '-', "000000111000000" },
            { '%', "101001010100101" }, { '.', "000000000000010" }, { 'm', "000111111101101" },
        };

        private static bool PopupOpen(XUiC_MapArea area)
        {
            var win = area.xui.GetWindow("mapAreaEnterWaypointName");
            return win != null && win.IsVisible;
        }

        /// <summary>The routes that have something recorded, in the order of the records.</summary>
        private static List<Alignment> Routes()
        {
            var list = new List<Alignment>();
            foreach (var a in ProjectRecords.Alignments)
            {
                if (ProjectRecords.Sections.Exists(s => s.Alignment == a.Id))
                {
                    list.Add(a);
                }
            }

            return list;
        }

        /// <summary>Key handling while the map shows: F8 toggles the profile, F9 goes to the next route.</summary>
        public static void Keys(XUiC_MapArea area)
        {
            if (PopupOpen(area))
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.F8))
            {
                Toggle(area);
            }
            else if (active && Input.GetKeyDown(KeyCode.F9))
            {
                Next(area);
            }
        }

        /// <summary>Plan view to profile and back (the map menu's TBM PROFILE / TBM PLAN, also F8).</summary>
        public static void Toggle(XUiC_MapArea area)
        {
            if (active)
            {
                Leave(area);
            }
            else
            {
                Enter(area, null);
            }
        }

        /// <summary>The profile of the next route (the map menu's NEXT ROUTE, also F9); from the plan it opens the profile of the newest route.</summary>
        public static void Next(XUiC_MapArea area)
        {
            if (!active)
            {
                Enter(area, null);
                return;
            }

            var routes = Routes();
            if (routes.Count > 0)
            {
                var at = routes.FindIndex(a => a.Id == alignId);
                Enter(area, routes[(at + 1) % routes.Count].Id);
            }
        }

        /// <summary>The map closed (or the profile was switched off): forget the mode, the map opens on the plan again.</summary>
        public static void Close()
        {
            active = false;
            if (root != null)
            {
                root.SetActive(false);
            }
        }

        private static void Leave(XUiC_MapArea area)
        {
            Close();
            area.PositionMapAt(new Vector3(savedMid.x, 0f, savedMid.y));
            area.mapMiddlePosPixel = savedMid;
            area.zoomScale = area.targetZoomScale = savedZoom;
            RouteMap.Invalidate();
        }

        private static void Tip(XUiC_MapArea area, string text)
        {
            GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, text);
        }

        private static void Enter(XUiC_MapArea area, string id)
        {
            var world = GameManager.Instance.World;
            if (world == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                Tip(area, "The route profile needs the project records, which live on the host.");
                return;
            }

            var current = ProjectRecords.Current; // loads the records
            var routes = Routes();
            Alignment a = null;
            if (id != null)
            {
                a = routes.Find(r => r.Id == id);
            }
            else
            {
                for (var i = routes.Count - 1; i >= 0 && a == null; i--)
                {
                    a = current != null && routes[i].Project == current.Code ? routes[i] : null;
                }

                if (a == null && routes.Count > 0)
                {
                    a = routes[routes.Count - 1];
                }
            }

            if (a == null)
            {
                Tip(area, "No routes are recorded yet: run a carrier program first.");
                return;
            }

            if (!active)
            {
                savedMid = area.mapMiddlePosPixel;
                savedZoom = area.targetZoomScale;
            }

            alignId = a.Id;
            Build(world, a);
            active = true;
            var corner = world.ClampToValidWorldPosForMap(new Vector2(-1e7f, -1e7f));
            x0 = corner.x + 100;
            z0 = corner.y + 100;
            Frame(area);
            Log.Out($"[{TunnelBoringModApi.ModId}] Route profile: {a.Id}, {length} m, image {w}x{h}, vertical x{exag}");
        }

        /// <summary>Centre the view on what is drawn (the plot and its labels, not the dark margin) and zoom so that all of it, height as well as width, shows.</summary>
        private static void Frame(XUiC_MapArea area)
        {
            const int labelsLeft = 70, labelsBelow = 50, spare = 24;
            var left = MarginL - labelsLeft;
            var right = w - MarginR + spare;
            var bottom = MarginB - labelsBelow;
            var top = h - MarginT + spare;
            var cx = (float)(x0 + (left + right) / 2.0);
            var cz = (float)(z0 + (bottom + top) / 2.0);
            area.PositionMapAt(new Vector3(cx, 0f, cz));
            area.mapMiddlePosPixel = new Vector2(cx, cz); // PositionMapAt snaps to a 16 m chunk; the view itself may sit anywhere
            var extent = Math.Max(right - left, top - bottom);
            var zoom = Mathf.Clamp(extent * RouteMap.PixelsPerMetre / 690f, 0.7f, 6.15f);
            area.zoomScale = area.targetZoomScale = zoom;
        }

        // ---- drawing ----

        private static Color32[] buf;

        private static void Put(int x, int y, Color32 c)
        {
            if (x >= 0 && y >= 0 && x < w && y < h)
            {
                buf[y * w + x] = c;
            }
        }

        private static void Blend(int x, int y, float amount)
        {
            if (x >= 0 && y >= 0 && x < w && y < h)
            {
                var c = buf[y * w + x];
                buf[y * w + x] = new Color32((byte)(c.r + (255 - c.r) * amount), (byte)(c.g + (255 - c.g) * amount), (byte)(c.b + (255 - c.b) * amount), 255);
            }
        }

        private static void Fill(int xa, int ya, int xb, int yb, Color32 c)
        {
            for (var y = Math.Max(0, Math.Min(ya, yb)); y <= Math.Min(h - 1, Math.Max(ya, yb)); y++)
            {
                for (var x = Math.Max(0, Math.Min(xa, xb)); x <= Math.Min(w - 1, Math.Max(xa, xb)); x++)
                {
                    buf[y * w + x] = c;
                }
            }
        }

        private static int TextWidth(string text)
        {
            return text.Length * 4 * TextScale - TextScale;
        }

        /// <summary>Draw small block text with its bottom-left at (x, y); a dark box behind it when asked.</summary>
        private static void Text(int x, int y, string text, Color32 color, bool box)
        {
            if (box)
            {
                Fill(x - 3, y - 3, x + TextWidth(text) + 2, y + 5 * TextScale + 2, new Color32(16, 15, 13, 255));
            }

            foreach (var ch in text)
            {
                string g;
                if (Glyphs.TryGetValue(ch, out g))
                {
                    for (var row = 0; row < 5; row++)
                    {
                        for (var col = 0; col < 3; col++)
                        {
                            if (g[row * 3 + col] == '1')
                            {
                                Fill(x + col * TextScale, y + (4 - row) * TextScale, x + col * TextScale + TextScale - 1, y + (4 - row) * TextScale + TextScale - 1, color);
                            }
                        }
                    }
                }

                x += 4 * TextScale;
            }
        }

        private static int SurfaceAt(World world, int x, int z)
        {
            int ground = world.GetTerrainHeight(x, z);
            return ground > 0 ? ground : (int)world.GetHeightAt(x, z);
        }

        private static int ColumnY(float elevation)
        {
            return MarginB + (int)(elevation * exag);
        }

        private static int ColumnX(int chain)
        {
            return MarginL + chain / mpp;
        }

        /// <summary>The recorded cells of a route by chainage, both what stands and what was undone (undone work is drawn faint).</summary>
        private static void Cells(Alignment a, out int[] liveX, out int[] liveY, out int[] liveZ, out bool[] live, out int[] voidY, out bool[] voided)
        {
            var secs = ProjectRecords.Sections.FindAll(s => s.Alignment == a.Id);
            var len = 0;
            foreach (var s in secs)
            {
                len = Math.Max(len, s.To);
            }

            length = len;
            var lX = new int[len + 1];
            var lY = new int[len + 1];
            var lZ = new int[len + 1];
            var lLive = new bool[len + 1];
            var vY = new int[len + 1];
            var vHas = new bool[len + 1];
            foreach (var s in secs)
            {
                Action<int, Vector3i> put = (c, cell) =>
                {
                    if (c < 0 || c > len)
                    {
                        return;
                    }

                    if (s.Void)
                    {
                        vY[c] = cell.y;
                        vHas[c] = true;
                    }
                    else
                    {
                        lX[c] = cell.x;
                        lY[c] = cell.y;
                        lZ[c] = cell.z;
                        lLive[c] = true;
                    }
                };
                if (s.From == 0)
                {
                    put(0, s.Start);
                }

                if (s.Points.Count > 0)
                {
                    for (var k = 0; k < s.Points.Count; k++)
                    {
                        put(s.From + k + 1, s.Points[k]);
                    }
                }
                else if (s.To > s.From)
                {
                    for (var c = s.From + 1; c <= s.To; c++)
                    {
                        var t = (c - s.From) / (float)(s.To - s.From);
                        put(c, new Vector3i(Mathf.RoundToInt(Mathf.Lerp(s.Start.x, s.End.x, t)), Mathf.RoundToInt(Mathf.Lerp(s.Start.y, s.End.y, t)), Mathf.RoundToInt(Mathf.Lerp(s.Start.z, s.End.z, t))));
                    }
                }
            }

            liveX = lX;
            liveY = lY;
            liveZ = lZ;
            live = lLive;
            voidY = vY;
            voided = vHas;
        }

        private static void Build(World world, Alignment a)
        {
            int[] lx, ly, lz, vy;
            bool[] live, voided;
            Cells(a, out lx, out ly, out lz, out live, out vy, out voided);
            var len = length;
            surface = new float[len + 1];
            floor = new int[len + 1];
            has = new bool[len + 1];
            var maxElev = 20f;
            for (var c = 0; c <= len; c++)
            {
                if (live[c])
                {
                    surface[c] = SurfaceAt(world, lx[c], lz[c]);
                    floor[c] = ly[c];
                    has[c] = true;
                    maxElev = Math.Max(maxElev, Math.Max(surface[c], ly[c] + TunnelHeight));
                }
                else if (voided[c])
                {
                    maxElev = Math.Max(maxElev, vy[c] + TunnelHeight);
                }
            }

            maxElev += 8f;
            exag = Math.Max(2, Math.Min(8, (int)(600f / maxElev)));
            mpp = Math.Max(1, (len + 1399) / 1400);
            w = len / mpp + 1 + MarginL + MarginR;
            h = Math.Min(2040, (int)(maxElev * exag) + MarginB + MarginT);
            if (texture == null || texture.width != w || texture.height != h)
            {
                if (texture != null)
                {
                    UnityEngine.Object.Destroy(texture);
                }

                texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.Profile" };
            }

            buf = new Color32[w * h];
            var sky = new Color32(30, 32, 38, 255);
            for (var i = 0; i < buf.Length; i++)
            {
                buf[i] = sky;
            }

            var rock = new Color32(92, 74, 56, 255);
            var bedrock = new Color32(66, 66, 74, 255);
            var ground = new Color32(236, 232, 214, 255);
            var amber = new Color32(255, 190, 40, 255);
            var faint = new Color32(110, 106, 96, 255);
            var cols = len / mpp + 1;

            // the ground ribbon under the route: bedrock, rock, the surface line
            var prevS = -1;
            for (var col = 0; col < cols; col++)
            {
                var c = Math.Min(len, col * mpp);
                if (!has[c] && !voided[c])
                {
                    prevS = -1;
                    continue;
                }

                var s = has[c] ? surface[c] : (c > 0 && has[c - 1] ? surface[c - 1] : 0f);
                if (s <= 0f)
                {
                    continue;
                }

                var px = MarginL + col;
                Fill(px, ColumnY(0), px, ColumnY(BedrockTop) - 1, bedrock);
                Fill(px, ColumnY(BedrockTop), px, ColumnY(s) - 1, rock);
                var ys = ColumnY(s);
                Fill(px, prevS < 0 ? ys : Math.Min(ys, prevS), px, prevS < 0 ? ys : Math.Max(ys, prevS), ground);
                prevS = ys;
            }

            // what was undone: faint outline of the floor and roof
            var prevF = -1;
            for (var col = 0; col < cols; col++)
            {
                var c = Math.Min(len, col * mpp);
                if (!voided[c] || has[c])
                {
                    prevF = -1;
                    continue;
                }

                var px = MarginL + col;
                var yf = ColumnY(vy[c]);
                var yr = ColumnY(vy[c] + TunnelHeight);
                Fill(px, prevF < 0 ? yf : Math.Min(yf, prevF), px, prevF < 0 ? yf : Math.Max(yf, prevF), faint);
                Put(px, yr, faint);
                prevF = yf;
            }

            // the tunnel: dark inside, amber floor and roof, red cover where the rock above the roof is thin, magenta where it breaks out
            var lastF = -1;
            var lastR = -1;
            for (var col = 0; col < cols; col++)
            {
                var c = Math.Min(len, col * mpp);
                if (!has[c])
                {
                    lastF = lastR = -1;
                    continue;
                }

                var px = MarginL + col;
                var yf = ColumnY(floor[c]);
                var yr = ColumnY(floor[c] + TunnelHeight);
                var cover = surface[c] - (floor[c] + TunnelHeight);
                if (cover < 3f)
                {
                    Fill(px, yr, px, ColumnY(surface[c]), cover < 0f ? new Color32(220, 60, 200, 255) : new Color32(170, 60, 50, 255));
                }

                Fill(px, yf, px, yr, new Color32(18, 16, 14, 255));
                Fill(px, lastF < 0 ? yf : Math.Min(yf, lastF), px, lastF < 0 ? yf : Math.Max(yf, lastF), amber);
                Fill(px, lastR < 0 ? yr : Math.Min(yr, lastR), px, lastR < 0 ? yr : Math.Max(yr, lastR), amber);
                lastF = yf;
                lastR = yr;
            }

            // grid over everything: elevation every 10 or more metres, chainage by distance on the page
            var elevStep = 10;
            while (elevStep * exag < 30)
            {
                elevStep *= 2;
            }

            for (var e = 0; e <= maxElev; e += elevStep)
            {
                var py = ColumnY(e);
                for (var px = MarginL; px < MarginL + cols; px += 3)
                {
                    Blend(px, py, 0.16f);
                }

                var label = e.ToString();
                Text(MarginL - 10 - TextWidth(label), py - 2 * TextScale, label, new Color32(200, 196, 180, 255), false);
            }

            var steps = new[] { 10, 20, 50, 100, 200, 500, 1000, 2000 };
            var chainStep = 2000;
            foreach (var st in steps)
            {
                if (st / mpp >= 90)
                {
                    chainStep = st;
                    break;
                }
            }

            for (var c = 0; c <= len; c += chainStep)
            {
                var px = ColumnX(c);
                for (var py = MarginB; py < MarginB + (int)(maxElev * exag); py += 3)
                {
                    Blend(px, py, 0.16f);
                }

                var label = ProjectRecords.Chain(c);
                Text(px - TextWidth(label) / 2, MarginB - 14 - 5 * TextScale, label, new Color32(200, 196, 180, 255), false);
            }

            // the grade of each slope, written above the ground at the middle of it. A run of slopes of one grade (a stair of 12 m
            // slope sections with level bits between them) is one label, repeated at most every 100 m; a label never covers the one before.
            var slopes = ProjectRecords.Sections.FindAll(x => x.Alignment == a.Id && !x.Void && x.To - x.From >= 6);
            slopes.Sort((p, q) => p.From.CompareTo(q.From));
            var lastText = "";
            var lastAt = -1000;
            var lastRight = -1000;
            foreach (var s in slopes)
            {

                var dy = s.End.y - s.Start.y;
                if (dy == 0)
                {
                    continue;
                }

                var run = Math.Sqrt((s.End.x - s.Start.x) * (double)(s.End.x - s.Start.x) + (s.End.z - s.Start.z) * (double)(s.End.z - s.Start.z));
                if (run < 1)
                {
                    continue;
                }

                var mid = (s.From + s.To) / 2;
                if (mid < 0 || mid > len || !has[mid])
                {
                    continue;
                }

                var label = (dy > 0 ? "+" : "-") + Math.Round(Math.Abs(dy) / run * 100).ToString("0") + "%";
                var left = ColumnX(mid) - TextWidth(label) / 2;
                if ((label == lastText && mid - lastAt < 100) || left < lastRight + 6)
                {
                    continue;
                }

                Text(left, ColumnY(surface[mid]) + 14, label, amber, true);
                lastText = label;
                lastAt = mid;
                lastRight = left + TextWidth(label);
            }

            texture.SetPixels32(buf);
            texture.Apply();
        }

        /// <summary>Called every frame while the profile shows: keep the image on the ground it sits on and write the readout.</summary>
        public static void Show(XUiC_MapArea area)
        {
            if (root == null)
            {
                root = new GameObject("TunnelBoringModProfile");
                root.layer = area.transformSpritesParent.gameObject.layer;
                root.transform.SetParent(area.transformSpritesParent, false);
                widget = root.AddComponent<UITexture>();
                widget.depth = 0;
            }

            root.SetActive(true);
            widget.mainTexture = texture;
            var k = RouteMap.PixelsPerMetre / area.zoomScale;
            widget.width = Math.Max(1, (int)Math.Round(w * k));
            widget.height = Math.Max(1, (int)Math.Round(h * k));
            root.transform.localPosition = new Vector3(
                (float)((x0 + w / 2.0 - area.mapMiddlePosPixel.x) * k + area.cTexMiddle.x),
                (float)((z0 + h / 2.0 - area.mapMiddlePosPixel.y) * k - area.cTexMiddle.y), 0f);

            var cursor = area.xui.playerUI.CursorController.GetScreenPosition();
            var at = (Vector3)CursorToWorld.Invoke(area, new object[] { (Vector3)cursor, false });
            var chain = (int)Math.Round((at.x - (x0 + MarginL)) * mpp);
            var elev = (at.z - (z0 + MarginB)) / exag;
            var text = alignId + "   " + ProjectRecords.Chain(Math.Max(0, chain));
            if (chain >= 0 && chain <= length && has[chain])
            {
                var roof = floor[chain] + TunnelHeight;
                text += "   ground " + surface[chain].ToString("0") + "  floor " + floor[chain] + "  roof " + roof + "  cover " + (surface[chain] - roof).ToString("0") + " m";
            }
            else
            {
                text += "   elevation " + elev.ToString("0.0") + " m";
            }

            area.uiLblCursorPos.Text = text + "   (x" + exag + " vertical, F9 next route, F8 plan)";
            area.uiLblCursorPos.IsVisible = true;
        }
    }
}

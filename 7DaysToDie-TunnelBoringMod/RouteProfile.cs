using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The route profile (long section), drawn into a pixel buffer for the terminal map's side view: the ground (from the chunk where one is loaded, else from the
    /// world heightmap), the bedrock layer, the floor and roof the machine cut, the cover over the roof (thin cover in red) and the grade of each slope.
    /// </summary>
    public static class RouteProfile
    {
        private const int BedrockTop = 3;     // the mod stays above y=3
        private const int TunnelHeight = 3;   // roof above the recorded floor cell (the stamp is 3 or 4 high; sections record theirs, older ones are read as 3)
        private const int MarginL = 120, MarginR = 120, MarginB = 110, MarginT = 120;
        private const int TextScale = 3;

        private static int w, h, exag = 4, mpp = 1, length;
        private static float[] surface = new float[0];
        private static int[] floor = new int[0];
        private static bool[] has = new bool[0];
        private static int[] cellHeight = new int[0]; // tunnel height at each chainage, 0 where the records do not say
        private static int[] cellX = new int[0], cellZ = new int[0]; // where each chainage is, for finding the carrier on the profile
        private static int[] colOf = new int[0];   // the column of the image each chainage is drawn in
        private static int viewChoice;       // 0: the route decides (depth view when it doubles back), 1: length view, 2: depth view
        private static bool depthShown;

        private static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
        {
            { '0', "111101101101111" }, { '1', "010110010010111" }, { '2', "111001111100111" }, { '3', "111001111001111" },
            { '4', "101101111001001" }, { '5', "111100111001111" }, { '6', "111100111101111" }, { '7', "111001001010010" },
            { '8', "111101111101111" }, { '9', "111101111001111" }, { '+', "000010111010000" }, { '-', "000000111000000" },
            { '%', "101001010100101" }, { '.', "000000000000010" }, { 'm', "000111111101101" },
        };

        /// <summary>The routes that have something recorded, in the order of the records.</summary>
        private static List<Alignment> Routes()
        {
            var list = new List<Alignment>();
            var plan = ProjectRecords.ActivePlan; // the side view is of one plan: only its routes
            foreach (var a in ProjectRecords.Alignments)
            {
                if (ProjectRecords.Sections.Exists(s => s.Alignment == a.Id) && (plan == null || ProjectRecords.RouteOfPlan(a, plan)))
                {
                    list.Add(a);
                }
            }

            if (RoutePreview.Has)
            {
                list.Add(new Alignment { Id = RoutePreview.Id, Project = "" }); // the dry run, as the last route
            }

            return list;
        }

        /// <summary>The chainage the route's carrier is nearest to (the route's own carrier, or the one whose queue is being previewed); -1 when it is not on the route.</summary>
        private static int CarrierChain(string id)
        {
            var world = GameManager.Instance.World;
            var al = ProjectRecords.Alignments.Find(x => x.Id == id);
            var carrierId = id == RoutePreview.Id ? RoutePreview.CarrierId : (al != null ? al.Carrier : 0);
            var entity = carrierId != 0 && world != null ? world.GetEntity(carrierId) : null;
            var best = -1;
            var bestD = 15.0; // further than that from the route: the carrier is not on it
            if (entity != null)
            {
                var p = entity.position;
                int cx = Mathf.FloorToInt(p.x), cy = Mathf.FloorToInt(p.y + 0.2f), cz = Mathf.FloorToInt(p.z);
                for (var c = 0; c <= length && c < cellX.Length; c++)
                {
                    if (!has[c])
                    {
                        continue;
                    }

                    var d = Math.Sqrt((cellX[c] - cx) * (double)(cellX[c] - cx) + (floor[c] - cy) * (double)(floor[c] - cy) + (cellZ[c] - cz) * (double)(cellZ[c] - cz));
                    if (d < bestD)
                    {
                        bestD = d;
                        best = c;
                    }
                }
            }

            return best;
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
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return Survey.GroundHeight(world, x + 0.5f, z + 0.5f); // a joined game has only the chunks round it: the survey's heights beyond them
            }

            int ground = world.GetTerrainHeight(x, z);
            return ground > 0 ? ground : (int)world.GetHeightAt(x, z);
        }

        private static int Hgt(int chain)
        {
            return chain >= 0 && chain < cellHeight.Length && cellHeight[chain] > 0 ? cellHeight[chain] : TunnelHeight;
        }

        private static int ColumnY(float elevation)
        {
            return MarginB + (int)(elevation * exag);
        }

        /// <summary>The recorded cells of a route by chainage, both what stands and what was undone (undone work is drawn faint).</summary>
        private static void Cells(Alignment a, out int[] liveX, out int[] liveY, out int[] liveZ, out bool[] live, out int[] voidY, out bool[] voided)
        {
            var secs = ProjectRecords.Sections.FindAll(s => s.Alignment == a.Id);
            if (a.Id == RoutePreview.Id)
            {
                // the dry run is one section from the start cell through the cells the walker returned
                var ghost = new Section { Id = "PREVIEW", Alignment = a.Id, Height = RoutePreview.Height, From = 0, To = RoutePreview.Cells.Count, Start = RoutePreview.Start, End = RoutePreview.Cells.Count > 0 ? RoutePreview.Cells[RoutePreview.Cells.Count - 1] : RoutePreview.Start };
                ghost.Points.AddRange(RoutePreview.Cells);
                secs = new List<Section> { ghost };
            }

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
            var hgt = new int[len + 1];
            foreach (var s in secs)
            {
                Action<int, Vector3i> put = (c, cell) =>
                {
                    if (c < 0 || c > len)
                    {
                        return;
                    }

                    hgt[c] = s.Height;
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

            cellHeight = hgt;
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
            cellX = lx;
            cellZ = lz;
            var len = length;
            surface = new float[len + 1];
            floor = new int[len + 1];
            has = new bool[len + 1];
            var maxElev = 20f;
            var liveCount = 0;
            for (var c = 0; c <= len; c++)
            {
                if (live[c])
                {
                    surface[c] = SurfaceAt(world, lx[c], lz[c]);
                    floor[c] = ly[c];
                    has[c] = true;
                    liveCount++;
                    maxElev = Math.Max(maxElev, Math.Max(surface[c], ly[c] + Hgt(c)));
                }
                else if (voided[c])
                {
                    maxElev = Math.Max(maxElev, vy[c] + Hgt(c));
                }
            }

            foreach (var h in ProjectRecords.Shafts)
            {
                if (h.Alignment == a.Id && !h.Void)
                {
                    maxElev = Math.Max(maxElev, h.MaxY + 3);
                }
            }

            // where each chainage sits across the page. Length view: along the tunnel, one column per metre of it. Depth view: along the
            // route's main direction on the ground, so that a tunnel which doubles back (a spiral) lies under the ground it passes
            // beneath, one loop below the other.
            int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
            for (var c = 0; c <= len; c++)
            {
                if (has[c])
                {
                    minX = Math.Min(minX, lx[c]);
                    maxX = Math.Max(maxX, lx[c]);
                    minZ = Math.Min(minZ, lz[c]);
                    maxZ = Math.Max(maxZ, lz[c]);
                }
            }

            // a route that stays within a small area for its length (a spiral, a switchback) is shown by depth unless asked otherwise
            var doublesBack = liveCount >= 2 && Math.Sqrt((maxX - minX) * (double)(maxX - minX) + (maxZ - minZ) * (double)(maxZ - minZ)) < 0.6 * len;
            depthShown = liveCount >= 2 && (viewChoice == 2 || (viewChoice == 0 && doublesBack));
            colOf = new int[len + 1];
            var far = new bool[len + 1]; // depth view: the half of the route on the far side of the axis, drawn lighter behind the near half
            int cols;
            if (depthShown)
            {
                double mx = 0, mz = 0;
                for (var c = 0; c <= len; c++)
                {
                    if (has[c])
                    {
                        mx += lx[c];
                        mz += lz[c];
                    }
                }

                mx /= liveCount;
                mz /= liveCount;
                double sxx = 0, szz = 0, sxz = 0;
                for (var c = 0; c <= len; c++)
                {
                    if (has[c])
                    {
                        sxx += (lx[c] - mx) * (lx[c] - mx);
                        szz += (lz[c] - mz) * (lz[c] - mz);
                        sxz += (lx[c] - mx) * (lz[c] - mz);
                    }
                }

                var theta = 0.5 * Math.Atan2(2 * sxz, sxx - szz);
                double ux = Math.Cos(theta), uz = Math.Sin(theta);
                var proj = new double[len + 1];
                double tmin = double.MaxValue, tmax = double.MinValue;
                for (var c = 0; c <= len; c++)
                {
                    if (has[c])
                    {
                        proj[c] = (lx[c] + 0.5 - mx) * ux + (lz[c] + 0.5 - mz) * uz;
                        tmin = Math.Min(tmin, proj[c]);
                        tmax = Math.Max(tmax, proj[c]);
                    }
                }

                var side = new double[len + 1];
                var sides = new List<double>();
                for (var c = 0; c <= len; c++)
                {
                    if (has[c])
                    {
                        side[c] = -(lx[c] + 0.5 - mx) * uz + (lz[c] + 0.5 - mz) * ux;
                        sides.Add(side[c]);
                    }
                }

                sides.Sort();
                var median = sides[sides.Count / 2];
                for (var c = 0; c <= len; c++)
                {
                    far[c] = has[c] && side[c] < median;
                }

                mpp = Math.Max(1, ((int)Math.Ceiling(tmax - tmin) + 1399) / 1400);
                var last = 0;
                for (var c = 0; c <= len; c++)
                {
                    if (has[c])
                    {
                        last = (int)((proj[c] - tmin) / mpp);
                    }

                    colOf[c] = last;
                }

                cols = (int)((tmax - tmin) / mpp) + 1;
            }
            else
            {
                mpp = Math.Max(1, (len + 1399) / 1400);
                for (var c = 0; c <= len; c++)
                {
                    colOf[c] = c / mpp;
                }

                cols = len / mpp + 1;
            }

            maxElev += 8f;
            exag = Math.Max(2, Math.Min(8, (int)(600f / maxElev)));
            w = cols + MarginL + MarginR;
            h = Math.Min(2040, (int)(maxElev * exag) + MarginB + MarginT);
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

            // the ground ribbon under the route: bedrock, rock, the surface line. A column's ground is the mean of the ground over the cells in it.
            var sum = new float[cols];
            var count = new int[cols];
            var firstCol = -1;
            var lastCol = -1;
            for (var c = 0; c <= len; c++)
            {
                if (has[c] && surface[c] > 0f)
                {
                    sum[colOf[c]] += surface[c];
                    count[colOf[c]]++;
                    firstCol = firstCol < 0 ? colOf[c] : Math.Min(firstCol, colOf[c]);
                    lastCol = Math.Max(lastCol, colOf[c]);
                }
            }

            var prevS = -1;
            var carry = 0f;
            for (var col = Math.Max(0, firstCol); firstCol >= 0 && col <= lastCol; col++)
            {
                if (count[col] > 0)
                {
                    carry = sum[col] / count[col];
                }

                var px = MarginL + col;
                Fill(px, ColumnY(0), px, ColumnY(BedrockTop) - 1, bedrock);
                Fill(px, ColumnY(BedrockTop), px, ColumnY(carry) - 1, rock);
                var ys = ColumnY(carry);
                Fill(px, prevS < 0 ? ys : Math.Min(ys, prevS), px, prevS < 0 ? ys : Math.Max(ys, prevS), ground);
                prevS = ys;
            }

            // the survey, where there is one: what lies in the ground straight under each chainage (ore, then voids, water, structures over it)
            if (Survey.Hazards.Count > 0 && !Survey.Hidden)
            {
                var order = new[] { HazardKind.Ore, HazardKind.Void, HazardKind.Water, HazardKind.Structure };
                foreach (var kind in order)
                {
                    var hc = Survey.ColorOf(kind);
                    var tint = new Color32((byte)(hc.r * 0.8f), (byte)(hc.g * 0.8f), (byte)(hc.b * 0.8f), 255);
                    for (var c = 0; c <= len; c++)
                    {
                        ColumnRuns runs;
                        if (!has[c] || !Survey.Hazards.TryGetValue(cellX[c], cellZ[c], out runs))
                        {
                            continue;
                        }

                        foreach (var r in runs)
                        {
                            if (r.Kind == kind && Survey.OreShown(r))
                            {
                                var px = MarginL + colOf[c];
                                var band = tint;
                                if (kind == HazardKind.Ore)
                                {
                                    var oc = Survey.OreColor((int)r.Ore); // each ore in its own colour
                                    band = new Color32((byte)(oc.r * 0.8f), (byte)(oc.g * 0.8f), (byte)(oc.b * 0.8f), 255);
                                }

                                if (r.Probable)
                                {
                                    band = Survey.Dim(band);
                                }

                                Fill(px, ColumnY(r.Y0), px, Math.Max(ColumnY(r.Y0), ColumnY(r.Y1 + 1) - 1), band);
                            }
                        }
                    }
                }
            }

            // what was undone: faint outline of the floor and roof
            var prevF = -1;
            for (var c = 0; c <= len; c++)
            {
                if (!voided[c] || has[c])
                {
                    prevF = -1;
                    continue;
                }

                var px = MarginL + colOf[c];
                var yf = ColumnY(vy[c]);
                var yr = ColumnY(vy[c] + Hgt(c));
                Fill(px, prevF < 0 ? yf : Math.Min(yf, prevF), px, prevF < 0 ? yf : Math.Max(yf, prevF), faint);
                Put(px, yr, faint);
                prevF = yf;
            }

            // the tunnel: dark inside, amber floor and roof, red cover where the rock above the roof is thin, magenta where it breaks out
            // the far half first and lighter, then the near half over it: the near slashes read as the tunnel, the far ones as what joins them
            for (var pass = 0; pass < 2; pass++)
            {
                var lastF = -1;
                var lastR = -1;
                var inside = pass == 0 ? new Color32(44, 41, 37, 255) : new Color32(18, 16, 14, 255);
                var edge = pass == 0 ? new Color32(150, 112, 40, 255) : amber;
                for (var c = 0; c <= len; c++)
                {
                    if (!has[c] || far[c] != (pass == 0))
                    {
                        lastF = lastR = -1;
                        continue;
                    }

                    var px = MarginL + colOf[c];
                    var yf = ColumnY(floor[c]);
                    var yr = ColumnY(floor[c] + Hgt(c));
                    var cover = surface[c] - (floor[c] + Hgt(c));
                    if (cover < 3f && pass == 1)
                    {
                        Fill(px, yr, px, ColumnY(surface[c]), cover < 0f ? Survey.ColorOfHazardOr(1, new Color32(220, 60, 200, 255)) : MapShared.Toned(FieldbookCore.Tone.Bad, new Color32(170, 60, 50, 255)));
                    }

                    Fill(px, yf, px, yr, inside);
                    Fill(px, lastF < 0 ? yf : Math.Min(yf, lastF), px, lastF < 0 ? yf : Math.Max(yf, lastF), edge);
                    Fill(px, lastR < 0 ? yr : Math.Min(yr, lastR), px, lastR < 0 ? yr : Math.Max(yr, lastR), edge);
                    lastF = yf;
                    lastR = yr;
                }
            }

            // the dry run's task nodes: a white square at the end of each program segment
            if (a.Id == RoutePreview.Id)
            {
                foreach (var n in RoutePreview.Nodes)
                {
                    var chain = n.Index + 1;
                    if (chain < 0 || chain > len || !has[chain])
                    {
                        continue;
                    }

                    var nx = MarginL + colOf[chain];
                    var ny = ColumnY(floor[chain] + Hgt(chain) / 2f);
                    Fill(nx - 4, ny - 4, nx + 4, ny + 4, new Color32(255, 255, 255, 255));
                    Fill(nx - 2, ny - 2, nx + 2, ny + 2, new Color32(18, 16, 14, 255));
                }
            }

            // manhole shafts: a bar up and down from where each leaves the tunnel, teal edged, with its chainage
            foreach (var h in ProjectRecords.Shafts)
            {
                if (h.Alignment != a.Id || h.Void || h.Chain < 0 || h.Chain > len)
                {
                    continue;
                }

                var sx = MarginL + colOf[h.Chain];
                var edgeShaft = new Color32(70, 210, 200, 255);
                Fill(sx - 2, ColumnY(h.MinY), sx + 2, ColumnY(h.MaxY + Hgt(h.Chain)), edgeShaft);
                Fill(sx - 1, ColumnY(h.MinY), sx + 1, ColumnY(h.MaxY + Hgt(h.Chain)), new Color32(18, 16, 14, 255));
            }

            // grid over everything: elevation every 10 or more metres, distance by spacing on the page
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
            var distStep = 2000;
            foreach (var st in steps)
            {
                if (st / mpp >= (depthShown ? 60 : 90))
                {
                    distStep = st;
                    break;
                }
            }

            for (var d = 0; d / mpp < cols; d += distStep)
            {
                var px = MarginL + d / mpp;
                for (var py = MarginB; py < MarginB + (int)(maxElev * exag); py += 3)
                {
                    Blend(px, py, 0.16f);
                }

                var label = depthShown ? d + "m" : ProjectRecords.Chain(d);
                Text(px - TextWidth(label) / 2, MarginB - 14 - 5 * TextScale, label, new Color32(200, 196, 180, 255), false);
            }

            // the grade of each slope, written above the ground at the middle of it. A run of slopes of one grade (a stair of 12 m
            // slope sections with level bits between them) is one label, repeated at most every 100 m; a label never covers another.
            var slopes = ProjectRecords.Sections.FindAll(x => x.Alignment == a.Id && !x.Void && x.To - x.From >= 6);
            slopes.Sort((p, q) => p.From.CompareTo(q.From));
            var lastText = "";
            var lastAt = -1000;
            var placed = new List<int[]>();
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
                var left = MarginL + colOf[mid] - TextWidth(label) / 2;
                var below = ColumnY(surface[mid]) + 14;
                if (label == lastText && mid - lastAt < 100)
                {
                    continue;
                }

                var right = left + TextWidth(label);
                if (placed.Exists(r => left < r[1] + 6 && right > r[0] - 6 && Math.Abs(below - r[2]) < 5 * TextScale + 10))
                {
                    continue;
                }

                Text(left, below, label, amber, true);
                lastText = label;
                lastAt = mid;
                placed.Add(new[] { left, right, below });
            }

        }

        /// <summary>What the picture was built from: it is made again when this changes.</summary>
        private static string LiveSignature(Alignment a)
        {
            return ProjectRecords.Sections.Count + "/" + a.Length + "/" + ProjectRecords.Shafts.Count + "/" + Survey.Version + "/" + FieldbookCore.Palette.Mode;
        }

        /// <summary>The cursor readout for the picture pixel (u, v): chainage, ground, floor, roof and cover; the task node there, if any.</summary>
        internal static string ReadAt(double u, double v)
        {
            return ReadAtId(termId, u, v);
        }

        private static string ReadAtId(string id, double u, double v)
        {
            var col = (int)Math.Round(u - MarginL);
            var elev = (v - MarginB) / exag;
            var text = id + "   ";
            var chain = -1;
            if (depthShown)
            {
                // the cell in this column nearest to the cursor in height: the loops lie one under the other
                var best = double.MaxValue;
                for (var c = 0; c <= length; c++)
                {
                    if (has[c] && Math.Abs(colOf[c] - col) <= 1 && Math.Abs(floor[c] + 1.5 - elev) < best)
                    {
                        best = Math.Abs(floor[c] + 1.5 - elev);
                        chain = c;
                    }
                }

                if (best > 6)
                {
                    chain = -1;
                }

                text += (int)(col * mpp) + " m along   ";
            }
            else
            {
                chain = (int)Math.Round((double)col * mpp);
            }

            text += chain >= 0 ? ProjectRecords.Chain(chain) : "";
            if (id == RoutePreview.Id && chain >= 0)
            {
                for (var i = 0; i < RoutePreview.Nodes.Count; i++)
                {
                    if (Math.Abs(RoutePreview.Nodes[i].Index + 1 - chain) <= Math.Max(2, 5 * mpp))
                    {
                        text = (RoutePreview.Proposal ? RoutePreview.ActiveName + " node " : "Node ") + (i + 1) + " of " + RoutePreview.Nodes.Count + ": " + RoutePreview.Nodes[i].Text + " ends   " + text;
                        break;
                    }
                }
            }

            if (chain >= 0 && chain <= length && has[chain])
            {
                var roof = floor[chain] + Hgt(chain);
                text += "   ground " + surface[chain].ToString("0") + "  floor " + floor[chain] + "  roof " + roof + "  cover " + (surface[chain] - roof).ToString("0") + " m";
            }
            else
            {
                text += "   elevation " + elev.ToString("0.0") + " m";
            }

            return text;
        }

        // ---- for the terminal map: the same picture, shown by our own window ----

        private static string termId = "";
        private static string termSig = "";

        internal static Color32[] Pixels { get { return buf; } }
        internal static int PixelsW { get { return w; } }
        internal static int PixelsH { get { return h; } }
        internal static int Exag { get { return exag; } }
        internal static string TermId { get { return termId; } }
        internal static bool TermDepth { get { return depthShown; } }
        internal static bool TermValid { get { return Routes().Exists(a => a.Id == termId); } }

        /// <summary>The plotted part of the picture (without the dark margin), in picture pixels.</summary>
        internal static void PlotBox(out int left, out int right, out int bottom, out int top)
        {
            left = MarginL - 70;
            right = w - MarginR + 24;
            bottom = MarginB - 50;
            top = h - MarginT + 24;
        }

        private static string TermSignature(Alignment a)
        {
            return LiveSignature(a) + "/" + RoutePreview.Version + "/" + viewChoice;
        }

        /// <summary>
        /// Build the picture for the terminal map. step 0 keeps the route on show (the proposal if there is one, else the newest of the project, the first time),
        /// 1 and -1 step through the proposals and then the routes. Returns the route's id, or null with a message.
        /// </summary>
        internal static string TermOpen(int step, out string message)
        {
            message = "";
            var world = GameManager.Instance.World;
            if (world == null)
            {
                message = "No world is loaded.";
                return null;
            }

            var current = ProjectRecords.Current; // loads the records
            var routes = Routes();
            if (routes.Count == 0)
            {
                message = "No routes yet: PLAN ROUTE first, or run a carrier program.";
                return null;
            }

            Alignment a = null;
            var at = routes.FindIndex(r => r.Id == termId);
            if (at >= 0 && step != 0 && NextTotal(routes) > 0)
            {
                // one ring: the proposals, then the built routes, and round to the first again
                var built = routes.FindAll(r => r.Id != RoutePreview.Id);
                var alts = RoutePreview.Proposal ? RoutePreview.Alts.Count : (RoutePreview.Has ? 1 : 0);
                var pos = termId == RoutePreview.Id ? (RoutePreview.Proposal ? RoutePreview.Active : 0) : alts + built.FindIndex(r => r.Id == termId);
                var total = alts + built.Count;
                var next = ((pos + step) % total + total) % total;
                if (next < alts)
                {
                    if (RoutePreview.Proposal)
                    {
                        RoutePreview.Select(next);
                    }

                    a = routes.Find(r => r.Id == RoutePreview.Id);
                }
                else
                {
                    a = built[next - alts];
                }
            }
            else if (at >= 0)
            {
                a = routes[at];
            }
            else
            {
                if (RoutePreview.Has)
                {
                    a = routes.Find(r => r.Id == RoutePreview.Id);
                }

                for (var i = routes.Count - 1; i >= 0 && a == null; i--)
                {
                    a = current != null && routes[i].Project == current.Code ? routes[i] : null;
                }

                if (a == null)
                {
                    a = routes[routes.Count - 1];
                }
            }

            termId = a.Id;
            Build(world, a);
            termSig = TermSignature(a);
            return termId;
        }

        /// <summary>How many routes stepping goes through (the proposals, then the built routes); 0 when there is nothing to step to.</summary>
        private static int NextTotal(List<Alignment> routes)
        {
            var alts = RoutePreview.Proposal ? RoutePreview.Alts.Count : (RoutePreview.Has ? 1 : 0);
            return alts + routes.FindAll(r => r.Id != RoutePreview.Id).Count;
        }

        /// <summary>Make the picture again when the records, the proposal on show or the view changed; true if it was rebuilt.</summary>
        internal static bool TermRefresh()
        {
            var a = Routes().Find(x => x.Id == termId);
            var world = GameManager.Instance.World;
            if (a == null || world == null)
            {
                return false;
            }

            var sig = TermSignature(a);
            if (sig == termSig)
            {
                return false;
            }

            Build(world, a);
            termSig = sig;
            return true;
        }

        /// <summary>Length view and depth view.</summary>
        internal static void TermToggleDepth()
        {
            viewChoice = depthShown ? 1 : 2;
        }

        /// <summary>Where the route's carrier is on the picture, if it is on the route shown.</summary>
        internal static bool CarrierAt(out int u, out int v)
        {
            u = v = 0;
            var best = CarrierChain(termId);
            if (best < 0)
            {
                return false;
            }

            u = MarginL + colOf[best];
            v = MarginB + floor[best] * exag + exag;
            return true;
        }

    }
}

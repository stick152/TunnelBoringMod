using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>What the shaft diagram shows: one manhole, side on.</summary>
    internal sealed class ShaftModel
    {
        public bool Down;
        public int Length;                       // the set length (0 = to bedrock, or to the surface going up)
        public List<ShaftLevel> Levels = new List<ShaftLevel>();
        public int Sel = -1;                     // the chosen level
        public bool TunnelSel, EndSel;           // the tunnel chamber is chosen / the (implicit) end chamber is chosen
        public bool HasGround;                   // the start height and the surface are known
        public int StartY, SurfaceY;             // the tunnel floor the shaft leaves from, and the ground over it
        public string TopName = "TUNNEL CHAMBER";   // the top chamber: a carrier tunnel, or a digger
        public string TunnelNote = "";         // the tunnel-level chamber's hall and door, for its label
        public bool Approx;                      // the start is a prediction (earlier segments of the route move the carrier)
    }

    /// <summary>
    /// The side view of a manhole shaft: the tunnel at the top (or the bottom, for a shaft going up), the shaft as a column, each level as a bar at its depth,
    /// the surface and bedrock when the ground is known. It draws into a small texture and hands back the text marks (with the pixel row each belongs at) for the panel to place as labels.
    /// </summary>
    internal static class ShaftDiagram
    {
        public const int W = 60, H = 300;
        public const int MaxMarks = 12;
        private static readonly string NL = ((char)10).ToString();

        public struct Mark
        {
            public int Py;
            public string Text;
            public int Prio;
            public int Lines;
        }

        private static readonly Color32 Sky = new Color32(30, 36, 48, 255);
        private static readonly Color32 Rock = new Color32(62, 56, 48, 255);
        private static readonly Color32 Bed = new Color32(40, 40, 50, 255);
        private static readonly Color32 Grass = new Color32(96, 170, 84, 255);
        private static readonly Color32 BedLine = new Color32(110, 110, 124, 255);
        private static readonly Color32 Tunnel = new Color32(214, 160, 40, 255);
        private static readonly Color32 Column = new Color32(160, 154, 142, 255);
        private static readonly Color32 Station = new Color32(255, 200, 40, 255);
        private static readonly Color32 Chosen = new Color32(255, 255, 255, 255);
        private static readonly Color32 Chamber = new Color32(64, 176, 164, 255);
        private static Color32 Bad
        {
            get
            {
                if (!FieldbookCore.Palette.Active)
                {
                    return new Color32(224, 64, 52, 255);
                }

                var c = FieldbookCore.Palette.Rgb(FieldbookCore.Tone.Bad, FieldbookCore.Palette.Mode);
                return new Color32((byte)c[0], (byte)c[1], (byte)c[2], 255);
            }
        }

        public static string Tilde(ShaftModel m)
        {
            return m.Approx ? "~" : "";
        }

        public static int DepthOf(ShaftModel m, ShaftLevel l)
        {
            return l.Bottom ? BottomDepth(m) : l.Depth;
        }

        /// <summary>How far down (or up) the shaft ends: its set length, else bedrock or the surface when the ground is known.</summary>
        private static int BottomDepth(ShaftModel m)
        {
            if (m.Length > 0)
            {
                return m.Length;
            }

            var deepest = 0;
            foreach (var l in m.Levels)
            {
                if (!l.Bottom)
                {
                    deepest = Math.Max(deepest, l.Depth);
                }
            }

            if (m.HasGround)
            {
                return Math.Max(m.Down ? m.StartY - 3 : m.SurfaceY - m.StartY, Math.Max(deepest, 1));
            }

            return deepest + 8;
        }

        public static void Render(Texture2D tex, ShaftModel m, List<Mark> marks)
        {
            marks.Clear();
            var pix = new Color32[W * H];
            var end = BottomDepth(m);
            var reach = end;
            foreach (var l in m.Levels)
            {
                reach = Math.Max(reach, DepthOf(m, l));
            }

            // the vertical range, in metres relative to the tunnel floor (up is positive)
            double top, bot;
            if (m.Down)
            {
                top = m.HasGround ? Math.Max(m.SurfaceY - m.StartY, 0) + 2 : 3;
                bot = m.HasGround ? Math.Min(3 - m.StartY, -reach) - 1 : -(reach + 3);
            }
            else
            {
                bot = -3;
                top = (m.HasGround ? Math.Max(m.SurfaceY - m.StartY, reach) : reach) + 3;
            }

            var span = Math.Max(top - bot, 8);
            top = bot + span;
            Func<double, int> row = r => Math.Max(0, Math.Min(H - 1, (int)Math.Round((top - r) * (H - 1) / span)));

            // the ground
            for (var py = 0; py < H; py++)
            {
                var r = top - py * span / (H - 1);
                Color32 c = Rock;
                if (m.HasGround)
                {
                    c = r > m.SurfaceY - m.StartY ? Sky : r < 3 - m.StartY ? Bed : Rock;
                }

                for (var x = 0; x < W; x++)
                {
                    pix[py * W + x] = c;
                }
            }

            if (m.HasGround)
            {
                Bar(pix, 0, W - 1, row(m.SurfaceY - m.StartY), 2, Grass);
                Bar(pix, 0, W - 1, row(3 - m.StartY), 2, BedLine);
            }

            // the column
            var a = row(0);
            var b = row(m.Down ? -end : end);
            Bar(pix, 26, 31, Math.Min(a, b), Math.Abs(a - b) + 1, Column);

            // the tunnel it leaves from
            Bar(pix, 2, 56, a - 1, 4, Tunnel);
            var virtualEnd = m.Levels.Count == 0; // no level yet: the end chamber is the engine's default one
            if (m.TunnelSel)
            {
                Bar(pix, 9, 49, a - 6, 13, Chosen);
            }

            Bar(pix, 11, 47, a - 4, 9, Chamber); // the chamber at tunnel level
            if (virtualEnd)
            {
                if (m.EndSel)
                {
                    Bar(pix, 9, 49, b - 6, 13, Chosen);
                }

                Bar(pix, 11, 47, b - 4, 9, Chamber); // and the one at the far end
            }

            // the levels
            var previous = 0;
            for (var i = 0; i < m.Levels.Count; i++)
            {
                var l = m.Levels[i];
                var d = DepthOf(m, l);
                var py = row(m.Down ? -d : d);
                var gap = !l.Bottom && d - previous < BoreProgram.MinLevelGap;
                if (!l.Bottom)
                {
                    previous = d;
                }

                if (i == m.Sel)
                {
                    Bar(pix, 11, 47, py - 4, 9, Chosen);
                }

                Bar(pix, l.Bottom ? 11 : 13, l.Bottom ? 47 : 45, l.Bottom ? py - 4 : py - 3, l.Bottom ? 9 : 7, l.Bottom ? Chamber : gap ? Bad : Station);

                var text = l.Bottom ? (m.Down ? "BEDROCK CHAMBER" : "SURFACE CHAMBER") + NL : "L" + (i + 1) + " " + d + " m";
                if (m.HasGround)
                {
                    text += (l.Bottom ? "" : "  ") + "Y" + Tilde(m) + (m.StartY + (m.Down ? -d : d));
                }

                if (gap)
                {
                    text += "  too close";
                }

                marks.Add(new Mark { Py = py, Text = text, Prio = l.Bottom ? 0 : i == m.Sel ? 1 : 3, Lines = l.Bottom ? 2 : 1 });
            }

            marks.Add(new Mark { Py = a, Text = m.TopName + "\n" + (m.HasGround ? "Y" + Tilde(m) + m.StartY : "0 m"), Prio = 0, Lines = 2 });
            if (m.HasGround)
            {
                marks.Add(new Mark { Py = row(m.SurfaceY - m.StartY), Text = "surface Y" + Tilde(m) + m.SurfaceY, Prio = 2 });
                marks.Add(new Mark { Py = row(3 - m.StartY), Text = "bedrock Y3", Prio = 2 });
            }

            if (virtualEnd)
            {
                marks.Add(new Mark { Py = b, Text = (m.Length > 0 ? "END CHAMBER" : m.Down ? "BEDROCK CHAMBER" : "SURFACE CHAMBER") + "\n" + (m.Length > 0 ? end + " m" : "") + (m.HasGround ? "  Y" + Tilde(m) + (m.StartY + (m.Down ? -end : end)) : ""), Prio = 0, Lines = 2 });
            }

            Upload(tex, pix);
        }

        private static void Bar(Color32[] pix, int x0, int x1, int py, int h, Color32 c)
        {
            for (var y = Math.Max(0, py); y < Math.Min(H, py + h); y++)
            {
                for (var x = Math.Max(0, x0); x <= Math.Min(W - 1, x1); x++)
                {
                    pix[y * W + x] = c;
                }
            }
        }

        /// <summary>Row 0 of a Unity texture is the bottom, so the drawing (row 0 at the top) goes in flipped.</summary>
        private static void Upload(Texture2D tex, Color32[] pix)
        {
            var flipped = new Color32[pix.Length];
            for (var y = 0; y < H; y++)
            {
                Array.Copy(pix, y * W, flipped, (H - 1 - y) * W, W);
            }

            tex.SetPixels32(flipped);
            tex.Apply(false);
        }

        /// <summary>Marks that do not crowd a more important one, most important first; the rest are dropped.</summary>
        public static List<Mark> Declutter(List<Mark> marks, int minGap)
        {
            var sorted = new List<Mark>(marks);
            sorted.Sort((p, q) => p.Prio != q.Prio ? p.Prio.CompareTo(q.Prio) : p.Py.CompareTo(q.Py));
            var kept = new List<Mark>();
            foreach (var mk in sorted)
            {
                if (kept.Count < MaxMarks && !kept.Exists(k => Math.Abs(k.Py - mk.Py) < (k.Lines > 1 || mk.Lines > 1 ? 26 : minGap)))
                {
                    kept.Add(mk);
                }
            }

            return kept;
        }
    }
}

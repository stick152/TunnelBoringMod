using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>The arithmetic of the runway tool, with no game types: which columns a strip covers, what level it is cut or filled to, and what each column needs.</summary>
    internal static class RunwayMath
    {
        public struct Column
        {
            public int X, Z;
            public float Along, Across; // metres from the start along the heading, and to its right
            public bool OnStrip;        // inside the strip itself (else only in the clearing margin round it)
        }

        public const float Margin = 3f;   // trees and the like are cleared this far out from the strip's edges and ends
        public const int MaxCut = 8;      // the deepest cut or fill a column may need, in blocks
        public const int Clearance = 24;  // blocks of air over the strip

        /// <summary>The columns of a strip that starts at (sx, sz) and runs <paramref name="length"/> metres along a compass heading (degrees, 0 = +Z, 90 = +X), <paramref name="width"/> wide, with the margin round it.</summary>
        public static List<Column> Footprint(float sx, float sz, float heading, float length, float width)
        {
            var r = heading * (float)Math.PI / 180f;
            float ax = (float)Math.Sin(r), az = (float)Math.Cos(r);   // along
            float cx = az, cz = -ax;                                   // across: to the right of the heading
            var reach = length + Margin + width / 2f + Margin;
            var list = new List<Column>();
            for (var x = (int)Math.Floor(sx - reach); x <= (int)Math.Ceiling(sx + reach); x++)
            {
                for (var z = (int)Math.Floor(sz - reach); z <= (int)Math.Ceiling(sz + reach); z++)
                {
                    float dx = x + 0.5f - sx, dz = z + 0.5f - sz;
                    var along = dx * ax + dz * az;
                    var across = dx * cx + dz * cz;
                    var onStrip = along >= 0f && along < length && Math.Abs(across) <= width / 2f;
                    var near = along >= -Margin && along < length + Margin && Math.Abs(across) <= width / 2f + Margin;
                    if (near)
                    {
                        list.Add(new Column { X = x, Z = z, Along = along, Across = across, OnStrip = onStrip });
                    }
                }
            }

            return list;
        }

        /// <summary>The level the strip is made to: the middle value of the surfaces under it (a flat strip needs the least cutting and filling when it sits at the median).</summary>
        public static int Level(IList<int> surfaces)
        {
            if (surfaces.Count == 0)
            {
                return 0;
            }

            var sorted = new List<int>(surfaces);
            sorted.Sort();
            return sorted[sorted.Count / 2];
        }

        public const float DefaultSlope = 0.015f; // 1.5 %: a real runway follows the land along its length, up to about this much, instead of being cut dead flat
        public const float MostSlope = 0.03f;

        /// <summary>The line the paving follows along the strip: the least-squares slope of the surfaces against the distance along (limited to +-<paramref name="maxSlope"/>, 0 for dead flat), and the base level that cuts and fills the least with that slope.</summary>
        public static void Profile(IList<float> alongs, IList<int> surfaces, float maxSlope, out float baseLevel, out float slope)
        {
            slope = 0f;
            var n = surfaces.Count;
            if (n == 0)
            {
                baseLevel = 0f;
                return;
            }

            if (maxSlope > 0f)
            {
                double ma = 0, ms = 0;
                for (var i = 0; i < n; i++)
                {
                    ma += alongs[i];
                    ms += surfaces[i];
                }

                ma /= n;
                ms /= n;
                double num = 0, den = 0;
                for (var i = 0; i < n; i++)
                {
                    num += (alongs[i] - ma) * (surfaces[i] - ms);
                    den += (alongs[i] - ma) * (alongs[i] - ma);
                }

                slope = den > 1e-9 ? (float)(num / den) : 0f;
                slope = Math.Max(-maxSlope, Math.Min(maxSlope, slope));
            }

            var rest = new List<float>(n);
            for (var i = 0; i < n; i++)
            {
                rest.Add(surfaces[i] - slope * alongs[i]);
            }

            rest.Sort();
            baseLevel = rest[n / 2];
        }

        /// <summary>The top cell of the paving at this distance along the strip.</summary>
        public static int LevelAt(float baseLevel, float slope, float along)
        {
            return (int)Math.Floor(baseLevel + slope * along + 0.5f);
        }

        /// <summary>
        /// The densities that put the terrain surface at a fractional height, the way the game's own generator does (height + 0.5 = cell + fraction: the cell gets -128 x fraction, the cell over it 127 x (1 - fraction)).
        /// Whole-block paving steps instead: a gentle grade turns into one-block ridges across the strip.
        /// </summary>
        public static void Densities(float surface, out int cell, out sbyte paveDensity, out sbyte airDensity)
        {
            var h = surface + 0.5f;
            cell = (int)Math.Floor(h);
            var f = h - cell;
            paveDensity = (sbyte)Math.Max(-128, Math.Min(-1, Math.Round(-128f * f)));
            airDensity = (sbyte)Math.Max(1, Math.Min(127, Math.Round(127f * (1f - f))));
        }

        /// <summary>What one column of the strip needs, for a surface at <paramref name="surface"/> (the top terrain cell), a level <paramref name="level"/> and the highest block of anything <paramref name="top"/>.</summary>
        public static void Needs(int surface, int level, int top, out int fillFrom, out int fillTo, out int clearFrom, out int clearTo)
        {
            // fill: from the cell over the surface up to under the paving; the paving is the cell at the level; everything above the level is cleared (cut ground, trees, anything)
            fillFrom = surface + 1;
            fillTo = level - 1;
            clearFrom = level + 1;
            clearTo = Math.Max(top, surface);
        }

        /// <summary>How many blocks this column is cut or filled: positive filled, negative cut.</summary>
        public static int Depth(int surface, int level)
        {
            return level - surface;
        }

        /// <summary>True when this column is beyond what the tool will cut or fill.</summary>
        public static bool TooDeep(int surface, int level)
        {
            return Math.Abs(Depth(surface, level)) > MaxCut;
        }
    }
}

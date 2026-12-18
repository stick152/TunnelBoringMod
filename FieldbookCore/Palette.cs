using System;

namespace FieldbookCore
{
    /// <summary>What a status colour means. The apps ask for a role, never for a literal red or green, so the colour blind setting can swap them in one place.</summary>
    public enum Tone { Good, Warn, Bad }

    /// <summary>
    /// The colour blind setting (Settings > Desktop). Mode 0 is the original look: every call returns the literal the site passes in, so nothing changes.
    /// Mode 1 (red-green) and 2 (blue-yellow) return a shared set that differs in lightness as well as hue, and add a mark (+ ! x) so a meaning
    /// still reads in greyscale. Game-free, so the arithmetic is unit-tested.
    /// </summary>
    public static class Palette
    {
        public const int Off = 0, RedGreen = 1, BlueYellow = 2, Modes = 3;

        /// <summary>0 off, 1 red-green safe, 2 blue-yellow safe (SettingDefaults.ColourMode).</summary>
        public static int Mode;

        // Good, Warn, Bad per mode (index 1 and 2); RGB.
        private static readonly int[][][] Sets =
        {
            null,
            new[] { new[] { 60, 140, 220 }, new[] { 240, 228, 66 }, new[] { 255, 122, 26 } },   // blue, yellow, orange (Okabe-Ito family, blue darkened so it splits from the orange)
            new[] { new[] { 120, 240, 160 }, new[] { 255, 160, 48 }, new[] { 255, 60, 90 } },    // green, orange, crimson
        };

        /// <summary>Six line colours for routes, per mode. Red-green leaves out red and green; blue-yellow leaves out blue and yellow.</summary>
        public const int RouteSlots = 6;

        private static readonly int[][][] Routes =
        {
            null,
            new[] { new[] { 80, 160, 255 }, new[] { 240, 228, 66 }, new[] { 220, 130, 200 }, new[] { 235, 235, 235 }, new[] { 0, 205, 190 }, new[] { 255, 150, 40 } },
            new[] { new[] { 255, 80, 80 }, new[] { 90, 220, 90 }, new[] { 235, 235, 235 }, new[] { 255, 150, 40 }, new[] { 255, 130, 200 }, new[] { 170, 170, 185 } },
        };

        /// <summary>The line colour for route slot <paramref name="slot"/> (cycled) in the current palette, or null when the palette is off.</summary>
        public static int[] Route(int slot)
        {
            return Active ? Routes[Mode][((slot % RouteSlots) + RouteSlots) % RouteSlots] : null;
        }

        // Ores in the order of Survey.OreNames (other, coal, iron, lead, oil, potassium nitrate) and hazards (void, structure, water, default), per mode.
        private static readonly int[][][] Ores =
        {
            null,
            new[] { new[] { 240, 228, 66 }, new[] { 140, 140, 150 }, new[] { 235, 235, 235 }, new[] { 120, 190, 255 }, new[] { 170, 120, 255 }, new[] { 0, 205, 190 } },
            new[] { new[] { 235, 235, 235 }, new[] { 120, 120, 130 }, new[] { 255, 80, 80 }, new[] { 255, 150, 40 }, new[] { 255, 130, 200 }, new[] { 90, 220, 90 } },
        };

        private static readonly int[][][] Hazards =
        {
            null,
            new[] { new[] { 255, 150, 40 }, new[] { 255, 70, 200 }, new[] { 40, 90, 230 }, new[] { 240, 228, 66 } },
            new[] { new[] { 255, 230, 60 }, new[] { 200, 100, 255 }, new[] { 60, 120, 255 }, new[] { 235, 235, 235 } },
        };

        /// <summary>Eight app accents (taskbar underline, title stripe, Everything kind words): Carriers, Shafts, Drones, Map, Projects, Surveys, Settings, Everything.</summary>
        public const int AppSlots = 8;

        private static readonly int[][][] Apps =
        {
            null,
            new[] { new[] { 213, 94, 0 }, new[] { 240, 228, 66 }, new[] { 150, 215, 255 }, new[] { 0, 158, 115 }, new[] { 60, 130, 220 }, new[] { 204, 121, 167 }, new[] { 205, 205, 205 }, new[] { 110, 110, 120 } },
            new[] { new[] { 255, 80, 80 }, new[] { 255, 150, 40 }, new[] { 150, 255, 150 }, new[] { 0, 160, 70 }, new[] { 255, 130, 200 }, new[] { 235, 235, 235 }, new[] { 130, 130, 145 }, new[] { 160, 60, 110 } },
        };

        /// <summary>The accent colour for app slot <paramref name="slot"/> (0 to 7), or null when the palette is off (the app's own colour stays).</summary>
        public static int[] App(int slot)
        {
            return Active && slot >= 0 && slot < AppSlots ? Apps[Mode][slot] : null;
        }

        /// <summary>Ore colour for ore kind <paramref name="kind"/> (0 to 5), or null when the palette is off.</summary>
        public static int[] Ore(int kind)
        {
            return Active ? Ores[Mode][Math.Max(0, Math.Min(kind, 5))] : null;
        }

        /// <summary>Hazard colour (0 void, 1 structure, 2 water, 3 default), or null when the palette is off.</summary>
        public static int[] Hazard(int kind)
        {
            return Active ? Hazards[Mode][Math.Max(0, Math.Min(kind, 3))] : null;
        }

        private static readonly string[] Marks = { "+", "!", "x" };

        public static bool Active { get { return Mode > 0 && Mode < Modes; } }

        public static int[] Rgb(Tone tone, int mode)
        {
            return Sets[mode][(int)tone];
        }

        /// <summary>"r,g,b,255" for a template colour or a sprite; <paramref name="off"/> is today's literal.</summary>
        public static string Rgba(Tone tone, string off)
        {
            if (!Active)
            {
                return off;
            }

            var c = Rgb(tone, Mode);
            return c[0] + "," + c[1] + "," + c[2] + ",255";
        }

        /// <summary>"RRGGBB" for a [tag] in text.</summary>
        public static string Tag(Tone tone, string off)
        {
            if (!Active)
            {
                return off;
            }

            var c = Rgb(tone, Mode);
            return c[0].ToString("X2") + c[1].ToString("X2") + c[2].ToString("X2");
        }

        /// <summary>The second cue: the caller's own symbol when off (a dot, an empty string), a plain + ! x when a palette is on.</summary>
        public static string Mark(Tone tone, string off)
        {
            return Active ? Marks[(int)tone] : off;
        }

        /// <summary>WCAG relative luminance, 0 to 1.</summary>
        public static double Luminance(int[] rgb)
        {
            double Lin(int v)
            {
                var s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : System.Math.Pow((s + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Lin(rgb[0]) + 0.7152 * Lin(rgb[1]) + 0.0722 * Lin(rgb[2]);
        }
    }
}

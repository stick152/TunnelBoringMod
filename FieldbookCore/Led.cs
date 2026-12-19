namespace FieldbookCore
{
    /// <summary>
    /// The one status light of the laptop apps. A state is 0 idle or unknown (grey), 1 working or fine (green), 2 waiting or low (amber), 3 blocked or failed (red).
    /// Colours go through <see cref="Palette"/>, so the colour blind setting changes every light at once and adds the mark (+ ! x) that reads without colour.
    /// Game-free, so the mapping is unit-tested.
    /// </summary>
    public static class Led
    {
        public const int Idle = 0, Good = 1, Warn = 2, Bad = 3;

        private static int Clamp(int state)
        {
            return state < 0 ? 0 : state > 3 ? 3 : state;
        }

        private static Tone? ToneOf(int state)
        {
            switch (Clamp(state))
            {
                case Good: return Tone.Good;
                case Warn: return Tone.Warn;
                case Bad: return Tone.Bad;
                default: return null;
            }
        }

        /// <summary>"r,g,b,255" for a sprite (the light drawn at a row's corner).</summary>
        public static string Rgba(int state)
        {
            switch (Clamp(state))
            {
                case Good: return Palette.Rgba(Tone.Good, "60,230,140,255");
                case Warn: return Palette.Rgba(Tone.Warn, "255,200,40,255");
                case Bad: return Palette.Rgba(Tone.Bad, "230,70,50,255");
                default: return "120,116,106,255";
            }
        }

        /// <summary>"RRGGBB" for a [tag] in text.</summary>
        public static string Tag(int state)
        {
            switch (Clamp(state))
            {
                case Good: return Palette.Tag(Tone.Good, "3CE68C");
                case Warn: return Palette.Tag(Tone.Warn, "FFC828");
                case Bad: return Palette.Tag(Tone.Bad, "E64632");
                default: return "787469";
            }
        }

        /// <summary>The second cue: + ! x with a palette on, empty when it is off or the light is idle.</summary>
        public static string Mark(int state)
        {
            var tone = ToneOf(state);
            return tone.HasValue ? Palette.Mark(tone.Value, "") : "";
        }

        /// <summary>The light inside a line of text (<paramref name="raised"/>: a smaller dot, set high, for lines of body text): a dot in the state's colour, or with a palette on the bold mark in the palette colour (idle stays a grey dot).</summary>
        public static string Text(int state, bool raised = false)
        {
            var m = Mark(state);
            var dot = raised ? "[sup]\u25CF[/sup]" : "\u25CF";
            return m.Length > 0 ? "[" + Tag(state) + "][b]" + m + "[/b][-]" : "[" + Tag(state) + "]" + dot + "[-]";
        }
    }
}

namespace FieldbookCore
{
    /// <summary>
    /// A log writer that puts a mod's tag in front of every line, so code that moves between mods does not name a mod. Each child makes one
    /// (<c>Logger.For("TunnelBoringMod")</c>) and writes <c>log.Out("text")</c>; the game's own log shows <c>[TunnelBoringMod] text</c>, exactly as the
    /// hand-written prefixes did. The tag is fixed when the logger is made, so a file moved into the kernel just takes the kernel's own logger.
    /// </summary>
    public sealed class Logger
    {
        private readonly string prefix;

        private Logger(string tag)
        {
            Tag = tag;
            prefix = "[" + tag + "] ";
        }

        public string Tag { get; }

        public static Logger For(string tag)
        {
            return new Logger(tag);
        }

        public void Out(string text)
        {
            Log.Out(prefix + text);
        }

        public void Warning(string text)
        {
            Log.Warning(prefix + text);
        }

        public void Error(string text)
        {
            Log.Error(prefix + text);
        }
    }
}

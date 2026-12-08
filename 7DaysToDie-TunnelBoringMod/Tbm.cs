using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>This mod's identity for logging: the tag and the tagged log writer (from the kernel). Code writes <c>Tbm.Log.Out("text")</c>.</summary>
    internal static class Tbm
    {
        public const string Tag = TunnelBoringModApi.ModId;

        public static readonly Logger Log = Logger.For(Tag);
    }
}

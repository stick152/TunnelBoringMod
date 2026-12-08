using FieldbookCore;

namespace Fieldbook
{
    /// <summary>This mod's identity for logging (the tag and the tagged writer from the kernel).</summary>
    internal static class Fb
    {
        public const string Tag = FieldbookApi.ModId;

        public static readonly Logger Log = Logger.For(Tag);
    }
}

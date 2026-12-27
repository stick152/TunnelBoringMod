using System.IO;
using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>This mod's identity for logging: the tag and the tagged log writer (from the kernel). Code writes <c>Tbm.Log.Out("text")</c>.</summary>
    internal static class Tbm
    {
        public const string Tag = TunnelBoringModApi.ModId;

        public static readonly Logger Log = Logger.For(Tag);

        /// <summary>A joined player's game (not the host, not the server): the world and its blocks belong to someone else.</summary>
        public static bool Joined
        {
            get { return !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer && !string.IsNullOrEmpty(GamePrefs.GetString(EnumGamePrefs.GameGuidClient)); }
        }

        /// <summary>Where this mod's per-world files go: the save folder, or for a joined player the game's own local folder for that server (there is no save folder on their PC).</summary>
        public static string SaveDir
        {
            get
            {
                if (!Joined)
                {
                    return GameIO.GetSaveGameDir();
                }

                var dir = GameIO.GetSaveGameLocalDir();
                Directory.CreateDirectory(dir);
                return dir;
            }
        }
    }
}

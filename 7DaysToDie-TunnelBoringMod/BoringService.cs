namespace TunnelBoringMod
{
    /// <summary>
    /// Client-side entry point for console commands. Single-player and listen-server hosts are the server, so the
    /// request is handled directly; remote clients send a package to the server.
    /// </summary>
    public static class BoringService
    {
        // Program the local player has selected (shared across consoles, client side).
        private static int presetIndex;
        private static string customProgram;

        public static bool ProgramChosen { get; private set; }

        public static void ClearProgram()
        {
            customProgram = null;
            ProgramChosen = false;
        }

        public static string SelectedProgram => customProgram ?? BorePresets.All[presetIndex].Text;
        public static string SelectedName => customProgram != null ? "Custom: " + customProgram : BorePresets.All[presetIndex].Name + " (" + BorePresets.All[presetIndex].Text + ")";

        public static void SelectNextPreset()
        {
            customProgram = null;
            ProgramChosen = true;
            presetIndex = (presetIndex + 1) % BorePresets.All.Length;
        }

        public static void SelectCustom(string text)
        {
            customProgram = text;
            ProgramChosen = true;
        }

        public static void SelectPreset(int index)
        {
            customProgram = null;
            ProgramChosen = true;
            presetIndex = ((index % BorePresets.All.Length) + BorePresets.All.Length) % BorePresets.All.Length;
        }

        /// <summary>Compass index 0..7 (0 = north, 2 = east) of the way the player is facing.</summary>
        public static int YawIndex(EntityPlayerLocal player)
        {
            var yaw = player.rotation.y;
            return (((int)System.Math.Round(yaw / 45.0) % 8) + 8) % 8;
        }

        public static void RequestStart(Vector3i pos, EntityPlayerLocal player)
        {
            RequestStart(pos, player, SelectedProgram);
        }

        public static void RequestStart(Vector3i pos, EntityPlayerLocal player, string program)
        {
            var yaw = YawIndex(player);
            if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                BoringJobs.Start(GameManager.Instance.World, pos, program, yaw, player.entityId);
            }
            else
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                    NetPackageManager.GetPackage<NetPackageTbmCommand>().Setup(pos, true, program, yaw));
            }
        }

        public static void RequestStop(Vector3i pos)
        {
            if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                BoringJobs.Stop(pos);
            }
            else
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                    NetPackageManager.GetPackage<NetPackageTbmCommand>().Setup(pos, false, "", 0));
            }
        }
    }
}

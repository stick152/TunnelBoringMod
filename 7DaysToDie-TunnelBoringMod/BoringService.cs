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

        /// <summary>Calibration (0..7 compass steps) added to the module heading; "tbm heading &lt;n&gt;". 0 = forward is away from the console front.</summary>
        public static int HeadingOffset = 0;

        /// <summary>
        /// Compass index 0..7 (0 = north, 2 = east) the machine bores toward: the way the console module points, not the way the
        /// player looks. A block faces its placer (rotation 0 = +Z, 1 = +X, 2 = -Z, 3 = -X), and the machine goes the other way,
        /// so standing behind the console while placing it makes it go the way you were looking.
        /// </summary>
        public static int ModuleYawIndex(Vector3i pos)
        {
            var bv = GameManager.Instance.World.GetBlock(pos);
            var front = (bv.rotation & 3) * 2;
            return (((front + 4 + HeadingOffset) % 8) + 8) % 8;
        }

        public static void RequestStart(Vector3i pos, EntityPlayerLocal player)
        {
            RequestStart(pos, player, SelectedProgram);
        }

        public static void RequestStart(Vector3i pos, EntityPlayerLocal player, string program, int carrierId = 0, int supportEvery = 0, int torchEvery = 0, int lining = 0, int frame = 0, int size = 0, int tunnel = 0)
        {
            var yaw = carrierId != 0 ? 0 : ModuleYawIndex(pos);
            if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                if (carrierId != 0)
                {
                    BoringJobs.StartCarrier(GameManager.Instance.World, carrierId, program, player.entityId, supportEvery, torchEvery, lining, frame, size, tunnel);
                }
                else
                {
                    BoringJobs.Start(GameManager.Instance.World, pos, program, yaw, player.entityId, lining, frame, size, tunnel);
                }
            }
            else
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                    NetPackageManager.GetPackage<NetPackageTbmCommand>().Setup(pos, true, program, yaw, carrierId, supportEvery, torchEvery, lining, -1, frame, size, tunnel));
            }
        }

        /// <summary>Resume (action 2) or clear (action 3) a stopped program.</summary>
        public static void RequestHalted(Vector3i pos, EntityPlayerLocal player, int carrierId, int action, int amount = 0, string program = "")
        {
            if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                if (action == 2)
                {
                    BoringJobs.Resume(carrierId, pos, player.entityId, program);
                }
                else if (action == 5)
                {
                    BoringJobs.UndoLast(carrierId, pos, player.entityId, amount);
                }
                else if (action == 6)
                {
                    BoringJobs.RedoLast(carrierId, pos, player.entityId);
                }
                else if (action == 9)
                {
                    BoringJobs.SetSpeed(carrierId, amount);
                }
                else
                {
                    BoringJobs.ClearHalted(carrierId, pos, player.entityId);
                }
            }
            else
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                    NetPackageManager.GetPackage<NetPackageTbmCommand>().Setup(pos, false, program, 0, carrierId, 0, 0, 0, action, 0, 0, 0, amount));
            }
        }

        /// <summary>Undo (7) or redo (8) one program of the session history by its root job id.</summary>
        public static void RequestJob(Vector3i pos, EntityPlayerLocal player, int carrierId, int action, int jobId, int amount)
        {
            if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                if (action == 7)
                {
                    BoringJobs.UndoJob(player.entityId, carrierId, jobId, amount);
                }
                else
                {
                    BoringJobs.RedoJob(player.entityId, carrierId, jobId);
                }
            }
            else
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                    NetPackageManager.GetPackage<NetPackageTbmCommand>().Setup(pos, false, "", 0, carrierId, 0, 0, 0, action, 0, 0, 0, amount, jobId));
            }
        }

        public static void RequestStop(Vector3i pos, int carrierId = 0)
        {
            if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                if (carrierId != 0)
                {
                    BoringJobs.StopCarrier(carrierId);
                }
                else
                {
                    BoringJobs.Stop(pos);
                }
            }
            else
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                    NetPackageManager.GetPackage<NetPackageTbmCommand>().Setup(pos, false, "", 0, carrierId));
            }
        }
    }
}

namespace TunnelBoringMod
{
    /// <summary>Client-side entry: route a console command to wherever the server logic lives.</summary>
    public static class BoringService
    {
        public static void Request(Vector3i pos, bool start)
        {
            var cm = SingletonMonoBehaviour<ConnectionManager>.Instance;
            var world = GameManager.Instance.World;
            if (world == null)
            {
                return;
            }

            if (cm.IsServer)
            {
                // Single-player or listen-server host: we are the server.
                BoringJobs.Handle(world, pos, start);
            }
            else
            {
                cm.SendToServer(NetPackageManager.GetPackage<NetPackageTbmCommand>().Setup(pos, start));
            }
        }
    }
}

namespace TunnelBoringMod
{
    /// <summary>
    /// Test-session defaults. Only active when the game was started with the launch argument <c>-tbmdebug</c> (Scripts\launch-sandbox.ps1 passes it):
    /// once the local player has spawned, turn the debug menu on (what the <c>dm</c> command toggles, so the Q key works) and switch god mode on
    /// without flight or no-collision (the debug menu's own God Mode button also turns those on; this does not). Once per world load.
    /// Never in a game joined as a client: the switch ships with the mod, and there it would be a cheat that needs no admin.
    /// </summary>
    internal static class DevDefaults
    {
        private static bool done, logged;
        private static bool? wanted;

        public static void Tick()
        {
            if (!(wanted ?? (wanted = GameUtils.GetLaunchArgument("tbmdebug") != null).Value))
            {
                return;
            }

            var world = GameManager.Instance?.World;
            if (world == null)
            {
                done = false;
                return;
            }

            if (done)
            {
                return;
            }

            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            var player = world.GetPrimaryPlayer();
            if (!logged)
            {
                logged = true;
                Tbm.Log.Out("Test defaults: waiting for the player (player " + (player != null) + ", spawned " + (player != null && player.Spawned) + ").");
            }

            if (player == null || !player.Spawned)
            {
                return;
            }

            done = true;
            // GameManager resets this pref when a game starts, so it has to be set after the spawn.
            GamePrefs.Set(EnumGamePrefs.DebugMenuEnabled, true);
            player.bEntityAliveFlagsChanged = true;
            player.IsGodMode.Value = true;
            player.Buffs.AddBuff("god");
            Tbm.Log.Out("Test defaults: debug menu on, god mode on (no flight).");
        }
    }
}

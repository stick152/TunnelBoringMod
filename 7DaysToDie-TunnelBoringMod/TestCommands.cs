using System;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Test aid for scripted play-testing: with the launch argument <c>-tbmcmdfile=&lt;path&gt;</c>, console commands written to that file are run
    /// once the player is in the world, and the file is deleted. Typing into the game window instead can end up in the chat or open the map.
    /// Without the argument it does nothing.
    /// </summary>
    public static class TestCommands
    {
        private static string path;
        private static bool read;
        private static float next;

        public static void Tick()
        {
            if (!read)
            {
                path = GameUtils.GetLaunchArgument("tbmcmdfile");
                read = true;
            }

            if (string.IsNullOrEmpty(path) || Time.unscaledTime < next)
            {
                return;
            }

            next = Time.unscaledTime + 0.5f;
            var world = GameManager.Instance.World;
            if (world == null || world.GetPrimaryPlayer() == null || !File.Exists(path))
            {
                return;
            }

            try
            {
                var lines = File.ReadAllLines(path);
                File.Delete(path);
                foreach (var line in lines)
                {
                    if (line.Trim().Length > 0)
                    {
                        SingletonMonoBehaviour<SdtdConsole>.Instance.ExecuteSync(line.Trim(), null);
                    }
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Out("Test commands: " + e.Message);
            }
        }
    }
}

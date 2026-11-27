using System;
using System.IO;
using System.Linq;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>
    /// The Machine and Supplies tab choices, remembered between game sessions in the user data folder (next to the presets):
    /// size, tunnel lining, frame material, shaft lining, frame and torch spacing. Presets still override them when loaded.
    /// </summary>
    public static class MachineSettings
    {
        private const string FileName = "TunnelBoringMod-machine.txt";
        public static int Size, Tunnel, Frame, Lining = 1, Support = 6, Torch = 12, Speed = 100;
        private static bool loaded;

        private static string FilePath => Path.Combine(GameIO.GetUserGameDataDir(), FileName);

        /// <summary>Read the file once per game run.</summary>
        public static void EnsureLoaded()
        {
            if (loaded)
            {
                return;
            }

            loaded = true;
            try
            {
                if (!File.Exists(FilePath))
                {
                    return;
                }

                var f = File.ReadAllText(FilePath, Encoding.UTF8).Trim().Split('\t');
                int size, tunnel, frame, lining, support, torch;
                if (f.Length >= 6 && int.TryParse(f[0], out size) && int.TryParse(f[1], out tunnel) && int.TryParse(f[2], out frame)
                    && int.TryParse(f[3], out lining) && int.TryParse(f[4], out support) && int.TryParse(f[5], out torch))
                {
                    Size = size; Tunnel = tunnel; Frame = frame; Lining = lining; Support = support; Torch = torch;
                    int speed;
                    if (f.Length >= 7 && int.TryParse(f[6], out speed))
                    {
                        Speed = Math.Max(10, Math.Min(speed, 200));
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not read the saved machine settings: {e.Message}");
            }
        }

        public static void Save()
        {
            try
            {
                File.WriteAllText(FilePath, string.Join("\t", new[] { Size, Tunnel, Frame, Lining, Support, Torch, Speed }.Select(v => v.ToString()).ToArray()), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not save the machine settings: {e.Message}");
            }
        }
    }
}

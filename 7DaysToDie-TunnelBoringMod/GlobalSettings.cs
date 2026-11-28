using System;
using System.IO;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>
    /// Settings that belong to the player and not to a carrier, kept in <c>TunnelBoringMod-settings.txt</c> in the user data folder (key, tab, value per line)
    /// and edited on the Settings page of the help window. They apply where the game runs the boring: single player and the host.
    /// </summary>
    public static class GlobalSettings
    {
        private const string FileName = "TunnelBoringMod-settings.txt";

        public static bool ProblemsOnly;       // messages: false = every message, true = only problems (stops, shortages, refusals)
        public static bool DetailedLog;        // detailed placement lines in the game log (frame fits, ramp pieces, torch spots, meshes)
        public static bool Confirm;            // ask for a second press before clearing a route, deleting a preset, discarding a job or undoing a whole program
        public static int SpeedCap = 200;      // highest throttle percent the Speed box offers
        /// <summary>What a carrier starts with the first time its window opens: size, tunnel lining, frame material, shaft lining, frame spacing, torch spacing, speed.</summary>
        public static readonly int[] Defaults = { 0, 0, 0, 1, 6, 12, 100 };

        private static bool loaded;

        private static string FilePath => Path.Combine(GameIO.GetUserGameDataDir(), FileName);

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
                    // First run with settings: the values you had been using become your defaults.
                    MachineSettings.EnsureLoaded();
                    Defaults[0] = MachineSettings.Size; Defaults[1] = MachineSettings.Tunnel; Defaults[2] = MachineSettings.Frame; Defaults[3] = MachineSettings.Lining;
                    Defaults[4] = MachineSettings.Support; Defaults[5] = MachineSettings.Torch; Defaults[6] = MachineSettings.Speed;
                    return;
                }

                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    var f = line.Split('\t');
                    int v;
                    if (f.Length != 2 || !int.TryParse(f[1], out v))
                    {
                        continue;
                    }

                    switch (f[0])
                    {
                        case "problemsOnly": ProblemsOnly = v != 0; break;
                        case "detailedLog": DetailedLog = v != 0; break;
                        case "confirm": Confirm = v != 0; break;
                        case "speedCap": SpeedCap = Math.Max(10, Math.Min(v, 200)); break;
                        case "defSize": Defaults[0] = v; break;
                        case "defTunnel": Defaults[1] = v; break;
                        case "defFrame": Defaults[2] = v; break;
                        case "defLining": Defaults[3] = v; break;
                        case "defSupport": Defaults[4] = v; break;
                        case "defTorch": Defaults[5] = v; break;
                        case "defSpeed": Defaults[6] = v; break;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not read the settings: {e.Message}");
            }
        }

        public static void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("problemsOnly\t").Append(ProblemsOnly ? 1 : 0).Append('\n');
                sb.Append("detailedLog\t").Append(DetailedLog ? 1 : 0).Append('\n');
                sb.Append("confirm\t").Append(Confirm ? 1 : 0).Append('\n');
                sb.Append("speedCap\t").Append(SpeedCap).Append('\n');
                var names = new[] { "defSize", "defTunnel", "defFrame", "defLining", "defSupport", "defTorch", "defSpeed" };
                for (var i = 0; i < names.Length; i++)
                {
                    sb.Append(names[i]).Append('\t').Append(Defaults[i]).Append('\n');
                }

                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not save the settings: {e.Message}");
            }
        }
    }

    /// <summary>Detailed log lines: written only when the "detailed log" setting is on.</summary>
    public static class Diag
    {
        public static void Out(string text)
        {
            GlobalSettings.EnsureLoaded();
            if (GlobalSettings.DetailedLog)
            {
                Log.Out(text);
            }
        }
    }
}

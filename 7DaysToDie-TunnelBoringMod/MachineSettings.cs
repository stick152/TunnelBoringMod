using System;
using System.IO;
using System.Linq;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>
    /// The Machine and Supplies tab choices, remembered between game sessions in the user data folder (next to the presets):
    /// size, tunnel lining, frame material, shaft lining, frame and torch spacing, speed. Presets still override them when loaded.
    /// The values above are the defaults a carrier without its own settings starts from (the last ones changed); each carrier then
    /// keeps its own set, remembered per save game in the same user data folder.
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

        private const string CarrierFileName = "TunnelBoringMod-carriers.txt";
        private static readonly System.Collections.Generic.Dictionary<string, int[]> ByCarrier = new System.Collections.Generic.Dictionary<string, int[]>();
        private static bool carriersLoaded;

        private static string CarrierFilePath => Path.Combine(GameIO.GetUserGameDataDir(), CarrierFileName);

        private static string CarrierKey(int carrierId)
        {
            string save;
            try
            {
                save = GameIO.GetSaveGameDir();
            }
            catch (Exception)
            {
                save = "";
            }

            return save + "|" + carrierId;
        }

        private static void EnsureCarriersLoaded()
        {
            if (carriersLoaded)
            {
                return;
            }

            carriersLoaded = true;
            try
            {
                if (!File.Exists(CarrierFilePath))
                {
                    return;
                }

                foreach (var line in File.ReadAllLines(CarrierFilePath, Encoding.UTF8))
                {
                    var f = line.Split('\t');
                    var v = new int[7];
                    var ok = f.Length == 8;
                    for (var i = 0; ok && i < 7; i++)
                    {
                        ok = int.TryParse(f[i + 1], out v[i]);
                    }

                    if (ok)
                    {
                        ByCarrier[f[0]] = v;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not read the per-carrier machine settings: {e.Message}");
            }
        }

        /// <summary>The settings of one carrier (size, tunnel, frame, lining, support, torch, speed) or the defaults when it has none yet.</summary>
        public static int[] ForCarrier(int carrierId)
        {
            EnsureLoaded();
            EnsureCarriersLoaded();
            int[] v;
            if (carrierId != 0 && ByCarrier.TryGetValue(CarrierKey(carrierId), out v))
            {
                return (int[])v.Clone();
            }

            if (carrierId != 0)
            {
                GlobalSettings.EnsureLoaded();
                return (int[])GlobalSettings.Defaults.Clone(); // a carrier set up for the first time starts from the defaults on the Settings page
            }

            return new[] { Size, Tunnel, Frame, Lining, Support, Torch, Speed };
        }

        public static bool HasCarrier(int carrierId)
        {
            EnsureCarriersLoaded();
            return carrierId != 0 && ByCarrier.ContainsKey(CarrierKey(carrierId));
        }

        /// <summary>Remember the settings of one carrier (carrier 0, a console, keeps the shared sticky values instead).</summary>
        public static void SetForCarrier(int carrierId, int[] v)
        {
            EnsureCarriersLoaded();
            if (carrierId == 0)
            {
                Size = v[0]; Tunnel = v[1]; Frame = v[2]; Lining = v[3]; Support = v[4]; Torch = v[5]; Speed = v[6];
                Save(); // the sticky values of the console and of anything without a carrier
                return;
            }

            ByCarrier[CarrierKey(carrierId)] = (int[])v.Clone();
            try
            {
                var sb = new StringBuilder();
                foreach (var kv in ByCarrier)
                {
                    sb.Append(kv.Key);
                    foreach (var x in kv.Value)
                    {
                        sb.Append('\t').Append(x);
                    }

                    sb.Append('\n');
                }

                File.WriteAllText(CarrierFilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not save the per-carrier machine settings: {e.Message}");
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

using System;
using System.IO;
using System.Text;
using UnityEngine;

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
        private static string written = "";
        private static float nextCheck;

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

                    if (LaptopDesktop.Load(f[0], v))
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
                        case "flight": SurveyFlight.Enabled = v != 0; break;
                        case "flightDrone": SurveyFlight.Drone = v != 0; break;
                        case "surveyCost": Survey.Charge = v != 0; break;
                        case "oreFilter": Survey.OreFilter = Math.Max(-1, Math.Min(v, Survey.OreNames.Length - 1)); break;
                        case "droneThird": DroneCam.ThirdPerson = v != 0; break;
                        case "droneMap": DroneCam.ShowMap = v != 0; break;
                        case "droneMapBlocks": DroneCam.MapBlocks = Math.Max(64, Math.Min(v, 1024)); break;
                        case "droneAltitude": DroneLane.Clearance = Math.Max(10, Math.Min(v, 150)); break;
                        case "droneView": DroneCam.ViewChunks = Math.Max(2, Math.Min(v, 8)); break;
                        case "droneFollow": DroneCam.FollowDistance = Math.Max(DroneCam.MinFollow, Math.Min(v / 10f, DroneCam.MaxFollow)); break;
                        case "dronePicture": DroneCam.PictureWidth = Math.Max(256, Math.Min(v, 1024)); break;
                        case "workAway": BoringJobs.KeepRunningAway = v != 0; break;
                        case "laptopZoom": LaptopZoom.Factor = Math.Max(1f, Math.Min(v / 100f, 4f)); break;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not read the settings: {e.Message}");
            }
            finally
            {
                written = Text();
            }
        }

        /// <summary>Every second or two, from the game update: load the file the first time, and write it when a setting (laptop, console or key) has changed.</summary>
        public static void Tick()
        {
            if (Time.time < nextCheck || GameManager.Instance == null || GameManager.Instance.World == null)
            {
                return;
            }

            nextCheck = Time.time + 2f;
            if (!loaded)
            {
                EnsureLoaded();
                return;
            }

            if (Text() != written)
            {
                Save();
            }
        }

        public static void Save()
        {
            try
            {
                var text = Text();
                File.WriteAllText(FilePath, text, new UTF8Encoding(false));
                written = text;
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not save the settings: {e.Message}");
            }
        }

        private static string Text()
        {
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

                sb.Append("flight\t").Append(SurveyFlight.Enabled ? 1 : 0).Append('\n');
                sb.Append("flightDrone\t").Append(SurveyFlight.Drone ? 1 : 0).Append('\n');
                sb.Append("surveyCost\t").Append(Survey.Charge ? 1 : 0).Append('\n');
                sb.Append("oreFilter\t").Append(Survey.OreFilter).Append('\n');
                sb.Append("droneThird\t").Append(DroneCam.ThirdPerson ? 1 : 0).Append('\n');
                sb.Append("droneMap\t").Append(DroneCam.ShowMap ? 1 : 0).Append('\n');
                sb.Append("droneMapBlocks\t").Append(DroneCam.MapBlocks).Append('\n');
                sb.Append("droneAltitude\t").Append(Math.Round(DroneLane.Clearance)).Append('\n');
                sb.Append("droneView\t").Append(DroneCam.ViewChunks).Append('\n');
                sb.Append("droneFollow\t").Append(Mathf.RoundToInt(DroneCam.FollowDistance * 10f)).Append('\n');
                sb.Append("dronePicture\t").Append(DroneCam.PictureWidth).Append('\n');
                sb.Append("workAway\t").Append(BoringJobs.KeepRunningAway ? 1 : 0).Append('\n');
                sb.Append("laptopZoom\t").Append(Mathf.RoundToInt(LaptopZoom.Factor * 100f)).Append('\n');
                LaptopDesktop.Write(sb);
                return sb.ToString();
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

using System;
using FieldbookCore;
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

        private static readonly SettingsFile Store = Build();

        private static SettingsFile Build()
        {
            var f = SettingsFile.For(FileName, Tbm.Log);
            f.OnFirstRun = () =>
            {
                // First run with settings: the values you had been using become your defaults.
                MachineSettings.EnsureLoaded();
                Defaults[0] = MachineSettings.Size; Defaults[1] = MachineSettings.Tunnel; Defaults[2] = MachineSettings.Frame; Defaults[3] = MachineSettings.Lining;
                Defaults[4] = MachineSettings.Support; Defaults[5] = MachineSettings.Torch; Defaults[6] = MachineSettings.Speed;
            };
            f.Add("problemsOnly", () => ProblemsOnly, v => ProblemsOnly = v);
            f.Add("detailedLog", () => DetailedLog, v => DetailedLog = v);
            f.Add("confirm", () => Confirm, v => Confirm = v);
            f.Add("speedCap", () => SpeedCap, v => SpeedCap = Math.Max(10, Math.Min(v, 200)));
            var names = new[] { "defSize", "defTunnel", "defFrame", "defLining", "defSupport", "defTorch", "defSpeed" };
            for (var i = 0; i < names.Length; i++)
            {
                var n = i;
                f.Add(names[i], () => Defaults[n], v => Defaults[n] = v);
            }

            f.Add("flight", () => SurveyFlight.Enabled, v => SurveyFlight.Enabled = v);
            f.Add("flightDrone", () => SurveyFlight.Drone, v => SurveyFlight.Drone = v);
            f.Add("flightGyro", () => SurveyFlight.Gyro, v => SurveyFlight.Gyro = v);
            f.Add("patternRings", () => PatternRings.Enabled, v => PatternRings.Enabled = v);
            f.Add("surveyGates", () => GateMarkers.Auto, v => GateMarkers.Auto = v);
            f.Add("flightRules", () => FlightRules.Mode, v => FlightRules.Mode = Math.Max(0, Math.Min(v, 1)));
            f.Add("surveyCost", () => Survey.Charge, v => Survey.Charge = v);
            f.Add("surveyPattern", () => Survey.Pattern, v => Survey.Pattern = Math.Max(0, Math.Min(v, 2)));
            f.Add("surveyDrones", () => Survey.SwarmDrones, v => Survey.SwarmDrones = Math.Max(0, Math.Min(v, 8)));
            f.Add("lumberRadius", () => Lumber.Radius, v => Lumber.Radius = Math.Max(25, Math.Min(v, 1000)));
            f.Add("lumberDrones", () => Lumber.Drones, v => Lumber.Drones = Math.Max(1, Math.Min(v, 8)));
            f.Add("forestRecovery", () => ForestRecovery.Enabled, v => ForestRecovery.Enabled = v);
            f.Add("naturalFire", () => TreeFire.Natural, v => TreeFire.Natural = v);
            f.Add("fireLevel", () => (int)FireRealism.Current, v => FireRealism.Current = (FireRealism.Level)Math.Max(0, Math.Min(v, 2)));
            f.Add("lumberReplant", () => Lumber.Replant, v => Lumber.Replant = v);
            f.Add("surveyLanes", () => Survey.SideLanes, v => Survey.SideLanes = Math.Max(1, Math.Min(v, 4)));
            f.Add("ambushSeismic", () => SurveyAmbush.SeismicPercent, v => SurveyAmbush.SeismicPercent = Math.Max(0, Math.Min(v, 100)));
            f.Add("ambushGpr", () => SurveyAmbush.GprPercent, v => SurveyAmbush.GprPercent = Math.Max(0, Math.Min(v, 100)));
            f.Add("ambushBandits", () => SurveyAmbush.BanditPercent, v => SurveyAmbush.BanditPercent = Math.Max(0, Math.Min(v, 100)));
            f.Add("stationRadius", () => SurveyStations.Radius, v => SurveyStations.Radius = v);
            f.Add("stationOverlap", () => Mathf.RoundToInt(SurveyStations.Overlap * 100f), v => SurveyStations.Overlap = v / 100f);
            f.Add("stationCache", () => SurveyStations.CachePercent, v => SurveyStations.CachePercent = v);
            f.Add("stationTolerance", () => Mathf.RoundToInt(SurveyStations.CacheTolerance * 10f), v => SurveyStations.CacheTolerance = v / 10f);
            f.Add("rigSpeed", () => RigBonus.SpeedPercent, v => RigBonus.SpeedPercent = v);
            f.Add("oreFilter", () => Survey.OreFilter, v => Survey.OreFilter = Math.Max(-1, Math.Min(v, Survey.OreNames.Length - 1)));
            f.Add("surveyHidden", () => Survey.Hidden, v => Survey.Hidden = v);
            f.Add("droneThird", () => DroneCam.ThirdPerson, v => DroneCam.ThirdPerson = v);
            f.Add("droneMap", () => DroneCam.ShowMap, v => DroneCam.ShowMap = v);
            f.Add("droneMapBlocks", () => DroneCam.MapBlocks, v => DroneCam.MapBlocks = Math.Max(64, Math.Min(v, 1024)));
            f.Add("droneAltitude", () => (int)Math.Round(DroneLane.Clearance), v => DroneLane.Clearance = Math.Max(10, Math.Min(v, 150)));
            f.Add("droneView", () => DroneCam.ViewChunks, v => DroneCam.ViewChunks = Math.Max(2, Math.Min(v, 8)));
            f.Add("droneFollow", () => Mathf.RoundToInt(DroneCam.FollowDistance * 10f), v => DroneCam.FollowDistance = Math.Max(DroneCam.MinFollow, Math.Min(v / 10f, DroneCam.MaxFollow)));
            f.Add("dronePicture", () => DroneCam.PictureWidth, v => DroneCam.PictureWidth = Math.Max(256, Math.Min(v, 1024)));
            f.Add("maxDrones", () => Fleet.MaxDrones, v => Fleet.MaxDrones = Math.Max(1, Math.Min(v, 8)));
            f.Add("fleetSelected", () => Fleet.Selected, v => Fleet.Selected = v);
            f.Add("tenderFull", () => Tender.FullPercent, v => Tender.FullPercent = Math.Max(0, Math.Min(v, 100)));
            f.Add("tenderReserve", () => Tender.Reserve, v => Tender.Reserve = Math.Max(0, Math.Min(v, 6000)));
            f.Add("diggerIso", () => RearControls.Iso, v => RearControls.Iso = v);
            f.Add("vehicleEye", () => VehicleView.Enabled, v => VehicleView.Enabled = v);
            f.Add("roundShafts", () => RoundShaft.Enabled, v => RoundShaft.Enabled = v);
            f.Add("roundRails", () => RoundShaft.Rails, v => RoundShaft.Rails = v);
            f.Add("droneStandAside", () => DroneCompanion.Enabled, v => DroneCompanion.Enabled = v);
            f.Add("workAway", () => BoringJobs.KeepRunningAway, v => BoringJobs.KeepRunningAway = v);
            return f;
        }

        public static void EnsureLoaded() { Store.EnsureLoaded(); }

        /// <summary>Every second or two, from the game update: load the file the first time, and write it when a setting (laptop, console or key) has changed.</summary>
        public static void Tick() { Store.Tick(); }

        public static void Save() { Store.Save(); }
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

using System.Runtime.CompilerServices;
using HarmonyLib;
using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>Mod entry point; the game finds the IModApi implementation in our assembly.</summary>
    public class TunnelBoringModApi : IModApi
    {
        public const string ModId = "TunnelBoringMod";

        public void InitMod(Mod modInstance)
        {
            // Version guard first, in a method of its own: a call to a kernel member that is missing throws when the CALLING method is compiled,
            // so Start (which holds every kernel call) must be a separate method for this check to get the chance to refuse.
            if (!Kernel.IsCompatible(1))
            {
                Log.Error($"[{ModId}] NOT starting: this build needs FieldbookCore api 1.x, found {Kernel.ApiVersion}. Update the FieldbookCore mod.");
                return;
            }

            Start(modInstance);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Start(Mod modInstance)
        {
            Log.Out($"[{ModId}] Loading v{modInstance.Version} from {modInstance.Path}");
            Kernel.RegisterChild(ModId, modInstance.Version.ToString());
            TbmApps.Register();
            TbmDevices.Register();
            PanelBase.ConfirmRule = () => { GlobalSettings.EnsureLoaded(); return GlobalSettings.Confirm; };
            HoldRepeater.RegisterOwner(c => c is XUiC_AppWindow || c is XUiC_TbmWindow || c is XUiC_TbmHelp || c is PanelBase);
            new Harmony("com.edwar.tunnelboringmod").PatchAll(typeof(TunnelBoringModApi).Assembly);
            SpeedReadout.Start();

            ModEvents.GameUpdate.RegisterHandler(BoringJobs.OnGameUpdate);
            ModEvents.GameUpdate.RegisterHandler((ref ModEvents.SGameUpdateData _) => { SurveyFlight.Tick(); Runway.Tick(); RoadBuild.Tick(); ShaftDiggers.Tick(); RigDraw.Tick(); SurveyStations.Tick(); DroneLane.Tick(); FleetSquad.Tick(); Tender.Tick(); Worksites.Tick(); Camp.Tick(); Lumber.Tick(); GlobalSettings.Tick(); StartMarker.Tick(); GateMarkers.Tick(); PatternRings.Tick(); SurveyMarks.Tick(); AirportMarks.Tick(); FarLook.Tick(); DevDefaults.Tick(); DroneCompanion.Tick(); MushroomGround.Tick(); ForestRecovery.Tick(); TreeFire.Tick(); TestCommands.Tick(); FarTerrain.Tick(); RemoteDrone.Tick(); RemoteSurvey.Tick(); RemoteStations.Tick(); WorksiteNet.Tick(); RigNet.Tick(); SharedNet.Tick(); PlanShare.Tick(); });
            ModEvents.WorldShuttingDown.RegisterHandler((ref ModEvents.SWorldShuttingDownData _) => { BoringJobs.Save(); BoringJobs.Clear(); ShaftDiggers.Clear(); ProjectRecords.SaveIfDirty(); ProjectRecords.Clear(); SurveyFlight.Abandon(); SurveyFlight.WorldGone(); DroneLane.Stop("the world is closing"); Tender.Clear(); Worksites.WorldGone(); Camp.Forget(); DiggerSpike.OffAll(); Lumber.ForgetBase(); DroneCam.Hide(); Survey.WaitForSave(); Survey.Clear(); RoutePreview.Clear(); MushroomGround.Clear(); ForestRecovery.Save(); ForestRecovery.Clear(); TreeFire.EndSession(); DroneCompanion.Clear(); FarTerrain.WorldGone(); RemoteDrone.Clear(); RemoteSurvey.Clear(); RemoteStations.Clear(); SurveyStations.Clear(); FireNet.Clear(); WorksiteNet.Clear(); RigNet.Clear(); SharedNet.Clear(); PlanShare.Clear(); });
            ModEvents.GameStartDone.RegisterHandler((ref ModEvents.SGameStartDoneData _) => { BoringJobs.Load(); Lumber.LoadBase(); Tender.LoadCrate(); Camp.WorldLoaded(); Worksites.WorldLoaded(); ForestRecovery.Load(); TreeFire.LoadAway(); });

            Log.Out($"[{ModId}] Loaded. Harmony patches applied.");
        }
    }
}

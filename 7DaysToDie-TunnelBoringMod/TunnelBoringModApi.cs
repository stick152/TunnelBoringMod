using HarmonyLib;

namespace TunnelBoringMod
{
    /// <summary>Mod entry point; the game finds the IModApi implementation in our assembly.</summary>
    public class TunnelBoringModApi : IModApi
    {
        public const string ModId = "TunnelBoringMod";

        public void InitMod(Mod modInstance)
        {
            Log.Out($"[{ModId}] Loading v{modInstance.Version} from {modInstance.Path}");
            new Harmony("com.edwar.tunnelboringmod").PatchAll(typeof(TunnelBoringModApi).Assembly);

            ModEvents.GameUpdate.RegisterHandler(BoringJobs.OnGameUpdate);
            ModEvents.GameUpdate.RegisterHandler((ref ModEvents.SGameUpdateData _) => { SurveyFlight.Tick(); ShaftDiggers.Tick(); DroneLane.Tick(); TbmMode.Watch(); XUiC_TbmLaptop.Tick(); GlobalSettings.Tick(); HeldLaptop.Tick(); StartMarker.Tick(); FarLook.Tick(); });
            ModEvents.WorldShuttingDown.RegisterHandler((ref ModEvents.SWorldShuttingDownData _) => { BoringJobs.Save(); BoringJobs.Clear(); ShaftDiggers.Clear(); ProjectRecords.SaveIfDirty(); ProjectRecords.Clear(); SurveyFlight.Abandon(); SurveyFlight.WorldGone(); DroneLane.Stop("the world is closing"); DroneCam.Hide(); Survey.Clear(); RoutePreview.Clear(); RouteMap.Invalidate(); });
            ModEvents.GameStartDone.RegisterHandler((ref ModEvents.SGameStartDoneData _) => BoringJobs.Load());

            Log.Out($"[{ModId}] Loaded. Harmony patches applied.");
        }
    }
}

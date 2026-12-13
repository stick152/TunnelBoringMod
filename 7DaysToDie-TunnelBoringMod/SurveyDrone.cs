namespace TunnelBoringMod
{
    /// <summary>
    /// What flies a survey: its speed, height, what it can read and how its camera behaves. For now a stand-in that is just a set of numbers the flight reads (the player
    /// is the airframe); the real drone item will make these from its parts (a cheap lidar one, a dearer one that also reads ore and water, upgrades such as radar later)
    /// and can override any of them.
    /// </summary>
    /// <summary>What a survey reads with. Surface (LiDAR: heights, structures) is in every survey; the others see below it. Magnetometer and Em only see a blur (probable readings).</summary>
    [System.Flags]
    public enum Instrument
    {
        Surface = 1,
        Gpr = 2,           // ground-penetrating radar: voids, water and structures within Survey.GprDepth blocks of the surface, exact
        Magnetometer = 4,  // airborne: iron ore only, probable
        Em = 8,            // airborne electromagnetic: water and lead ore, probable
        Seismic = 16,      // a station on the ground: voids, water and every ore at full depth, exact
        Ground = Surface | Gpr | Seismic, // the player's own read from where they stand, until placed stations exist: everything, exact
    }

    public sealed class SurveyDrone
    {
        public string Name;
        public Instrument Instruments; // what it carries
        public int MaxTier;          // the deepest survey it reads: 1 basic (voids, structures), 2 deep (adds water and ore)
        public float Speed;          // metres a second along the lanes
        public float Above;          // metres above the highest ground met so far
        public float LookAhead;      // the ground this far ahead must be loaded before it moves on
        public float TurnRate;       // degrees a second the camera swings round to a new heading
        public float Smoothing;      // seconds the airframe takes to round a corner of the path
        public float Pitch;          // the camera's own pitch while flying (negative looks down)
        public float PitchDown;      // the furthest the camera may look down (negative: -90 is straight down)
        public float PitchUp;        // and up (0 is the horizon: a drone's camera sits on its underside and cannot look above it); left and right are free all round

        public static readonly SurveyDrone Lidar = new SurveyDrone { Name = "lidar drone", Instruments = Instrument.Surface | Instrument.Gpr, MaxTier = 1, Speed = 30f, Above = 45f, LookAhead = 40f, Pitch = -35f, TurnRate = 60f, Smoothing = 0.8f, PitchDown = -90f, PitchUp = 0f };
        public static readonly SurveyDrone Survey = new SurveyDrone { Name = "survey drone", Instruments = Instrument.Surface | Instrument.Gpr | Instrument.Magnetometer | Instrument.Em, MaxTier = 2, Speed = 24f, Above = 45f, LookAhead = 40f, Pitch = -35f, TurnRate = 45f, Smoothing = 1.0f, PitchDown = -90f, PitchUp = 0f };

        /// <summary>The one in use (no item to choose by yet: tbm survey drone lidar|survey).</summary>
        public static SurveyDrone Current = Survey;
    }
}

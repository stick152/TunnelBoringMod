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

        // Drone modules: what a drone is made of decides what it can do. Each fitted instrument costs a little speed, turning and settling time (weight and drag), so the
        // two stand-in drones are only two loadouts: the numbers below reproduce them (lidar 30 m/s, 60 deg/s, 0.8 s; survey 24 m/s, 45 deg/s, 1.0 s).
        // Surface (the LiDAR) is the airframe's own and costs nothing. Seismic is a ground station, never carried by a drone.
        const float BaseSpeed = 32f, BaseTurnRate = 64f, BaseSmoothing = 0.7f;
        static readonly Instrument[] Carried = { Instrument.Gpr, Instrument.Magnetometer, Instrument.Em };
        static readonly float[] SpeedCost = { 2f, 3f, 3f };       // m/s each takes off the top speed
        static readonly float[] TurnCost = { 4f, 9f, 6f };        // deg/s each takes off the camera swing
        static readonly float[] SettleCost = { 0.1f, 0.1f, 0.1f }; // seconds each adds to rounding a corner

        /// <summary>The instruments the airborne modules can bring, in the order they are fitted.</summary>
        public const Instrument Airborne = Instrument.Gpr | Instrument.Magnetometer | Instrument.Em;

        /// <summary>A drone built from the modules fitted (Surface is always there; anything not airborne is ignored). Speed, turning and settling follow from the modules, and the deepest tier follows from what they read (ore or water from the air needs the magnetometer or EM: tier 2).</summary>
        public static SurveyDrone Build(Instrument modules)
        {
            var fitted = Instrument.Surface | (modules & Airborne);
            float speed = BaseSpeed, turn = BaseTurnRate, settle = BaseSmoothing;
            for (var i = 0; i < Carried.Length; i++)
            {
                if ((fitted & Carried[i]) == 0) continue;
                speed -= SpeedCost[i]; turn -= TurnCost[i]; settle += SettleCost[i];
            }
            var deep = (fitted & (Instrument.Magnetometer | Instrument.Em)) != 0;
            return new SurveyDrone { Name = deep ? "survey drone" : "lidar drone", Instruments = fitted, MaxTier = deep ? 2 : 1, Speed = speed, Above = 45f, LookAhead = 40f, Pitch = -35f, TurnRate = turn, Smoothing = settle, PitchDown = -90f, PitchUp = 0f };
        }

        // The two loadouts the console picks between until drone items carry the modules.
        public static readonly SurveyDrone Lidar = Build(Instrument.Gpr);
        public static readonly SurveyDrone Survey = Build(Airborne);

        /// <summary>The one in use (no item to choose by yet: tbm survey drone lidar|survey).</summary>
        public static SurveyDrone Current = Survey;
    }
}

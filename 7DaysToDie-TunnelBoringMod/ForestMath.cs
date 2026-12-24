using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The game-free rules of natural forest spread: where the permanent clearings are, where seeds try to land, and how a self-sown tree ages.
    /// Everything comes from map position and step number, so a chunk caught up later gets the same answers as one that was watched.
    /// </summary>
    public static class ForestMath
    {
        /// <summary>The forest moves on in steps of this many forest days (see <see cref="DefaultSpeed"/>).</summary>
        public const int StepDays = 5;

        /// <summary>The most steps a chunk that was away is brought forward at once (120 forest days).</summary>
        public const int MaxCatchUp = 24;

        /// <summary>Seeds that try to land in one 16 x 16 chunk each step. Most find no room, no parent tree or a clearing.</summary>
        public const int AttemptsPerStep = 3;

        /// <summary>A seed only takes within this many blocks of a grown tree.</summary>
        public const int SeedRange = 12;

        /// <summary>No new seedling closer than this to another tree.</summary>
        public const int Spacing = 4;

        /// <summary>
        /// No seed takes where <see cref="CrowdLimit"/> oaks and pines, young ones included, already stand within <see cref="CrowdRadius"/>. It is
        /// what sets how thick the forest ends up: tuned to about twice the trees a new map starts with.
        /// </summary>
        public const int CrowdRadius = 21;

        public const int CrowdLimit = 3;

        private const int ClearingCell = 18;
        private const double ClearingThreshold = 0.355;   // about a quarter of the map: see ForestMathTests

        private const uint ClearingSalt = 0x5EED0001u;

        private const int GroveCell = 48;
        private const double GroveThreshold = 0.45;
        private const uint GroveSalt = 0x0AC00001u;

        /// <summary>Fires start somewhere in each square of this many blocks, once every one to two game years.</summary>
        public const int FireCell = 96;

        /// <summary>No fire in the first steps after the feature starts.</summary>
        public const int FireGraceSteps = 12;

        /// <summary>The furthest a fire reaches from its middle, its ragged edge included.</summary>
        public const int FireReach = 64;

        public struct Fire
        {
            public int X;
            public int Z;
            public int Radius;
            public bool Big;
        }

        /// <summary>The fire one square has in one step, if it has one. Three in four are small.</summary>
        public static bool FireAt(int cellX, int cellZ, int step, out Fire fire)
        {
            fire = default(Fire);
            if (step <= FireGraceSteps)
            {
                return false;
            }

            var period = 365 / StepDays + (int)(Hash(cellX, cellZ, 1, 71) % (365 / StepDays + 1));
            if (step % period != (int)(Hash(cellX, cellZ, 2, 71) % period))
            {
                return false;
            }

            var h = Hash(cellX, cellZ, step, 72);
            fire.Big = (h & 3) == 0;
            fire.Radius = fire.Big ? 28 + (int)((h >> 2) % 21) : 10 + (int)((h >> 2) % 9);
            fire.X = cellX * FireCell + (int)((h >> 8) % FireCell);
            fire.Z = cellZ * FireCell + (int)((h >> 18) % FireCell);
            return true;
        }

        public static bool Burns(Fire fire, int x, int z)
        {
            double dx = x - fire.X;
            double dz = z - fire.Z;
            return Math.Sqrt(dx * dx + dz * dz) + (Noise(x, z, 9, 0x0F1E0001u) - 0.5) * fire.Radius * 0.6 < fire.Radius;
        }

        /// <summary>A repeatable roll for one spot and step: true with the given probability.</summary>
        public static bool Chance(int x, int z, int step, int kind, double probability)
        {
            return Hash(x, z, step, kind) < probability * 4294967296.0;
        }

        public static int Pick(int x, int z, int step, int kind, int count)
        {
            return (int)(Hash(x, z, step, kind) % (uint)count);
        }

        /// <summary>Old age takes a grown tree this often each step, and a crowded one more often.</summary>
        public const double DeathChance = 0.0033;
        public const double CrowdedDeathChance = 0.0133;

        /// <summary>Steps a dead or burnt trunk stands: most fall within 120 days, one in ten lasts up to 200.</summary>
        public static int FallSteps(int x, int z, int step)
        {
            var h = Hash(x, z, step, 81);
            return h % 10 == 0 ? 25 + (int)((h >> 8) % 16) : 6 + (int)((h >> 8) % 19);
        }

        /// <summary>Burnt ground, counted in steps from when a column starts to recover: green, then saplings, then forest again.</summary>
        public const int GreenSteps = 6;
        public const int SaplingSteps = 12;
        public const int ForestSteps = 50;

        /// <summary>A freshly burnt column waits this long before it can start to recover.</summary>
        public const int BurnRestSteps = 6;

        /// <summary>Recovery reaches this many blocks further each step (about a block every two days).</summary>
        public const int FrontReach = 3;

        private static uint Hash(int a, int b, int c, int d)
        {
            unchecked
            {
                var h = 2166136261u;
                h = (h ^ (uint)a) * 16777619u;
                h = (h ^ (uint)b) * 16777619u;
                h = (h ^ (uint)c) * 16777619u;
                h = (h ^ (uint)d) * 16777619u;
                h ^= h >> 15;
                h *= 2246822519u;
                h ^= h >> 13;
                h *= 3266489917u;
                return h ^ (h >> 16);
            }
        }

        private static double Corner(int cx, int cz, uint salt)
        {
            return (Hash(cx, cz, 0, (int)salt) & 0xFFFFFF) / (double)0x1000000;
        }

        /// <summary>True where no tree ever seeds itself: irregular patches covering about a quarter of the map.</summary>
        public static bool IsClearing(int x, int z)
        {
            return Noise(x, z, ClearingCell, ClearingSalt) < ClearingThreshold;
        }

        /// <summary>True where oaks hold the ground: patches covering about two fifths of the map. Elsewhere pines do.</summary>
        public static bool IsOakGround(int x, int z)
        {
            return Noise(x, z, GroveCell, GroveSalt) < GroveThreshold;
        }

        /// <summary>
        /// Which kind a seed is, from the squared distance to the nearest oak and pine in range (int.MaxValue for none): the ground's own kind if one
        /// is in range, otherwise the other. This is what keeps groves together instead of the commoner kind taking over. False with neither in range.
        /// </summary>
        public static bool Parent(int x, int z, int oakFar, int pineFar, out bool oak)
        {
            oak = IsOakGround(x, z) ? oakFar != int.MaxValue : pineFar == int.MaxValue && oakFar != int.MaxValue;
            return oakFar != int.MaxValue || pineFar != int.MaxValue;
        }

        /// <summary>Smooth noise from 0 to 1 over the map.</summary>
        private static double Noise(int x, int z, int cell, uint salt)
        {
            var fx = x / (double)cell;
            var fz = z / (double)cell;
            var cx = (int)Math.Floor(fx);
            var cz = (int)Math.Floor(fz);
            var tx = fx - cx;
            var tz = fz - cz;
            tx = tx * tx * (3 - 2 * tx);
            tz = tz * tz * (3 - 2 * tz);
            var near = Corner(cx, cz, salt) + (Corner(cx + 1, cz, salt) - Corner(cx, cz, salt)) * tx;
            var far = Corner(cx, cz + 1, salt) + (Corner(cx + 1, cz + 1, salt) - Corner(cx, cz + 1, salt)) * tx;
            return near + (far - near) * tz;
        }

        /// <summary>Where the seed of one attempt lands inside its chunk (0..15), and a spare number for how the tree is turned.</summary>
        public static void Attempt(int chunkX, int chunkZ, int step, int attempt, out int x, out int z, out int turn)
        {
            var h = Hash(chunkX, chunkZ, step, attempt);
            x = (int)(h & 15);
            z = (int)((h >> 4) & 15);
            turn = (int)((h >> 8) & 3);
        }

        /// <summary>The age in days at which a self-sown tree reaches each size. Oak: 1 m, 8 m, small, medium, large. Pine: 1 m, 12 m, 19 m, 27 m.</summary>
        private static readonly int[] OakDays = { 0, 15, 30, 50, 75 };
        private static readonly int[] PineDays = { 0, 30, 50, 75 };

        public static int SizeAt(bool oak, int ageDays)
        {
            var days = oak ? OakDays : PineDays;
            var size = 0;
            while (size + 1 < days.Length && ageDays >= days[size + 1])
            {
                size++;
            }

            return size;
        }

        public static int LastSize(bool oak)
        {
            return (oak ? OakDays : PineDays).Length - 1;
        }

        /// <summary>
        /// Forest days that pass in one game day. At 12, on 60-minute days, a big burn is forest again after about 26 real hours (280 forest days),
        /// and a chunk takes a step about every half hour.
        /// </summary>
        public const double DefaultSpeed = 12;

        /// <summary>The forest's own clock, in forest days: what it read at the anchor, plus the game days since then times the speed.</summary>
        public static double Days(ulong worldTime, ulong anchorTime, double anchorDays, double speed)
        {
            return anchorDays + (worldTime > anchorTime ? (worldTime - anchorTime) / 24000.0 * speed : 0);
        }

        /// <summary>The step a chunk is in. Each chunk turns over at its own point within the step, so they do not all change together.</summary>
        public static int StepAt(double days, int chunkX, int chunkZ)
        {
            var offset = Hash(chunkX, chunkZ, 3, 84) % 1000 * StepDays / 1000.0;
            return (int)((days + offset) / StepDays);
        }
    }
}

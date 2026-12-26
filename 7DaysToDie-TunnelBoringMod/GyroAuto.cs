using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Spike: the gyrocopter flies itself while the player sits in the driver's seat. The vanilla vehicle reads its flight from <c>EntityVehicle.movementInput</c> (forward, strafe,
    /// jump = nose up, down = nose down); the game fills that from the player's controls in <c>MoveByAttachedEntity</c> and we overwrite it right after. Why the player must be in
    /// seat 0: the rotor motors only spin while <c>hasDriver</c> is set, and <c>movementInput</c> only exists while a local player is attached.
    /// Controls: holds a heading (or steers at a point) and a height above the ground (looking ahead along the heading so it climbs before a hill). No obstacle avoidance.
    /// Console: <c>tbm gyro auto [metres above ground]</c>, <c>tbm gyro to X Z [metres]</c>, <c>tbm gyro off</c>. Backspace also ends it.
    /// </summary>
    internal static class GyroAuto
    {
        private static int vehicleId = -1;
        private static bool turnLookSaved;  // the player's "turn towards look" vehicle setting, put back when the autopilot lets go
        private static bool savedTurnLook;
        private static float heading;        // degrees, 0 = +Z
        private static float headCmd;       // the heading as handed to the steering on the circuit and the final: it turns toward `heading` at a set rate, not in one step
        private static bool headCmdOn;
        private static float strafeCmd;
        private static bool strafeOn;
        private static float pitchCmd;      // the same for the pitch on the circuit and the landing
        private static bool pitchCmdOn;
        private static float lastSpeed = 10f; // the ground speed of the last tick (the circuit's turn radius)
        private const float CircuitTurnRate = 30f; // degrees a second the heading command moves on the circuit (a radius of about 20 m at 10.5 m/s: the circuit's legs are laid out for 23 m; at 14 the base turn was never flown, see the 11:39 log)
        private const float CruiseTurnRate = 22f;  // and in the cruise and the search
        private const float FinalTurnRate = 20f;   // and on the final approach, where only small corrections are left
        private static bool hasPoint;
        private static float pointX, pointZ;
        private static float agl = 40f;      // metres above the highest ground met ahead
        private static float nextLog;
        private const int Mask = 1073807360; // the layers the game's drone movement test uses (terrain, blocks, trees)
        private static float ground, cruiseTop, smoothTop = -1f, boost, nextSample; // highest top ahead (cached, sampled four times a second), the held cruise level, the climb added by the nose ray
        private static float trim;       // slow correction of the climb rate, so a steady sag or rise is leaned out

        public static bool Active => vehicleId >= 0;

        // Survey lead (tier 6): the survey flight moves the point the gyrocopter is steered at, every frame, and the autopilot flies at it without stopping on arrival
        private static bool led, returnLand;
        private static float leadSpeed, leadHeight;
        public const int TierSurvey = 6;

        /// <summary>The survey is leading the gyrocopter (it has not ended or been taken over).</summary>
        public static bool Led => led && vehicleId >= 0;

        public static float LeadSpeed => leadSpeed;   // horizontal speed, metres a second

        public static float LeadHeight => leadHeight; // metres above the ground under it

        public static string StopReason = "";
        private static float pathLevel, pathUntil;
        private static bool holdHome;
        private const float PathClear = 25f; // holding a survey's cruise altitude, the look ahead only keeps this much over what stands there
        private const float HomeLetDown = 1000f; // metres from home where the way back leaves the cruise altitude

        /// <summary>A survey's cruise: hold the height over this level (not over the ground) for the next second.</summary>
        internal static void FollowLevel(float level)
        {
            pathLevel = level;
            pathUntil = Time.time + 1f;
        }

        /// <summary>The way home from a survey keeps its cruise altitude until near.</summary>
        internal static void HoldLevelHome(float level)
        {
            pathLevel = level;
            holdHome = true;
        }

        /// <summary>Whether a survey could be flown by this player's gyrocopter now: null when it could, else what is missing.</summary>
        internal static string SurveyCheck(EntityPlayerLocal player, out EntityVGyroCopter gyro)
        {
            gyro = player != null ? player.AttachedToEntity as EntityVGyroCopter : null;
            if (gyro == null || gyro.AttachedMainEntity != player)
            {
                return "A survey flown by the gyrocopter needs you in its driver's seat.";
            }

            if (Tier(gyro) < TierSurvey)
            {
                return "A survey flown by the gyrocopter needs an autopilot of tier " + TierSurvey + " (this one is tier " + Tier(gyro) + ").";
            }

            var gate = FlightRules.Gate(GameManager.Instance.World);
            if (gate != null)
            {
                return gate + ".";
            }

            if (EntityVehicle.VehicleFuelUsageModifier > 0f && gyro.vehicle.GetFuelPercent() < 0.3f)
            {
                return "Not enough fuel for a survey flight: fill the tank first.";
            }

            return OnGround(gyro) ? CheckRunway(GameManager.Instance.World, gyro, gyro.transform.eulerAngles.y) : null;
        }

        /// <summary>Fuel units burnt for each metre at the slow speed (the engine's km per litre; throttle on burns by distance, the turbo doubles it).</summary>
        private static float FuelPerMetre(EntityVGyroCopter g)
        {
            var km = 0.15f; // the gyrocopter's value in vehicles.xml, when the engine part is not found
            foreach (var part in g.vehicle.GetParts())
            {
                var engine = part as VPEngine;
                if (engine != null && engine.fuelKmPerL > 0f)
                {
                    km = engine.fuelKmPerL;
                    break;
                }
            }

            return g.vehicle.EffectFuelUsePer / (km * 1000f);
        }

        /// <summary>Null when the tank covers flying this far at the slow speed plus the loiter and landing reserve, else why not. Fuel use switched off in the game rules: always fine.</summary>
        internal static string FuelShort(EntityVGyroCopter g, float metres)
        {
            if (EntityVehicle.VehicleFuelUsageModifier <= 0f)
            {
                return null;
            }

            var need = GyroMath.FuelNeeded(metres, FuelPerMetre(g));
            var have = g.vehicle.GetFuelLevel();
            if (have >= need)
            {
                return null;
            }

            var max = Mathf.Max(g.vehicle.GetMaxFuelLevel(), 0.01f);
            return "Not enough fuel: " + metres.ToString("0") + " m of flying, with a search and a landing in reserve, needs about " + (100f * need / max).ToString("0") + "% of the tank and it has " + (100f * have / max).ToString("0") + "%.";
        }

        /// <summary>The fuel check for a survey: the way to its start, the path, and the way back from its end to where it began.</summary>
        internal static string SurveyFuelShort(EntityVGyroCopter g, float toStart, float path, float endToBase)
        {
            return FuelShort(g, toStart + path + endToBase);
        }

        /// <summary>Is there fuel (reserve included) for this far in the air, from the craft being led? Used on the way: false means turn for home.</summary>
        internal static bool FuelCovers(float metres)
        {
            var g = GameManager.Instance.World == null ? null : GameManager.Instance.World.GetPrimaryPlayer() == null ? null : GameManager.Instance.World.GetPrimaryPlayer().AttachedToEntity as EntityVGyroCopter;
            return g == null || FuelShort(g, metres) == null;
        }

        /// <summary>Start leading the gyrocopter for a survey (taking off first when it stands on the ground). Null when it started, else why not.</summary>
        internal static string BeginSurvey(EntityPlayerLocal player)
        {
            EntityVGyroCopter gyro;
            var failed = SurveyCheck(player, out gyro);
            if (failed != null)
            {
                return failed;
            }

            agl = Mathf.Clamp(DroneLane.Clearance, 8f, 200f);
            heading = gyro.transform.eulerAngles.y;
            pointX = gyro.position.x;
            pointZ = gyro.position.z;
            hasPoint = true;
            Begin(gyro);
            led = true;
            returnLand = false;
            StopReason = "";
            SetDeparture(GameManager.Instance.World, gyro);
            Tbm.Log.Out($"Gyro survey: leading from {gyro.position}, {agl:0} m above the ground, tier {Tier(gyro)}, fuel {gyro.vehicle.GetFuelPercent():0.00}");
            return null;
        }

        /// <summary>Where the survey wants it to fly (a path point ahead).</summary>
        internal static void Steer(float x, float z)
        {
            pointX = x;
            pointZ = z;
        }

        /// <summary>The survey is over or cancelled: the autopilot holds the heading it has.</summary>
        internal static void Release()
        {
            led = false;
            returnLand = false;
            hasPoint = false;
        }

        /// <summary>The survey is done: fly back to where it began and land on a clear strip there.</summary>
        internal static void ReturnAndLand(float x, float z)
        {
            if (vehicleId < 0)
            {
                return;
            }

            pointX = x;
            pointZ = z;
            hasPoint = true;
            led = true;
            returnLand = true;
            landOnStrip = false;
        }

        private static bool landOnStrip;          // the way home ends on one strip, not whichever suits best on arrival (two runways near each other)
        private static float landStripX, landStripZ; // its start

        /// <summary>After <see cref="ReturnAndLand"/>: land on the strip that starts here.</summary>
        internal static void LandOn(float sx, float sz)
        {
            landOnStrip = true;
            landStripX = sx;
            landStripZ = sz;
        }

        public static int VehicleId => vehicleId;

        public const string ModName = "modTbmGyroAutopilot";

        // what each tier of the autopilot mod adds (tier 1: holds the heading and a height above the bare terrain)
        public const int TierTrees = 2;   // the height look-ahead counts trees and buildings, not just the terrain
        public const int TierRay = 3;     // the nose ray raises the level for what the heights do not show
        public const int TierPoint = 4;   // tbm gyro to X Z: flies at a point
        public const int TierLanding = 5; // takes off from the ground (after checking the run) and lands on a clear flat strip

        // Search: letting down to a low cruise while it looks for a strip it can reach. Emergency: the engine is out (no fuel): a glide to the least damaging place in reach.
        private enum Mode { Cruise, Search, Landing, Rollout, Emergency, Circuit, GlideTest }

        // The power-off glide test (tbm gyro glidetest <pitch> [floor]): no thrust, the nose held at a set angle, speed and sink logged; at the floor height the power comes back and it climbs away in Cruise.
        private static float gtPitch, gtFloor, gtStart, gtNextLog;

        // The power-off final (tbm gyro finaltune): on a runway landing the power is cut at pfCutDist metres from the touchdown mark (negative = over the threshold, which is TouchMargin + the displacement
        // from the mark), the nose held at pfNose, and in the last pfFlareH metres eased up to pfFlare (a small angle: the tail is low, see tbm gyro geometry). Measured 2026-12-20: power off, nose -8
        // settles at 5 m/s airspeed sinking 1.4 m/s (ratio 3.6); it bleeds about 1.5 m/s each second from 9 m/s, and does not stall down to 4.2 m/s.
        // Fly the pattern (tbm gyro pattern [laps]): joins the circuit of the nearest runway (taking off first if parked), and on every landing but the last goes round again without stopping
        // (a touch and go: full power, climb out, rejoin at circuit height). patternJoin is the wait to be high enough to join after a take-off or a touch and go.
        private static bool finalTurn;           // the turn from base onto final is flown as one arc: the heading demand is the runway heading itself until it is within 10 degrees of it (the aim-ahead line-up demanded only a 34 degree intercept, then turned again as the cross-track shrank: two turns)
        private static bool takeoffSprint;      // every take-off sprints (the turbo speed) until pattern height: the first take-off ran 5 s at the slow speed (the +4 m rotor margin over flat ground read as a climb demand on the runway)
        private static float lapFuelStart = -1f, lapFuelBurn; // the fuel fraction when this lap's take-off began, and what the last lap burnt: a touch and go needs fuel for another lap
        private static int patternLaps;
        private static bool patternJoin;
        private static Runway.Approach patternApp; // the runway end in use for the pattern: the one taken off from (or touched down on), so every lap is flown on the same one; Length 0 = none
        private static bool pfOn = true, powerCut;
        private static float pfNose = -2f, pfFlare = 0f, pfFlareH = 2.5f, pfCutDist = -1f, pfNextLog, pfMaxPitch, pfCutAt;
        private static readonly GlideStats gtStats = new GlideStats();
        private const float GlideSettle = 5f; // seconds of the test thrown away before the average starts: the nose takes a few seconds to get to its angle and the speed to settle
        private static Mode mode;
        private static float searchUntil, nextPlan, glideRatio = 3f, siteScore;
        private static float reached;
        private static bool rulesSaid;       // the flight rules (horde night) have already sent it down on this flight
        private static float nextRules;
        private static float badX, badZ, badUntil, nextRay; // a strip that the rays found blocked (kept out of the next plans for a while), and when the landing rays were last cast
        private static string planNote = "";
        private static bool lowFuelSaid, hasSite, simulated; // simulated: tbm gyro engineout, which only cuts the thrust
        private static readonly string[] Why = { "ground not loaded", "something standing on it", "water", "slope", "trees or buildings on the way in", "too high to reach (letting down)" };
        // the circuit round a runway (see CircuitMath): the corners to fly in order, which one is next, and the strip being flown to
        private static List<CircuitMath.Corner> circ;
        private static int circI;
        private static Runway.Approach circApp;
        private static float circGround, circY, circGrad; // the strip's surface level, and the height and the let-down gradient wanted on this leg
        private static int goArounds;                     // go-arounds on this strip since the last time something else was flown: after three it is given up
        private static float departY, departHeading;      // after a take-off from a strip: hold the run's heading until this height (y), 0 when not
        private static float needGrad;                // the climb gradient the highest thing in the next 140 m needs (metres up per metre along)
        private static bool onRunway;               // landing on a runway the player paved: lined up on its centre line, not on a straight line from where the plan was made
        private static float runH, runRoll, runDist; // its landing heading, the roll left after the touchdown point, and the distance still to go to that point along it
        private static bool wasAirborne;         // it has been well off the ground since the autopilot took over (a take-off run on the ground is not a crash)
        private static float downFor;               // how long it has been on or near the ground since then, without landing on purpose
        private static float landX, landZ, landGround, stillFor; // the touchdown point and the terrain height there, and how long it has been standing still on the roll-out

        /// <summary>The autopilot mod is installed in this vehicle (its item value holds the installed mods).</summary>
        public static bool Fitted(EntityVehicle v)
        {
            return Tier(v) > 0;
        }

        /// <summary>The installed autopilot's tier (its quality, 1 to 6), or 0 when there is none.</summary>
        public static int Tier(EntityVehicle v)
        {
            var mods = v != null && v.vehicle != null && v.vehicle.itemValue != null ? v.vehicle.itemValue.modifications : null;
            if (mods == null)
            {
                return 0;
            }

            foreach (var m in mods)
            {
                if (m != null && !m.IsEmpty() && m.ItemClass != null && m.ItemClass.GetItemName() == ModName)
                {
                    return Mathf.Clamp((int)m.Quality, 1, 6);
                }
            }

            return 0;
        }

        public const string RadioName = "modFbRadio"; // the laptop's radio module, which also fits the gyrocopter

        /// <summary>The quality (tier 1 to 6) of the radio module installed in this vehicle, or 0 when there is none.</summary>
        public static int RadioTier(EntityVehicle v)
        {
            var mods = v != null && v.vehicle != null && v.vehicle.itemValue != null ? v.vehicle.itemValue.modifications : null;
            if (mods != null)
            {
                foreach (var m in mods)
                {
                    if (m != null && !m.IsEmpty() && m.ItemClass != null && m.ItemClass.GetItemName() == RadioName)
                    {
                        return Mathf.Clamp((int)m.Quality, 1, 6);
                    }
                }
            }

            return 0;
        }

        /// <summary>P in the driver's seat: engage (holding the heading it has) or switch off. Returns the line to show.</summary>
        public static string Toggle(EntityPlayerLocal player)
        {
            if (Active)
            {
                Stop("switched off");
                return "Autopilot off.";
            }

            var gyro = player.AttachedToEntity as EntityVehicle;
            return Command(new List<string> { "gyro", Tier(gyro) >= TierLanding && OnGround(gyro) ? "takeoff" : "auto" });
        }

        /// <summary>The land key: start a landing on a clear strip ahead, or give it up and fly on if one is under way.</summary>
        public static string LandKey(EntityPlayerLocal player)
        {
            if (Active && mode == Mode.Emergency)
            {
                return "The engine is out: it is gliding to the best place in reach.";
            }

            if (Active && patternLaps > 1)
            {
                // flying the pattern with laps to go: the land key makes the next landing the last one (a full stop), and flies the circuit on; pressed again it abandons the landing as before
                patternLaps = 1;
                Tbm.Log.Out("Gyro pattern: the land key: the next landing is a full stop");
                return "Pattern ended: the next landing is a full stop. The land key again flies on.";
            }

            if (Active && mode != Mode.Cruise)
            {
                mode = Mode.Cruise;
                cruiseTop = -1f;
                boost = 0f;
                return "Landing abandoned: flying on.";
            }

            return Command(new List<string> { "gyro", "land" });
        }

        /// <summary>The ground's height at a point: the terrain generator's, except on a runway the player paved (where the ground was moved).</summary>
        private static float LevelAt(World world, float x, float z)
        {
            float paved;
            return Runway.TryGround(x, z, out paved) ? paved : world.GetHeightAt(x, z);
        }

        /// <summary>On the ground: the machine's pivot is about a metre above the terrain, and it is not moving fast.</summary>
        public static bool OnGround(EntityVehicle v)
        {
            var world = GameManager.Instance.World;
            return v.position.y - LevelAt(world, v.position.x, v.position.z) < 2.5f && v.vehicle.CurrentForwardVelocity < 0.5f * v.vehicle.VelocityMaxForward;
        }

        /// <summary>Six rays (three across the rotor's width, low and at rotor height) along the way it is moving: true when one meets something standing more than 1.2 m above the terrain there.</summary>
        private static bool Obstructed(World world, Vector3 pos, Vector3 vel, Vector3 fwd, out string what)
        {
            what = null;
            var dir = new Vector3(vel.x, 0f, vel.z);
            var speed = dir.magnitude;
            if (speed < 2f)
            {
                dir = new Vector3(fwd.x, 0f, fwd.z);
            }

            if (dir.sqrMagnitude < 0.01f)
            {
                return false;
            }

            dir.Normalize();
            var reach = 14f + speed * 1.5f;
            // a box swept ahead: the rotor disc's width (9 m) from the wheels up past the rotor. Rays 3.5 m apart miss a trunk between them (a tree is a single column of blocks a metre wide)
            RaycastHit hit;
            if (Physics.BoxCast(pos + Vector3.up * 2.4f - Origin.position, new Vector3(4.5f, 1.8f, 0.2f), dir, out hit, Quaternion.LookRotation(dir), reach, Mask))
            {
                var at = hit.point + Origin.position;
                if (at.y - LevelAt(world, at.x, at.z) > 1.2f)
                {
                    what = hit.collider != null ? hit.collider.name : "?";
                    return true;
                }
            }

            return false;
        }

        /// <summary>The most nose-up it may ask for at this speed: 18 degrees at 10 m/s and over, falling to 2 at 5 m/s. The rotor spins from the forward speed; pulling up hard at 4 m/s took it to a stand-still in the air and a fall (the circling log).</summary>
        private static float SlowPitchCap(float hspeed)
        {
            return Mathf.Lerp(2f, 12f, Mathf.InverseLerp(6f, 10f, hspeed));
        }

        private static Vector2 Ahead(float degrees)
        {
            var r = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(r), Mathf.Cos(r));
        }

        /// <summary>The top of what can be hit in a column: the highest block that has a movement collider, is terrain or is water. The game's height map counts every block, so grass, bushes,
        /// trash and the like (no collider) would read as obstacles; they are stepped down through. Not loaded: 0.</summary>
        private static float SolidTop(World world, int x, int z)
        {
            var y = world.GetHeight(x, z);
            for (var i = 0; i < 30 && y > 0; i++, y--)
            {
                var b = world.GetBlock(new Vector3i(x, y, z));
                if (b.isair)
                {
                    continue;
                }

                var block = b.Block;
                if (block.IsCollideMovement || block.shape.IsTerrain() || world.IsWater(new Vector3i(x, y, z)))
                {
                    return y + DroneAvoid.TreeExtra(b, y); // a tall pine's model stands above the 20 blocks of its column
                }
            }

            return y;
        }

        /// <summary>The highest solid top in a 9 m square around a point (the rotor is wider than the wheels): like <see cref="DroneAvoid.Top"/> but without grass, trash and plants.</summary>
        private static float ClearTop(World world, float x, float z)
        {
            var top = 0f;
            for (var i = -1; i <= 1; i++)
            {
                for (var j = -1; j <= 1; j++)
                {
                    top = Mathf.Max(top, SolidTop(world, (int)x + i * 4, (int)z + j * 4));
                }
            }

            return top > 0f ? top : LevelAt(world, x, z); // not loaded: the terrain generator's height
        }

        /// <summary>Null when the way ahead of a take-off run is clear, else what is in it.</summary>
        private static string CheckRunway(World world, EntityVehicle v, float degrees)
        {
            var pos = v.position;
            var a = Ahead(degrees);
            var here = LevelAt(world, pos.x, pos.z);
            // every column of a strip 9 m wide (the rotor), a metre apart: a trunk is one column, and samples 10 m apart (a 3 x 3 spread) missed nearly all of them: the take-off was cleared, and then flew into the pines
            var side = new Vector2(-a.y, a.x);
            for (var d = 4f; d <= GyroMath.RunwayLook; d += 1f)
            {
                for (var k = -4; k <= 4; k++)
                {
                    var top = SolidTop(world, Mathf.FloorToInt(pos.x + a.x * d + side.x * k), Mathf.FloorToInt(pos.z + a.y * d + side.y * k));
                    if (top - here > GyroMath.TakeoffAllowance(d) && top > 0f)
                    {
                        return "Not enough room to take off: something " + (top - here).ToString("0") + " m high stands " + d.ToString("0") + " m ahead. Turn the nose to a clearer way.";
                    }
                }
            }

            var flat = new Vector3(a.x, 0f, a.y);
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up - Origin.position, flat, out hit, 60f, Mask)) // the ground run and the lift-off only: a trunk 100 m out is the height check's business
            {
                return "Not enough room to take off: something blocks the way " + hit.distance.ToString("0") + " m ahead. Turn the nose to a clearer way.";
            }

            return null;
        }

        private static bool Loaded(World world, float x, float z)
        {
            return world.GetChunkFromWorldPos(new Vector3i(Mathf.FloorToInt(x), 64, Mathf.FloorToInt(z))) != null;
        }

        private static bool Wet(World world, float x, float z, float top)
        {
            var t = Mathf.FloorToInt(top);
            return world.IsWater(new Vector3i(Mathf.FloorToInt(x), t, Mathf.FloorToInt(z))) || world.IsWater(new Vector3i(Mathf.FloorToInt(x), t + 1, Mathf.FloorToInt(z)))
                || world.IsWater(new Vector3i(Mathf.FloorToInt(x), t - 1, Mathf.FloorToInt(z)));
        }

        /// <summary>The surface at a column (trees, buildings and plants count), and the bare terrain under it. Not loaded: both are the terrain generator's height.</summary>
        private static bool Column(World world, float x, float z, out float terrain, out float top)
        {
            terrain = LevelAt(world, x, z);
            var loaded = Loaded(world, x, z);
            top = loaded ? SolidTop(world, Mathf.FloorToInt(x), Mathf.FloorToInt(z)) : 0f;
            if (top <= 0f)
            {
                top = terrain;
            }

            return loaded;
        }

        /// <summary>Why the strip that starts this far ahead is no good (an index into Why), or -1 when it is clear, flat and dry, the glide path reaches it from here and nothing stands in the way in.</summary>
        private static int StripReason(World world, Vector3 pos, Vector2 a, float start, bool recheck)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            var side = new Vector2(-a.y, a.x);
            for (var s = 0f; s <= GyroMath.StripLength; s += 10f)
            {
                for (var k = -2; k <= 2; k++)
                {
                    var x = pos.x + a.x * (start + s) + side.x * 2.5f * k; // the rotor disc is wider than the wheels: five columns, +-5 m
                    var z = pos.z + a.y * (start + s) + side.y * 2.5f * k;
                    float terrain, top;
                    if (!Column(world, x, z, out terrain, out top))
                    {
                        if (start + s > 100f)
                        {
                            continue; // too far out to be loaded yet: it is looked at again on the way in
                        }

                        return 0;
                    }

                    if (top - terrain > 1.6f)
                    {
                        return 1; // the road, not the verge: grass and a kerb are fine, a car, a pole or a tree is not
                    }

                    if (Wet(world, x, z, top))
                    {
                        return 2;
                    }

                    lo = Mathf.Min(lo, terrain);
                    hi = Mathf.Max(hi, terrain);
                }
            }

            if (hi - lo > 3f)
            {
                return 3;
            }

            var touch = LevelAt(world, pos.x + a.x * start, pos.z + a.y * start);
            for (var s = 15f; s < start - 5f && !recheck; s += 15f)
            {
                // what stands on the way in must be cleared by a margin; bare ground only needs a couple of metres (the path is only a few metres up near the strip)
                var x = pos.x + a.x * s;
                var z = pos.z + a.y * s;
                var top = ClearTop(world, x, z);
                var terrain = LevelAt(world, x, z);
                var near = start - s < 20f; // in the last 20 m the path is only a couple of metres up: bare ground is not judged, but nothing may stand there (the rotor is 3 m above the seat)
                if (near)
                {
                    if (top - terrain > 1.6f)
                    {
                        return 1;
                    }

                    continue;
                }

                var need = top - terrain > 1.6f ? top + GyroMath.Margin : terrain + 2f;
                if (need > Mathf.Min(pos.y, touch + GyroMath.GlideHeight(start - s)))
                {
                    return 4;
                }
            }

            if (pos.y - touch > GyroMath.GlideHeight(start) + 4f)
            {
                return 5;
            }

            return FinePass(world, pos, a, start);
        }

        private static int fineBudget;   // fine passes left in this plan (each is a thousand columns)

        /// <summary>The close look at a strip that passed the coarse one: every column of a metre grid over the strip and the last 60 m of the way in (13 wide, +-6 m). The coarse samples are 10 m apart, and a tree is one metre of trunk: it was missed by most samples, and the gyrocopter flew into it.</summary>
        private static int FinePass(World world, Vector3 pos, Vector2 a, float start)
        {
            if (fineBudget <= 0)
            {
                return 1; // not looked at closely: not trusted (the budget is per plan, and the landing re-check has its own)
            }

            fineBudget--;
            var side = new Vector2(-a.y, a.x);
            var touch = LevelAt(world, pos.x + a.x * start, pos.z + a.y * start);
            var from = -(start - 5f); // the whole way in, a metre apart: a tree is one column, and the glide path goes through the forest
            for (var s = from; s <= GyroMath.StripLength; s += 1f)
            {
                var far = start + s;
                for (var k = -6; k <= 6; k++)
                {
                    var x = pos.x + a.x * far + side.x * k;
                    var z = pos.z + a.y * far + side.y * k;
                    float terrain, top;
                    if (!Column(world, x, z, out terrain, out top))
                    {
                        if (far > 100f)
                        {
                            continue; // not loaded yet: looked at again on the way in
                        }

                        return 0;
                    }

                    if (top - terrain <= 1.6f)
                    {
                        continue;
                    }

                    // on the strip anything standing is in the way; before it, only what reaches the glide path less the rotor's height above the seat
                    if (s >= 0f || top > Mathf.Min(pos.y, touch + GyroMath.GlideHeight(-s)) - 3.5f)
                    {
                        return 1;
                    }
                }
            }

            return -1;
        }

        /// <summary>The best runway to land on from here: the way in whose line-up point is nearest, preferring one the aircraft is already lined up on (in front of the touchdown point and within 40 degrees of the landing heading).</summary>
        internal static bool RunwayChoice(World world, Vector3 pos, out Runway.Approach best, out bool aligned, out bool high, bool wantedStripOnly = false)
        {
            best = default(Runway.Approach);
            aligned = false;
            high = false;
            var bestScore = float.MaxValue;
            foreach (var a in Runway.Approaches(pos.x, pos.z, 700f))
            {
                if (wantedStripOnly && (Mathf.Abs(a.SX - landStripX) > 1f || Mathf.Abs(a.SZ - landStripZ) > 1f))
                {
                    continue;
                }

                if (Time.time < badUntil && Mathf.Pow(a.TX - badX, 2f) + Mathf.Pow(a.TZ - badZ, 2f) < 60f * 60f)
                {
                    continue; // the rays found something near there
                }

                var dx = a.TX - pos.x;
                var dz = a.TZ - pos.z;
                var dist = Mathf.Sqrt(dx * dx + dz * dz);
                var lined = dist >= GyroMath.MinApproach && Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, a.Heading)) <= 40f;
                var score = lined ? dist - 1000f : Mathf.Sqrt(Mathf.Pow(a.FixX - pos.x, 2f) + Mathf.Pow(a.FixZ - pos.z, 2f));
                if (score < bestScore)
                {
                    bestScore = score;
                    best = a;
                    aligned = lined;
                    high = lined && !GyroMath.CanStillLand(pos.y - LevelAt(world, a.TX, a.TZ), 10f, dist + a.Roll); // only too high to get down on the strip at the most it may sink: the landing lets down as steeply as that, not a glide-path gate that held it circling
                }
            }

            return bestScore < float.MaxValue;
        }

        /// <summary>The tallest top (y) under the legs of a circuit that are flown level or climbing: downwind, base and the climb-outs (not the final, which the landing checks look at).</summary>
        private static float ScanCircuit(World world, List<CircuitMath.Corner> corners)
        {
            var tallest = 0f;
            for (var i = 0; i + 1 < corners.Count; i++)
            {
                var a = corners[i];
                if (a.Leg == CircuitMath.Leg.Final)
                {
                    continue;
                }

                var b = corners[i + 1];
                float dx = b.X - a.X, dz = b.Z - a.Z;
                var len = Mathf.Sqrt(dx * dx + dz * dz);
                if (len < 1f)
                {
                    continue;
                }

                float ux = dx / len, uz = dz / len;
                for (var d = 0f; d <= len; d += 15f)
                {
                    for (var k = -1; k <= 1; k++)
                    {
                        var x = a.X + ux * d + uz * k * 15f;
                        var z = a.Z + uz * d - ux * k * 15f;
                        if (Loaded(world, x, z))
                        {
                            tallest = Mathf.Max(tallest, DroneAvoid.Top(world, x, z));
                        }
                    }
                }
            }

            return tallest;
        }

        /// <summary>The side of a strip the circuit is flown on and its height: the side with the lower ground and trees under it, and 15 m over the tallest of those (never under 30 m). Worked out each flight.</summary>
        /// <summary>The runway end whose pattern is being flown now (the autopilot's circuit or landing), if any.</summary>
        internal static bool PatternInUse(out Runway.Approach a)
        {
            a = circApp;
            return Active && (mode == Mode.Circuit || mode == Mode.Landing) && circApp.Length > 0f;
        }

        internal static float StripLevel(World world, float x, float z) { return LevelAt(world, x, z); }

        /// <summary>The side, height over the strip and strip level of the circuit this autopilot would fly here.</summary>
        internal static void TrainingCircuit(World world, Runway.Approach a, out int side, out float height, out float ground)
        {
            PlanCircuit(world, a, out side, out height);
            ground = LevelAt(world, a.TX, a.TZ);
        }

        private static void PlanCircuit(World world, Runway.Approach a, out int side, out float height)
        {
            var ground = LevelAt(world, a.TX, a.TZ);
            var bestTop = float.MaxValue;
            side = 1;
            foreach (var sd in new[] { 1, -1 })
            {
                var f = CircuitMath.FrameFor(a.SX, a.SZ, a.SHeading, a.Length, a.FromStart, sd, a.Displace);
                var top = ScanCircuit(world, CircuitMath.Landing(f, CircuitMath.MinHeight));
                if (top < bestTop)
                {
                    bestTop = top;
                    side = sd;
                }
            }

            height = CircuitMath.Height(bestTop - ground, a.Length);
        }

        /// <summary>Starts flying the circuit round a strip: joining the downwind leg to land (or, from a go-around, climbing ahead first from <paramref name="along"/> metres down the run, <paramref name="alt"/> up).</summary>
        private static void EnterCircuit(World world, Vector3 pos, Runway.Approach a, bool goAround, float along, float alt)
        {
            int side;
            float height;
            PlanCircuit(world, a, out side, out height);
            var f = CircuitMath.FrameFor(a.SX, a.SZ, a.SHeading, a.Length, a.FromStart, side, a.Displace);
            var landing = CircuitMath.Landing(f, height);
            if (goAround && float.IsNaN(along))
            {
                // from where it is (a climb-out of the runway in use): how far down the run and how high
                along = (pos.x - f.OX) * f.DX + (pos.z - f.OZ) * f.DZ;
                alt = pos.y - LevelAt(world, a.TX, a.TZ);
            }

            List<CircuitMath.Corner> list;
            if (goAround)
            {
                list = CircuitMath.GoAround(f, height, along, alt);
            }
            else
            {
                list = new List<CircuitMath.Corner> { CircuitMath.Join(f, height, pos.x, pos.z) };
                for (var i = 1; i < landing.Count; i++)
                {
                    list.Add(landing[i]);
                }
            }

            circ = list;
            circI = 0;
            circApp = a;
            circGround = LevelAt(world, a.TX, a.TZ);
            onRunway = false;
            mode = Mode.Circuit;
            cruiseTop = -1f;
            boost = 0f;
            Tbm.Log.Out($"Gyro circuit: {(goAround ? "go-around" : "joining")} the strip at {a.SX:0} {a.SZ:0} from its {(a.FromStart ? "start" : "far")} end, {(side > 0 ? "right" : "left")}-hand, {height:0} m above it, {list.Count} corners");
        }

        /// <summary>Flies the circuit's legs: heading at a point ahead on the current leg (so the line is held, not cut), the height along the leg, the next corner when this one is reached; at the final fix it hands over to the landing.</summary>
        private static void FollowCircuit(Vector3 pos, EntityPlayerLocal player)
        {
            if (circ == null || circI >= circ.Count)
            {
                mode = Mode.Search;
                searchUntil = Time.time + 90f;
                nextPlan = 0f;
                return;
            }

            var c = circ[circI];
            var dx = c.X - pos.x;
            var dz = c.Z - pos.z;
            var dist = Mathf.Sqrt(dx * dx + dz * dz);
            var passed = false;
            if (circI > 0)
            {
                var r = circ[circI - 1].Heading * Mathf.Deg2Rad;
                passed = dx * Mathf.Sin(r) + dz * Mathf.Cos(r) < 0f && dist < 60f;
            }

            // a turn is started early: the arc of the heading command (radius speed / rate) begins this far before the corner, so the new leg is joined, not overshot
            var capture = 25f;
            if (circI > 0 && circI + 1 < circ.Count)
            {
                var pp = circ[circI - 1];
                var nn = circ[circI + 1];
                var turn = Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(c.X - pp.X, c.Z - pp.Z) * Mathf.Rad2Deg, Mathf.Atan2(nn.X - c.X, nn.Z - c.Z) * Mathf.Rad2Deg));
                var radius = Mathf.Max(lastSpeed, 8f) / (CircuitTurnRate * Mathf.Deg2Rad);
                capture = Mathf.Clamp(radius * Mathf.Tan(Mathf.Min(turn, 150f) * 0.5f * Mathf.Deg2Rad) + 5f, 25f, 55f);
                if (c.Leg == CircuitMath.Leg.Final)
                {
                    // the turn onto final is flown by the landing at its own, slower rate (20 degrees a second, a radius of 26 m at 9 m/s, not 17), and the nose lags the heading command by about 0.8 s (the turn is now one arc to the runway heading, see finalTurn):
                    // started 25 m out it overshot the centre line by 10 m (the 07:37 log, strip cross -19 at the hand-over, +10 at the far side)
                    var finalRadius = Mathf.Max(lastSpeed, 8f) / (FinalTurnRate * Mathf.Deg2Rad);
                    capture = Mathf.Clamp(finalRadius * Mathf.Tan(Mathf.Min(turn, 150f) * 0.5f * Mathf.Deg2Rad) + Mathf.Max(lastSpeed, 8f) * 0.8f, 25f, 65f);
                }
            }

            if (dist < capture || passed)
            {
                if (circI >= circ.Count - 2 && circ[circI].Leg == CircuitMath.Leg.Final)
                {
                    StartFinal(pos);
                    return;
                }

                circI++;
                if (circI >= circ.Count)
                {
                    StartFinal(pos);
                    return;
                }

                c = circ[circI];
                dx = c.X - pos.x;
                dz = c.Z - pos.z;
                dist = Mathf.Sqrt(dx * dx + dz * dz);
            }

            if (circI == 0)
            {
                heading = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
                circY = circGround + c.Alt;
                circGrad = 0f;
                return;
            }

            var p = circ[circI - 1];
            float lx = c.X - p.X, lz = c.Z - p.Z;
            var len = Mathf.Max(Mathf.Sqrt(lx * lx + lz * lz), 1f);
            float ux = lx / len, uz = lz / len;
            var t = Mathf.Clamp((pos.x - p.X) * ux + (pos.z - p.Z) * uz, 0f, len);
            var cross = (pos.x - p.X) * uz - (pos.z - p.Z) * ux;
            var lead = Mathf.Clamp(Mathf.Abs(cross) * 1.5f, 40f, 100f);
            var along = Mathf.Min(t + lead, len);
            var ax = p.X + ux * along;
            var az = p.Z + uz * along;
            heading = Mathf.Atan2(ax - pos.x, az - pos.z) * Mathf.Rad2Deg;
            circY = circGround + p.Alt + (c.Alt - p.Alt) * (t / len);
            circGrad = (c.Alt - p.Alt) / len;
        }

        /// <summary>Where it is against the strip it is flying the circuit or the final of (metres along the landing direction from the touch point, and across: negative is left), for the log: the 11:12 flight's lateral error could not be reconstructed from the yaw and speed (the track is not the nose).</summary>
        private static string StripNote(Vector3 pos)
        {
            if (!(mode == Mode.Circuit || ((mode == Mode.Landing || mode == Mode.Rollout) && onRunway)) || circApp.Length <= 0f)
            {
                return "";
            }

            var r = circApp.Heading * Mathf.Deg2Rad;
            float hx = Mathf.Sin(r), hz = Mathf.Cos(r);
            float rx = pos.x - circApp.TX, rz = pos.z - circApp.TZ;
            return $"strip {rx * hx + rz * hz:0}/{rx * hz - rz * hx:0} ";
        }

        /// <summary>At the final fix: lined up on the centre line, the landing takes over (the same landing a straight-in approach flies).</summary>
        private static void StartFinal(Vector3 pos)
        {
            var a = circApp;
            landX = a.TX;
            landZ = a.TZ;
            landGround = circGround;
            runH = a.Heading;
            runRoll = a.Roll;
            onRunway = true;
            runDist = (a.TX - pos.x) * Mathf.Sin(a.Heading * Mathf.Deg2Rad) + (a.TZ - pos.z) * Mathf.Cos(a.Heading * Mathf.Deg2Rad);
            mode = Mode.Landing;
            finalTurn = true;
            Tbm.Log.Out($"Gyro circuit: on final, {runDist:0} m out, {pos.y - circGround:0.0} m up");
        }

        /// <summary>Too high, or something ahead, on a landing on a strip: go round the circuit (true). After three go-arounds on the same strip it is given up (false: the caller searches elsewhere).</summary>
        private static bool GoAroundStrip(World world, Vector3 pos, float height)
        {
            if (!onRunway)
            {
                return false;
            }

            goArounds++;
            if (goArounds > 3)
            {
                goArounds = 0;
                badX = landX;
                badZ = landZ;
                badUntil = Time.time + 120f;
                return false;
            }

            EnterCircuit(world, pos, circApp, true, CircuitMath.TouchMargin + circApp.Displace - runDist, height);
            return true;
        }

        /// <summary>Takes off from a strip it stands on and is lined up with: the run's heading is held until circuit height, then it turns to wherever it is going.</summary>
        private static void SetDeparture(World world, EntityVehicle gyro)
        {
            departY = 0f;
            patternApp = default(Runway.Approach);
            var yaw = gyro.transform.eulerAngles.y;
            foreach (var a in Runway.Approaches(gyro.position.x, gyro.position.z, 60f))
            {
                if (Mathf.Abs(Mathf.DeltaAngle(a.Heading, yaw)) > 25f)
                {
                    continue;
                }

                int side;
                float height;
                PlanCircuit(world, a, out side, out height);
                departY = LevelAt(world, a.TX, a.TZ) + Mathf.Min(height, agl * 0.9f); // the cruise does not climb above its own height, so the hold ends there at the latest
                departHeading = a.Heading;
                patternApp = a;
                Tbm.Log.Out($"Gyro departure: climbing straight out on {CircuitMath.Norm(a.Heading):0} to {height:0} m above the strip before turning");
                return;
            }
        }

        /// <summary>Looks for a strip ahead, a little to each side of the heading too. True when one is found (landX, landZ, landGround and heading are set); else says what stopped it.</summary>
        private static bool Plan(World world, Vector3 pos, float degrees, out string why)
        {
            var counts = new int[Why.Length];
            reached = 0f;
            onRunway = false;
            Runway.Approach ra;
            bool aligned, high;
            if (RunwayChoice(world, pos, out ra, out aligned, out high) && aligned && !high)
            {
                landX = ra.TX;
                landZ = ra.TZ;
                landGround = LevelAt(world, landX, landZ);
                runH = ra.Heading;
                runRoll = ra.Roll;
                runDist = ((ra.TX - pos.x) * Mathf.Sin(ra.Heading * Mathf.Deg2Rad) + (ra.TZ - pos.z) * Mathf.Cos(ra.Heading * Mathf.Deg2Rad)); // set now: the landing branch of this same tick runs before the line-up block refreshes it, and a stale 0 made every acceptance look 'too high with no strip left'
                circApp = ra;
                circGround = landGround;
                onRunway = true;
                heading = Mathf.Atan2(ra.TX - pos.x, ra.TZ - pos.z) * Mathf.Rad2Deg;
                why = null;
                return true;
            }

            if (Time.time < searchUntil - 25f && Runway.Approaches(pos.x, pos.z, 700f).Count > 0)
            {
                why = "coming round to a runway";
                planNote = "a runway is in reach: lining up on it first";
                return false; // a runway in reach is the place to land: any other strip is only taken in the last 25 seconds of the search
            }

            fineBudget = 8; // fine looks at strips that passed the coarse samples, at most this many a plan: in a forest most of them fail it
            foreach (var off in new[] { 0f, 8f, -8f, 16f, -16f, 24f, -24f, 34f, -34f, 45f, -45f })
            {
                var a = Ahead(degrees + off);
                for (var d = GyroMath.MinApproach; d <= GyroMath.MaxSearch; d += 10f)
                {
                    if (!Loaded(world, pos.x + a.x * d, pos.z + a.y * d))
                    {
                        break; // the loaded ground ends here
                    }

                    reached = Mathf.Max(reached, d);
                    var r = StripReason(world, pos, a, d, false);
                    if (r < 0 && Time.time < badUntil && Mathf.Pow(pos.x + a.x * d - badX, 2f) + Mathf.Pow(pos.z + a.y * d - badZ, 2f) < 60f * 60f)
                    {
                        r = 1; // the rays found something there that the heights did not show
                    }

                    if (r < 0)
                    {
                        landX = pos.x + a.x * d;
                        landZ = pos.z + a.y * d;
                        landGround = LevelAt(world, landX, landZ);
                        heading = degrees + off;
                        why = null;
                        return true;
                    }

                    counts[r]++;
                }
            }

            var best = 0;
            for (var i = 1; i < counts.Length; i++)
            {
                best = counts[i] > counts[best] ? i : best;
            }

            why = counts[best] > 0 ? Why[best] : "no loaded ground ahead";
            planNote = $"loaded to {reached:0} m; unloaded {counts[0]}, standing {counts[1]}, water {counts[2]}, slope {counts[3]}, approach {counts[4]}, high {counts[5]}";
            return false;
        }

        /// <summary>Penalty of landing at a spot (a disc of 5 m): bigger is worse. Out of the loaded ground counts as bad.</summary>
        private static float SitePenalty(World world, float x, float z, float distance)
        {
            int unloaded = 0, water = 0, obstacles = 0;
            float lo = float.MaxValue, hi = float.MinValue;
            for (var i = -1; i <= 7; i++)
            {
                var px = i < 0 ? x : x + Mathf.Cos(i * 0.7854f) * 5f;
                var pz = i < 0 ? z : z + Mathf.Sin(i * 0.7854f) * 5f;
                float terrain, top;
                if (!Column(world, px, pz, out terrain, out top))
                {
                    unloaded++;
                    continue;
                }

                obstacles += top - terrain > 1.6f ? 1 : 0;
                water += Wet(world, px, pz, top) ? 1 : 0;
                lo = Mathf.Min(lo, terrain);
                hi = Mathf.Max(hi, terrain);
            }

            return GyroMath.SitePenalty(unloaded, water, obstacles, hi >= lo ? hi - lo : 0f, distance);
        }

        /// <summary>Engine out: choose the least damaging place the glide can reach (any direction, a turn costs a little), keeping the one it has unless another is clearly better.</summary>
        private static void PickSite(World world, Vector3 pos, float height, float yaw)
        {
            var range = Mathf.Min(GyroMath.EngineOutRange(height, glideRatio), 400f);
            var bestPen = float.MaxValue;
            float bx = pos.x, bz = pos.z;
            for (var deg = 0; deg < 360; deg += 30)
            {
                var a = Ahead(deg);
                var turn = Mathf.Abs(Mathf.DeltaAngle(yaw, deg)) * 0.12f;
                for (var d = Mathf.Max(30f, height); d <= Mathf.Max(range, 30f); d += 25f) // nearer than the height is overflown: a straight dive does not come down that steeply
                {
                    var x = pos.x + a.x * d;
                    var z = pos.z + a.y * d;
                    var pen = SitePenalty(world, x, z, d) + turn;
                    for (var s = 25f; s < d && pen < bestPen; s += 25f)
                    {
                        var top = ClearTop(world, pos.x + a.x * s, pos.z + a.y * s);
                        if (top + 2f > pos.y - s / glideRatio)
                        {
                            pen += 25f; // it would not clear what is on the way
                        }
                    }

                    if (pen < bestPen)
                    {
                        bestPen = pen;
                        bx = x;
                        bz = z;
                    }
                }
            }

            if (!hasSite || bestPen < siteScore - 4f)
            {
                landX = bx;
                landZ = bz;
                siteScore = bestPen;
                hasSite = true;
            }
            else
            {
                siteScore = SitePenalty(world, landX, landZ, Mathf.Sqrt((landX - pos.x) * (landX - pos.x) + (landZ - pos.z) * (landZ - pos.z)));
            }
        }

        private static void EnterEmergency(EntityPlayerLocal player, string why)
        {
            mode = Mode.Emergency;
            hasSite = false;
            nextPlan = 0f;
            Tbm.Log.Out("Gyro emergency: " + why);
            GameManager.ShowTooltip(player, why + ": gliding to the best place to land. Backspace or P takes the controls.");
        }

        public static string Command(List<string> p)
        {
            var verb = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (verb == "off")
            {
                Stop("switched off");
                return "Autopilot off.";
            }

            if (verb == "rings")
            {
                if (p.Count > 2 && (p[2] == "on" || p[2] == "off"))
                {
                    PatternRings.Enabled = p[2] == "on";
                }

                return "Pattern rings are " + (PatternRings.Enabled ? "on: they show round a runway when you drive a gyrocopter near it" : "off") + ". Usage: tbm gyro rings on|off.";
            }

            var player = GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
            var gyro = player != null ? player.AttachedToEntity as EntityVGyroCopter : null;
            if (gyro == null || gyro.AttachedMainEntity != player)
            {
                return "Sit in the driver's seat of a gyrocopter first (the rotors only run with a driver), get airborne, then tbm gyro auto.";
            }

            if (!Fitted(gyro))
            {
                return "This gyrocopter has no autopilot fitted: craft a Gyrocopter Autopilot and install it in a mod slot.";
            }

            if (verb == "takeoff" || verb == "auto" || verb == "to")
            {
                var gate = FlightRules.Gate(GameManager.Instance.World);
                if (gate != null)
                {
                    return gate + ". (tbm flight rules off turns this rule off.)";
                }
            }

            if (verb == "takeoff")
            {
                if (Tier(gyro) < TierLanding)
                {
                    return "Taking off by itself needs an autopilot of tier " + TierLanding + " (this one is tier " + Tier(gyro) + ").";
                }

                if (!OnGround(gyro))
                {
                    return "Already in the air: tbm gyro auto.";
                }

                var flatYaw = gyro.transform.eulerAngles.y;
                var blocked = CheckRunway(GameManager.Instance.World, gyro, flatYaw);
                if (blocked != null)
                {
                    return blocked;
                }

                if (p.Count > 2 && Num(p[2], out var m))
                {
                    agl = Mathf.Clamp(m, 8f, 200f);
                }

                hasPoint = false;
                heading = flatYaw;
                Begin(gyro);
                takeoffSprint = true;
                lapFuelStart = gyro.vehicle.GetFuelPercent();
                SetDeparture(GameManager.Instance.World, gyro);
                return "Taking off: " + agl + " m above the ground, heading " + heading.ToString("0") + " deg. Backspace or P ends it.";
            }

            if (verb == "land")
            {
                if (Tier(gyro) < TierLanding)
                {
                    return "Landing by itself needs an autopilot of tier " + TierLanding + " (this one is tier " + Tier(gyro) + ").";
                }

                if (OnGround(gyro))
                {
                    return "Already on the ground.";
                }

                var world = GameManager.Instance.World;
                var degrees = Active && vehicleId == gyro.entityId ? heading : gyro.transform.eulerAngles.y;
                hasPoint = false;
                string why;
                searchUntil = Time.time + 90f;
                var ok = Plan(world, gyro.position, degrees, out why);
                Begin(gyro);
                if (ok)
                {
                    mode = Mode.Landing;
                    var dist = Mathf.Sqrt((landX - gyro.position.x) * (landX - gyro.position.x) + (landZ - gyro.position.z) * (landZ - gyro.position.z));
                    return "Landing on a strip " + dist.ToString("0") + " m ahead. Press the land key again to fly on, Backspace or P to take the controls.";
                }

                heading = degrees;
                mode = Mode.Search;
                searchUntil = Time.time + 90f;
                nextPlan = Time.time + 0.5f;
                return "No strip to land on yet (" + why + "). Letting down to " + GyroMath.SearchHeight.ToString("0") + " m and looking as it goes; the land key again flies on.";
            }

            if (verb == "pattern")
            {
                if (Tier(gyro) < TierLanding)
                {
                    return "Flying the pattern needs an autopilot of tier " + TierLanding + " (this one is tier " + Tier(gyro) + ").";
                }

                float lapsIn;
                var laps = p.Count > 2 && Num(p[2], out lapsIn) ? Mathf.Clamp(Mathf.RoundToInt(lapsIn), 1, 20) : 1;
                var pw = GameManager.Instance.World;
                if (OnGround(gyro))
                {
                    var said = Command(new List<string> { "gyro", "takeoff" });
                    if (!said.StartsWith("Taking off"))
                    {
                        return said;
                    }

                    patternLaps = laps;
                    patternJoin = true;
                    return "Pattern: " + laps + " landing" + (laps > 1 ? "s" : "") + ", " + said;
                }

                Runway.Approach pra;
                bool paligned, phigh;
                if (!RunwayChoice(pw, gyro.position, out pra, out paligned, out phigh))
                {
                    return "No runway within reach to fly the pattern of.";
                }

                if (!Active)
                {
                    hasPoint = false;
                    Begin(gyro);
                }

                hasPoint = false;
                led = false;
                heading = gyro.transform.eulerAngles.y;
                goArounds = 0;
                patternLaps = laps;
                patternJoin = false;
                EnterCircuit(pw, gyro.position, pra, false, 0f, 0f);
                Tbm.Log.Out($"Gyro pattern: {laps} landing(s), joining the circuit");
                return "Pattern: joining the circuit, " + laps + " landing" + (laps > 1 ? "s" : "") + ". Backspace or P takes the controls.";
            }

            if (verb == "glidetest")
            {
                float gp, gf = 40f;
                if (p.Count < 3 || !Num(p[2], out gp))
                {
                    return "tbm gyro glidetest <nose angle in degrees, -15 to 12> [floor height in metres, default 40]: cuts the power, holds the nose at that angle and logs speed and sink down to the floor height, then the power comes back. Start it from a level flight at least floor + 30 m up (the trees are taller than 15 m, so the default floor is 40).";
                }

                if (p.Count > 3 && Num(p[3], out var fl))
                {
                    gf = Mathf.Clamp(fl, 8f, 80f);
                }

                gp = Mathf.Clamp(gp, -15f, 12f);
                if (OnGround(gyro))
                {
                    return "Get airborne first.";
                }

                var here0 = LevelAt(GameManager.Instance.World, gyro.position.x, gyro.position.z);
                if (gyro.position.y - here0 < gf + 30f)
                {
                    return "Too low: start the glide test at least " + (gf + 30f).ToString("0") + " m above the ground (it is " + (gyro.position.y - here0).ToString("0") + " m).";
                }

                if (!Active)
                {
                    hasPoint = false;
                    Begin(gyro);
                }

                heading = gyro.transform.eulerAngles.y;
                led = false;
                hasPoint = false;
                gtPitch = gp;
                gtFloor = gf;
                gtStart = Time.time;
                gtNextLog = 0f;
                gtStats.Reset();
                mode = Mode.GlideTest;
                Tbm.Log.Out($"Gyro glide test: begins at {gyro.position.y - here0:0} m up, nose {gp:0.0} degrees, power off, floor {gf:0} m");
                return "Glide test: power off, nose " + gp.ToString("0.#") + " degrees, back on at " + gf.ToString("0") + " m. Backspace takes the controls.";
            }

            if (verb == "finaltune")
            {
                if (p.Count > 2 && (p[2] == "on" || p[2] == "off"))
                {
                    pfOn = p[2] == "on";
                }
                else if (p.Count > 2)
                {
                    float nose, flare;
                    if (!Num(p[2], out nose) || p.Count < 4 || !Num(p[3], out flare))
                    {
                        return "tbm gyro finaltune [on|off | <glide nose, degrees, default -2> <flare nose, degrees, default 0> [flare height m, default 2.5] [cut distance from the mark m, -1 = over the threshold]]";
                    }

                    pfNose = Mathf.Clamp(nose, -12f, 4f);
                    pfFlare = Mathf.Clamp(flare, -5f, 12f);
                    if (p.Count > 4 && Num(p[4], out var fh))
                    {
                        pfFlareH = Mathf.Clamp(fh, 1f, 6f);
                    }

                    if (p.Count > 5 && Num(p[5], out var cd))
                    {
                        pfCutDist = cd < 0f ? -1f : Mathf.Clamp(cd, 5f, 120f);
                    }
                }

                return "Power-off final " + (pfOn ? "on" : "off") + ": glide nose " + pfNose.ToString("0.#") + ", flare nose " + pfFlare.ToString("0.#") + " below " + pfFlareH.ToString("0.#") + " m, power cut " + (pfCutDist < 0f ? "over the threshold" : pfCutDist.ToString("0") + " m from the mark") + ". It applies to the runway landings of the circuit.";
            }

            if (verb == "geometry")
            {
                return GearGeometry(gyro);
            }

            if (verb == "engineout")
            {
                if (Tier(gyro) < TierLanding)
                {
                    return "The engine-out glide needs an autopilot of tier " + TierLanding + " (this one is tier " + Tier(gyro) + ").";
                }

                if (OnGround(gyro))
                {
                    return "Already on the ground.";
                }

                if (!Active)
                {
                    hasPoint = false;
                    heading = gyro.transform.eulerAngles.y;
                    Begin(gyro);
                }

                EnterEmergency(GameManager.Instance.World.GetPrimaryPlayer() as EntityPlayerLocal, "Engine out (test: no thrust, the fuel is not touched)");
                simulated = true;
                return "Simulating an engine failure.";
            }

            if (verb == "auto")
            {
                if (p.Count > 2 && Num(p[2], out var m))
                {
                    agl = Mathf.Clamp(m, 8f, 200f);
                }

                hasPoint = false;
                heading = gyro.transform.eulerAngles.y;
            }
            else if (verb == "to" && Tier(gyro) < TierPoint)
            {
                return "Flying to a point needs an autopilot of tier " + TierPoint + " (this one is tier " + Tier(gyro) + ").";
            }
            else if (verb == "to" && p.Count > 3 && Num(p[2], out pointX) && Num(p[3], out pointZ))
            {
                if (p.Count > 4 && Num(p[4], out var m))
                {
                    agl = Mathf.Clamp(m, 8f, 200f);
                }

                hasPoint = true;
            }
            else
            {
                return "Usage: tbm gyro auto [metres above ground] (holds your heading), tbm gyro to X Z [metres] (flies at the point), tbm gyro takeoff [metres], tbm gyro land, tbm gyro engineout (test), tbm gyro off.";
            }

            Begin(gyro);
            return "Autopilot on: " + (hasPoint ? "to " + pointX + " " + pointZ : "heading " + heading.ToString("0") + " deg") + ", " + agl + " m above the ground. Backspace or tbm gyro off ends it.";
        }

        private static void Begin(EntityVehicle gyro)
        {
            vehicleId = gyro.entityId;
            mode = Mode.Cruise;
            holdHome = false;
            pathUntil = 0f;
            trim = 0f;
            cruiseTop = -1f;
            smoothTop = -1f;
            boost = 0f;
            nextSample = 0f;
            stillFor = 0f;
            wasAirborne = false;
            downFor = 0f;
            departY = 0f;
            goArounds = 0;
            lowFuelSaid = false;
            rulesSaid = false;
            nextRules = 0f;
            hasSite = false;
            simulated = false;
        }

        /// <summary>Logs every collider and wheel of the gyrocopter in its own frame (x right, y up, z forward, metres) and works out the nose-up angle at which the tail would strike with the aircraft pivoting about the rearmost wheels' ground contact. Run it parked on level ground (the wheels at rest height). Solid parts are measured by their corners (a box exactly, any other shape by its bounding box, which is a little generous), so read the per-part lines too.</summary>
        private static string GearGeometry(EntityVGyroCopter gyro)
        {
            var t = gyro.PhysicsTransform != null ? gyro.PhysicsTransform : gyro.transform; // the model and its colliders are under the physics transform, not the entity's own
            var wheelList = new List<WheelCollider>();
            if (gyro.wheels != null)
            {
                foreach (var wh in gyro.wheels)
                {
                    if (wh != null && wh.wheelC != null)
                    {
                        wheelList.Add(wh.wheelC);
                    }
                }
            }

            var wheels = wheelList.ToArray();
            Tbm.Log.Out($"Gyro geometry: {wheels.Length} wheel(s) from the vehicle's wheel list, {t.GetComponentsInChildren<WheelCollider>().Length} wheel collider(s) under {t.name}");
            if (wheels.Length == 0)
            {
                return "No wheel colliders found on this gyrocopter (see the log).";
            }

            float pivotY = 0f, pivotZ = float.MaxValue;
            foreach (var w in wheels)
            {
                Vector3 wp;
                Quaternion wq;
                w.GetWorldPose(out wp, out wq);
                var c = t.InverseTransformPoint(wp);
                var bottom = c.y - w.radius * t.lossyScale.y;
                Tbm.Log.Out($"Gyro geometry: wheel {w.name} centre x {c.x:0.00} y {c.y:0.00} z {c.z:0.00} radius {w.radius * t.lossyScale.y:0.00} bottom y {bottom:0.00} grounded {w.isGrounded}");
                if (c.z < pivotZ)
                {
                    pivotZ = c.z;
                    pivotY = bottom;
                }
            }

            var best = 90f;
            var bestName = "(none)";
            foreach (var col in t.GetComponentsInChildren<Collider>())
            {
                if (col is WheelCollider)
                {
                    continue;
                }

                var pts = new List<Vector3>();
                var box = col as BoxCollider;
                if (box != null)
                {
                    for (var i = 0; i < 8; i++)
                    {
                        var corner = box.center + Vector3.Scale(box.size * 0.5f, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                        pts.Add(t.InverseTransformPoint(col.transform.TransformPoint(corner)));
                    }
                }
                else
                {
                    var b = col.bounds;
                    for (var i = 0; i < 8; i++)
                    {
                        pts.Add(t.InverseTransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f))));
                    }
                }

                float lo = float.MaxValue, hi = float.MinValue, back = float.MaxValue, front = float.MinValue, partBest = 90f;
                foreach (var q in pts)
                {
                    lo = Mathf.Min(lo, q.y);
                    hi = Mathf.Max(hi, q.y);
                    back = Mathf.Min(back, q.z);
                    front = Mathf.Max(front, q.z);
                    if (!col.isTrigger && q.z < pivotZ - 0.05f && q.y - pivotY > 0.1f)
                    {
                        partBest = Mathf.Min(partBest, GyroMath.StrikeAngle(q.y - pivotY, pivotZ - q.z));
                    }
                }

                Tbm.Log.Out($"Gyro geometry: collider {col.name} ({col.GetType().Name}{(col.isTrigger ? ", trigger" : "")}) y {lo:0.00} to {hi:0.00}, z {back:0.00} to {front:0.00}, tail strike at {(partBest < 90f ? partBest.ToString("0.0") + " deg" : "-")}");
                if (partBest < best)
                {
                    best = partBest;
                    bestName = col.name;
                }
            }

            Tbm.Log.Out($"Gyro geometry: pivot (rearmost wheel contact) y {pivotY:0.00} z {pivotZ:0.00}; tail strike at {best:0.0} degrees nose up, first part {bestName}");
            return "Tail strike at about " + best.ToString("0.0") + " degrees nose up (part: " + bestName + "). Every collider and wheel is in the log, lines 'Gyro geometry'.";
        }

        private static bool Num(string s, out float v)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        public static void Stop(string why)
        {
            if (vehicleId >= 0)
            {
                Tbm.Log.Out("Gyro autopilot off: " + why);
            }

            vehicleId = -1;
            led = false;
            returnLand = false;
            patternLaps = 0;
            patternJoin = false;
            takeoffSprint = false;
            StopReason = why;
            if (turnLookSaved)
            {
                EntityVehicle.isTurnTowardsLook = savedTurnLook;
                turnLookSaved = false;
            }
        }

        /// <summary>Called right after the game has copied the player's controls into the vehicle: replace them with ours.</summary>
        public static void Tick(EntityVehicle v, EntityPlayerLocal player)
        {
            var input = v.movementInput;
            if (vehicleId < 0 || v.entityId != vehicleId || input == null)
            {
                return;
            }

            if (v.AttachedMainEntity != player)
            {
                Stop("player left the driver's seat");
                return;
            }

            if (!Fitted(v))
            {
                Stop("autopilot removed");
                return;
            }

            if (TbmKey.BackspacePressed())
            {
                Stop("Backspace");
                return;
            }

            // the player's controls are ignored while the autopilot flies: whatever the game copied from the keyboard, mouse or controller is cleared (only ours is set below), and the
            // vehicle's "turn towards look" steering (on by default: the wheel angle, and with it the 8 degree lean, follows where the camera looks, which is what the controller's stick
            // was doing to the lean and turn) is off, with the player's setting put back when the autopilot stops. The analog steering path is used, so the lean follows our rudder size
            input.Clear();
            input.running = false;
            input.downToggle = false;
            input.lastInputController = true;
            if (!turnLookSaved)
            {
                savedTurnLook = EntityVehicle.isTurnTowardsLook;
                turnLookSaved = true;
            }

            EntityVehicle.isTurnTowardsLook = false;

            var world = GameManager.Instance.World;
            var tier = Tier(v);
            var pos = v.position;
            var fwd = v.transform.forward;
            var rb = v.vehicleRB;
            var vel = rb.velocity;
            var yaw = v.transform.eulerAngles.y;
            if (led && mode != Mode.Cruise)
            {
                led = false; // low fuel or an engine out took over: the survey flight sees that and ends
                returnLand = false;
                hasPoint = false;
                StopReason = "the autopilot went to " + mode + (mode == Mode.Emergency ? " (engine out)" : " (low fuel)");
            }

            if (hasPoint)
            {
                var dx = pointX - pos.x;
                var dz = pointZ - pos.z;
                if (!led && dx * dx + dz * dz < 30f * 30f)
                {
                    Stop("arrived");
                    return;
                }

                if (led && returnLand && dx * dx + dz * dz < 120f * 120f)
                {
                    // back at the base: land on a clear strip ahead (the heading is the way in)
                    heading = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
                    led = false;
                    returnLand = false;
                    hasPoint = false;
                    Runway.Approach ha;
                    bool haligned, hhigh;
                    if (landOnStrip && Tier(v) >= TierLanding && RunwayChoice(world, pos, out ha, out haligned, out hhigh, true))
                    {
                        goArounds = 0;
                        patternLaps = 0;
                        patternJoin = false;
                        EnterCircuit(world, pos, ha, false, 0f, 0f);
                        GameManager.ShowTooltip(player, "Back at the airport: joining its circuit to land.");
                        return;
                    }

                    GameManager.ShowTooltip(player, Command(new List<string> { "gyro", "land" }));
                    return;
                }

                // on the take-off run it keeps its heading: the first metres are not the time to turn toward the first lane
                if (!led || pos.y - LevelAt(world, pos.x, pos.z) > 6f)
                {
                    heading = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
                }
            }

            var dtime = Time.deltaTime;
            if (mode == Mode.Cruise && !rulesSaid && Time.time >= nextRules)
            {
                nextRules = Time.time + 2f;
                var gate = FlightRules.Gate(world);
                if (gate != null)
                {
                    rulesSaid = true;
                    Tbm.Log.Out("Gyro autopilot: " + gate);
                    if (tier >= TierLanding)
                    {
                        mode = Mode.Search; // look for a place to land, as with low fuel (a survey in progress ends: it is only led in Cruise)
                        searchUntil = Time.time + 90f;
                        nextPlan = 0f;
                        GameManager.ShowTooltip(player, gate + ": looking for a place to land.");
                    }
                    else
                    {
                        Stop("horde night");
                        GameManager.ShowTooltip(player, gate + ": the autopilot is off. Land it.");
                        return;
                    }
                }
            }

            if (tier >= TierLanding && mode != Mode.Emergency && mode != Mode.Rollout && EntityVehicle.VehicleFuelUsageModifier > 0f)
            {
                if (v.vehicle.GetFuelLevel() <= 0.01f)
                {
                    EnterEmergency(player, "Out of fuel");
                }
                else if (mode == Mode.Cruise && !lowFuelSaid && patternLaps == 0 && !patternJoin && !takeoffSprint && v.vehicle.GetFuelPercent() < GyroMath.LowFuel)
                {
                    lowFuelSaid = true;
                    mode = Mode.Search;
                    searchUntil = Time.time + 90f;
                    nextPlan = 0f;
                    GameManager.ShowTooltip(player, "Low fuel: looking for a place to land.");
                }
            }

            if (mode == Mode.Emergency && Time.time >= nextPlan)
            {
                nextPlan = Time.time + 1f;
                PickSite(world, pos, pos.y - LevelAt(world, pos.x, pos.z), yaw);
            }

            if (mode == Mode.Emergency && hasSite)
            {
                heading = Mathf.Atan2(landX - pos.x, landZ - pos.z) * Mathf.Rad2Deg;
            }

            if (departY > 0f)
            {
                if (pos.y < departY)
                {
                    heading = departHeading; // climbing out straight: the turn toward the target waits for circuit height
                }
                else
                {
                    departY = 0f;
                }
            }

            if (mode == Mode.Circuit)
            {
                FollowCircuit(pos, player);
            }

            if (mode == Mode.Landing && onRunway)
            {
                // line up on the centre line: aim at a point on it a little ahead (further ahead the further off it is), so the path comes in along the strip
                var h = Ahead(runH);
                float rx = pos.x - landX, rz = pos.z - landZ;
                var along = rx * h.x + rz * h.y;
                var cross = rx * h.y - rz * h.x;
                runDist = -along;
                if (finalTurn && Mathf.Abs(Mathf.DeltaAngle(yaw, runH)) < 10f)
                {
                    finalTurn = false;
                }

                var aim = along + Mathf.Clamp(Mathf.Abs(cross) * 1.5f, 15f, 120f); // not capped at the mark: past it (floated long after a strike) the aim must stay ahead, or the heading flips back toward the mark (14:53 log, 40 degrees of swing in the flare)
                heading = finalTurn ? runH : Mathf.Atan2(landX + h.x * aim - pos.x, landZ + h.y * aim - pos.z) * Mathf.Rad2Deg;
            }
            else if (mode == Mode.Rollout && onRunway)
            {
                // roll out along the centre line: aim at a point on it ahead (further the further off it is), so a touchdown with the nose off by 15 degrees is walked back to the line, not held at the runway's heading
                // while it drifted 9 m across (the first circuit landing ended off the side)
                var h = Ahead(runH);
                float rx = pos.x - landX, rz = pos.z - landZ;
                var along = rx * h.x + rz * h.y;
                var cross = rx * h.y - rz * h.x;
                var lead = Mathf.Clamp(Mathf.Abs(cross) * 4f, 20f, 60f);
                heading = Mathf.Atan2(landX + h.x * (along + lead) - pos.x, landZ + h.y * (along + lead) - pos.z) * Mathf.Rad2Deg;
            }

            var ahead = Ahead(heading);
            var here = LevelAt(world, pos.x, pos.z);
            var height = pos.y - here;
            var speed = v.vehicle.CurrentForwardVelocity;
            var hspeed = new Vector2(vel.x, vel.z).magnitude;
            lastSpeed = hspeed;
            leadSpeed = hspeed;
            leadHeight = height;
            var grounded = height < 2.5f && speed < 0.5f * v.vehicle.VelocityMaxForward;
            if (takeoffSprint && (mode != Mode.Cruise || (wasAirborne && departY <= 0f && height > 25f)))
            {
                takeoffSprint = false; // pattern height reached (or something else took over)
            }

            // low fuel on a take-off or in the pattern: on the take-off roll with runway to stop on, abort and stop; otherwise fly the pattern and make it the last landing (not a touch and go, and not
            // off the runway to look for another place). Cruise alone used to see the warning, so in the circuit it never fired (the 07:53 flight starved on its fifth lap)
            if (tier >= TierLanding && !lowFuelSaid && (patternLaps > 0 || patternJoin || takeoffSprint) && mode != Mode.Emergency && mode != Mode.Rollout && EntityVehicle.VehicleFuelUsageModifier > 0f && v.vehicle.GetFuelPercent() < GyroMath.LowFuel)
            {
                lowFuelSaid = true;
                patternLaps = Mathf.Min(patternLaps, 1);
                if (patternApp.Length > 0f)
                {
                    var ff = CircuitMath.FrameFor(patternApp.SX, patternApp.SZ, patternApp.SHeading, patternApp.Length, patternApp.FromStart, 1, patternApp.Displace);
                    var left = patternApp.Length - ((pos.x - ff.OX) * ff.DX + (pos.z - ff.OZ) * ff.DZ);
                    if (mode == Mode.Cruise && grounded && !wasAirborne && left >= 80f)
                    {
                        landX = patternApp.TX;
                        landZ = patternApp.TZ;
                        landGround = LevelAt(world, landX, landZ);
                        runH = patternApp.Heading;
                        runRoll = patternApp.Roll;
                        onRunway = true;
                        circApp = patternApp;
                        mode = Mode.Rollout;
                        stillFor = 0f;
                        patternLaps = 0;
                        patternJoin = false;
                        departY = 0f;
                        takeoffSprint = false;
                        GameManager.ShowTooltip(player, "Low fuel on the take-off roll: take-off abandoned, " + left.ToString("0") + " m of runway left.");
                        Tbm.Log.Out($"Gyro low fuel: take-off abandoned on the roll, {left:0} m of runway left, speed {hspeed:0.0}");
                    }
                    else
                    {
                        patternLaps = 1;
                        if (mode == Mode.Cruise)
                        {
                            patternJoin = true; // a plain take-off joins the pattern of its runway for the landing too
                        }

                        GameManager.ShowTooltip(player, "Low fuel: flying the pattern for the last landing" + (left < 80f ? " (" + left.ToString("0") + " m of runway left: too little to stop on)." : "."));
                        Tbm.Log.Out($"Gyro low fuel: flying the pattern for the last landing, {left:0} m of runway left, {height:0.0} m up");
                    }
                }
            }

            // down on the ground after flying, but not landing on purpose (a tree strike, a bounce): the engine off and the brake on, not flying on or turning back for the strip (a log
            // had it driving through the trees at 8 m/s trying to climb out)
            if (height > 8f)
            {
                wasAirborne = true;
            }

            downFor = wasAirborne && height < (mode == Mode.Landing ? 1.2f : 2f) && (mode == Mode.Cruise || mode == Mode.Search || mode == Mode.Landing || mode == Mode.Circuit) ? downFor + dtime : 0f;
            // the landing's own touchdown (1.5 m, and the gyrocopter rests at about 1.0) comes first: the first circuit landing in the 11:12 log floated at 1.5-2 m for a second in the flare, was taken for a strike
            // (the 2 m rule), and its roll-out then held its nose heading with no centre-line steering, 17 m left of the line at touchdown and 39 m at rest
            if (downFor > 1f)
            {
                mode = Mode.Rollout;
                onRunway = false;
                heading = yaw; // brake where it points, not toward the old target
                stillFor = 0f;
                GameManager.ShowTooltip(player, "Down: engine off, braking.");
                Tbm.Log.Out($"Gyro auto: down on the ground at {pos.x:0} {pos.z:0}, {height:0.0} m up, speed {hspeed:0.0}: engine off and braking");
            }

            var pitch = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
            var pitchRate = -v.transform.InverseTransformDirection(rb.angularVelocity).x * Mathf.Rad2Deg; // nose up is positive
            float climbWanted, pitchWanted;
            var blocked = false;

            if (patternJoin && mode == Mode.Cruise && departY <= 0f && height > 25f)
            {
                patternJoin = false;
                if (patternApp.Length > 0f)
                {
                    // the pattern of the runway end just left: straight out to past the far end, crosswind, downwind, base, final; never the nearest end (it alternated ends every lap)
                    goArounds = 0;
                    EnterCircuit(world, pos, patternApp, true, float.NaN, 0f);
                    Tbm.Log.Out($"Gyro pattern: climbed out, flying the pattern of the runway end in use ({patternLaps} landing(s) left)");
                }
                else
                {
                    patternLaps = 0;
                    GameManager.ShowTooltip(player, "Pattern: no runway to join.");
                }
            }

            if (mode == Mode.Cruise || mode == Mode.Search)
            {
                if (mode == Mode.Search && Time.time >= nextPlan)
                {
                    nextPlan = Time.time + 0.5f;
                    string why;
                    if (Plan(world, pos, heading, out why))
                    {
                        mode = Mode.Landing;
                        GameManager.ShowTooltip(player, "Landing on a strip " + Mathf.Sqrt((landX - pos.x) * (landX - pos.x) + (landZ - pos.z) * (landZ - pos.z)).ToString("0") + " m ahead.");
                    }
                    else if (Runway.Approaches(pos.x, pos.z, 700f).Count > 0)
                    {
                        Runway.Approach ra;
                        bool aligned, high;
                        if (RunwayChoice(world, pos, out ra, out aligned, out high))
                        {
                            goArounds = 0;
                            EnterCircuit(world, pos, ra, false, 0f, 0f); // none ahead to land on: join the circuit of a runway in reach
                        }
                    }

                    if (mode == Mode.Search && Time.time > searchUntil)
                    {
                        mode = Mode.Cruise;
                        GameManager.ShowTooltip(player, "No place to land found (" + why + "): flying on.");
                    }
                }
            }

            if (mode == Mode.Cruise || mode == Mode.Search)
            {
                // the highest top (terrain, trees, buildings) in a stretch from a little behind to 140 m ahead (a climb of 4 m/s at 17 m/s needs the room); it is taken up at once and let down slowly,
                // so the gap between two trees does not dip the machine into the next one
                if (Time.time >= nextSample)
                {
                    nextSample = Time.time + 0.25f;
                    var top = 0f;
                    var need = 0f;
                    for (var d = -10; d <= 140; d += 15)
                    {
                        var t = tier >= TierTrees ? DroneAvoid.Top(world, pos.x + ahead.x * d, pos.z + ahead.y * d) : LevelAt(world, pos.x + ahead.x * d, pos.z + ahead.y * d);
                        top = Mathf.Max(top, t);
                        if (d > 0)
                        {
                            need = Mathf.Max(need, (t + 4f - pos.y) / d); // the climb gradient that clears this column with the rotor's height to spare
                        }
                    }

                    needGrad = need;

                    cruiseTop = cruiseTop < 0f || top > cruiseTop ? top : Mathf.Max(top, cruiseTop - 1.5f * 0.25f);
                }

                // the level held over is eased toward that (a ramp, not a step), so a tree or a chunk loading in does not jolt the climb command
                smoothTop = smoothTop < 0f ? cruiseTop : cruiseTop < 0f ? smoothTop : GyroMath.EaseLevel(smoothTop, cruiseTop, dtime);
                var onPath = mode == Mode.Cruise && (Time.time < pathUntil || (holdHome && returnLand && new Vector2(pointX - pos.x, pointZ - pos.z).magnitude > HomeLetDown));
                ground = onPath ? Mathf.Max(pathLevel, smoothTop - Mathf.Max(0f, agl - PathClear)) : smoothTop;

                // the nose ray: something in the way ahead that the heights do not show (an overhang, a wire) raises the level until the way is clear. Cast from above the nose and
                // only once off the ground, or the run-up itself is "something in the way" (the first take-off log: 21 m of climb asked for on the ground)
                blocked = tier >= TierRay && height > 4f && Physics.Raycast(pos + Vector3.up * 1.5f - Origin.position, fwd, 45f, Mask);
                boost = Mathf.Clamp(boost + (blocked ? 12f : -4f) * dtime, 0f, 40f);

                // pitch: the height error sets a climb rate, the climb rate error a pitch, and the pitch is reached with the nose up / nose down pulses
                var heightErr = ground + (mode == Mode.Search ? Mathf.Min(agl, GyroMath.SearchHeight) : agl) + boost - pos.y;
                if (!grounded && Mathf.Abs(heightErr) < 6f && Mathf.Abs(vel.y) < 1.5f)
                {
                    trim = Mathf.Clamp(trim + heightErr * 0.02f * dtime, -1.5f, 1.5f); // only while near the level and steady: a big error would wind it up
                }
                else
                {
                    trim -= trim * 0.3f * dtime; // otherwise it bleeds away
                }

                // a band, not a number: inside it nothing is asked (a pilot lets the height wander a few metres; chasing every one was a hunting cycle of 8 to 10 s, pitch +12 to -4 and
                // 93 to 109 m up around a 100 m hold, in the 15:32 log). The band shrinks near the ground, where the search holds 15 m
                var holdAgl = mode == Mode.Search ? Mathf.Min(agl, GyroMath.SearchHeight) : agl;
                var band = onPath ? 1f : Mathf.Min(5f, 0.1f * holdAgl);
                var heightPush = Mathf.Sign(heightErr) * Mathf.Max(Mathf.Abs(heightErr) - band, 0f);
                climbWanted = Mathf.Clamp(heightPush * 0.12f + trim, -4f, 4f);
                if (hspeed < 12.5f)
                {
                    pitchWanted = Mathf.Clamp(GyroMath.PitchFor(climbWanted, vel.y), -12f, SlowPitchCap(hspeed)); // the measured plant at the slow speed
                }
                else
                {
                    // the pitch that holds the wanted climb at this speed (the flight path angle) plus a push for the error: the push alone left a steady error, 2.4 m/s of the 4 asked for, and a pine was hit
                    var feedForward = Mathf.Asin(Mathf.Clamp(climbWanted / Mathf.Max(hspeed, 10f), -0.4f, 0.4f)) * Mathf.Rad2Deg;
                    pitchWanted = Mathf.Clamp(feedForward + (climbWanted - vel.y) * 4f, -12f, SlowPitchCap(hspeed));
                }

                input.moveForward = 1f;
                // fast climbs 4 m/s at best, a gradient of 0.23 at 17 m/s: when something ahead needs a steeper one it slows to the 9 m/s speed (a gradient of 0.44)
                // low down the +4 m rotor margin over flat ground reads as a climb demand of 0.2 or more (the 08:24 log: sprint on to 4.4 m/s, off from 7.1 m/s until 3 m up, when 'grounded' ended at half the top speed), so the take-off sprint ignores the tree test under 8 m
                input.running = v.vehicle.CanTurbo && mode == Mode.Cruise && ((takeoffSprint && (height < 8f || needGrad < 0.23f)) || (!led && needGrad < 0.17f)); // a survey flies at the slow speed, and so does a search (it is looking for a place to land). true for the gyrocopter (only the pedals of a minibike switch it off): the vanilla turbo speed cap of 15 m/s, and a speed mod adds to that
            }
            else if (mode == Mode.Circuit)
            {
                // the circuit's legs at the slow speed: the height of the leg, with its own let-down as a feed-forward, the same pitch law as the cruise, and the nose ray raises it if something is in the way
                blocked = tier >= TierRay && height > 4f && Physics.Raycast(pos + Vector3.up * 1.5f - Origin.position, fwd, 45f, Mask);
                boost = Mathf.Clamp(boost + (blocked ? 12f : -4f) * dtime, 0f, 40f);
                ground = circY;
                var circErr = circY + boost - pos.y;
                climbWanted = Mathf.Clamp(circErr * 0.25f + circGrad * Mathf.Max(hspeed, 8f), -2.5f, 2.5f);
                pitchWanted = Mathf.Clamp(GyroMath.PitchFor(climbWanted, vel.y), -12f, SlowPitchCap(hspeed));
                input.moveForward = 1f;
                input.running = false;
            }
            else if (mode == Mode.Landing)
            {
                // down the glide path to the touchdown point at the slow (non-turbo) speed, sinking no faster than the limit for the height, a little nose up near the ground
                var dist = onRunway ? runDist : (landX - pos.x) * ahead.x + (landZ - pos.z) * ahead.y;
                if (Time.time >= nextPlan && dist > 25f && !onRunway) // a paved strip is not looked at again: the rays below still see what stands on it
                {
                    // the strip is looked at again as it comes into the loaded ground: a building or a car that was not there to see is a reason to give up
                    nextPlan = Time.time + 0.5f;
                    fineBudget = 1;
                    var r = StripReason(world, pos, ahead, dist, true);
                    if (r >= 0 && r <= 3)
                    {
                        mode = Mode.Search;
                        searchUntil = Time.time + 90f;
                        GameManager.ShowTooltip(player, "The strip is not clear after all (" + Why[r] + "): looking again.");
                        Tbm.Log.Out("Gyro landing: strip given up, " + Why[r]);
                    }
                }

                // rays ahead along the way it is going (the rotor is wider than the wheels, and above the seat): the heights do not show a trunk between the sampled columns or a branch
                // over the strip (the first gyrocopter-survey landing flew into a pine at 3 m up, 40 m past its mark). Anything standing 1.2 m or more above the ground there: go round
                if (height > 1.2f && Time.time >= nextRay)
                {
                    nextRay = Time.time + 0.1f;
                    string hit;
                    if (Obstructed(world, pos, vel, fwd, out hit))
                    {
                        Tbm.Log.Out($"Gyro landing: ray hit {hit} at {height:0.0} m up, {dist:0} m from the mark");
                        if (GoAroundStrip(world, pos, height))
                        {
                            GameManager.ShowTooltip(player, "Something in the way ahead: going round the circuit.");
                        }
                        else
                        {
                            badX = landX;
                            badZ = landZ;
                            badUntil = Time.time + 120f;
                            mode = Mode.Search;
                            searchUntil = Time.time + 90f;
                            nextPlan = Time.time + 1.5f;
                            cruiseTop = -1f;
                            boost = 0f;
                            GameManager.ShowTooltip(player, "Something in the way ahead: going round.");
                            Tbm.Log.Out($"Gyro landing: ray hit {hit}: going round");
                        }
                    }
                }

                // too high to get down on what is left of the strip (a re-plan can leave it above the glide path, and the sink is limited): go round and look again
                if (mode == Mode.Landing && !powerCut && dist < 30f && height > 2f && !GyroMath.CanStillLand(height, hspeed, dist + (onRunway ? runRoll + 20f : GyroMath.StripLength)))
                {
                    Tbm.Log.Out($"Gyro landing: too high, {height:0.0} m up at {hspeed:0.0} m/s, {dist:0} m from the mark: going round");
                    if (GoAroundStrip(world, pos, height))
                    {
                        GameManager.ShowTooltip(player, "Too high for the strip: going round the circuit.");
                    }
                    else
                    {
                        mode = Mode.Search;
                        searchUntil = Time.time + 90f;
                        nextPlan = Time.time + 1.5f;
                        cruiseTop = -1f;
                        boost = 0f;
                        GameManager.ShowTooltip(player, "Too high for the strip: going round.");
                    }
                }

                var glidePath = landGround + GyroMath.GlideHeight(dist);
                var path = Mathf.Min(glidePath, pos.y); // never climbs to the path: too high just means a steeper let-down
                ground = landGround;
                // following a path that itself drops at 1.3 m/s with only a gain on the height error leaves it that error behind for good: 5 m above the path at 10.7 m/s (every landing in the
                // 13-21 log arrived 7 m up at 30 m out and went round). So the path's own sink is added, while it is above the path (not when it is on or below it, which holds its level)
                var follow = Mathf.Max(0.6f, Mathf.Clamp01((pos.y - glidePath) / 1.5f)); // below the path it still sinks at 0.6 of the path's rate, not level: it floated 30 m at 5 m up (touched down 35 m past the mark)
                climbWanted = Mathf.Clamp(-follow * GyroMath.GlideSink(dist, hspeed) + (path - pos.y) * 0.25f, -GyroMath.SinkLimit(height), 3f);
                pitchWanted = Mathf.Clamp(GyroMath.PitchFor(climbWanted, vel.y), -12f, SlowPitchCap(hspeed));
                if (dist < 0f)
                {
                    // past the mark and still up (a float after a strike held 2 m up for 100 m, the 3 degree floor below being level flight): it must come down now
                    climbWanted = Mathf.Min(climbWanted, -Mathf.Min(1.0f, 0.4f + 0.3f * height));
                    pitchWanted = Mathf.Clamp(GyroMath.PitchFor(climbWanted, vel.y), -12f, SlowPitchCap(hspeed));
                }
                else if (height < 4f)
                {
                    pitchWanted = Mathf.Max(pitchWanted, GyroMath.FlareFloor(height)); // a flat 3 degrees here is level flight: it floated 65 m (17:19 log)
                }

                input.moveForward = 1f;
                input.running = false;

                // the power-off final: cut over the threshold, hold a glide nose, flare a little at the end. The engine comes back if the rotor speed gets too low (the glide test saw no stall to 4.2 m/s)
                if (pfOn && onRunway && !powerCut && circApp.Length > 0f && height > 2.5f && height < 20f && dist > 0f && dist <= (pfCutDist >= 0f ? pfCutDist : CircuitMath.TouchMargin + circApp.Displace))
                {
                    powerCut = true;
                    pfCutAt = Time.time;
                    pfNextLog = 0f;
                    pfMaxPitch = -90f;
                    Tbm.Log.Out($"Gyro final: power cut at {dist:0} m from the mark, {height:0.0} m up, groundspeed {hspeed:0.0}, airspeed {speed:0.0}, sink {-vel.y:0.0}, nose wanted {pfNose:0.0} flare {pfFlare:0.0} below {pfFlareH:0.0} m");
                }

                if (powerCut)
                {
                    if (speed < 4.3f && height > 3f)
                    {
                        powerCut = false;
                        pfOn = false; // not again this flight: the rotor is too slow
                        Tbm.Log.Out($"Gyro final: rotor speed low (airspeed {speed:0.0}) at {height:0.0} m up: power back on, power-off final off for this flight");
                    }
                    else
                    {
                        input.moveForward = 0f;
                        climbWanted = vel.y;
                        var flareMix = Mathf.Clamp01((pfFlareH + 1.5f - height) / pfFlareH); // 0 above pfFlareH + 1.5 (touchdown is at 1.5 m), 1 at the touchdown height
                        pitchWanted = Mathf.Lerp(pfNose, pfFlare, flareMix);
                        pfMaxPitch = Mathf.Max(pfMaxPitch, pitch);
                        if (Time.time >= pfNextLog)
                        {
                            pfNextLog = Time.time + 0.25f;
                            Tbm.Log.Out($"Gyro final: t {Time.time - pfCutAt:0.0} dist {dist:0.0} agl {height:0.0} groundspeed {hspeed:0.0} airspeed {speed:0.0} sink {-vel.y:0.0} pitch {pitch:0.0}/{pitchWanted:0.0}");
                        }
                    }
                }

                var fuelNow = v.vehicle.GetFuelPercent();
                var burn = lapFuelStart >= 0f ? Mathf.Max(lapFuelStart - fuelNow, 0f) : 0.1f; // what the lap just flown burnt (10 per cent if not known)
                if (height < 1.5f && patternLaps > 1 && onRunway && fuelNow - 1.3f * burn < GyroMath.LowFuel * 0.6f)
                {
                    Tbm.Log.Out($"Gyro pattern: fuel {fuelNow * 100f:0}%, the last lap burnt {burn * 100f:0}%: not enough for another lap, this is the last landing");
                    GameManager.ShowTooltip(player, "Low fuel for another lap: landing for good.");
                    patternLaps = 0;
                }

                if (height < 1.5f && patternLaps > 1 && onRunway)
                {
                    // touch and go: the wheels are down, full power and away, rejoining the circuit at height
                    patternLaps--;
                    Tbm.Log.Out($"Gyro landing: touched down at {pos.x:0} {pos.z:0}, {dist:0} m from the mark, speed {hspeed:0.0}, sink {vel.y:0.0}, pitch {pitch:0.0}, highest nose since the cut {(powerCut ? pfMaxPitch : 0f):0.0}, power cut {powerCut}: touch and go, {patternLaps} landing(s) left");
                    mode = Mode.Cruise;
                    heading = runH;
                    led = false;
                    hasPoint = false;
                    wasAirborne = false;
                    downFor = 0f;
                    cruiseTop = -1f;
                    boost = 0f;
                    SetDeparture(world, v);
                    patternApp = circApp;
                    patternJoin = true;
                    takeoffSprint = true;
                    lapFuelBurn = burn;
                    lapFuelStart = fuelNow;
                    GameManager.ShowTooltip(player, "Touch and go: " + patternLaps + " landing" + (patternLaps > 1 ? "s" : "") + " left.");
                }
                else if (height < 1.5f)
                {
                    mode = Mode.Rollout;
                    stillFor = 0f;
                    Tbm.Log.Out($"Gyro landing: touched down at {pos.x:0} {pos.z:0}, {dist:0} m from the mark, speed {hspeed:0.0}, sink {vel.y:0.0}, pitch {pitch:0.0}, highest nose since the cut {(powerCut ? pfMaxPitch : 0f):0.0}, power cut {powerCut}");
                }
                else if (dist < -(onRunway ? Mathf.Min(runRoll, GyroMath.StripLength) : GyroMath.StripLength))
                {
                    if (GoAroundStrip(world, pos, height))
                    {
                        GameManager.ShowTooltip(player, "Missed the strip: going round the circuit.");
                    }
                    else
                    {
                        mode = Mode.Cruise; // overshot the strip: fly on
                        cruiseTop = -1f;
                        boost = 0f;
                        GameManager.ShowTooltip(player, "Missed the strip: flying on.");
                    }
                }
            }
            else if (mode == Mode.GlideTest)
            {
                // no thrust, the nose held at the test angle (the pitch loop below follows pitchWanted); everything is logged twice a second
                ground = here;
                climbWanted = vel.y;
                pitchWanted = gtPitch;
                input.moveForward = 0f;
                input.running = false;
                var gtT = Time.time - gtStart;
                if (gtT >= GlideSettle)
                {
                    gtStats.Add(dtime, hspeed, -vel.y);
                }

                if (Time.time >= gtNextLog)
                {
                    gtNextLog = Time.time + 0.5f;
                    Tbm.Log.Out($"Gyro glide test: t {gtT:0.0} agl {height:0.0} groundspeed {hspeed:0.0} airspeed {speed:0.0} sink {-vel.y:0.0} pitch {pitch:0.0}/{gtPitch:0.0}");
                }

                var gtDone = height < gtFloor ? "reached the floor height" : speed < 4f ? "too slow (rotor losing speed)" : -vel.y > 9f ? "sinking too fast" : gtT > 90f ? "time out" : null;
                if (gtDone != null)
                {
                    Tbm.Log.Out($"Gyro glide test: ended ({gtDone}) after {gtT:0.0} s. Nose {gtPitch:0.0}: from {gtStats.Seconds:0.0} s of steady glide, mean ground speed {gtStats.MeanSpeed:0.0} m/s, mean sink {gtStats.MeanSink:0.00} m/s, glide ratio {gtStats.Ratio:0.0}");
                    GameManager.ShowTooltip(player, "Glide test ended (" + gtDone + "): nose " + gtPitch.ToString("0.#") + ", " + gtStats.MeanSpeed.ToString("0.0") + " m/s, sink " + gtStats.MeanSink.ToString("0.0") + ", ratio " + gtStats.Ratio.ToString("0.0") + ". Power back on.");
                    mode = Mode.Cruise;
                    cruiseTop = -1f;
                    boost = 0f;
                }
            }
            else if (mode == Mode.Emergency)
            {
                // no thrust (the prop is dead; the rotor spins from the forward speed alone): nose down to hold a safe speed, nose up in the last metres to take the sink off
                // the rotor spins from the forward speed, so speed is everything: dive to keep 11 m/s (hard when below 8), and no hard turns when slow. The signed speed is used: going backwards is not "slow enough to pitch up"
                climbWanted = vel.y;
                pitchWanted = Mathf.Clamp(-(speed - 11f) * 3f, -25f, 12f);
                if (speed < 8f && height > 8f)
                {
                    pitchWanted = -25f;
                }
                else if (height < 10f && speed >= 8f)
                {
                    pitchWanted = Mathf.Max(pitchWanted, height < 4f ? 8f : 4f);
                }

                input.moveForward = 0f;
                input.running = false;
                if (vel.y < -1f && speed > 3f)
                {
                    glideRatio = Mathf.Lerp(glideRatio, Mathf.Clamp(speed / -vel.y, 1.5f, 10f), 0.3f * dtime); // learn what the glide really is
                }

                if (height < 1.5f)
                {
                    mode = Mode.Rollout;
                    stillFor = 0f;
                    Tbm.Log.Out($"Gyro emergency: touched down at {pos.x:0} {pos.z:0}, {Mathf.Sqrt((landX - pos.x) * (landX - pos.x) + (landZ - pos.z) * (landZ - pos.z)):0} m from the site, speed {hspeed:0.0}, sink {vel.y:0.0}");
                }
            }
            else
            {
                // roll-out: no thrust, the brake on (the jump input is the wheel brake on the ground), steering to hold the line; done when it has stood still for a second
                climbWanted = 0f;
                pitchWanted = 0f;
                input.moveForward = 0f;
                input.running = false;
                if (hspeed < 0.7f)
                {
                    stillFor += dtime;
                }
                else
                {
                    stillFor = 0f;
                }

                if (stillFor > 1f)
                {
                    Stop("landed");
                    GameManager.ShowTooltip(player, "Landed.");
                    return;
                }
            }

            if (mode != Mode.Landing)
            {
                powerCut = false;
                finalTurn = false;
            }

            var smoothTurn = !grounded && (mode == Mode.Cruise || mode == Mode.Search || mode == Mode.Circuit || mode == Mode.Landing);
            if (smoothTurn)
            {
                // smooth inputs: the heading command turns at a set rate (the full-steer turns of the first circuits cost speed, and the base-to-final turn overshot the centre line by 20 degrees)
                if (!headCmdOn)
                {
                    headCmd = yaw;
                    headCmdOn = true;
                }

                headCmd = Mathf.MoveTowardsAngle(headCmd, heading, (mode == Mode.Circuit ? CircuitTurnRate : mode == Mode.Landing ? FinalTurnRate : CruiseTurnRate) * dtime);
                headCmd = yaw + Mathf.Clamp(Mathf.DeltaAngle(yaw, headCmd), -30f, 30f); // no wind-up if the nose lags
                heading = headCmd;
            }
            else
            {
                headCmdOn = false;
            }

            var strafeWanted = Mathf.Clamp(Mathf.DeltaAngle(yaw, heading) / 25f, -1f, 1f) * (mode == Mode.Emergency ? Mathf.Clamp01((speed - 6f) / 4f) : 1f);
            if (smoothTurn)
            {
                // the gyrocopter turns with a rudder torque that scales with the strafe input (vehicles.xml: inputStrafe, relativeTorque 0.03 about the up axis); the bank is automatic and at most 8 degrees (tiltAngleMax).
                // Full input is 45-50 degrees a second and costs speed (the circuit's 150 degree turn went 10.4 -> 4.2 m/s), so the rudder is capped and eased in and out. At 14 degrees a second the circuit was not flown (join overshoot, no base leg, final handed over 46 m off the line)
                if (!strafeOn)
                {
                    strafeCmd = 0f;
                    strafeOn = true;
                }

                var rudderCap = mode == Mode.Circuit || mode == Mode.Landing ? 0.6f : 0.45f; // 0.6 is about 30 degrees a second
                strafeCmd = Mathf.MoveTowards(strafeCmd, Mathf.Clamp(strafeWanted, -rudderCap, rudderCap), 2.5f * dtime);
                strafeWanted = strafeCmd;
            }
            else
            {
                strafeOn = false;
            }

            input.moveStrafe = strafeWanted;
            if (mode == Mode.Rollout)
            {
                // the brake is the same input as nose up: held only while the nose is low, or it pitches up on the roll-out (35 degrees in the first landing)
                var nose = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
                input.jump = nose < 5f;
                input.down = nose > 8f;
            }
            else
            {
                if (mode == Mode.Circuit || mode == Mode.Landing || mode == Mode.GlideTest || ((mode == Mode.Cruise || mode == Mode.Search) && !grounded))
                {
                    // the pitch command moves at a set rate too (4 degrees a second; 10 in the last 4 m, where the flare must be on time)
                    if (!pitchCmdOn)
                    {
                        pitchCmd = pitch;
                        pitchCmdOn = true;
                    }

                    pitchCmd = Mathf.MoveTowards(pitchCmd, pitchWanted, (mode == Mode.Landing ? (height < 4f ? 10f : height < 20f ? 7f : 4f) : 4f) * dtime);
                    pitchCmd = pitch + Mathf.Clamp(pitchCmd - pitch, -8f, 8f);
                    pitchWanted = pitchCmd;
                }
                else
                {
                    pitchCmdOn = false;
                }

                var pitchErr = pitchWanted - pitch - 0.25f * pitchRate;
                var steady = (mode == Mode.Cruise || mode == Mode.Search) && grounded; // the take-off run: no pitch commands until it is moving
                input.jump = !steady && pitchErr > 1f;
                input.down = !steady && pitchErr < -1f;
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 1f;
                Tbm.Log.Out($"Gyro auto: {mode} tier {tier} site {landX:0} {landZ:0}/{siteScore:0} ratio {glideRatio:0.0} {(mode == Mode.Search ? planNote : mode == Mode.Circuit && circ != null && circI < circ.Count ? $"corner {circI}/{circ.Count} {circ[circI].Leg} to y {circY:0.0}" : "")} y {pos.y:0.0} top-ahead {ground:0.0} boost {boost:0.0} blocked {blocked} agl {height:0.0} climb {vel.y:0.0}/{climbWanted:0.0} trim {trim:0.00} turbo {input.running} pitch {pitch:0.0}/{pitchWanted:0.0} yaw {yaw:0}/{heading:0} track {Mathf.Atan2(vel.x, vel.z) * Mathf.Rad2Deg:0} {StripNote(pos)}fwdSpeed {speed:0.0} grounded {grounded}");
            }
        }
    }

    /// <summary>The key (P, or the controller's D-pad right) in a gyrocopter's driver seat toggles the autopilot (from the ground, at tier 5, it takes off); ] (the left stick click) lands it. Every letter key is bound in the game, so the land key is ]. Not X: in the vehicle controls X is pitch up, A is pitch down, Y gets out, B is the inventory, the rest of the D-pad and the bumpers are taken too.</summary>
    [HarmonyPatch(typeof(EntityPlayerLocal), "Update")]
    public static class GyroAutoKeyPatch
    {
        /// <summary>A laptop on the toolbelt or in the bag. Counted by name: the game's item count skips an item with mods installed, and the laptop takes modules.</summary>
        private static bool CarriesLaptop(EntityPlayerLocal p)
        {
            for (var i = 0; i < p.inventory.Length; i++)
            {
                if (IsLaptop(p.inventory.GetStackAt(i)))
                {
                    return true;
                }
            }

            var found = false;
            p.bag.PerformActionOnSlots(s => found |= IsLaptop(s));
            return found;
        }

        private static bool IsLaptop(ItemStack s)
        {
            return s != null && !s.IsEmpty() && s.itemValue.ItemClass != null && s.itemValue.ItemClass.GetItemName() == "fieldbookLaptop";
        }

        public static void Postfix(EntityPlayerLocal __instance)
        {
            var toggle = Input.GetKeyDown(TbmKey.Key) || InControl.InputManager.ActiveDevice.GetControl(InControl.InputControlType.DPadRight).WasPressed;
            var land = Input.GetKeyDown(KeyCode.RightBracket) || InControl.InputManager.ActiveDevice.GetControl(InControl.InputControlType.LeftStickButton).WasPressed; // the only ones free in the vehicle controls
            var laptop = Input.GetKeyDown(KeyCode.Backslash); // not bound in the game's vehicle (or any other) controls: opens the laptop from the seat, where an item cannot be used
            if (!toggle && !land && !laptop)
            {
                return;
            }

            var gyro = __instance.AttachedToEntity as EntityVGyroCopter;
            if (gyro == null || gyro.AttachedMainEntity != __instance)
            {
                return;
            }

            var ui = LocalPlayerUI.GetUIForPlayer(__instance);
            if (ui == null || ui.windowManager.IsInputActive() || ui.windowManager.IsModalWindowOpen())
            {
                return;
            }

            if (laptop)
            {
                if (CarriesLaptop(__instance))
                {
                    FieldbookCore.Laptop.OpenWindow(ui);
                }
                else
                {
                    GameManager.ShowTooltip(__instance, "No laptop in your bag or on your toolbelt.");
                }

                return;
            }

            if (!GyroAuto.Fitted(gyro))
            {
                return; // nothing to say to a plain gyrocopter
            }

            GameManager.ShowTooltip(__instance, land ? GyroAuto.LandKey(__instance) : GyroAuto.Toggle(__instance));
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), nameof(EntityVehicle.MoveByAttachedEntity))]
    public static class GyroAutoPatch
    {
        public static void Postfix(EntityVehicle __instance, EntityPlayerLocal _player)
        {
            if (GyroAuto.Active)
            {
                GyroAuto.Tick(__instance, _player);
            }
        }
    }
}

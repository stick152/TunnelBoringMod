using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The survey as a flight: the player is lifted above the corner of the region nearest START and carried along its lanes (one way, then back the other), waiting
    /// where the ground ahead has not loaded yet (which the player's presence also makes the game load) or where the reading has not caught up. The region is read
    /// behind. Backspace cancels: the player goes back to where they were and the survey keeps what was read so far.
    /// </summary>
    public static class SurveyFlight
    {
        internal const float PatientFor = 4f;  // seconds the ground ahead may take before the flight goes on regardless
        internal const double Budget = 6;      // milliseconds a frame spent reading columns (tried at 1 to 8: no difference to the frame rate)
        private const float LogEvery = 60f;  // seconds between progress lines in the log
        internal const double Lag = 24;        // the flight waits when the reading is further behind than this

        private static bool flying;

        /// <summary>A survey is being flown: by the one flight here, or by the drones of the swarm.</summary>
        public static bool Flying => flying || SurveySwarm.Active;
        public static bool Enabled = true; // tbm survey flight off: read what is loaded, at once
        public static bool Drone = true;   // the flight is the player's own drone, not the player (tbm survey flight player: the player flies it)

        /// <summary>"Flown by you" is gone (the gyrocopter's gates and autopilot replace it): a saved setting that still says so means the drone.</summary>
        public static void Normalise()
        {
            if (Enabled && !Gyro)
            {
                Drone = true;
            }
        }

        /// <summary>Who is flying the survey now, for messages: "drone 123", "your gyrocopter" or "you" (reading on foot).</summary>
        public static string FlierName => SurveySwarm.Active ? "your drones" : ByGyro ? "your gyrocopter" : ByDrone ? "drone " + craftId : "you";

        public static bool Gyro = false;   // the flight is the player's gyrocopter (tier 6 autopilot), the player sitting in it

        /// <summary>The flight is being made by the player's drone, and the player stays where they are.</summary>
        public static bool ByDrone { get; private set; }

        /// <summary>The flight is being made by the gyrocopter the player sits in, steered by its autopilot.</summary>
        public static bool ByGyro { get; private set; }

        private static Vector3 base_;   // where the gyrocopter began: it flies back here to land

        internal const float Leash = 30f;   // the path point the drone is steered at is never further than this ahead of it
        internal const float Reach = 3.5f;  // the drone's sentry point is a short step from it: beyond 5 m its own state plans a path instead of flying straight
        internal const float DroneView = 6; // chunks kept loaded round the drone
        private static EntityDrone craft;
        private static int craftId;
        private static ChunkManager.ChunkObserver observer;
        private static float boost, checkAt;
        private static DroneAvoid avoid = new DroneAvoid();
        private static Cruise cruise = new Cruise();
        private static Vector3 checkedFrom;

        /// <summary>What the map follows during a flight: the drone, or the player when the player flies.</summary>
        public static Vector3 Focus(EntityPlayerLocal me)
        {
            return ByDrone && Tbm.Joined ? RemoteDrone.Position(craftId) : ByDrone && craft != null ? craft.position : me.position;
        }

        /// <summary>Whether a flight started now would be made by a drone of the player's (and which); null when the player would fly it or there is none.</summary>
        public static bool DroneAvailable(EntityPlayerLocal who)
        {
            return Drone && !Gyro && who != null && Fleet.Drone(who) != null;
        }

        /// <summary>When the gyrocopter is the flier: what stops it (null when nothing does). Asked before the survey is paid for.</summary>
        public static string GyroCheck(EntityPlayerLocal who)
        {
            if (!Gyro)
            {
                return null;
            }

            EntityVGyroCopter g;
            return GyroAuto.SurveyCheck(who, out g);
        }

        private static Plan plan;
        private static EntityPlayerLocal player;
        private static Vector3 homePos, homeRot;
        private static Vector2 savedLimit;
        private static bool limited;
        public static double Along { get { return along; } } // the single flight; a swarm has SurveySwarm.Paths
        private static double along;
        private const float LineBack = 110f;  // the point to join the path's line at is this far behind its point, in line with it
        private static bool lineCaught;       // the gyrocopter has come to the line of the path (near its point, or at the entry point)
        private static float altitude, waiting;
        private static bool wasGod;
        private static float aimedYaw;
        private static bool turning;
        private static Vector3 shown, shownVelocity; // where the drone is drawn: the path point, eased so its corners are rounded
        private static float nextLog, started, waitedTotal, nextFuelCheck;

        /// <summary>The gyrocopter survey's cruise: one altitude above sea level for the whole trip, this high ground plus the drone altitude setting. Kept after the flight for the rings still up.</summary>
        public static float CruiseFloor { get; private set; }
        /// <summary>The highest cruise (metres above sea level). The gyrocopter's rotor lift fades out from 260 (vehicles.xml), so a path planned above that flew under its own rings.</summary>
        internal const float Ceiling = 250f;

        private static float Capped(float floor)
        {
            return Mathf.Min(floor, Ceiling - DroneLane.Clearance);
        }

        private static float nextLevel;
        private const float Unseen = 20f; // trees not loaded yet: at least this far over the bare ground, so they seldom raise the cruise

        private static float TopAt(World world, double x, double z)
        {
            return Mathf.Max(DroneAvoid.Top(world, (float)x, (float)z), world.GetHeightAt((float)x, (float)z) + Unseen);
        }

        private static float TopAlongPath(World world, double from, double to)
        {
            var top = 0f;
            for (var a = from; a <= Math.Min(Survey.PathLength, to); a += 10)
            {
                double x, z;
                Survey.PathPoint(a, out x, out z);
                top = Mathf.Max(top, TopAt(world, x, z));
            }

            return top;
        }

        private static float TopOnLeg(World world, double x0, double z0, double x1, double z1)
        {
            var n = (int)Math.Ceiling(Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)) / 10.0);
            var top = 0f;
            for (var i = 0; i <= n; i++)
            {
                var t = n == 0 ? 0.0 : i / (double)n;
                top = Mathf.Max(top, TopAt(world, x0 + (x1 - x0) * t, z0 + (z1 - z0) * t));
            }

            return top;
        }

        private static void Raise(float top, string why)
        {
            top = Capped(top);
            if (top > CruiseFloor + 0.5f)
            {
                Tbm.Log.Out($"Survey cruise raised {top - CruiseFloor:0} m ({why}), to {top + DroneLane.Clearance:0} m above sea level");
                CruiseFloor = top;
            }
        }

        /// <summary>Hold the cruise altitude, raising it when something higher has loaded on the stretch ahead.</summary>
        private static void FlyLevel(World world)
        {
            if (Time.time >= nextLevel)
            {
                nextLevel = Time.time + 1f;
                Raise(TopAlongPath(world, along, along + 900), "higher ground loaded ahead");
            }

            GyroAuto.FollowLevel(CruiseFloor);
        }

        public static string Start(EntityPlayerLocal who, Plan p, int tier)
        {
            if (Flying)
            {
                return "A survey flight is already under way.";
            }

            if (Gyro)
            {
                var stop = GyroCheck(who);
                if (stop != null)
                {
                    return stop;
                }

                Survey.RoundTurns = true;
                var refused = Survey.Begin(p, tier, who.AttachedToEntity != null ? who.AttachedToEntity.position : who.position);
                if (refused != null)
                {
                    return refused;
                }

                // the fuel for the whole trip: to the start of the path, along it, and back from its end to here, with a search and a landing in reserve
                var from = who.AttachedToEntity.position;
                double sx, sz, ex, ez;
                var front = Survey.ReadFront; // a survey carried on from an earlier flight starts at the first chunk still to read
                var first = front == double.MaxValue ? Survey.PathLength : Math.Max(0.0, front - 30);
                Survey.PathPoint(first, out sx, out sz);
                Survey.PathPoint(Survey.PathLength, out ex, out ez);
                var toStart = new Vector2(from.x - (float)sx, from.z - (float)sz).magnitude;
                var backFromEnd = new Vector2(from.x - (float)ex, from.z - (float)ez).magnitude;
                stop = GyroAuto.SurveyFuelShort(who.AttachedToEntity as EntityVGyroCopter, toStart, (float)(Survey.PathLength - first), backFromEnd);
                if (stop == null)
                {
                    stop = GyroAuto.BeginSurvey(who);
                }

                if (stop != null)
                {
                    Survey.Finish(p); // the survey was only begun: close it
                    return stop;
                }

                plan = p;
                player = who;
                ByGyro = true;
                lineCaught = false;
                base_ = who.AttachedToEntity.position;
                along = 0;
                var world = GameManager.Instance.World;
                CruiseFloor = Capped(Mathf.Max(TopAlongPath(world, first, Survey.PathLength), Mathf.Max(TopOnLeg(world, from.x, from.z, sx, sz), TopOnLeg(world, ex, ez, from.x, from.z))));
                nextLevel = 0f;
                Tbm.Log.Out($"Survey cruise: {CruiseFloor + DroneLane.Clearance:0} m above sea level (highest ground {CruiseFloor:0} plus {DroneLane.Clearance:0})");
                waiting = 0f;
                flying = true;
                started = Time.time;
                nextLog = Time.time + LogEvery;
                waitedTotal = 0f;
                nextFuelCheck = 0f;
                Tbm.Log.Out($"Survey flight of {p.Name} by gyrocopter begins from {base_}: {Survey.Columns} columns, path {Survey.PathLength:0} m");
                return null;
            }

            Survey.RoundTurns = false;
            var useDrone = Drone ? Fleet.Drone(who) : null;
            if (Drone && useDrone == null)
            {
                if (DroneLane.Unloaded(who) != null)
                {
                    return "Your drone is not loaded (left too far away). On the map, right-click its dim icon and load it first.";
                }

                return "A survey is flown by your drone: deploy one near you first.";
            }

            var failed = Survey.Begin(p, tier, useDrone != null ? useDrone.position : who.position); // the path begins at the end nearer the flier
            if (failed != null)
            {
                return failed;
            }

            plan = p;
            player = who;
            if (useDrone != null)
            {
                ByDrone = true;
                craft = useDrone;
                craftId = craft.entityId;
                if (Tbm.Joined)
                {
                    RemoteDrone.Begin(craft); // the drone is the server's: it is flown there
                }
                else
                {
                    craft.SentryMode(); // order Stay: the game does not pull it back to its owner
                    craft.SpeedFlying = Mathf.Min(SurveyDrone.Current.Speed, 14f);
                    observer = GameManager.Instance.AddChunkObserver(craft.position, false, (int)DroneView, -1);
                }

                along = 0;
                waiting = 0f;
                boost = 0f;
                avoid = new DroneAvoid();
                cruise = new Cruise();
                checkedFrom = craft.position;
                checkAt = Time.time + 1f;
                flying = true;
                started = Time.time;
                nextLog = Time.time + LogEvery;
                waitedTotal = 0f;
                nextFuelCheck = 0f;
                Tbm.Log.Out($"Survey flight of {p.Name} by drone {craft.entityId} begins from {craft.position}: {Survey.Columns} columns, path {Survey.PathLength:0} m");
                return null;
            }

            homePos = who.position;
            homeRot = who.rotation;
            along = 0;
            waiting = 0f;
            altitude = homePos.y + SurveyDrone.Current.Above;
            wasGod = who.IsGodMode.Value;
            who.IsGodMode.Value = true;   // nothing can hurt the player while the flight lasts
            flying = true;
            started = Time.time;
            nextLog = Time.time + LogEvery;
            waitedTotal = 0f;
            nextFuelCheck = 0f;
            Place(true);
            Remember(wasGod);
            Tbm.Log.Out($"Survey flight of {p.Name} begins from {homePos}: {Survey.Columns} columns, path {Survey.PathLength:0} m");
            return null;
        }

        public static void Cancel(string why)
        {
            if (SurveySwarm.Active)
            {
                SurveySwarm.Stop(why);
                return;
            }

            if (flying)
            {
                Land(why, false, true);
            }
        }

        /// <summary>Every frame, from the game's update.</summary>
        public static void Tick()
        {
            if (!flying)
            {
                Recover();
                return;
            }

            if (player == null || player.IsDead() || GameManager.Instance.World == null)
            {
                if (ByDrone || ByGyro)
                {
                    Abandon();
                    return;
                }

                flying = false;
                return;
            }

            if (TbmKey.BackspacePressed())
            {
                Land("Survey flight cancelled", false, true); // a gyrocopter flies home and lands (it used to be released to fly straight on)
                return;
            }

            var world = GameManager.Instance.World;
            if (ByGyro)
            {
                GyroTick(world);
                return;
            }

            if (ByDrone)
            {
                DroneTick(world);
                return;
            }

            // ground already surveyed is not flown again: carry on from the next chunk still to read (or to the end when there is none)
            var front = Survey.ReadFront;
            if (front == double.MaxValue)
            {
                along = Mathf.Max((float)along, (float)Survey.PathLength);
            }
            else if (front - along > 100)
            {
                along = front - 30;
                waiting = 0f;
            }

            double x, z;
            var drone = SurveyDrone.Current;
            Survey.PathPoint(along + drone.LookAhead, out x, out z);
            var loaded = along + drone.LookAhead >= Survey.PathLength || world.GetChunkFromWorldPos(new Vector3i((int)x, 64, (int)z)) != null;
            var caughtUp = along - Survey.ReadFront < Lag;
            if ((loaded || waiting > PatientFor) && caughtUp)
            {
                along += drone.Speed * Time.deltaTime;
                waiting = 0f;
            }
            else
            {
                waiting += Time.deltaTime;
                waitedTotal += Time.deltaTime;
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + LogEvery;
                Survey.Checkpoint();
                int left, missing;
                Survey.Progress(out left, out missing);
                Tbm.Log.Out($"Survey flight: {100 * along / Survey.PathLength:0}% of {Survey.PathLength:0} m flown in {(Time.time - started) / 60f:0.0} min, " +
                    $"{left} chunks to read ({missing} waiting to load), held up {waitedTotal:0} s, altitude {altitude:0} m");
            }

            Survey.ReadUpTo(along + 8, Budget);
            Survey.PathPoint(along, out x, out z);
            if (world.GetChunkFromWorldPos(new Vector3i((int)x, 64, (int)z)) != null)
            {
                altitude = Mathf.Max(altitude, world.GetHeightAt((float)x, (float)z) + drone.Above);
            }

            Place(false);
            Aim();
            if (along >= Survey.PathLength && Survey.ReadFront > Survey.PathLength && !Survey.Awaiting)
            {
                Land("Survey flight complete", true);
            }
        }

        /// <summary>The flight by gyrocopter: the path point moves on at the gyrocopter's own speed while it is near the point and the reading keeps up; the autopilot is steered at a point further along.</summary>
        private static void GyroTick(World world)
        {
            if (!GyroAuto.Led)
            {
                Land("Survey flight ended: " + (GyroAuto.Active ? GyroAuto.StopReason : "the autopilot is off (" + GyroAuto.StopReason + ")"), false);
                return;
            }

            var craftPos = player.AttachedToEntity != null ? player.AttachedToEntity.position : player.position;
            observer = observer ?? GameManager.Instance.AddChunkObserver(craftPos, false, (int)DroneView, -1);
            observer.SetPosition(craftPos);
            var d = SurveyDrone.Current;
            var speed = Mathf.Min(GyroAuto.LeadSpeed, 14f);
            var airborne = GyroAuto.LeadHeight > 8f;
            if (Survey.ReadFront == double.MaxValue)
            {
                along = Mathf.Max((float)along, (float)Survey.PathLength); // nothing left to read
            }
            else if (Survey.ReadFront - along > 100)
            {
                var skipped = Survey.ReadFront - 30 - along;
                GateMarkers.SkipTo(Survey.ReadFront - 30); // the rings go with it
                Tbm.Log.Out($"Survey flight: ground already surveyed, the path point jumps {skipped:0} m, to {Survey.ReadFront - 30:0}");
                along = Survey.ReadFront - 30; // ground already surveyed is not flown again: on to the next chunk still to read
                waiting = 0f;
            }

            double x, z, tx, tz;
            FlyLevel(world);
            Survey.PathPoint(along, out x, out z);
            var near = new Vector2(craftPos.x - (float)x, craftPos.z - (float)z).magnitude < Leash;
            Survey.PathPoint(along + d.LookAhead, out tx, out tz);
            var loaded = along + d.LookAhead >= Survey.PathLength || world.GetChunkFromWorldPos(new Vector3i((int)tx, 64, (int)tz)) != null;
            var caughtUp = along - Survey.ReadFront < Lag;
            if (airborne && near && (loaded || waiting > PatientFor) && caughtUp)
            {
                along += speed * Time.deltaTime;
                waiting = 0f;
            }
            else
            {
                waiting += Time.deltaTime;
                waitedTotal += Time.deltaTime;
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + LogEvery;
                Survey.Checkpoint();
                int left, missing;
                Survey.Progress(out left, out missing);
                Tbm.Log.Out($"Survey flight (gyro): {100 * along / Survey.PathLength:0}% of {Survey.PathLength:0} m flown in {(Time.time - started) / 60f:0.0} min, " +
                    $"{left} chunks to read ({missing} waiting to load), held up {waitedTotal:0} s, {new Vector2(craftPos.x - (float)x, craftPos.z - (float)z).magnitude:0} m from the path point, " +
                    $"speed {GyroAuto.LeadSpeed:0.0}, height {GyroAuto.LeadHeight:0}, near {near}, loaded {loaded}, caught up {caughtUp}");
            }

            Survey.ReadUpTo(along + 8, Budget);

            // the fuel for what is left: the rest of the path, then home from its end, with the search and the landing in reserve. When that no longer fits (held up waiting for
            // chunks, detours), it turns for home with what it has read rather than running dry out there
            if (Time.time >= nextFuelCheck)
            {
                nextFuelCheck = Time.time + 2f;
                double ex, ez;
                Survey.PathPoint(Survey.PathLength, out ex, out ez);
                var toPoint = new Vector2(craftPos.x - (float)x, craftPos.z - (float)z).magnitude;
                var homeFromEnd = new Vector2(base_.x - (float)ex, base_.z - (float)ez).magnitude;
                if (!GyroAuto.FuelCovers(toPoint + (float)(Survey.PathLength - along) + homeFromEnd))
                {
                    Land("Survey flight cut short: the fuel left only covers the way home", false, true);
                    return;
                }
            }

            // joining the line: coming to the path point from far off, at any angle, the aim 30 m along the path is inside the aircraft's turning circle (27 m at the gentle turn rate) and it
            // circled it, twice, in the 13:04 flight. So it first flies to a point on the path's line, behind the point and in line with the first stretch, and turns onto the line there,
            // with room to settle. Coming back from a jump on the path (surveyed ground is skipped) does the same
            var dPath = new Vector2(craftPos.x - (float)x, craftPos.z - (float)z).magnitude;
            if (!lineCaught && dPath < 60f)
            {
                lineCaught = true;
            }
            else if (lineCaught && dPath > 160f)
            {
                lineCaught = false;
            }

            double nx, nz;
            Survey.PathPoint(Math.Min(along + 20, Survey.PathLength), out nx, out nz);
            var legLen = Mathf.Max((float)Math.Sqrt((nx - x) * (nx - x) + (nz - z) * (nz - z)), 1f);
            var entryX = (float)x - (float)(nx - x) / legLen * LineBack;
            var entryZ = (float)z - (float)(nz - z) / legLen * LineBack;
            if (!lineCaught && new Vector2(craftPos.x - entryX, craftPos.z - entryZ).magnitude < 45f)
            {
                lineCaught = true; // at the entry point: turned onto the line from here
            }

            if (!lineCaught && legLen > 5f)
            {
                GyroAuto.Steer(entryX, entryZ);
            }
            else
            {
                // aim a little way along the path: the point it follows moves at its own speed, so the aim stays ahead of it and it never overshoots
                Survey.PathPoint(Math.Min(along + 30, Survey.PathLength), out tx, out tz);
                GyroAuto.Steer((float)tx, (float)tz);
            }

            if (along >= Survey.PathLength && Survey.ReadFront > Survey.PathLength && !Survey.Awaiting)
            {
                Land("Survey flight complete", true);
            }
        }

        /// <summary>The flight by drone: the path point moves on while the drone is near it and the reading keeps up; the drone is steered at it, over the ground there.</summary>
        private static void DroneTick(World world)
        {
            var joined = Tbm.Joined;
            if (joined ? RemoteDrone.Gone(craftId) : craft == null || craft.IsDead() || craft.GetState() == EntityDrone.State.Shutdown)
            {
                Land("Survey flight ended: the drone is lost or shut down", false);
                return;
            }

            var pos = joined ? RemoteDrone.Position(craftId) : craft.position;
            if (!joined)
            {
                observer.SetPosition(pos);
                DroneLane.RevealFor(player, world, pos);
            }

            if (LinkHold.Lost(pos))
            {
                if (joined)
                {
                    RemoteDrone.Fly(craftId, Survey.FlownPath, along, 0f, true);
                }
                else
                {
                    craft.SentryPos = pos; // no radio link: it hovers where it is
                }

                return;
            }

            var d = SurveyDrone.Current;
            var speed = Mathf.Min(d.Speed, 14f);
            if (Survey.ReadFront == double.MaxValue)
            {
                along = Mathf.Max((float)along, (float)Survey.PathLength); // nothing left to read
            }
            else if (Survey.ReadFront - along > 100)
            {
                along = Survey.ReadFront - 30; // ground already surveyed is not flown again: on to the next chunk still to read
                waiting = 0f;
            }

            double x, z, tx, tz;
            Survey.PathPoint(along, out x, out z);
            var near = new Vector2(pos.x - (float)x, pos.z - (float)z).magnitude < Leash;
            Survey.PathPoint(along + d.LookAhead, out tx, out tz);
            var loaded = joined || along + d.LookAhead >= Survey.PathLength || world.GetChunkFromWorldPos(new Vector3i((int)tx, 64, (int)tz)) != null;
            var caughtUp = along - Survey.ReadFront < Lag;
            if (near && (loaded || waiting > PatientFor) && caughtUp)
            {
                along += speed * Time.deltaTime;
                waiting = 0f;
            }
            else
            {
                waiting += Time.deltaTime;
                waitedTotal += Time.deltaTime;
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + LogEvery;
                Survey.Checkpoint();
                int left, missing;
                Survey.Progress(out left, out missing);
                Tbm.Log.Out($"Survey flight (drone): {100 * along / Survey.PathLength:0}% of {Survey.PathLength:0} m flown in {(Time.time - started) / 60f:0.0} min, " +
                    $"{left} chunks to read ({missing} waiting to load), held up {waitedTotal:0} s, lift {boost:0}, drone {(pos - player.position).magnitude:0} m from the player, {new Vector2(pos.x - (float)x, pos.z - (float)z).magnitude:0} m from the path point, height {pos.y:0} (ground {world.GetHeightAt(pos.x, pos.z):0}), near {near}, loaded {loaded}, caught up {caughtUp}");
            }

            Survey.ReadUpTo(along + 8, Budget);
            if (joined)
            {
                RemoteDrone.Fly(craftId, Survey.FlownPath, along, speed, false);
                if (along >= Survey.PathLength && Survey.ReadFront > Survey.PathLength && !Survey.Awaiting)
                {
                    Land("Survey flight complete", true);
                }

                return;
            }

            // steer at the path ahead, at a height over the ground there; lifted when it has hardly moved in a second (something in the way), eased down when it is moving again
            Survey.PathPoint(along + 8, out tx, out tz);
            var y = pos.y;
            var groundKnown = world.GetChunkFromWorldPos(new Vector3i((int)tx, 64, (int)tz)) != null;
            if (groundKnown)
            {
                // a steady altitude that clears everything in the stretch from just behind to well ahead of the drone (trees, buildings, ridges), climbing early and descending only slowly
                var required = -1f;
                if (cruise.Due())
                {
                    var top = DroneAvoid.Top(world, pos.x, pos.z);
                    for (var k = -Cruise.Behind; k <= Cruise.Ahead; k += Cruise.Step)
                    {
                        double sx, sz;
                        Survey.PathPoint(Math.Max(0.0, along + k), out sx, out sz);
                        top = Mathf.Max(top, DroneAvoid.Top(world, (float)sx, (float)sz));
                    }

                    required = top;
                }

                y = cruise.Update(required, DroneLane.Clearance) + boost;
            }

            if (Time.time >= checkAt)
            {
                var moved = (pos - checkedFrom).magnitude;
                var wanted = loaded && caughtUp && along < Survey.PathLength; // not only when near: a drone stuck short of the point must lift too
                boost = wanted && moved < speed * 0.25f ? Mathf.Min(boost + 6f, 40f) : Mathf.Max(0f, boost - 2f);
                checkedFrom = pos;
                checkAt = Time.time + 1f;
            }

            var step = new Vector3((float)tx, y, (float)tz) - pos;
            if (step.magnitude > Reach)
            {
                step = step.normalized * Reach;
            }

            craft.SentryPos = avoid.Steer(craft, pos + step, near && loaded && caughtUp && along < Survey.PathLength);
            craft.currentSpeedFlying = speed;

            if (along >= Survey.PathLength && Survey.ReadFront > Survey.PathLength && !Survey.Awaiting)
            {
                Land("Survey flight complete", true);
            }
        }

        private static void Place(bool first)
        {
            double x, z, x2, z2;
            Survey.PathPoint(along, out x, out z);
            Survey.PathPoint(along + 4, out x2, out z2);
            var spot = new Vector3((float)x, altitude, (float)z);
            var yaw = Mathf.Atan2((float)(x2 - x), (float)(z2 - z)) * Mathf.Rad2Deg;
            if (first)
            {
                shown = spot;
                shownVelocity = Vector3.zero;
                turning = false;
                aimedYaw = yaw;
                player.TeleportToPosition(spot, false, new Vector3(SurveyDrone.Current.Pitch, yaw, 0f)); // forward along the lane and down
            }
            else
            {
                shown = (spot - shown).sqrMagnitude > 150f * 150f ? spot : Vector3.SmoothDamp(shown, spot, ref shownVelocity, SurveyDrone.Current.Smoothing);
                player.SetPosition(shown);
                player.motion = Vector3.zero;
            }
        }

        /// <summary>Gives the game's own camera the pitch limit, so it stops at the horizon by itself (clamping after the mouse had moved it jittered).
        /// From vp_FPCamera: the view is AngleAxis(-m_Pitch, Vector3.left), a turn of +m_Pitch about +x, so on the camera down is positive (the player's rotation.x has the other sign),
        /// and m_Pitch is clamped to [-Limit.x, -Limit.y]. The camera may look from the horizon (0) down to 90, so Limit.x = PitchUp (0) and Limit.y = PitchDown (-90).</summary>
        private static void LimitCamera(SurveyDrone d)
        {
            var cam = player.vp_FPCamera;
            if (limited || cam == null)
            {
                return;
            }

            savedLimit = cam.RotationPitchLimit;
            cam.RotationPitchLimit = new Vector2(d.PitchUp, d.PitchDown);
            limited = true;
        }

        private static float loggedAt = -100f;

        /// <summary>For finding the camera's own pitch convention: what the camera and the player report, every few seconds.</summary>
        private static void LogCamera(float rotationPitch)
        {
            var cam = player.vp_FPCamera;
            if (cam == null || Time.time - loggedAt < 5f)
            {
                return;
            }

            loggedAt = Time.time;
            Tbm.Log.Out($"camera pitch {cam.Pitch:F1}, player rotation.x {rotationPitch:F1}, limit {cam.RotationPitchLimit}");
        }

        private static void UnlimitCamera()
        {
            if (limited && player != null && player.vp_FPCamera != null)
            {
                player.vp_FPCamera.RotationPitchLimit = savedLimit;
            }

            limited = false;
        }

        /// <summary>The camera is turned the way the drone travels when it starts and each time the lane turns; between those the viewer looks where they like (setting the view every frame fought the mouse).</summary>
        private static void Aim()
        {
            // the camera is on the drone's underside: it can look anywhere from the horizon down to straight below, and all the way round, but not above the horizon
            var d = SurveyDrone.Current;
            var now = player.rotation;
            LimitCamera(d);
            var pitch = Mathf.Clamp(now.x, d.PitchDown, d.PitchUp);
            if (!Mathf.Approximately(pitch, now.x))
            {
                player.SetRotation(new Vector3(pitch, now.y, now.z));
            }

            double x, z, x2, z2;
            Survey.PathPoint(along, out x, out z);
            Survey.PathPoint(along + 8, out x2, out z2);
            if (Mathf.Abs((float)(x2 - x)) + Mathf.Abs((float)(z2 - z)) < 0.01f)
            {
                return;
            }

            var yaw = Mathf.Atan2((float)(x2 - x), (float)(z2 - z)) * Mathf.Rad2Deg;
            var off = Mathf.Abs(Mathf.DeltaAngle(aimedYaw, yaw));
            if (!turning && off < 30f)
            {
                return;
            }

            // swing round to the new heading at the drone's turn rate, over a second or so, and then leave the view to the viewer again.
            // The camera keeps its own yaw (the mouse adds to it, and the player's rotation follows it), so that is what is turned: teleporting with a rotation each frame
            // set the player's and then the camera put its own back, and the view flashed between the two.
            var cam = player.vp_FPCamera;
            if (!turning && cam != null)
            {
                aimedYaw = cam.Yaw; // begin from where the viewer is looking
            }

            turning = Mathf.Abs(Mathf.DeltaAngle(aimedYaw, yaw)) > 1f;
            aimedYaw = turning ? Mathf.MoveTowardsAngle(aimedYaw, yaw, d.TurnRate * Time.deltaTime) : yaw;
            if (cam != null)
            {
                cam.Yaw = aimedYaw;
            }
            else
            {
                player.TeleportToPosition(shown, false, new Vector3(pitch, aimedYaw, 0f));
            }
        }

        // ---- the way home when the game ends mid-flight: where the flight began is written down, and put back at the next load ----

        private static bool recovered;
        private static float seen = -1f;

        private static string HomeFile()
        {
            return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.flight.txt");
        }

        private static void Remember(bool god)
        {
            try
            {
                File.WriteAllText(HomeFile(), string.Join(" ", new[]
                {
                    homePos.x.ToString("R", CultureInfo.InvariantCulture), homePos.y.ToString("R", CultureInfo.InvariantCulture), homePos.z.ToString("R", CultureInfo.InvariantCulture),
                    homeRot.x.ToString("R", CultureInfo.InvariantCulture), homeRot.y.ToString("R", CultureInfo.InvariantCulture), homeRot.z.ToString("R", CultureInfo.InvariantCulture),
                    god ? "1" : "0"
                }));
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Survey flight home not written down: {e.Message}");
            }
        }

        private static void Forget()
        {
            try
            {
                File.Delete(HomeFile());
            }
            catch (Exception)
            {
            }
        }

        /// <summary>The world is going away mid-flight (quit to menu or desktop): keep the survey so far; the way home stays on file for the next load.</summary>
        public static void Abandon()
        {
            SurveySwarm.Stop("The world is closing");
            if (!flying)
            {
                return;
            }

            flying = false;
            limited = false;
            var byDrone = ByDrone;
            ByDrone = false;
            ByGyro = false;
            if (observer != null)
            {
                GameManager.Instance.RemoveChunkObserver(observer);
                observer = null;
            }

            try
            {
                Survey.ReadUpTo(along + 8, 500);
                Survey.Finish(plan);
                Tbm.Log.Out($"Survey flight ended with the world; the survey so far is kept" + (byDrone ? "; the drone stays where it was and comes back with the game's own recovery or the Follow order" : " and the player will be sent home at the next load"));
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Survey flight not closed: {e.Message}");
            }
        }

        public static void WorldGone()
        {
            recovered = false;
            seen = -1f;
        }

        /// <summary>After a load: if a flight was cut short, send the player back to where it began.</summary>
        private static void Recover()
        {
            if (recovered)
            {
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                seen = -1f;
                return;
            }

            if (seen < 0f)
            {
                seen = Time.time;
                return;
            }

            if (Time.time - seen < 4f)
            {
                return; // let the player settle in first
            }

            recovered = true;
            try
            {
                var path = HomeFile();
                if (!File.Exists(path))
                {
                    return;
                }

                var f = File.ReadAllText(path).Trim().Split(' ');
                File.Delete(path);
                var c = CultureInfo.InvariantCulture;
                me.IsGodMode.Value = f[6] == "1";
                me.TeleportToPosition(new Vector3(float.Parse(f[0], c), float.Parse(f[1], c), float.Parse(f[2], c)), false, new Vector3(float.Parse(f[3], c), float.Parse(f[4], c), float.Parse(f[5], c)));
                GameManager.ShowTooltip(me, "The survey flight was cut short: you are back where it began.");
                Tbm.Log.Out($"Survey flight cut short: the player is sent back to where it began");
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not send the player home after a survey flight: {e.Message}");
            }
        }

        /// <summary>The map menu's CANCEL SURVEY: the same as Backspace.</summary>
        public static void Cancel()
        {
            if (SurveySwarm.Active)
            {
                SurveySwarm.Stop("Survey cancelled");
                return;
            }

            if (flying)
            {
                Land("Survey flight cancelled", false, true); // a gyrocopter flies home and lands (it used to be released to fly straight on)
            }
        }

        private static void Land(string why, bool complete, bool goHome = false)
        {
            flying = false;
            var byGyroFlight = ByGyro;
            if (ByGyro)
            {
                ByGyro = false;
                Survey.ReadUpTo(along + 8, 1e9);
                var result = Survey.Finish(plan);
                if (!complete)
                {
                    result += " What was read stays in the survey.";
                }

                if (observer != null)
                {
                    GameManager.Instance.RemoveChunkObserver(observer);
                    observer = null;
                }

                string next;
                if ((complete || goHome) && GyroAuto.Active)
                {
                    Runway.RunwayInfo to;
                    var airport = Runway.Airport(AirportMarks.Departed, base_.x, base_.z, player.position.x, player.position.z, out to);
                    var r = to.Heading * Mathf.Deg2Rad;
                    var homeX = airport ? to.X + Mathf.Sin(r) * to.Length / 2f : base_.x;
                    var homeZ = airport ? to.Z + Mathf.Cos(r) * to.Length / 2f : base_.z;
                    GyroAuto.ReturnAndLand(homeX, homeZ);
                    if (airport)
                    {
                        GyroAuto.LandOn(to.X, to.Z);
                    }

                    Tbm.Log.Out($"Flying back to {(airport ? to.Label : "where it began")} ({homeX:0} {homeZ:0}); began at {base_.x:0} {base_.z:0}, departed strip {AirportMarks.Departed}");
                    if (byGyroFlight && GameManager.Instance.World != null)
                    {
                        Raise(TopOnLeg(GameManager.Instance.World, player.position.x, player.position.z, homeX, homeZ), "the way home");
                        GyroAuto.HoldLevelHome(CruiseFloor);
                    }
                    next = airport ? "Flying back to " + to.Label + " to land." : "Flying back to where it began to land.";
                }
                else
                {
                    GyroAuto.Release();
                    next = GyroAuto.Active ? "The autopilot holds its heading: land key or P." : "";
                }

                GameManager.ShowTooltip(player, why + ". " + result + " " + next);
                Tbm.Log.Out($"{why}");
                return;
            }

            if (ByDrone)
            {
                ByDrone = false;
                Survey.ReadUpTo(along + 8, 1e9);
                var summary = Survey.Finish(plan);
                if (!complete)
                {
                    summary += " What was read stays in the survey.";
                }

                // home while its chunks are still loaded: the game brings a following drone to its owner from beyond 32 m (and recovers one that was left unloaded)
                string home;
                if (Tbm.Joined)
                {
                    RemoteDrone.End(craftId);
                    home = "Your drone is coming home.";
                }
                else
                {
                    home = DroneLane.Home(player);
                }

                if (observer != null)
                {
                    GameManager.Instance.RemoveChunkObserver(observer);
                    observer = null;
                }

                GameManager.ShowTooltip(player, why + ". " + summary + " " + home);
                Tbm.Log.Out($"{why}");
                return;
            }

            UnlimitCamera();
            Survey.ReadUpTo(along + 8, 1e9); // what the reading was behind with, before it is counted
            var text = Survey.Finish(plan);
            if (!complete)
            {
                text += " What was read stays in the survey.";
            }

            player.IsGodMode.Value = wasGod;
            player.TeleportToPosition(homePos, false, homeRot);
            Forget();
            GameManager.ShowTooltip(player, why + ". " + text);
            Tbm.Log.Out($"{why}");
        }
    }
}

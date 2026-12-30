using System;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// One drone flying and reading one piece of a survey (slice 3 of Documentation/FleetRefactor.md): the flight of <see cref="SurveyFlight"/> by drone, with its own reader in place of the
    /// survey's single one. The pieces are made and handed out by <see cref="SurveySwarm"/>; a piece whose drone is lost goes to another drone with its reader as it was.
    /// </summary>
    public sealed class SurveyJob : DroneJob
    {
        private readonly Survey.Reader reader;
        private ChunkManager.ChunkObserver observer;
        private int droneId;
        private bool joined; // the drone is the server's: it is flown there
        private DroneAvoid avoid;
        private Cruise cruise;
        private double along;
        private float waiting, waitedTotal, boost, checkAt, started, nextLog;
        private Vector3 checkedFrom;
        private const float StuckAfter = 45f; // seconds behind its path point without moving sideways
        private float movedAt;
        private Vector3 movedFrom;
        private int lastCx = int.MinValue, lastCz = int.MinValue;

        /// <summary>The piece was read to its end (the job did not just stop).</summary>
        public bool Completed { get; private set; }

        /// <summary>The job stopped because its drone stayed where it was: the swarm does not send that one again.</summary>
        public bool Stuck { get; private set; }

        internal Survey.Reader Reader { get { return reader; } }

        internal SurveyJob(EntityPlayerLocal who, EntityDrone drone, Survey.Reader piece)
        {
            Owner = who;
            Drone = drone;
            reader = piece;
        }

        public override string Kind { get { return "survey"; } }

        public override string Status
        {
            get
            {
                int left, missing;
                reader.Progress(out left, out missing);
                return "survey piece, " + left + " chunks to read (" + missing + " waiting to load)";
            }
        }

        public override string Start()
        {
            droneId = Drone.entityId;
            joined = Tbm.Joined;
            if (joined)
            {
                RemoteDrone.Begin(Drone);
            }
            else
            {
                Drone.SentryMode(); // order Stay: the game does not pull it back to its owner
                Drone.SpeedFlying = Mathf.Min(SurveyDrone.Current.Speed, 14f);
                observer = GameManager.Instance.AddChunkObserver(Drone.position, false, (int)SurveyFlight.DroneView, -1);
            }

            avoid = new DroneAvoid();
            cruise = new Cruise();
            along = 0;
            waiting = waitedTotal = boost = 0f;
            checkedFrom = Drone.position;
            checkAt = Time.time + 1f;
            started = Time.time;
            nextLog = Time.time + 30f;
            Link.Reset();
            Tbm.Log.Out($"Survey piece: drone {Drone.entityId} takes a piece of {Survey.PlanName}, to {reader.LastAlong:0} m along the path, from {Drone.position}");
            return null;
        }

        protected override void OnStop(string why)
        {
            if (observer != null)
            {
                GameManager.Instance.RemoveChunkObserver(observer);
                observer = null;
            }

            if (joined)
            {
                if (!Completed)
                {
                    reader.ReadUpTo(along + 8, 500);
                }

                RemoteDrone.End(droneId);
            }
            else if (Drone != null && !Drone.IsDead() && Drone.GetState() != EntityDrone.State.Shutdown)
            {
                if (!Completed)
                {
                    reader.ReadUpTo(along + 8, 500); // what it was behind with
                }

                DroneLane.Release(Drone);
                Drone.FollowMode(); // the game brings a following drone to its owner from beyond 32 m
            }

            Tbm.Log.Out($"Survey piece ended ({why}): drone {droneId}, {(Completed ? "read to its end" : "not finished")}, {Time.time - started:0} s, held up {waitedTotal:0} s");
        }

        public override void Tick()
        {
            var world = GameManager.Instance.World;
            var lost = joined ? RemoteDrone.Gone(droneId) : Drone == null || Drone.IsDead() || Drone.GetState() == EntityDrone.State.Shutdown;
            if (world == null || lost || Owner == null || Owner.IsDead())
            {
                Stop("the drone is lost or shut down");
                return;
            }

            var craft = Drone;
            var pos = joined ? RemoteDrone.Position(droneId) : craft.position;
            if (!joined)
            {
                observer.SetPosition(pos);
                DroneLane.Reveal((EntityPlayerLocal)Owner, world, pos, ref lastCx, ref lastCz);
            }

            if (Link.Lost(pos))
            {
                movedAt = 0f; // hovering on purpose
                if (joined)
                {
                    RemoteDrone.Fly(droneId, reader.Path, along, 0f, true);
                }
                else
                {
                    craft.SentryPos = pos; // no radio link: it hovers where it is
                }

                return;
            }

            var d = SurveyDrone.Current;
            var speed = Mathf.Min(d.Speed, 14f);
            var front = reader.Front;
            if (front != double.MaxValue && front - along > 100)
            {
                along = front - 30; // ground already surveyed is not flown again: on to the next chunk still to read
                waiting = 0f;
            }

            double x, z, tx, tz;
            reader.Path.PathPoint(along, out x, out z);
            var near = new Vector2(pos.x - (float)x, pos.z - (float)z).magnitude < SurveyFlight.Leash;
            reader.Path.PathPoint(along + d.LookAhead, out tx, out tz);
            var loaded = joined || along + d.LookAhead >= reader.Path.PathLength || world.GetChunkFromWorldPos(new Vector3i((int)tx, 64, (int)tz)) != null;
            var caughtUp = along - front < SurveyFlight.Lag;

            // behind its path point it should be flying there, whatever the chunks and the reading are doing
            if (near || movedAt == 0f || new Vector2(pos.x - movedFrom.x, pos.z - movedFrom.z).magnitude > 5f)
            {
                movedFrom = pos;
                movedAt = Time.time;
            }
            else if (Time.time - movedAt > StuckAfter)
            {
                Stuck = true;
                Stop("the drone is not moving");
                return;
            }

            if (near && (loaded || waiting > SurveyFlight.PatientFor) && caughtUp)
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
                nextLog = Time.time + 30f;
                int left, missing;
                reader.Progress(out left, out missing);
                Tbm.Log.Out($"Survey piece: drone {droneId} at {along:0} of {reader.LastAlong:0} m along, {left} chunks to read ({missing} waiting to load), held up {waitedTotal:0} s, {new Vector2(pos.x - (float)x, pos.z - (float)z).magnitude:0} m from its path point, height {pos.y:0}");
            }

            reader.ReadUpTo(along + 8, SurveySwarm.BudgetEach);
            if (joined)
            {
                RemoteDrone.Fly(droneId, reader.Path, along, speed, false);
                Finish();
                return;
            }

            // steer at the path ahead, at a height over the ground there (as the single drone flight does)
            reader.Path.PathPoint(along + 8, out tx, out tz);
            var y = pos.y;
            if (world.GetChunkFromWorldPos(new Vector3i((int)tx, 64, (int)tz)) != null)
            {
                var required = -1f;
                if (cruise.Due())
                {
                    var top = DroneAvoid.Top(world, pos.x, pos.z);
                    for (var k = -Cruise.Behind; k <= Cruise.Ahead; k += Cruise.Step)
                    {
                        double sx, sz;
                        reader.Path.PathPoint(Math.Max(0.0, along + k), out sx, out sz);
                        top = Mathf.Max(top, DroneAvoid.Top(world, (float)sx, (float)sz));
                    }

                    required = top;
                }

                y = cruise.Update(required, DroneLane.Clearance) + boost;
            }

            var left2 = reader.Front != double.MaxValue;
            if (Time.time >= checkAt)
            {
                var moved = (pos - checkedFrom).magnitude;
                var wanted = loaded && caughtUp && left2;
                boost = wanted && moved < speed * 0.25f ? Mathf.Min(boost + 6f, 40f) : Mathf.Max(0f, boost - 2f);
                checkedFrom = pos;
                checkAt = Time.time + 1f;
            }

            var step = new Vector3((float)tx, y, (float)tz) - pos;
            if (step.magnitude > SurveyFlight.Reach)
            {
                step = step.normalized * SurveyFlight.Reach;
            }

            craft.SentryPos = avoid.Steer(craft, Fleet.Apart(craft, pos + step), near && loaded && caughtUp && left2);
            craft.currentSpeedFlying = speed;

            Finish();
        }

        private void Finish()
        {
            if (reader.Front == double.MaxValue && !reader.Awaiting)
            {
                reader.ReadUpTo(along + 8, 1e9); // what the reading was behind with, before it is counted
                Completed = true;
                Stop("piece done");
            }
        }
    }
}

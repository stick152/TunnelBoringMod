using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// One job flown by one drone (slice 1 of Documentation/FleetRefactor.md). A job owns everything its flight needs (chunk observer, avoidance, cruise height,
    /// radio link state), so several jobs can run at once on several drones. <see cref="Fleet.Assign"/> starts one, <see cref="Fleet.Tick"/> ticks them all.
    /// </summary>
    public abstract class DroneJob
    {
        public EntityDrone Drone { get; protected set; }
        public EntityPlayer Owner { get; protected set; }
        public bool Finished { get; private set; }

        /// <summary>The job does not fly before this time: drones that start together from one spot leave a second apart (see <see cref="Fleet.Assign"/>).</summary>
        internal float StartAt;

        /// <summary>A short word for the job ("lane").</summary>
        public abstract string Kind { get; }

        /// <summary>One line of what it is doing now, for the status lists.</summary>
        public virtual string Status { get { return Kind; } }

        internal readonly LinkState Link = new LinkState();

        private float holdUntil;

        /// <summary>
        /// A drone just loaded from the save still carries an order to follow that the game applies a moment later, over the job's own Sentry order, and the job would then never fly.
        /// For a job's first half minute the drone is put back on station when that happens.
        /// </summary>
        internal void KeepOnStation()
        {
            if (holdUntil == 0f)
            {
                holdUntil = Time.time + 30f;
            }

            if (Time.time > holdUntil || Drone == null)
            {
                return;
            }

            var state = Drone.GetState();
            if (state == EntityDrone.State.Idle || state == EntityDrone.State.Follow)
            {
                var speed = Drone.SpeedFlying;
                Drone.transitionState = EntityDrone.State.None;
                Drone.SentryMode();
                Drone.SpeedFlying = speed;
                Tbm.Log.Out($"Drone {Drone.entityId}: back on station for its {Kind} job (it was {state})");
            }
        }

        /// <summary>Sets the flight up. Returns null, or the reason it cannot start.</summary>
        public abstract string Start();

        public abstract void Tick();

        /// <summary>Ends the job (once). Releases what it holds.</summary>
        public void Stop(string why)
        {
            if (Finished)
            {
                return;
            }

            Finished = true;
            OnStop(why);
        }

        protected abstract void OnStop(string why);
    }
}

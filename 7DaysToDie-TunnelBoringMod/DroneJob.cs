using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// One job flown by one drone (slice 1 of Documentation/FleetRefactor.md). A job owns everything its flight needs (chunk observer, avoidance, cruise height,
    /// radio link state), so several jobs can run at once on several drones. <see cref="Fleet.Assign"/> starts one, <see cref="Fleet.Tick"/> ticks them all.
    /// </summary>
    public abstract class DroneJob
    {
        public EntityDrone Drone { get; protected set; }
        public EntityPlayerLocal Owner { get; protected set; }
        public bool Finished { get; private set; }

        /// <summary>The job does not fly before this time: drones that start together from one spot leave a second apart (see <see cref="Fleet.Assign"/>).</summary>
        internal float StartAt;

        /// <summary>A short word for the job ("lane").</summary>
        public abstract string Kind { get; }

        /// <summary>One line of what it is doing now, for the status lists.</summary>
        public virtual string Status { get { return Kind; } }

        internal readonly LinkState Link = new LinkState();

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

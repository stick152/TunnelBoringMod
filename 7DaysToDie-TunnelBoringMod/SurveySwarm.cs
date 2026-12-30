using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A survey read by several drones at once (slice 3 of Documentation/FleetRefactor.md). The chunks still to read (what the shared survey does not hold yet) are cut into pieces, one per
    /// drone that is worth sending (<see cref="Survey.Split"/>); each drone flies and reads its piece (<see cref="SurveyJob"/>); a piece whose drone is lost goes to the nearest free drone;
    /// the survey is closed once, when every piece is done.
    /// </summary>
    internal static class SurveySwarm
    {
        /// <summary>The fewest chunks worth a drone's trip: a piece is never halved below this.</summary>
        public const int MinChunks = 40;

        private sealed class Piece
        {
            public Survey.Reader Reader;
            public SurveyJob Job;
            public bool Done;
        }

        private static readonly List<Piece> pieces = new List<Piece>();
        private static readonly HashSet<int> stuck = new HashSet<int>(); // drones that would not move on this survey
        private static Plan plan;
        private static EntityPlayerLocal owner;
        private static float started, nextLog;

        public static bool Active { get; private set; }

        /// <summary>The path of each unfinished piece and how far along it its reading is (for the maps).</summary>
        public static List<KeyValuePair<ISurveyArea, double>> Paths()
        {
            var list = new List<KeyValuePair<ISurveyArea, double>>();
            foreach (var p in pieces)
            {
                if (!p.Done && p.Job != null && !p.Job.Finished)
                {
                    var front = p.Reader.Front;
                    list.Add(new KeyValuePair<ISurveyArea, double>(p.Reader.Path, front == double.MaxValue ? p.Reader.Path.PathLength : front));
                }
            }

            return list;
        }

        /// <summary>Whether the SURVEY button should send the swarm: the player's drones fly it, none is picked by hand, and one is free.</summary>
        public static bool Wanted(EntityPlayerLocal who)
        {
            return who != null && SurveyFlight.Drone && !SurveyFlight.Gyro && Survey.SwarmDrones != 1 && FreeDrones(who).Count > 0; // a picked drone no longer forces a solo flight: it leads the swarm. Only "1 drone" flies alone
        }

        /// <summary>The drones now reading, for the Drones app and the map.</summary>
        public static int Reading
        {
            get
            {
                return Paths().Count;
            }
        }

        /// <summary>The reading time a frame is shared between the drones that are reading.</summary>
        public static double BudgetEach
        {
            get
            {
                var n = 0;
                foreach (var p in pieces)
                {
                    if (p.Job != null && !p.Job.Finished)
                    {
                        n++;
                    }
                }

                return SurveyFlight.Budget / Mathf.Max(1, n);
            }
        }

        /// <summary>How many drones of this player may read one survey. All of them for now, since the drones need nothing; this is the one place the survey module will limit it.</summary>
        public static int DronesAllowed(EntityPlayerLocal who)
        {
            return Fleet.MaxDrones;
        }

        internal static List<EntityDrone> FreeDrones(EntityPlayer who)
        {
            var list = new List<EntityDrone>();
            foreach (var f in Fleet.List(who))
            {
                var d = f.Entity as EntityDrone;
                if (!f.IsGyro && d != null && Fleet.JobOf(d.entityId) == null && !RemoteDrone.Piloted(d.entityId) && WorksiteNet.JobStatus(d.entityId) == null)
                {
                    list.Add(d);
                }
            }

            return list;
        }

        public static string Start(EntityPlayerLocal who, Plan p, int tier, int most)
        {
            if (Active || SurveyFlight.Flying)
            {
                return "A survey is already under way (tbm drone stop).";
            }

            var free = FreeDrones(who);
            if (free.Count == 0)
            {
                return "No drone of yours is free to fly a survey.";
            }

            free.Sort((a, b) => (a.position - who.position).sqrMagnitude.CompareTo((b.position - who.position).sqrMagnitude));
            var lead = free.Find(d => d.entityId == Fleet.Selected); // the picked drone takes the first piece (the path begins at its end)
            if (lead != null)
            {
                free.Remove(lead);
                free.Insert(0, lead);
            }

            var failed = Survey.Begin(p, tier, free[0].position); // the path begins at the end nearer the first drone
            if (failed != null)
            {
                return failed;
            }

            var asked = most <= 0 ? 8 : most;
            var allowed = Mathf.Min(Mathf.Min(asked, DronesAllowed(who)), free.Count);
            var readers = Survey.Split(allowed, MinChunks);
            plan = p;
            owner = who;
            pieces.Clear();
            stuck.Clear();
            if (readers.Count == 0)
            {
                return Survey.Finish(p) + " Nothing was left to read.";
            }

            foreach (var r in readers)
            {
                pieces.Add(new Piece { Reader = r });
            }

            // each piece goes to the free drone nearest its first chunk, nearest pair first
            var open = new List<Piece>(pieces);
            while (open.Count > 0 && free.Count > 0)
            {
                Piece bestPiece = null;
                EntityDrone bestDrone = null;
                var bestDist = float.MaxValue;
                foreach (var piece in open)
                {
                    double x, z;
                    piece.Reader.Path.PathPoint(piece.Reader.Items[0].Along, out x, out z);
                    foreach (var d in free)
                    {
                        var dist = new Vector2(d.position.x - (float)x, d.position.z - (float)z).magnitude;
                        if (dist < bestDist)
                        {
                            bestDist = dist;
                            bestPiece = piece;
                            bestDrone = d;
                        }
                    }
                }

                open.Remove(bestPiece);
                free.Remove(bestDrone);
                Claim(bestPiece, bestDrone);
            }

            Active = true;
            started = Time.time;
            nextLog = Time.time + 30f;
            var chunks = 0;
            foreach (var piece in pieces)
            {
                chunks += piece.Reader.Items.Count;
            }

            Tbm.Log.Out($"Survey swarm of {p.Name}: {chunks} chunks to read in {pieces.Count} pieces (lanes beginning on the near side), {allowed} drones allowed ({LimitText(asked, DronesAllowed(who), free.Count, Fleet.List(who).FindAll(f => !f.IsGyro).Count)}), path {Survey.PathLength:0} m");
            return null;
        }

        /// <summary>Which limit set the number of drones: the swarm setting, the Drones allowed setting, or the drones that are free (the rest have a job).</summary>
        private static string LimitText(int asked, int allowedSetting, int free, int owned)
        {
            var n = Mathf.Min(Mathf.Min(asked, allowedSetting), free);
            var why = new List<string>();
            if (asked == n)
            {
                why.Add("the swarm setting is " + (asked == 8 && Survey.SwarmDrones <= 0 ? "every free drone" : asked.ToString()));
            }

            if (allowedSetting == n)
            {
                why.Add("Drones allowed is " + allowedSetting);
            }

            if (free == n)
            {
                why.Add("only " + free + " of " + owned + " drones are free");
            }

            return "limit: " + string.Join(", ", why.ToArray());
        }

        private static void Claim(Piece piece, EntityDrone drone)
        {
            var job = new SurveyJob(owner, drone, piece.Reader);
            var why = Fleet.Assign(job);
            if (why != null)
            {
                Tbm.Log.Out($"Survey swarm: drone {drone.entityId} could not take a piece: {why}");
                return;
            }

            piece.Job = job;
        }

        public static void Stop(string why)
        {
            if (!Active)
            {
                return;
            }

            foreach (var p in pieces)
            {
                if (p.Job != null)
                {
                    p.Job.Stop(why);
                }
            }

            Close(why, false);
        }

        private static void Close(string why, bool complete)
        {
            Active = false;
            var text = Survey.Finish(plan);
            pieces.Clear();
            GameManager.ShowTooltip(owner, why + ". " + text + (complete ? "" : " What was read stays in the survey."));
            Tbm.Log.Out($"Survey swarm ended ({why}) after {Time.time - started:0} s");
        }

        /// <summary>Every frame, from <see cref="Fleet.Tick"/>.</summary>
        public static void Tick()
        {
            if (!Active)
            {
                return;
            }

            if (owner == null || owner.IsDead() || GameManager.Instance.World == null)
            {
                Active = false;
                pieces.Clear();
                return;
            }

            if (TbmKey.BackspacePressed())
            {
                Stop("Survey cancelled");
                return;
            }

            var all = true;
            foreach (var p in pieces)
            {
                if (p.Done)
                {
                    continue;
                }

                if (p.Job != null && p.Job.Finished)
                {
                    if (p.Job.Completed)
                    {
                        p.Done = true;
                        continue;
                    }

                    if (p.Job.Stuck && stuck.Add(p.Job.Drone.entityId))
                    {
                        GameManager.ShowTooltip(owner, "A survey drone stopped moving. It is being brought back to you; another will take its lane.");
                        DroneLane.Fetch(owner, p.Job.Drone.entityId);
                    }

                    p.Job = null; // its drone was lost or stuck: the piece waits for another, with its reader as it was
                }

                all = false;
                if (p.Job == null)
                {
                    var free = FreeDrones(owner);
                    free.RemoveAll(d => stuck.Contains(d.entityId));
                    if (free.Count > 0)
                    {
                        double x, z;
                        p.Reader.Path.PathPoint(p.Reader.Front == double.MaxValue ? 0 : p.Reader.Front, out x, out z);
                        EntityDrone best = null;
                        foreach (var d in free)
                        {
                            if (best == null || new Vector2(d.position.x - (float)x, d.position.z - (float)z).sqrMagnitude < new Vector2(best.position.x - (float)x, best.position.z - (float)z).sqrMagnitude)
                            {
                                best = d;
                            }
                        }

                        Tbm.Log.Out($"Survey swarm: drone {best.entityId} takes over a piece left by a lost or stuck drone");
                        Claim(p, best);
                    }
                }
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 30f;
                Survey.Checkpoint();
                var done = 0;
                foreach (var p in pieces)
                {
                    if (p.Done)
                    {
                        done++;
                    }
                }

                Tbm.Log.Out($"Survey swarm: {done} of {pieces.Count} pieces done after {(Time.time - started) / 60f:0.0} min");
            }

            if (all)
            {
                Close("Survey complete", true);
            }
            else if (stuck.Count > 0 && pieces.TrueForAll(p => p.Done || p.Job == null))
            {
                Stop("A drone stopped moving and no other is free to take its lane"); // nothing is flying, and nothing is left to send
            }
        }
    }
}

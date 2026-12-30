using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Worksite jobs survive a reload. While the world runs, the staked worksite and each drone's worksite job (clearing or building, on which section) are kept in <c>TunnelBoringMod.worksitejobs.txt</c> in the save folder.
    /// After the next load the worksite is staked again, the sections' chunks are loaded, and each drone that is found gets its job back. Nothing about progress is kept: the stages are measured from the world again.
    /// </summary>
    internal static partial class Worksites
    {
        private sealed class Resuming
        {
            public int Drone, Section = -1, Only = -1;
            public bool Build, Auto, Attached;
        }

        private static string[] resumeSite;
        private static readonly List<Resuming> resumeJobs = new List<Resuming>();
        private static float resumeFrom, resumeSaveAt;
        private static string resumeSaved = "";
        private const float ResumeGiveUp = 300f;   // seconds the drones have to turn up (they may be far away until the area loads)

        private static string ResumePath()
        {
            return Path.Combine(Tbm.SaveDir, "TunnelBoringMod.worksitejobs.txt");
        }

        private static string Num(string s)
        {
            return s.Replace('|', '/');
        }

        /// <summary>The text that would be saved now, or null when there is nothing to come back to (no worksite, or no drone working one).</summary>
        private static string ResumeText()
        {
            if (current == null || current.Src == null)
            {
                return null;
            }

            var sb = new StringBuilder();
            sb.Append("site|").Append(string.Join("|", current.Src)).Append('\n');
            var n = 0;
            foreach (var j in Fleet.Jobs())
            {
                var sec = SectionOf(j);
                if (sec == null || j.Drone == null)
                {
                    continue;
                }

                var lj = j as LumberJob;
                var sj = j as SiteJob;
                var only = sj != null && sj.Only != null ? sj.Only.Index : -1;
                sb.Append("job|").Append(j.Drone.entityId).Append('|').Append(sj != null ? "build" : "lumber").Append('|').Append(sec.Index).Append('|')
                    .Append(lj != null && lj.Auto ? 1 : 0).Append('|').Append(only).Append('\n');
                n++;
            }

            foreach (var r in resumeJobs)   // drones whose owner is away
            {
                sb.Append("job|").Append(r.Drone).Append('|').Append(r.Build ? "build" : "lumber").Append('|').Append(r.Section).Append('|').Append(r.Auto ? 1 : 0).Append('|').Append(r.Only).Append('\n');
                n++;
            }

            // a server's worksite stays staked with no drone on it: it is everyone's, and whoever comes back finds it
            return n == 0 && !GameManager.IsDedicatedServer ? null : sb.ToString();
        }

        private static void SaveResume()
        {
            try
            {
                var text = ResumeText() ?? "";
                if (text == resumeSaved)
                {
                    return;
                }

                resumeSaved = text;
                var path = ResumePath();
                if (text.Length == 0)
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
                else
                {
                    File.WriteAllText(path, text);
                }
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Worksite resume file: " + ex.Message);
            }
        }

        private static void ForgetResume()
        {
            resumeSite = null;
            resumeJobs.Clear();
            resumeSaved = "";
            try
            {
                var path = ResumePath();
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (System.Exception ex)
            {
                Tbm.Log.Warning("Worksite resume file: " + ex.Message);
            }
        }

        /// <summary>A save has been loaded: read what was being worked when it was left.</summary>
        internal static void WorldLoaded()
        {
            resumeSite = null;
            resumeJobs.Clear();
            resumeSaved = "";
            if (Tbm.Joined)
            {
                return; // the worksite is the server's
            }

            try
            {
                var path = ResumePath();
                if (!File.Exists(path))
                {
                    return;
                }

                foreach (var line in File.ReadAllLines(path))
                {
                    var p = line.Split('|');
                    int d, s, o, a;
                    if (p[0] == "site" && (p.Length == 8 || p.Length == 9))
                    {
                        resumeSite = new string[p.Length - 1];
                        System.Array.Copy(p, 1, resumeSite, 0, p.Length - 1);
                    }
                    else if (p[0] == "job" && p.Length == 6 && int.TryParse(p[1], out d) && int.TryParse(p[3], out s) && int.TryParse(p[4], out a) && int.TryParse(p[5], out o))
                    {
                        resumeJobs.Add(new Resuming { Drone = d, Build = p[2] == "build", Section = s, Auto = a == 1, Only = o });
                    }
                }

                if (resumeSite == null || resumeJobs.Count == 0 && !GameManager.IsDedicatedServer)
                {
                    resumeSite = null;
                    resumeJobs.Clear();
                    return;
                }

                resumeFrom = Time.time;
                Tbm.Log.Out($"Worksite resume: {resumeSite[1]} with {resumeJobs.Count} drone jobs to pick up again");
            }
            catch (System.Exception ex)
            {
                resumeSite = null;
                resumeJobs.Clear();
                Tbm.Log.Warning("Worksite resume file: " + ex.Message);
            }
        }

        /// <summary>The world is closing: keep what the drones were doing, then put everything away.</summary>
        internal static void WorldGone()
        {
            if (resumeSite == null)
            {
                SaveResume();
            }

            Teardown("stopped, the world is closing");
            resumeSite = null;
            resumeJobs.Clear();
            resumeSaved = "";
        }

        /// <summary>A worksite drone's owner has left: pick the job up again when the drone is back.</summary>
        internal static void OwnerLeft(DroneJob j)
        {
            var sec = SectionOf(j);
            if (sec == null || ReferenceEquals(j.Drone, null))
            {
                return;
            }

            var lj = j as LumberJob;
            var sj = j as SiteJob;
            resumeFrom = Time.time;
            resumeJobs.Add(new Resuming { Drone = j.Drone.entityId, Build = sj != null, Section = sec.Index, Auto = lj != null && lj.Auto, Only = sj != null && sj.Only != null ? sj.Only.Index : -1, Attached = true });
        }

        private static void Resume()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || !GameManager.IsDedicatedServer && world.GetPrimaryPlayer() == null)
            {
                return;
            }

            if (!GameManager.IsDedicatedServer && Time.time - resumeFrom > ResumeGiveUp)
            {
                Tbm.Log.Out($"Worksite resume: gave up on {resumeJobs.Count} drone jobs (the drones did not turn up)");
                resumeSite = null;
                resumeJobs.Clear();
                ReleaseObservers();
                return;
            }

            if (current == null)
            {
                if (resumeSite == null)
                {
                    resumeJobs.Clear();
                    return;
                }

                var pending = new List<Resuming>(resumeJobs);   // staking clears what was pending for an earlier site
                float sx, sz, ex, ez, w;
                var ci = CultureInfo.InvariantCulture;
                if (!float.TryParse(resumeSite[2], NumberStyles.Float, ci, out sx) || !float.TryParse(resumeSite[3], NumberStyles.Float, ci, out sz)
                    || !float.TryParse(resumeSite[4], NumberStyles.Float, ci, out ex) || !float.TryParse(resumeSite[5], NumberStyles.Float, ci, out ez) || !float.TryParse(resumeSite[6], NumberStyles.Float, ci, out w))
                {
                    resumeSite = null;
                    resumeJobs.Clear();
                    return;
                }

                string said;
                var tunnel = resumeSite.Length > 7 && resumeSite[7].StartsWith(TunnelMark);
                if (resumeSite.Length > 7)
                {
                    var pts = new List<RoadPoint> { new RoadPoint(sx, 0, sz) };
                    foreach (var vt in (tunnel ? resumeSite[7].Substring(TunnelMark.Length) : resumeSite[7]).Split('~')[0].Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                    {
                        var xz = vt.Split(',');
                        float vx, vz;
                        if (xz.Length == 2 && float.TryParse(xz[0], NumberStyles.Float, ci, out vx) && float.TryParse(xz[1], NumberStyles.Float, ci, out vz))
                        {
                            pts.Add(new RoadPoint(vx, 0, vz));
                        }
                    }

                    pts.Add(new RoadPoint(ex, 0, ez));
                    said = tunnel ? ShowTunnel(resumeSite[0], resumeSite[1], pts, resumeSite[7].Substring(TunnelMark.Length)) : ShowRoad(resumeSite[0], resumeSite[1], pts, w, resumeSite[7]);
                }
                else
                {
                    said = Show(resumeSite[0], resumeSite[1], sx, sz, ex, ez, w);
                }

                Camp.Cancel();   // a reload is not a new stake: no camp goes up, and the base crate stays the one the player set

                if (current == null)
                {
                    Tbm.Log.Out("Worksite resume: could not stake it again: " + said);
                    resumeSite = null;
                    resumeJobs.Clear();
                    return;
                }

                resumeJobs.Clear();
                resumeJobs.AddRange(pending);
                resumeSite = null;
                return;
            }

            for (var i = resumeJobs.Count - 1; i >= 0; i--)
            {
                var r = resumeJobs[i];
                if (r.Section < 0 || r.Section >= current.Sections.Count)
                {
                    resumeJobs.RemoveAt(i);
                    continue;
                }

                var sec = current.Sections[r.Section];
                if (!r.Attached)
                {
                    r.Attached = true;
                    Attach(sec);   // loads the section's chunks, which brings the drone's own chunk in
                }

                var drone = world.GetEntity(r.Drone) as EntityDrone;
                if (drone == null || drone.IsDead())
                {
                    continue;
                }

                if (Fleet.JobOf(drone.entityId) != null)
                {
                    resumeJobs.RemoveAt(i);
                    continue;
                }

                EntityPlayer owner = null;
                foreach (var p in world.Players.list)
                {
                    if (drone.belongsToPlayerId(p.entityId))
                    {
                        owner = p;
                    }
                }

                if (owner == null || owner.IsDead())
                {
                    continue;
                }

                if (sec.Observer == null)
                {
                    Attach(sec);
                }

                if (r.Build && !sec.ClearDone)
                {
                    continue;   // a builder needs its section's trees read as clear first
                }

                var job = r.Build ? (DroneJob)new SiteJob(owner, drone, r.Only >= 0 && r.Only < current.Sections.Count ? current.Sections[r.Only] : null) : new LumberJob(owner, drone, sec, r.Auto);
                var why = Fleet.Assign(job);
                Tbm.Log.Out(why == null ? $"Worksite resume: drone {r.Drone} is back to {(r.Build ? "building" : "clearing")} section {r.Section + 1}" : $"Worksite resume: drone {r.Drone} could not go back to work: {why}");
                resumeJobs.RemoveAt(i);
            }

            if (resumeJobs.Count == 0)
            {
                resumeSite = null;
                ReleaseObservers();
            }
        }

        /// <summary>Drops the chunk observers of sections that no job works (the resume held them to load the drones).</summary>
        private static void ReleaseObservers()
        {
            if (current == null)
            {
                return;
            }

            foreach (var s in current.Sections)
            {
                if (!HasJob(s))
                {
                    DropObserver(s);
                }
            }
        }
    }
}

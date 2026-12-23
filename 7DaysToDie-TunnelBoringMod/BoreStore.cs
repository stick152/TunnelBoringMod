using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>
    /// Saves running jobs and a short event log to our own file in the save-game dir (a custom TileEntity is not
    /// practical). Format: one line per record: "next=N", "event\t text", "job\t key=value\t key=value ...".
    /// </summary>
    public static class BoreStore
    {
        private const string FileName = "TunnelBoringMod.jobs.txt";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static string FilePath
        {
            get { return Path.Combine(GameIO.GetSaveGameDir(), FileName); }
        }

        public static void Save(IEnumerable<BoreJob> jobs, int nextId, IEnumerable<string> events)
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("next=").Append(nextId.ToString(Inv)).Append('\n');
                foreach (var e in events)
                {
                    sb.Append("event\t").Append(e.Replace('\t', ' ').Replace('\n', ' ')).Append('\n');
                }

                foreach (var j in jobs)
                {
                    var w = j.Walker;
                    sb.Append("job");
                    Field(sb, "id", j.Id);
                    Field(sb, "owner", j.OwnerEntityId);
                    Field(sb, "pos", j.ConsolePos.x + "," + j.ConsolePos.y + "," + j.ConsolePos.z);
                    Field(sb, "prog", j.Program.ToString());
                    Field(sb, "steps", j.Steps);
                    Field(sb, "prev", j.HasPrevStamp ? 1 : 0);
                    Field(sb, "pending", j.Pending.HasValue ? j.Pending.Value.X + "," + j.Pending.Value.Y + "," + j.Pending.Value.Z : "");
                    Field(sb, "seg", w.SegIndex);
                    Field(sb, "segp", w.SegProgress.ToString("R", Inv));
                    Field(sb, "x", w.X.ToString("R", Inv));
                    Field(sb, "y", w.Y.ToString("R", Inv));
                    Field(sb, "z", w.Z.ToString("R", Inv));
                    Field(sb, "yaw", w.Yaw.ToString("R", Inv));
                    Field(sb, "pitch", w.Pitch.ToString("R", Inv));
                    Field(sb, "cur", w.Current.X + "," + w.Current.Y + "," + w.Current.Z);
                    Field(sb, "walked", w.CellsWalked);
                    Field(sb, "started", w.SegmentStarted ? 1 : 0);
                    Field(sb, "done", w.Done ? 1 : 0);
                    Field(sb, "pman", j.PendingManhole ? 1 : 0);
                    Field(sb, "pdown", j.PendingDown ? 1 : 0);
                    Field(sb, "mface", j.ManholeFace);
                    Field(sb, "slo", j.ShaftLo);
                    Field(sb, "shi", j.ShaftHi);
                    Field(sb, "capy", j.ShaftCapY);
                    Field(sb, "capst", j.CapStage);
                    Field(sb, "parent", j.ParentId);
                    Field(sb, "carrier", j.CarrierId);
                    if (j.MachineEntityId != 0)
                    {
                        Field(sb, "mach", j.MachineEntityId);
                        Field(sb, "homex", j.HomePos.x);
                        Field(sb, "homey", j.HomePos.y);
                        Field(sb, "homez", j.HomePos.z);
                        Field(sb, "stx", j.StartPos.x);
                        Field(sb, "sty", j.StartPos.y);
                        Field(sb, "stz", j.StartPos.z);
                        Field(sb, "cachey", j.CacheY);
                        Field(sb, "perfect", j.Perfect ? 1 : 0);
                        Field(sb, "pipe", j.PipeUsed);
                        Field(sb, "refit", j.Refit ? 1 : 0);
                        Field(sb, "refitface", j.RefitFace);
                        Field(sb, "refitl", j.RefitLadderL);
                        Field(sb, "refitround", j.RefitRound ? 1 : 0);
                    }
                    Field(sb, "supev", j.SupportEvery);
                    Field(sb, "torchev", j.TorchEvery);
                    Field(sb, "shtorch", j.ShaftTorchEvery);
                    Field(sb, "framemat", j.FrameMat);
                    Field(sb, "size", j.Size);
                    Field(sb, "tunnellining", j.TunnelLining);
                    Field(sb, "bevel", j.Bevel ? 1 : 0);
                    Field(sb, "lining", j.Lining);
                    Field(sb, "baselining", j.BaseLining);
                    Field(sb, "round", j.Round ? 1 : 0);
                    Field(sb, "roundladder", j.RoundLadder);
                    Field(sb, "hallface", j.HallFace);
                    Field(sb, "halllen", j.HallLen);
                    Field(sb, "hally", j.HallY);
                    Field(sb, "door", j.Door);
                    Field(sb, "halt", (j.State == JobState.Stopped || j.State == JobState.Blocked) ? 1 : 0);
                    Field(sb, "reason", (j.Reason ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '));
                    Field(sb, "wait", j.WaitForId);
                    Field(sb, "upcap", j.UpCapping ? 1 : 0);
                    Field(sb, "sup", j.SupportPos.HasValue ? j.SupportPos.Value.x + "," + j.SupportPos.Value.y + "," + j.SupportPos.Value.z : "");
                    sb.Append('\n');
                }

                var path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Tbm.Log.Warning("Could not save jobs: " + ex.Message);
            }
        }

        public static void Load(out List<BoreJob> jobs, out int nextId, out List<string> events)
        {
            jobs = new List<BoreJob>();
            events = new List<string>();
            nextId = 1;
            try
            {
                var path = FilePath;
                if (!File.Exists(path))
                {
                    return;
                }

                foreach (var line in File.ReadAllLines(path))
                {
                    if (line.StartsWith("next=", StringComparison.Ordinal))
                    {
                        int.TryParse(line.Substring(5), NumberStyles.Integer, Inv, out nextId);
                    }
                    else if (line.StartsWith("event\t", StringComparison.Ordinal))
                    {
                        events.Add(line.Substring(6));
                    }
                    else if (line.StartsWith("job\t", StringComparison.Ordinal))
                    {
                        var job = ParseJob(line);
                        if (job != null)
                        {
                            jobs.Add(job);
                            if (job.Id >= nextId)
                            {
                                nextId = job.Id + 1;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Tbm.Log.Warning("Could not load jobs: " + ex.Message);
            }
        }

        private static BoreJob ParseJob(string line)
        {
            try
            {
                var f = new Dictionary<string, string>();
                foreach (var part in line.Split('\t'))
                {
                    var eq = part.IndexOf('=');
                    if (eq > 0)
                    {
                        f[part.Substring(0, eq)] = part.Substring(eq + 1);
                    }
                }

                BoreProgram program;
                string error;
                if (!BoreProgram.TryParse(f["prog"], out program, out error))
                {
                    return null;
                }

                var pos = Cells(f["pos"]);
                var cur = Cells(f["cur"]);
                var walker = new PathWalker(program, cur, 0)
                {
                    SegIndex = int.Parse(f["seg"], Inv),
                    SegProgress = double.Parse(f["segp"], Inv),
                    X = double.Parse(f["x"], Inv),
                    Y = double.Parse(f["y"], Inv),
                    Z = double.Parse(f["z"], Inv),
                    Yaw = double.Parse(f["yaw"], Inv),
                    Pitch = double.Parse(f["pitch"], Inv),
                    Current = cur,
                    CellsWalked = long.Parse(f["walked"], Inv),
                    SegmentStarted = f["started"] == "1",
                    Done = f["done"] == "1",
                };

                var job = new BoreJob
                {
                    Id = int.Parse(f["id"], Inv),
                    OwnerEntityId = int.Parse(f["owner"], Inv),
                    ConsolePos = new Vector3i(pos.X, pos.Y, pos.Z),
                    Program = program,
                    Walker = walker,
                    Steps = int.Parse(f["steps"], Inv),
                    HasPrevStamp = f["prev"] == "1",
                    State = JobState.Paused, // re-checked against nearby players on the first tick
                };
                string pman;
                job.PendingManhole = f.TryGetValue("pman", out pman) && pman == "1";
                string pdown;
                job.PendingDown = f.TryGetValue("pdown", out pdown) && pdown == "1";
                string mface;
                job.ManholeFace = f.TryGetValue("mface", out mface) ? int.Parse(mface, Inv) : -1;
                string sv;
                if (f.TryGetValue("slo", out sv)) { job.ShaftLo = int.Parse(sv, Inv); }
                if (f.TryGetValue("shi", out sv)) { job.ShaftHi = int.Parse(sv, Inv); }
                if (f.TryGetValue("capy", out sv)) { job.ShaftCapY = int.Parse(sv, Inv); }
                if (f.TryGetValue("capst", out sv)) { job.CapStage = int.Parse(sv, Inv); }
                if (f.TryGetValue("parent", out sv)) { job.ParentId = int.Parse(sv, Inv); }
                if (f.TryGetValue("carrier", out sv)) { job.CarrierId = int.Parse(sv, Inv); }
                if (f.TryGetValue("mach", out sv)) { job.MachineEntityId = int.Parse(sv, Inv); }
                if (job.MachineEntityId != 0)
                {
                    int hx = 0, hy = 0, hz = 0;
                    if (f.TryGetValue("homex", out sv)) { hx = int.Parse(sv, Inv); }
                    if (f.TryGetValue("homey", out sv)) { hy = int.Parse(sv, Inv); }
                    if (f.TryGetValue("homez", out sv)) { hz = int.Parse(sv, Inv); }
                    job.HomePos = new Vector3i(hx, hy, hz);
                    int sx = hx, sy = hy, sz = hz;
                    if (f.TryGetValue("stx", out sv)) { sx = int.Parse(sv, Inv); }
                    if (f.TryGetValue("sty", out sv)) { sy = int.Parse(sv, Inv); }
                    if (f.TryGetValue("stz", out sv)) { sz = int.Parse(sv, Inv); }
                    job.StartPos = new Vector3i(sx, sy, sz);
                    if (f.TryGetValue("cachey", out sv)) { job.CacheY = int.Parse(sv, Inv); }
                    if (f.TryGetValue("perfect", out sv)) { job.Perfect = sv == "1"; }
                    if (f.TryGetValue("pipe", out sv)) { job.PipeUsed = int.Parse(sv, Inv); }
                    if (f.TryGetValue("refit", out sv)) { job.Refit = int.Parse(sv, Inv) != 0; }
                    if (f.TryGetValue("refitface", out sv)) { job.RefitFace = int.Parse(sv, Inv); }
                    if (f.TryGetValue("refitl", out sv)) { job.RefitLadderL = int.Parse(sv, Inv); }
                    if (f.TryGetValue("refitround", out sv)) { job.RefitRound = sv == "1"; }
                }
                if (f.TryGetValue("supev", out sv)) { job.SupportEvery = int.Parse(sv, Inv); }
                if (f.TryGetValue("torchev", out sv)) { job.TorchEvery = int.Parse(sv, Inv); }
                if (f.TryGetValue("shtorch", out sv)) { job.ShaftTorchEvery = int.Parse(sv, Inv); }
                if (f.TryGetValue("framemat", out sv)) { job.FrameMat = int.Parse(sv, Inv); }
                if (f.TryGetValue("bevel", out sv)) { job.Bevel = sv == "1"; }
                if (f.TryGetValue("tunnellining", out sv)) { job.TunnelLining = int.Parse(sv, Inv); }
                if (f.TryGetValue("size", out sv)) { job.Size = int.Parse(sv, Inv); job.Profile = BoreProfile.ForSize(job.Size); }
                if (f.TryGetValue("lining", out sv)) { job.Lining = int.Parse(sv, Inv); }
                job.BaseLining = job.Lining;
                if (f.TryGetValue("baselining", out sv)) { job.BaseLining = int.Parse(sv, Inv); }
                if (f.TryGetValue("round", out sv)) { job.Round = sv == "1"; }
                if (f.TryGetValue("roundladder", out sv) && RoundShaft.IsShaftLadder(sv)) { job.RoundLadder = sv; }
                if (f.TryGetValue("hallface", out sv)) { job.HallFace = int.Parse(sv, Inv); }
                if (f.TryGetValue("halllen", out sv)) { job.HallLen = int.Parse(sv, Inv); }
                if (f.TryGetValue("hally", out sv)) { job.HallY = int.Parse(sv, Inv); }
                if (f.TryGetValue("door", out sv)) { job.Door = int.Parse(sv, Inv); }
                if (f.TryGetValue("reason", out sv)) { job.Reason = sv; }
                if (f.TryGetValue("halt", out sv) && sv == "1" && job.ParentId == 0) { job.State = JobState.Stopped; }
                if (f.TryGetValue("wait", out sv)) { job.WaitForId = int.Parse(sv, Inv); }
                if (f.TryGetValue("upcap", out sv)) { job.UpCapping = sv == "1"; }
                string sup;
                if (f.TryGetValue("sup", out sup) && sup.Length > 0)
                {
                    var sc = Cells(sup);
                    job.SupportPos = new Vector3i(sc.X, sc.Y, sc.Z);
                }

                if (f["pending"].Length > 0)
                {
                    job.Pending = Cells(f["pending"]);
                }

                return job;
            }
            catch (Exception ex)
            {
                Tbm.Log.Warning("Skipping unreadable job record: " + ex.Message);
                return null;
            }
        }

        private static void Field(StringBuilder sb, string key, object value)
        {
            sb.Append('\t').Append(key).Append('=').Append(Convert.ToString(value, Inv));
        }

        private static Cell Cells(string s)
        {
            var p = s.Split(',');
            return new Cell(int.Parse(p[0], Inv), int.Parse(p[1], Inv), int.Parse(p[2], Inv));
        }
    }
}

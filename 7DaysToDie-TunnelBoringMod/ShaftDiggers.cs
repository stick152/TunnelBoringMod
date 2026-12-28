using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>One shaft digger: a placed console block, known to the laptop whether or not it has ever had a job.</summary>
    public sealed class Digger
    {
        public int Id;               // stable within the save game; the key of its machine settings
        public Vector3i Pos;
        public string Owner = "";    // the placing player's platform id, when known
        public int ParentJob;        // the tunnel job that spawned it (0 = placed by hand, a stand-alone digger)
        public ulong Placed;         // world time
        public string Program = "";  // the shaft program set up in the laptop, in program text ("" = the default, MD*); a start sends it
        public string Adopted = "";  // the shaft (centre cell, "x,z") whose levels were last taken as the plan; the plan is not taken again from the same shaft, so the player's edits stay
        public int EntityId;         // a deployable digger (EntityShaftDigger): its entity id (0 = a console block); Pos then follows the entity

        public bool Spawned { get { return ParentJob != 0; } }
    }

    /// <summary>
    /// Registry of the shaft diggers (console blocks) in this save game. An idle console has no entity and no job, so the laptop cannot find it
    /// any other way. Blocks add themselves when placed or loaded (a console placed before this registry existed joins when its chunk loads) and
    /// leave when removed; unloading a chunk does not remove one. Server only; saved in the save-game folder.
    /// </summary>
    public static class ShaftDiggers
    {
        private const string FileName = "TunnelBoringMod.shafts.txt";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly List<Digger> All = new List<Digger>();
        private static int next = 1;
        private static bool loaded;
        private static bool dirty;

        private static string FilePath { get { return Path.Combine(Tbm.SaveDir, FileName); } }

        public static IList<Digger> List { get { return All; } }

        /// <summary>The program a digger runs: what the SHAFTS app set up, or the plain shaft down to bedrock when nothing was set.</summary>
        public static string ProgramFor(Digger d)
        {
            BoreProgram p;
            string error;
            if (d != null && d.Program.Length > 0 && BoreProgram.TryParse(d.Program, out p, out error) && p.Segments.Count > 0 && p.Segments[0].IsManhole)
            {
                return p.ToString();
            }

            p = new BoreProgram();
            p.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.ManholeDown, Length = 0 });
            return p.ToString();
        }

        public static Digger At(Vector3i pos)
        {
            return All.Find(d => d.Pos == pos);
        }

        public static Digger ById(int id)
        {
            return id == 0 ? null : All.Find(d => d.Id == id);
        }

        /// <summary>Add the digger at this position if it is not known yet (a block loading again does nothing). Returns the entry.</summary>
        public static Digger Register(Vector3i pos, string owner = "", int parentJob = 0)
        {
            var d = At(pos);
            if (d != null)
            {
                if (parentJob != 0 && d.ParentJob == 0)
                {
                    d.ParentJob = parentJob;
                    Changed();
                }

                return d;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            d = new Digger { Id = loaded ? next++ : 0, Pos = pos, Owner = owner ?? "", ParentJob = parentJob, Placed = world != null ? world.worldTime : 0UL };
            All.Add(d);
            Tbm.Log.Out($"Shaft digger {(d.Id == 0 ? "(id after load)" : "#" + d.Id)} registered at {pos}{(parentJob != 0 ? ", spawned by job " + parentJob : "")}");
            Changed();
            return d;
        }

        /// <summary>A deployable digger entered the world (placed, or loaded again): find it by entity id, else add it. Unloading never removes it; only picking it up does.</summary>
        public static Digger RegisterEntity(int entityId, Vector3i pos, string owner)
        {
            var d = All.Find(x => x.EntityId == entityId);
            if (d != null)
            {
                if (d.Pos != pos)
                {
                    d.Pos = pos;
                    Changed();
                }

                return d;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            d = new Digger { Id = loaded ? next++ : 0, Pos = pos, Owner = owner ?? "", EntityId = entityId, Placed = world != null ? world.worldTime : 0UL };
            All.Add(d);
            Tbm.Log.Out($"Shaft digger entity {entityId} {(d.Id == 0 ? "(id after load)" : "#" + d.Id)} registered at {pos}");
            Changed();
            return d;
        }

        public static void UnregisterEntity(int entityId)
        {
            var d = All.Find(x => x.EntityId == entityId);
            if (d != null)
            {
                Unregister(d.Pos);
            }
        }

        /// <summary>A tunnel job placed a shaft drill here: register it (before or after the block's own hook) and note which job spawned it.</summary>
        public static void NoteSpawned(Vector3i pos, int parentJob)
        {
            Register(pos, "", parentJob);
        }

        /// <summary>Remember the program the player set up for this digger (saved with the registry).</summary>
        public static void SetProgram(Digger d, string text)
        {
            if (d != null && d.Program != text)
            {
                d.Program = text ?? "";
                Changed();
                if (Tbm.Joined)
                {
                    RigNet.Send(RigNet.Edit.Program, d.Id, d.Program);
                }
            }
        }

        public static void SetAdopted(Digger d, string key)
        {
            if (d != null && d.Adopted != key)
            {
                d.Adopted = key;
                Changed();
                if (Tbm.Joined)
                {
                    RigNet.Send(RigNet.Edit.Adopted, d.Id, d.Adopted);
                }
            }
        }

        /// <summary>A joined player's copy of the server's registry. A digger already known keeps its object: the panel holds on to the one it shows.</summary>
        internal static void Mirror(List<RigNet.Row> rows)
        {
            All.RemoveAll(d => !rows.Exists(r => r.Id == d.Id));
            foreach (var r in rows)
            {
                var d = All.Find(x => x.Id == r.Id);
                if (d == null)
                {
                    d = new Digger { Id = r.Id };
                    All.Add(d);
                }

                d.Pos = r.Pos;
                d.ParentJob = r.ParentJob;
                d.EntityId = r.EntityId;
                d.Program = r.Program;
                d.Adopted = r.Adopted;
            }
        }

        public static void Unregister(Vector3i pos)
        {
            var d = All.Find(x => x.Pos == pos);
            if (d == null)
            {
                return;
            }

            All.Remove(d);
            if (d.Id != 0)
            {
                MachineSettings.ForgetDigger(d.Id);
            }

            Tbm.Log.Out($"Shaft digger #{d.Id} at {pos} removed from the registry");
            Changed();
        }

        private static void Changed()
        {
            dirty = true;
            if (loaded)
            {
                SaveIfDirty();
            }
        }

        private static float pruneAt;

        /// <summary>Every ten seconds, drop a digger whose chunk is loaded but whose console is gone (removed while the mod was not looking, or by a tool that skips the block hooks).</summary>
        public static void Tick()
        {
            if (!loaded || All.Count == 0 || UnityEngine.Time.time < pruneAt)
            {
                return;
            }

            pruneAt = UnityEngine.Time.time + 10f;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            foreach (var d in All.ToArray())
            {
                if (d.EntityId == 0 && world.GetChunkFromWorldPos(d.Pos) != null && !(world.GetBlock(d.Pos).Block is BlockShaftDigger))
                {
                    Unregister(d.Pos);
                }
            }
        }

        private static int ParseInt(string t)
        {
            int n;
            return int.TryParse(t, NumberStyles.None, Inv, out n) ? n : 0;
        }

        public static void Clear()
        {
            All.Clear();
            next = 1;
            loaded = false;
            dirty = false;
        }

        public static void SaveIfDirty()
        {
            if (!dirty || !loaded)
            {
                return;
            }

            try
            {
                var sb = new StringBuilder();
                sb.Append("next=").Append(next.ToString(Inv)).Append('\n');
                foreach (var d in All)
                {
                    sb.Append("digger\t").Append(d.Id.ToString(Inv)).Append('\t').Append(d.Pos.x).Append(',').Append(d.Pos.y).Append(',').Append(d.Pos.z)
                        .Append('\t').Append(d.Owner.Replace('\t', ' ').Replace('\n', ' ')).Append('\t').Append(d.ParentJob.ToString(Inv)).Append('\t').Append(d.Placed.ToString(Inv)).Append('\t').Append(d.Program.Replace('\t', ' ').Replace('\n', ' ')).Append('\t').Append(d.EntityId.ToString(Inv)).Append('\t').Append(d.Adopted).Append('\n');
                }

                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
                dirty = false;
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not save the shaft digger registry: {e.Message}");
            }
        }

        /// <summary>Read the saved registry once the world has started. Diggers registered by chunks that loaded before this keep their place and take the saved id when the file knows them.</summary>
        public static void Load()
        {
            var early = new List<Digger>(All.FindAll(d => d.Id == 0)); // registered this session before the load; anything else is left over from the last world
            All.Clear();
            next = 1;
            var fromFile = new List<Digger>();
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        var f = line.Split('\t');
                        if (f.Length == 1 && line.StartsWith("next="))
                        {
                            int n;
                            if (int.TryParse(line.Substring(5), NumberStyles.None, Inv, out n))
                            {
                                next = Math.Max(1, n);
                            }
                        }
                        else if (f.Length >= 6 && f[0] == "digger")
                        {
                            var p = f[2].Split(',');
                            int id, x, y, z, parent;
                            ulong placed;
                            if (p.Length == 3 && int.TryParse(f[1], NumberStyles.None, Inv, out id) && int.TryParse(p[0], NumberStyles.AllowLeadingSign, Inv, out x)
                                && int.TryParse(p[1], NumberStyles.AllowLeadingSign, Inv, out y) && int.TryParse(p[2], NumberStyles.AllowLeadingSign, Inv, out z)
                                && int.TryParse(f[4], NumberStyles.None, Inv, out parent) && ulong.TryParse(f[5], NumberStyles.None, Inv, out placed) && id > 0)
                            {
                                fromFile.Add(new Digger { Id = id, Pos = new Vector3i(x, y, z), Owner = f[3], ParentJob = parent, Placed = placed, Program = f.Length > 6 ? f[6] : "", EntityId = f.Length > 7 ? ParseInt(f[7]) : 0, Adopted = f.Length > 8 ? f[8] : "" });
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Warning($"Could not read the shaft digger registry: {e.Message}");
            }

            foreach (var d in fromFile)
            {
                next = Math.Max(next, d.Id + 1);
                All.Add(d);
            }

            loaded = true;
            foreach (var e in early)
            {
                var known = e.EntityId != 0 ? All.Find(x => x.EntityId == e.EntityId) : At(e.Pos);
                if (known != null)
                {
                    known.ParentJob = Math.Max(known.ParentJob, e.ParentJob);
                }
                else
                {
                    e.Id = next++;
                    All.Add(e);
                    dirty = true;
                }
            }

            Tbm.Log.Out($"Restored {All.Count} shaft digger(s)");
            if (dirty)
            {
                SaveIfDirty();
            }
        }
    }
}

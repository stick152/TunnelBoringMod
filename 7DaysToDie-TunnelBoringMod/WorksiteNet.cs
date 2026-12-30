using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// Worksites and lumberjacks on a server. There is one worksite for everyone, and it is the server's: it keeps it, reads it and flies the drones. A joined player's game sends
    /// orders here (stake, send drones, set the base crate, stop) and draws what the server reports back once a second. Each player commands only their own drones.
    /// </summary>
    internal static class WorksiteNet
    {
        internal enum Op : byte { Watch, StakeStrip, StakeRoad, StakeTunnel, Hide, Start, Stop, SetBase, LumberStart, LumberStop, DroneStop }

        private const float Every = 1f;
        private const float WatchFor = 6f;   // seconds a player goes on getting reports after their panel last asked

        // ---- the joined player's side ----

        internal struct Box
        {
            public Vector3 Centre;
            public float Yaw, Length, Width;
            public byte State;
        }

        internal struct Job
        {
            public int Drone, Owner;
            public Vector3 Pos;
            public string Status;
        }

        /// <summary>What the server last said.</summary>
        internal sealed class State
        {
            public bool HasSite, Finished;
            public string PlanId = "";
            public string[] Src = new string[0];
            public string Status = "", SiteText = "", CrateText = "", LumberText = "";
            public readonly List<Box> Boxes = new List<Box>();
            public readonly List<Job> Jobs = new List<Job>();
        }

        private static State mirror = new State();
        private static Worksite stub;
        private static float watchAt, saidAt;
        private static string said = "";
        private static string builtMarked = "";

        /// <summary>The server's worksite as far as naming the staked plan goes, or null.</summary>
        internal static Worksite Stub { get { return stub; } }

        /// <summary>A panel is showing worksite or drone state: keep the reports coming.</summary>
        internal static void Watch()
        {
            if (Time.unscaledTime >= watchAt)
            {
                watchAt = Time.unscaledTime + 2f;
                Send(Op.Watch);
            }
        }

        internal static string Send(Op op, params string[] words)
        {
            return Send(op, words, null);
        }

        internal static string Send(Op op, string[] words, double[] numbers)
        {
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmSite>().Setup(op, words, numbers));
            return "Asked the server.";
        }

        internal static string F(float v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>The server's answer to an order: a tooltip, and a line on the panel for a while.</summary>
        internal static void Answered(string text)
        {
            said = text;
            saidAt = Time.unscaledTime;
            Tbm.Log.Out("Worksite (server): " + text);
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me != null)
            {
                GameManager.ShowTooltip(me, text);
            }
        }

        private static string Said()
        {
            return said.Length > 0 && Time.unscaledTime - saidAt < 15f ? "[ffc828]" + said + "[-]\n" : "";
        }

        internal static int SectionCount()
        {
            return mirror.Boxes.Count;
        }

        internal static string StatusText()
        {
            Watch();
            return mirror.Status.Length > 0 ? mirror.Status : "No worksite staked on the server.";
        }

        internal static string SiteTabText()
        {
            Watch();
            return Said() + (mirror.SiteText.Length > 0 ? mirror.SiteText : "No worksite staked on the server.");
        }

        internal static string CrateTabText()
        {
            Watch();
            return mirror.CrateText.Length > 0 ? mirror.CrateText : "Asking the server about the base crate.";
        }

        internal static string LumberTabText()
        {
            Watch();
            return Said() + mirror.LumberText;
        }

        /// <summary>What the server says this drone is doing, or null when it has no job there.</summary>
        internal static string JobStatus(int droneId)
        {
            foreach (var j in mirror.Jobs)
            {
                if (j.Drone == droneId)
                {
                    return j.Status;
                }
            }

            return null;
        }

        internal static IEnumerable<Job> Jobs()
        {
            return mirror.Jobs;
        }

        internal static void Arrived(State s)
        {
            mirror = s;
            stub = s.HasSite ? new Worksite { PlanId = s.PlanId, Src = s.Src } : null;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            StakeBoxes.RemoveKeys("ws:");
            for (var i = 0; i < s.Boxes.Count; i++)
            {
                var b = s.Boxes[i];
                StakeBoxes.Put("ws:" + s.PlanId + ":" + i, b.Centre, b.Yaw, b.Length, b.Width, b.State);
            }

            // the finished road or runway: its owner's plan reads as built
            if (s.HasSite && s.Finished && builtMarked != s.PlanId + string.Join("|", s.Src))
            {
                builtMarked = s.PlanId + string.Join("|", s.Src);
                Worksites.MarkBuilt(stub);
            }
        }

        // ---- the server's side ----

        private static readonly Dictionary<int, float> watchers = new Dictionary<int, float>();
        private static readonly HashSet<int> told = new HashSet<int>();            // players whose last report was not empty
        private static readonly Dictionary<int, long> bags = new Dictionary<int, long>();   // drones that have had a job, and what their storage looked like when last sent
        private static float reportAt, bagAt;

        public static void Tick()
        {
            var net = SingletonMonoBehaviour<ConnectionManager>.Instance;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || net == null || !net.IsServer || net.ClientCount() == 0)
            {
                return;
            }

            if (Time.time >= bagAt)
            {
                bagAt = Time.time + 0.5f;
                SendStorage(world);
            }

            if (Time.time < reportAt)
            {
                return;
            }

            reportAt = Time.time + Every;
            var busy = Worksites.Current != null || Fleet.Jobs().Count > 0;
            foreach (var client in net.Clients.List)
            {
                var player = world.GetEntity(client.entityId) as EntityPlayer;
                if (player == null)
                {
                    continue;
                }

                float asked;
                var watching = watchers.TryGetValue(client.entityId, out asked) && Time.time - asked < WatchFor;
                if (!busy && !watching && !told.Contains(client.entityId))
                {
                    continue;
                }

                var s = Report(player, watching);
                client.SendPackage(NetPackageManager.GetPackage<NetPackageTbmSiteState>().Setup(s));
                if (busy)
                {
                    told.Add(client.entityId);
                }
                else
                {
                    told.Remove(client.entityId);
                }
            }
        }

        private static State Report(EntityPlayer player, bool watching)
        {
            var ws = Worksites.Current;
            var s = new State { HasSite = ws != null };
            if (ws != null)
            {
                s.PlanId = ws.PlanId;
                s.Src = ws.Src ?? new string[0];
                s.Finished = ws.Registered;
                s.Status = Worksites.Status(true);
                Worksites.Boxes(s.Boxes);
            }

            foreach (var j in Fleet.Jobs())
            {
                if (!j.Finished && j.Drone != null && j.Owner != null)
                {
                    s.Jobs.Add(new Job { Drone = j.Drone.entityId, Owner = j.Owner.entityId, Pos = j.Drone.position, Status = j.Status });
                }
            }

            if (watching)
            {
                s.SiteText = SiteText();
                s.CrateText = CrateText();
                s.LumberText = LumberText(player);
            }

            return s;
        }

        /// <summary>A job changes a drone's storage on the server: tell the players' games, or one that opens it would see (and send back) what it held before.</summary>
        private static void SendStorage(World world)
        {
            foreach (var j in Fleet.Jobs())
            {
                if (j.Drone != null && !bags.ContainsKey(j.Drone.entityId))
                {
                    bags[j.Drone.entityId] = 0;
                }
            }

            foreach (var id in new List<int>(bags.Keys))
            {
                var d = world.GetEntity(id) as EntityDrone;
                if (d == null || d.bag == null)
                {
                    bags.Remove(id);
                    continue;
                }

                var grid = d.bag.ItemGrid;
                long sum = 17;
                for (var i = 0; i < grid.Length; i++)
                {
                    var stack = grid[i];
                    sum = sum * 31 + (stack == null || stack.IsEmpty() ? 0 : stack.itemValue.type * 1009L + stack.count * 101L + stack.itemValue.Meta * 13L + (long)stack.itemValue.UseTimes);
                }

                if (bags[id] != sum)
                {
                    bags[id] = sum;
                    d.SendSyncData(EntityDrone.cSyncStorage);
                }
                else if (Fleet.JobOf(id) == null)
                {
                    bags.Remove(id); // the job is over and its last change has been sent
                }
            }
        }

        internal static string Order(World world, EntityPlayer who, Op op, string[] w, double[] numbers)
        {
            switch (op)
            {
                case Op.StakeStrip:
                {
                    float sx, sz, ex, ez, width;
                    if (w.Length < 7 || !Num(w[2], out sx) || !Num(w[3], out sz) || !Num(w[4], out ex) || !Num(w[5], out ez) || !Num(w[6], out width) || !Sane(sx, sz, ex, ez, width))
                    {
                        return "The server could not read that plan.";
                    }

                    return Worksites.Show(w[0], w[1], sx, sz, ex, ez, width);
                }

                case Op.StakeRoad:
                case Op.StakeTunnel:
                {
                    float width;
                    if (w.Length < 8 || w.Length % 2 != 0 || w.Length > 4 + 2 * 66 || !Num(w[2], out width) || width < 0f || width > 60f)
                    {
                        return "The server could not read that plan.";
                    }

                    var line = new List<RoadPoint>();
                    for (var i = 4; i + 1 < w.Length; i += 2)
                    {
                        float x, z;
                        if (!Num(w[i], out x) || !Num(w[i + 1], out z) || (line.Count > 0 && !Sane((float)line[0].X, (float)line[0].Z, x, z, 1f)))
                        {
                            return "The server could not read that plan.";
                        }

                        line.Add(new RoadPoint(x, 0, z));
                    }

                    return op == Op.StakeTunnel ? Worksites.ShowTunnel(w[0], w[1], line, w[3]) : Worksites.ShowRoad(w[0], w[1], line, width, w[3], numbers);
                }

                case Op.Hide:
                    Worksites.Hide();
                    return "Worksite removed.";
                case Op.Start:
                {
                    int section, most;
                    if (w.Length < 2 || !int.TryParse(w[0], out section) || !int.TryParse(w[1], out most))
                    {
                        return null;
                    }

                    return Worksites.StartClear(who, section, Mathf.Clamp(most, 1, Fleet.MaxDrones)) ?? "Worksite drones are out.";
                }

                case Op.Stop:
                {
                    int section;
                    int.TryParse(w.Length > 0 ? w[0] : "0", out section);
                    return "Stopped " + Worksites.StopClear(section, who.entityId) + " of your worksite drone job(s).";
                }

                case Op.SetBase:
                {
                    int x, y, z;
                    if (w.Length == 3 && int.TryParse(w[0], out x) && int.TryParse(w[1], out y) && int.TryParse(w[2], out z))
                    {
                        return Lumber.SetBaseAt(new Vector3i(x, y, z));
                    }

                    return Lumber.SetBaseNear(who);
                }

                case Op.LumberStart:
                {
                    float radius;
                    int most;
                    if (w.Length < 2 || !Num(w[0], out radius) || !int.TryParse(w[1], out most))
                    {
                        return null;
                    }

                    return Lumber.Start(who, Mathf.Clamp(radius, 5f, 1000f), Mathf.Clamp(most, 1, Fleet.MaxDrones)) ?? "Lumberjack drones are out.";
                }

                case Op.LumberStop:
                    return "Stopped " + StopJobs(who.entityId, true) + " of your lumberjack(s).";
                case Op.DroneStop:
                {
                    var n = StopJobs(who.entityId, false);
                    return n > 0 ? "Stopped " + n + " of your drone job(s)." : null;
                }
            }

            return null;
        }

        private static int StopJobs(int owner, bool lumberOnly)
        {
            var n = 0;
            foreach (var j in Fleet.Jobs())
            {
                if (j.Owner != null && j.Owner.entityId == owner && (!lumberOnly || j is LumberJob))
                {
                    j.Stop("stopped");
                    n++;
                }
            }

            return n;
        }

        private static bool Num(string s, out float v)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);
        }

        private static bool Sane(float sx, float sz, float ex, float ez, float width)
        {
            return width > 0f && width <= 60f && new Vector2(ex - sx, ez - sz).magnitude <= 6000f && Mathf.Abs(sx) <= 20000f && Mathf.Abs(sz) <= 20000f;
        }

        internal static void Watched(int playerId)
        {
            if (!watchers.ContainsKey(playerId) || Time.time - watchers[playerId] >= WatchFor)
            {
                reportAt = 0f; // a panel just opened: answer it now
            }

            watchers[playerId] = Time.time;
        }

        /// <summary>The world is closing.</summary>
        public static void Clear()
        {
            watchers.Clear();
            told.Clear();
            bags.Clear();
            mirror = new State();
            stub = null;
            said = builtMarked = "";
        }

        // ---- the panels' text, made where the worksite is ----

        /// <summary>The base crate on the Worksites tab: where it is and what the drones can take from it.</summary>
        internal static string CrateText()
        {
            if (!Lumber.HasBase)
            {
                return "No base crate. Stand by a storage crate and press SET BASE. Builders take shovels, augers and concrete mix from it.";
            }

            var at = Lumber.BaseCrate;
            return "Base crate at " + at.x + ", " + at.y + ", " + at.z + ": " + Lumber.InBase("resourceConcreteMix") + " concrete mix, " + Lumber.InBase("ammoGasCan") + " gas cans, " + Lumber.InBase("resourceWood") + " wood\n" + Lumber.BaseTools();
        }

        /// <summary>The Worksites tab: each section's stage, then the drones working them.</summary>
        internal static string SiteText()
        {
            var s = new StringBuilder(Worksites.Status(true));
            s.Append("\n" + Camp.Line());
            foreach (var j in Fleet.Jobs())
            {
                var sec = Worksites.SectionOf(j);
                if (sec != null && !j.Finished && j.Drone != null)
                {
                    s.Append("\nDrone " + j.Drone.entityId + " T" + DroneTools.Tier(j.Drone) + " on section " + (sec.Index + 1) + ": " + j.Status);
                }
            }

            return s.ToString();
        }

        /// <summary>The Lumberjack tab: the base crate, then what each lumberjack drone is doing.</summary>
        internal static string LumberText(EntityPlayer me)
        {
            var s = new StringBuilder();
            if (Lumber.HasBase)
            {
                s.Append("Base crate at " + Lumber.BaseCrate.x + ", " + Lumber.BaseCrate.y + ", " + Lumber.BaseCrate.z + ": " + Lumber.InBase("ammoGasCan") + " gas cans, " + Lumber.InBase("resourceWood") + " wood, " + Lumber.BaseTools() + ".\n");
            }
            else
            {
                s.Append("No base crate yet. Stand next to a storage crate and press SET BASE. Drones unload wood there and take gas cans from it.\n");
            }

            var any = false;
            foreach (var j in Fleet.Jobs())
            {
                if (j is LumberJob && !j.Finished && j.Drone != null)
                {
                    any = true;
                    s.Append("Drone " + j.Drone.entityId + " T" + DroneTools.Tier(j.Drone) + ": " + j.Status + "\n");
                }
            }

            var free = me != null ? SurveySwarm.FreeDrones(me) : new List<EntityDrone>();
            if (!any)
            {
                s.Append("No lumberjack is out. Free drones: " + free.Count + ".\n");
            }

            foreach (var d in free)
            {
                s.Append("Free, drone " + d.entityId + " T" + DroneTools.Tier(d) + ": " + DroneTools.ToolText(d) + ", " + DroneTools.KitText(d) + "\n");
            }

            foreach (var kv in Lumber.Ended)
            {
                var running = Fleet.JobOf(kv.Key) as LumberJob;
                if (running == null || running.Finished)
                {
                    s.Append("Last, drone " + kv.Key + ": " + kv.Value.Key + " (" + Mathf.RoundToInt(Time.time - kv.Value.Value) + " s ago)\n");
                }
            }

            s.Append("Trees marked as obstructions (runway or road markers on) are cut first.");
            return s.ToString();
        }

        /// <summary>A drone's work sound, heard by every player near it.</summary>
        internal static void Sound(Entity at, string clip)
        {
            Audio.Manager.BroadcastPlay(at, clip);
        }
    }

    /// <summary>Client -> server: an order for the worksite or my drones.</summary>
    [Preserve]
    public class NetPackageTbmSite : NetPackage
    {
        private byte op;
        private string[] words = new string[0];
        private double[] numbers = new double[0];

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        internal NetPackageTbmSite Setup(WorksiteNet.Op _op, string[] _words, double[] _numbers)
        {
            op = (byte)_op;
            words = _words ?? new string[0];
            numbers = _numbers ?? new double[0];
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            op = _reader.ReadByte();
            words = new string[_reader.ReadByte()];
            for (var i = 0; i < words.Length; i++)
            {
                words[i] = _reader.ReadString();
            }

            numbers = new double[_reader.ReadUInt16()];
            for (var i = 0; i < numbers.Length; i++)
            {
                numbers[i] = _reader.ReadDouble();
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write(op);
            w.Write((byte)words.Length);
            foreach (var s in words)
            {
                w.Write(s);
            }

            w.Write((ushort)numbers.Length);
            foreach (var n in numbers)
            {
                w.Write(n);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            var player = _world != null && Sender != null ? _world.GetEntity(Sender.entityId) as EntityPlayer : null;
            if (player == null)
            {
                return;
            }

            var what = (WorksiteNet.Op)op;
            if (what == WorksiteNet.Op.Watch)
            {
                WorksiteNet.Watched(player.entityId);
                return;
            }

            var text = WorksiteNet.Order(_world, player, what, words, numbers.Length > 0 ? numbers : null);
            Tbm.Log.Out($"{Sender.playerName}: worksite order {what} {string.Join(" ", words)}: {text}");
            if (text != null)
            {
                Sender.SendPackage(NetPackageManager.GetPackage<NetPackageTbmSiteSaid>().Setup(text));
            }
        }
    }

    /// <summary>Server -> client: the answer to an order.</summary>
    [Preserve]
    public class NetPackageTbmSiteSaid : NetPackage
    {
        private string text = "";

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmSiteSaid Setup(string _text)
        {
            text = _text ?? "";
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            text = _reader.ReadString();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            ((BinaryWriter)_writer).Write(text);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null)
            {
                WorksiteNet.Answered(text);
            }
        }
    }

    /// <summary>Server -> client: the worksite and the drone jobs as they are now.</summary>
    [Preserve]
    public class NetPackageTbmSiteState : NetPackage
    {
        private WorksiteNet.State state = new WorksiteNet.State();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        internal NetPackageTbmSiteState Setup(WorksiteNet.State _state)
        {
            state = _state;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            var s = new WorksiteNet.State { HasSite = _reader.ReadBoolean(), Finished = _reader.ReadBoolean(), PlanId = _reader.ReadString() };
            s.Src = new string[_reader.ReadByte()];
            for (var i = 0; i < s.Src.Length; i++)
            {
                s.Src[i] = _reader.ReadString();
            }

            s.Status = _reader.ReadString();
            s.SiteText = _reader.ReadString();
            s.CrateText = _reader.ReadString();
            s.LumberText = _reader.ReadString();
            var boxes = _reader.ReadUInt16();
            for (var i = 0; i < boxes; i++)
            {
                s.Boxes.Add(new WorksiteNet.Box
                {
                    Centre = new Vector3(_reader.ReadSingle(), 0f, _reader.ReadSingle()), Yaw = _reader.ReadSingle(), Length = _reader.ReadSingle(), Width = _reader.ReadSingle(), State = _reader.ReadByte()
                });
            }

            var jobs = _reader.ReadByte();
            for (var i = 0; i < jobs; i++)
            {
                s.Jobs.Add(new WorksiteNet.Job
                {
                    Drone = _reader.ReadInt32(), Owner = _reader.ReadInt32(), Pos = new Vector3(_reader.ReadSingle(), _reader.ReadSingle(), _reader.ReadSingle()), Status = _reader.ReadString()
                });
            }

            state = s;
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            var s = state;
            w.Write(s.HasSite);
            w.Write(s.Finished);
            w.Write(s.PlanId ?? "");
            w.Write((byte)s.Src.Length);
            foreach (var part in s.Src)
            {
                w.Write(part ?? "");
            }

            w.Write(s.Status);
            w.Write(s.SiteText);
            w.Write(s.CrateText);
            w.Write(s.LumberText);
            w.Write((ushort)s.Boxes.Count);
            foreach (var b in s.Boxes)
            {
                w.Write(b.Centre.x);
                w.Write(b.Centre.z);
                w.Write(b.Yaw);
                w.Write(b.Length);
                w.Write(b.Width);
                w.Write(b.State);
            }

            var jobs = Mathf.Min(255, s.Jobs.Count);
            w.Write((byte)jobs);
            for (var i = 0; i < jobs; i++)
            {
                var j = s.Jobs[i];
                w.Write(j.Drone);
                w.Write(j.Owner);
                w.Write(j.Pos.x);
                w.Write(j.Pos.y);
                w.Write(j.Pos.z);
                w.Write(j.Status ?? "");
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null)
            {
                WorksiteNet.Arrived(state);
            }
        }
    }
}

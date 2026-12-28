using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The shaft diggers for a joined player. The registry, the jobs and the rig storage live on the server; it reports them once a second, and the joined game keeps
    /// a copy: the same <see cref="ShaftDiggers"/> list the laptop, map and panel read, what each digger is doing, where its drill is, and what its storage holds.
    /// Plan changes made on a joined player's panel are sent back.
    /// </summary>
    internal static class RigNet
    {
        internal enum Edit : byte { Program, Adopted, Round }

        private const float Every = 1f;
        private const float EditWins = 3f; // seconds a change made here is kept over reports that may have left the server before it arrived

        internal sealed class Row
        {
            public int Id, ParentJob, EntityId;
            public Vector3i Pos;
            public string Program = "", Adopted = "", State = "Idle";
            public float Progress;
            public byte Led, Button;
            public ItemStack[] Bag;
        }

        private static readonly Dictionary<int, Row> rows = new Dictionary<int, Row>();
        private static readonly List<BoringJobs.RigPose> poses = new List<BoringJobs.RigPose>();
        private static readonly Dictionary<long, KeyValuePair<string, float>> edits = new Dictionary<long, KeyValuePair<string, float>>();
        private static float reportAt;
        private static bool toldSome;

        internal static List<BoringJobs.RigPose> Poses { get { return new List<BoringJobs.RigPose>(poses); } }

        private static Row Find(Vector3i pos, int entityId)
        {
            foreach (var r in rows.Values)
            {
                if (entityId != 0 ? r.EntityId == entityId : r.Pos == pos)
                {
                    return r;
                }
            }

            return null;
        }

        internal static string State(Vector3i pos, int entityId, out float progress)
        {
            var r = Find(pos, entityId);
            progress = r != null ? r.Progress : 0f;
            return r != null ? r.State : "Idle";
        }

        internal static int Led(Vector3i pos, int entityId)
        {
            var r = Find(pos, entityId);
            return r != null ? r.Led : 0;
        }

        internal static int Button(Vector3i pos, int entityId)
        {
            var r = Find(pos, entityId);
            return r != null ? r.Button : 0;
        }

        internal static void Send(Edit kind, int diggerId, string text)
        {
            edits[diggerId * 4L + (byte)kind] = new KeyValuePair<string, float>(text ?? "", Time.unscaledTime + EditWins);
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmRigEdit>().Setup(kind, diggerId, text));
        }

        /// <summary>The Shape box of the player starting a shaft, so the server digs the shape they were shown.</summary>
        internal static void SendShape(bool round)
        {
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmRigEdit>().Setup(Edit.Round, 0, round ? "1" : "0"));
        }

        private static string Kept(Edit kind, int diggerId, string fromServer)
        {
            KeyValuePair<string, float> e;
            return edits.TryGetValue(diggerId * 4L + (byte)kind, out e) && Time.unscaledTime < e.Value ? e.Key : fromServer;
        }

        internal static void Arrived(List<Row> list, List<BoringJobs.RigPose> drills)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || !Tbm.Joined)
            {
                return;
            }

            rows.Clear();
            poses.Clear();
            poses.AddRange(drills);
            foreach (var r in list)
            {
                rows[r.Id] = r;
                r.Program = Kept(Edit.Program, r.Id, r.Program);
                r.Adopted = Kept(Edit.Adopted, r.Id, r.Adopted);
                TakeBag(world, r);
            }

            ShaftDiggers.Mirror(list);
        }

        /// <summary>The joined game's copy of a rig's storage, for the supply counts. Left alone while this player has it open: the window is the newer copy then.</summary>
        private static void TakeBag(World world, Row r)
        {
            var rig = r.EntityId != 0 ? world.GetEntity(r.EntityId) as EntityShaftDigger : null;
            if (rig == null || r.Bag == null || LockManager.Instance.IsLockedByLocalPlayer(rig))
            {
                return;
            }

            rig.EnsureBag();
            rig.bag.SetSlots(r.Bag);
        }

        public static void Tick()
        {
            var net = SingletonMonoBehaviour<ConnectionManager>.Instance;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || net == null || !net.IsServer || net.ClientCount() == 0 || Time.time < reportAt)
            {
                return;
            }

            reportAt = Time.time + Every;
            if (ShaftDiggers.List.Count == 0 && !toldSome)
            {
                return;
            }

            toldSome = ShaftDiggers.List.Count > 0;
            var list = new List<Row>();
            foreach (var d in ShaftDiggers.List)
            {
                if (d.Id == 0)
                {
                    continue; // not numbered until the saved registry is read
                }

                var r = new Row { Id = d.Id, ParentJob = d.ParentJob, EntityId = d.EntityId, Pos = d.Pos, Program = d.Program, Adopted = d.Adopted };
                r.State = BoringJobs.DescribeShaft(d.Pos, out r.Progress, d.EntityId);
                r.Led = (byte)BoringJobs.ShaftLed(d.Pos, d.EntityId);
                r.Button = (byte)BoringJobs.RigButton(d.Pos, d.EntityId);
                var rig = d.EntityId != 0 ? world.GetEntity(d.EntityId) as EntityShaftDigger : null;
                r.Bag = rig != null && rig.bag != null ? rig.bag.ItemGrid.CloneItems() : null;
                list.Add(r);
            }

            net.SendPackage(NetPackageManager.GetPackage<NetPackageTbmRigState>().Setup(list, BoringJobs.RigPoses(world)));
        }

        internal static void Apply(Edit kind, int diggerId, string text)
        {
            if (kind == Edit.Round)
            {
                GlobalSettings.EnsureLoaded();
                RoundShaft.Enabled = text == "1";
                GlobalSettings.Save();
                return;
            }

            var d = ShaftDiggers.ById(diggerId);
            if (d == null || d.Spawned || text.Length > BoreProgram.MaxTextLength)
            {
                return;
            }

            if (kind == Edit.Adopted)
            {
                ShaftDiggers.SetAdopted(d, text);
                return;
            }

            BoreProgram p;
            string error;
            if (BoreProgram.TryParse(text, out p, out error) && p.Segments.Count > 0 && p.Segments[0].IsManhole)
            {
                ShaftDiggers.SetProgram(d, p.ToString());
                reportAt = 0f;
            }
        }

        /// <summary>The world is closing.</summary>
        public static void Clear()
        {
            rows.Clear();
            poses.Clear();
            edits.Clear();
            toldSome = false;
        }
    }

    /// <summary>Client -> server: a change to a shaft digger's plan.</summary>
    [Preserve]
    public class NetPackageTbmRigEdit : NetPackage
    {
        private byte kind;
        private int diggerId;
        private string text = "";

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        internal NetPackageTbmRigEdit Setup(RigNet.Edit _kind, int _diggerId, string _text)
        {
            kind = (byte)_kind;
            diggerId = _diggerId;
            text = _text ?? "";
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            kind = _reader.ReadByte();
            diggerId = _reader.ReadInt32();
            text = _reader.ReadString();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write(kind);
            w.Write(diggerId);
            w.Write(text);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            var player = _world != null && Sender != null ? _world.GetEntity(Sender.entityId) as EntityPlayer : null;
            if (player != null)
            {
                RigNet.Apply((RigNet.Edit)kind, diggerId, text);
            }
        }
    }

    /// <summary>Server -> client: the shaft diggers as they are now.</summary>
    [Preserve]
    public class NetPackageTbmRigState : NetPackage
    {
        private List<RigNet.Row> rows = new List<RigNet.Row>();
        private List<BoringJobs.RigPose> poses = new List<BoringJobs.RigPose>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        internal NetPackageTbmRigState Setup(List<RigNet.Row> _rows, List<BoringJobs.RigPose> _poses)
        {
            rows = _rows;
            poses = _poses;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            rows = new List<RigNet.Row>();
            for (var n = _reader.ReadUInt16(); n > 0; n--)
            {
                var r = new RigNet.Row
                {
                    Id = _reader.ReadInt32(), ParentJob = _reader.ReadInt32(), EntityId = _reader.ReadInt32(), Pos = StreamUtils.ReadVector3i(_reader),
                    Program = _reader.ReadString(), Adopted = _reader.ReadString(), State = _reader.ReadString(), Progress = _reader.ReadSingle(), Led = _reader.ReadByte(), Button = _reader.ReadByte()
                };
                if (_reader.ReadBoolean())
                {
                    r.Bag = GameUtils.ReadItemStack(_reader);
                }

                rows.Add(r);
            }

            poses = new List<BoringJobs.RigPose>();
            for (var n = _reader.ReadUInt16(); n > 0; n--)
            {
                poses.Add(new BoringJobs.RigPose
                {
                    EntityId = _reader.ReadInt32(), Rig = new Vector3(_reader.ReadSingle(), _reader.ReadSingle(), _reader.ReadSingle()),
                    Head = StreamUtils.ReadVector3i(_reader), Start = StreamUtils.ReadVector3i(_reader), Spinning = _reader.ReadBoolean()
                });
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write((ushort)rows.Count);
            foreach (var r in rows)
            {
                w.Write(r.Id);
                w.Write(r.ParentJob);
                w.Write(r.EntityId);
                StreamUtils.Write(_writer, r.Pos);
                w.Write(r.Program ?? "");
                w.Write(r.Adopted ?? "");
                w.Write(r.State ?? "");
                w.Write(r.Progress);
                w.Write(r.Led);
                w.Write(r.Button);
                w.Write(r.Bag != null);
                if (r.Bag != null)
                {
                    GameUtils.WriteItemStack(_writer, r.Bag);
                }
            }

            w.Write((ushort)poses.Count);
            foreach (var p in poses)
            {
                w.Write(p.EntityId);
                w.Write(p.Rig.x);
                w.Write(p.Rig.y);
                w.Write(p.Rig.z);
                StreamUtils.Write(_writer, p.Head);
                StreamUtils.Write(_writer, p.Start);
                w.Write(p.Spinning);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null)
            {
                RigNet.Arrived(rows, poses);
            }
        }
    }
}

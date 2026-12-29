using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// Plans and surveys between party members and allies on a server. Each game keeps its own plans and survey files; it sends its plans, the chunks and station discs it
    /// reads, and the state of the station reads it runs to the server, which passes them on to that player's party and allies only. Another player's plan is shown with
    /// their name, can be surveyed (stations, flights), is not saved here and goes when nothing is heard of it. What is surveyed goes back the same way. Changing or removing
    /// another player's plan does not reach them: the next word from them puts it back.
    /// </summary>
    internal static class PlanShare
    {
        private const float PlansEvery = 2f;
        private const float PlansResend = 10f;
        private const float Kept = 30f;         // another player's plans go this long after the last word
        private const float SurveyEvery = 0.2f;
        private const int ChunksAtOnce = 6;
        private const float SaveEvery = 30f;

        private static float plansAt, plansSentAt, surveyAt, saveAt;
        private static string plansSent = "";
        private static bool unsaved;
        private static readonly Queue<long> chunks = new Queue<long>();
        private static readonly HashSet<long> queued = new HashSet<long>();
        private static readonly List<Survey.DiscRead> discs = new List<Survey.DiscRead>();
        private static readonly HashSet<string> shapes = new HashSet<string>();      // own plans whose ground has been queued
        private static readonly Dictionary<int, float> heard = new Dictionary<int, float>(); // the players whose plans are here -> when last heard

        internal enum Station : byte { Off, Reading, Done }

        private static bool Online(out ConnectionManager net, out World world, out EntityPlayerLocal me)
        {
            net = SingletonMonoBehaviour<ConnectionManager>.Instance;
            world = GameManager.Instance != null ? GameManager.Instance.World : null;
            me = world?.GetPrimaryPlayer();
            return net != null && me != null && (net.IsServer ? net.ClientCount() > 0 : Tbm.Joined);
        }

        public static void Tick()
        {
            ConnectionManager net;
            World world;
            EntityPlayerLocal me;
            if (!Online(out net, out world, out me))
            {
                return;
            }

            if (Time.time >= plansAt)
            {
                plansAt = Time.time + PlansEvery;
                SendPlans(me);
                foreach (var owner in new List<int>(heard.Keys))
                {
                    if (Time.time - heard[owner] > Kept)
                    {
                        heard.Remove(owner);
                        ProjectRecords.DropShared(owner);
                    }
                }
            }

            if (Time.time >= surveyAt && (chunks.Count > 0 || discs.Count > 0))
            {
                surveyAt = Time.time + SurveyEvery;
                SendSurvey(me);
            }

            if (unsaved && Time.time >= saveAt)
            {
                unsaved = false;
                Survey.Save();
            }
        }

        private static void SendPlans(EntityPlayerLocal me)
        {
            var text = ProjectRecords.OwnPlanText(out var own);
            foreach (var plan in own)
            {
                if (plan.Surveyable && shapes.Add(plan.Id + " " + plan.Start + " " + plan.End + " " + plan.SiteRadius + " " + plan.Outline.Count))
                {
                    foreach (var c in Survey.HeldChunks(plan))
                    {
                        Queue(c.Key, c.Value);
                    }
                }
            }

            if (text == plansSent && Time.time - plansSentAt < PlansResend)
            {
                return;
            }

            plansSent = text;
            plansSentAt = Time.time;
            Send(NetPackageManager.GetPackage<NetPackageTbmShare>().SetupPlans(me.entityId, me.PlayerDisplayName, text));
        }

        private static void Queue(int cx, int cz)
        {
            var key = ((long)cx << 32) ^ (uint)cz;
            if (queued.Add(key))
            {
                chunks.Enqueue(key);
            }
        }

        /// <summary>This game has put a chunk into its survey.</summary>
        internal static void Read(int cx, int cz)
        {
            if (Online(out _, out _, out _))
            {
                Queue(cx, cz);
            }
        }

        /// <summary>This game has put a station's disc into its survey.</summary>
        internal static void ReadDisc(Survey.DiscRead disc)
        {
            if (Online(out _, out _, out _))
            {
                discs.Add(disc);
            }
        }

        private static void SendSurvey(EntityPlayerLocal me)
        {
            var list = new List<NetPackageTbmShare.Chunk>();
            while (chunks.Count > 0 && list.Count < ChunksAtOnce)
            {
                var key = chunks.Dequeue();
                queued.Remove(key);
                var cx = (int)(key >> 32);
                var cz = (int)(uint)key;
                var reading = Survey.ShareChunk(cx, cz, out var tier);
                if (reading != null)
                {
                    list.Add(new NetPackageTbmShare.Chunk { Cx = cx, Cz = cz, Tier = (byte)tier, Reading = reading });
                }
            }

            var sent = chunks.Count == 0 ? new List<Survey.DiscRead>(discs) : new List<Survey.DiscRead>(); // the discs last: their ground is there by then
            if (chunks.Count == 0)
            {
                discs.Clear();
            }

            if (list.Count > 0 || sent.Count > 0)
            {
                Send(NetPackageManager.GetPackage<NetPackageTbmShare>().SetupSurvey(me.entityId, list, sent));
            }
        }

        /// <summary>A station read this player runs has started, finished or stopped.</summary>
        internal static void StationState(int entityId, Station state, float left, float seconds, string planId)
        {
            if (Online(out _, out _, out var me))
            {
                Send(NetPackageManager.GetPackage<NetPackageTbmShare>().SetupStation(me.entityId, entityId, state, left, seconds, planId));
            }
        }

        private static void Send(NetPackageTbmShare package)
        {
            var net = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (net.IsServer)
            {
                Relay(GameManager.Instance.World, package);
            }
            else
            {
                net.SendToServer(package);
            }
        }

        private static bool Mates(EntityPlayer a, EntityPlayer b)
        {
            return a != null && b != null && a != b && (a.Party != null && a.Party == b.Party || a.IsFriendsWith(b));
        }

        /// <summary>Server: pass on what one player sent to their party and allies (and take it in, if the host is one of them).</summary>
        internal static void Relay(World world, NetPackageTbmShare package)
        {
            var owner = world.GetEntity(package.Owner) as EntityPlayer;
            foreach (var client in SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.List)
            {
                if ((package.To == 0 || package.To == client.entityId) && Mates(owner, world.GetEntity(client.entityId) as EntityPlayer))
                {
                    client.SendPackage(package.Copy());
                }
            }

            var me = world.GetPrimaryPlayer();
            if (me != null && (package.To == 0 || package.To == me.entityId) && Mates(owner, me))
            {
                Take(package);
            }
        }

        /// <summary>This game: what a party member or ally sent.</summary>
        internal static void Take(NetPackageTbmShare p)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world?.GetPrimaryPlayer();
            if (me == null || p.Owner == me.entityId)
            {
                return;
            }

            if (p.What == NetPackageTbmShare.Kind.Plans)
            {
                if (!heard.ContainsKey(p.Owner))
                {
                    Send(NetPackageManager.GetPackage<NetPackageTbmShare>().SetupAsk(me.entityId, p.Owner)); // new here: ask for what they have surveyed already
                    Tbm.Log.Out($"Sharing plans and surveys with {p.Name}");
                }

                heard[p.Owner] = Time.time;
                ProjectRecords.TakeShared(p.Owner, p.Name, p.Text);
            }
            else if (p.What == NetPackageTbmShare.Kind.Survey)
            {
                foreach (var c in p.Chunks)
                {
                    Survey.TakeShared(c.Cx, c.Cz, c.Tier, c.Reading);
                }

                foreach (var d in p.Discs)
                {
                    Survey.TakeSharedDisc(d);
                }

                if (!unsaved)
                {
                    unsaved = true;
                    saveAt = Time.time + SaveEvery;
                }
            }
            else if (p.What == NetPackageTbmShare.Kind.Station)
            {
                SurveyStations.Mirror(p.Owner, p.EntityId, p.State, p.Left, p.Seconds, p.Text);
            }
            else
            {
                shapes.Clear(); // everything held for our plans goes again
                Survey.Follow(null);
                discs.AddRange(Survey.Reads);
                foreach (var d in Survey.Reads)
                {
                    for (var cx = Mathf.FloorToInt((d.X - d.Radius) / 16f); cx <= Mathf.FloorToInt((d.X + d.Radius) / 16f); cx++)
                    {
                        for (var cz = Mathf.FloorToInt((d.Z - d.Radius) / 16f); cz <= Mathf.FloorToInt((d.Z + d.Radius) / 16f); cz++)
                        {
                            Queue(cx, cz);
                        }
                    }
                }

                plansAt = 0f;
            }
        }

        public static void Clear()
        {
            chunks.Clear();
            queued.Clear();
            discs.Clear();
            shapes.Clear();
            heard.Clear();
            plansSent = "";
            unsaved = false;
            plansAt = surveyAt = saveAt = 0f;
        }
    }

    /// <summary>Both ways: plans, survey or station state for a player's party and allies.</summary>
    [Preserve]
    public class NetPackageTbmShare : NetPackage
    {
        internal enum Kind : byte { Plans, Survey, Station, Ask }

        internal struct Chunk
        {
            public int Cx, Cz;
            public byte Tier;
            public Survey.ChunkReading Reading;
        }

        internal Kind What;
        internal int Owner, To, EntityId;     // To: 0 for all the party and allies, else one of them
        internal string Name = "", Text = "";
        internal PlanShare.Station State;
        internal float Left, Seconds;
        internal List<Chunk> Chunks = new List<Chunk>();
        internal List<Survey.DiscRead> Discs = new List<Survey.DiscRead>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.Both;

        private NetPackageTbmShare Reset(Kind what, int owner)
        {
            What = what;
            Owner = owner;
            To = EntityId = 0;
            Name = Text = "";
            State = PlanShare.Station.Off;
            Left = Seconds = 0f;
            Chunks = new List<Chunk>();
            Discs = new List<Survey.DiscRead>();
            return this;
        }

        internal NetPackageTbmShare SetupPlans(int owner, string name, string text)
        {
            Reset(Kind.Plans, owner);
            Name = name ?? "";
            Text = text;
            return this;
        }

        internal NetPackageTbmShare SetupSurvey(int owner, List<Chunk> chunks, List<Survey.DiscRead> discs)
        {
            Reset(Kind.Survey, owner);
            Chunks = chunks;
            Discs = discs;
            return this;
        }

        internal NetPackageTbmShare SetupStation(int owner, int entityId, PlanShare.Station state, float left, float seconds, string planId)
        {
            Reset(Kind.Station, owner);
            EntityId = entityId;
            State = state;
            Left = left;
            Seconds = seconds;
            Text = planId ?? "";
            return this;
        }

        internal NetPackageTbmShare SetupAsk(int owner, int to)
        {
            Reset(Kind.Ask, owner);
            To = to;
            return this;
        }

        internal NetPackageTbmShare Copy()
        {
            var p = NetPackageManager.GetPackage<NetPackageTbmShare>().Reset(What, Owner);
            p.To = To;
            p.EntityId = EntityId;
            p.Name = Name;
            p.Text = Text;
            p.State = State;
            p.Left = Left;
            p.Seconds = Seconds;
            p.Chunks = Chunks;
            p.Discs = Discs;
            return p;
        }

        public override void read(PooledBinaryReader _reader)
        {
            Reset((Kind)_reader.ReadByte(), _reader.ReadInt32());
            To = _reader.ReadInt32();
            EntityId = _reader.ReadInt32();
            Name = _reader.ReadString();
            Text = _reader.ReadString();
            State = (PlanShare.Station)_reader.ReadByte();
            Left = _reader.ReadSingle();
            Seconds = _reader.ReadSingle();
            for (var n = (int)_reader.ReadByte(); n > 0; n--)
            {
                var c = new Chunk { Cx = _reader.ReadInt32(), Cz = _reader.ReadInt32(), Tier = _reader.ReadByte() };
                c.Reading = Survey.ChunkReading.Read(_reader);
                Chunks.Add(c);
            }

            for (var n = (int)_reader.ReadUInt16(); n > 0; n--)
            {
                Discs.Add(new Survey.DiscRead { X = _reader.ReadInt32(), Z = _reader.ReadInt32(), Radius = _reader.ReadInt32(), Tier = _reader.ReadByte(), Time = _reader.ReadUInt64() });
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write((byte)What);
            w.Write(Owner);
            w.Write(To);
            w.Write(EntityId);
            w.Write(Name);
            w.Write(Text);
            w.Write((byte)State);
            w.Write(Left);
            w.Write(Seconds);
            w.Write((byte)Chunks.Count);
            foreach (var c in Chunks)
            {
                w.Write(c.Cx);
                w.Write(c.Cz);
                w.Write(c.Tier);
                c.Reading.Write(w);
            }

            w.Write((ushort)Discs.Count);
            foreach (var d in Discs)
            {
                w.Write(d.X);
                w.Write(d.Z);
                w.Write(d.Radius);
                w.Write((byte)d.Tier);
                w.Write(d.Time);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null)
            {
                return;
            }

            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                PlanShare.Take(this);
            }
            else if (Sender != null)
            {
                Owner = Sender.entityId;
                PlanShare.Relay(_world, this);
            }
        }
    }
}

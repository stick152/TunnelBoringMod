using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the players of a server share beyond the game's own blocks and entities: the runway strips (the server's file is the only one; joined games mirror it, and
    /// send their home, name, undo and repair orders back), the obstructions a joined game has marked (only it draws them; the server's lumberjacks cut those first), the
    /// survey rings the other players have on show, and the looping tool sounds of the drones (the game plays
    /// a sound sequence only where it is called, which is the server, where the drone jobs run).
    /// </summary>
    internal static class SharedNet
    {
        private const float StripEvery = 1f;
        private const float RingResend = 3f;
        private const float LoopResend = 3f;
        private const float MarkResend = 10f;
        private const float MarkKept = 30f; // the server forgets a player's marks this long after the last word of them
        private const int MaxMarked = 1000;

        private static float stripAt, ringAt, ringSentAt;
        private static string ringSent = "";
        private static readonly Dictionary<int, string> stripsTold = new Dictionary<int, string>(); // player id -> the strip list last sent
        private static readonly Dictionary<string, float> loopSent = new Dictionary<string, float>();

        private static float markAt, markSentAt;
        private static string markSent = "";
        private static readonly Dictionary<int, KeyValuePair<float, List<Vector2i>>> marked = new Dictionary<int, KeyValuePair<float, List<Vector2i>>>(); // server: player id -> when heard, the columns

        private static readonly Dictionary<int, string> busyTold = new Dictionary<int, string>(); // player id -> the busy carriers last sent
        private static readonly HashSet<int> busy = new HashSet<int>(); // joined: the carriers the server has a program on

        /// <summary>Joined player: whether the server has a program on this carrier (its jobs are not held here).</summary>
        internal static bool CarrierBusy(int carrierId)
        {
            return busy.Contains(carrierId);
        }

        internal static void TakeBusy(List<int> carriers)
        {
            busy.Clear();
            busy.UnionWith(carriers);
        }

        private static void SendBusy(ConnectionManager net, World world)
        {
            var carriers = BoringJobs.BusyCarriers();
            var text = string.Join(",", carriers);
            var here = new HashSet<int>();
            foreach (var client in net.Clients.List)
            {
                if (world.GetEntity(client.entityId) as EntityPlayer == null)
                {
                    continue; // not in the world yet
                }

                here.Add(client.entityId);
                string told;
                if (busyTold.TryGetValue(client.entityId, out told) && told == text)
                {
                    continue;
                }

                client.SendPackage(NetPackageManager.GetPackage<NetPackageTbmBusyCarriers>().Setup(carriers));
                busyTold[client.entityId] = text;
            }

            foreach (var id in new List<int>(busyTold.Keys))
            {
                if (!here.Contains(id))
                {
                    busyTold.Remove(id);
                }
            }
        }

        private static bool Online(out ConnectionManager net, out World world)
        {
            net = SingletonMonoBehaviour<ConnectionManager>.Instance;
            world = GameManager.Instance != null ? GameManager.Instance.World : null;
            return net != null && world != null && (net.IsServer ? net.ClientCount() > 0 : Tbm.Joined);
        }

        public static void Tick()
        {
            ConnectionManager net;
            World world;
            if (!Online(out net, out world))
            {
                return;
            }

            if (net.IsServer && Time.time >= stripAt)
            {
                stripAt = Time.time + StripEvery;
                SendStrips(net, world);
                SendBusy(net, world);
            }

            if (!net.IsServer && Time.time >= markAt)
            {
                markAt = Time.time + 2f;
                SendMarked(net);
            }

            if (Time.time >= ringAt)
            {
                ringAt = Time.time + 0.5f;
                SendRings(net, world);
            }
        }

        private static void SendStrips(ConnectionManager net, World world)
        {
            var lines = Runway.Lines();
            var text = string.Join("\n", lines);
            var here = new HashSet<int>();
            foreach (var client in net.Clients.List)
            {
                if (world.GetEntity(client.entityId) as EntityPlayer == null)
                {
                    continue; // not in the world yet
                }

                here.Add(client.entityId);
                string told;
                if (stripsTold.TryGetValue(client.entityId, out told) && told == text)
                {
                    continue;
                }

                client.SendPackage(NetPackageManager.GetPackage<NetPackageTbmStrips>().Setup(lines));
                stripsTold[client.entityId] = text;
            }

            foreach (var id in new List<int>(stripsTold.Keys))
            {
                if (!here.Contains(id))
                {
                    stripsTold.Remove(id); // gone: told again if it comes back
                }
            }
        }

        /// <summary>A joined player's home, name, undo or repair order for a runway.</summary>
        internal static string OrderStrip(List<string> words)
        {
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmStripOrder>().Setup(words));
            return "Asked the server.";
        }

        /// <summary>The obstruction columns this game has marked itself.</summary>
        private static List<Vector2i> OwnMarked()
        {
            var spots = Runway.MarkedColumns();
            spots.AddRange(RunwaySite.MarkedColumns());
            return spots;
        }

        private static void SendMarked(ConnectionManager net)
        {
            var spots = OwnMarked();
            if (spots.Count > MaxMarked)
            {
                spots.RemoveRange(MaxMarked, spots.Count - MaxMarked);
            }

            var text = "";
            foreach (var m in spots)
            {
                text += m.x + " " + m.y + ";";
            }

            if (text == markSent && (spots.Count == 0 || Time.time - markSentAt < MarkResend))
            {
                return;
            }

            markSent = text;
            markSentAt = Time.time;
            net.SendToServer(NetPackageManager.GetPackage<NetPackageTbmMarked>().Setup(spots));
        }

        /// <summary>Server: what a joined player has marked now (empty: nothing any more).</summary>
        internal static void Marked(int player, string name, List<Vector2i> spots)
        {
            KeyValuePair<float, List<Vector2i>> before;
            var had = marked.TryGetValue(player, out before) ? before.Value.Count : 0;
            if (had != spots.Count)
            {
                Tbm.Log.Out($"{name} has {spots.Count} obstructions marked");
            }

            if (spots.Count == 0)
            {
                marked.Remove(player);
            }
            else
            {
                marked[player] = new KeyValuePair<float, List<Vector2i>>(Time.time, spots);
            }
        }

        /// <summary>The obstruction columns marked by this game and, on a server, by the players joined to it: what the lumberjack drones clear first and do not replant.</summary>
        internal static List<Vector2i> MarkedColumns()
        {
            var spots = OwnMarked();
            foreach (var kv in marked.Values)
            {
                if (Time.time - kv.Key < MarkKept)
                {
                    spots.AddRange(kv.Value);
                }
            }

            return spots;
        }

        private static void SendRings(ConnectionManager net, World world)
        {
            var me = world.GetPrimaryPlayer();
            if (me == null)
            {
                return; // a dedicated server has no rings of its own
            }

            var rings = GateMarkers.Snapshot();
            var text = "";
            foreach (var g in rings)
            {
                text += g.Gate.X.ToString("0") + " " + g.Gate.Y.ToString("0") + " " + g.Gate.Z.ToString("0") + " " + g.Colour + " " + g.State + " " + g.Progress / 10 + ";";
            }

            if (text == ringSent && (rings.Count == 0 || Time.time - ringSentAt < RingResend))
            {
                return;
            }

            ringSent = text;
            ringSentAt = Time.time;
            var package = NetPackageManager.GetPackage<NetPackageTbmRings>().Setup(me.entityId, rings);
            if (net.IsServer)
            {
                net.SendPackage(package);
            }
            else
            {
                net.SendToServer(package);
            }
        }

        /// <summary>Starts or stops a drone's looping tool sound for everyone. Call it for as long as the tool runs: a player who has only now come near hears it too.</summary>
        internal static void Loop(Entity at, string clip, bool on)
        {
            if (at == null)
            {
                return;
            }

            if (!GameManager.IsDedicatedServer)
            {
                PlayLoop(at, clip, on);
            }

            var net = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (net == null || !net.IsServer || net.ClientCount() == 0)
            {
                return;
            }

            var key = at.entityId + clip;
            float sent;
            if (on && loopSent.TryGetValue(key, out sent) && Time.time - sent < LoopResend)
            {
                return;
            }

            if (on)
            {
                loopSent[key] = Time.time;
            }
            else
            {
                loopSent.Remove(key);
            }

            net.SendPackage(NetPackageManager.GetPackage<NetPackageTbmLoop>().Setup(at.entityId, clip, on));
        }

        internal static void PlayLoop(Entity at, string clip, bool on)
        {
            Dictionary<string, Audio.Manager.SequenceGOs> playing;
            var has = Audio.Manager.sequenceOnEntity.TryGetValue(at.entityId, out playing) && playing.ContainsKey(clip);
            if (on && !has)
            {
                Audio.Manager.PlaySequence(at, clip);
                Carry(at, clip);
            }
            else if (!on && has)
            {
                Audio.Manager.StopSequence(at, clip);
            }
        }

        private static AnimationCurve carry;

        /// <summary>
        /// The game's tool sounds are made for a tool in your own hands: half volume, a sixth of that left 20 m off, and a drone's cut lasts a second or two. A drone's
        /// loop is turned up and fades more slowly: full to 5 m, half at 30 m, gone at 100 m.
        /// </summary>
        private static void Carry(Entity at, string clip)
        {
            Dictionary<string, Audio.Manager.SequenceGOs> playing;
            Audio.Manager.SequenceGOs parts;
            if (!Audio.Manager.sequenceOnEntity.TryGetValue(at.entityId, out playing) || !playing.TryGetValue(clip, out parts))
            {
                return;
            }

            if (carry == null)
            {
                carry = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.05f, 1f), new Keyframe(0.3f, 0.5f), new Keyframe(1f, 0f));
            }

            foreach (var go in new[] { parts.nearStart, parts.nearLoop, parts.nearEnd, parts.farStart, parts.farLoop, parts.farEnd })
            {
                var source = go != null ? go.GetComponent<AudioSource>() : null;
                if (source == null)
                {
                    continue;
                }

                source.volume = Mathf.Min(1f, source.volume * 2f);
                source.maxDistance = 100f;
                source.rolloffMode = AudioRolloffMode.Custom;
                source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, carry);
            }
        }

        /// <summary>The world is closing.</summary>
        public static void Clear()
        {
            busyTold.Clear();
            busy.Clear();
            stripsTold.Clear();
            loopSent.Clear();
            marked.Clear();
            ringSent = markSent = "";
            stripAt = ringAt = markAt = 0f;
            Runway.ClearMirror();
            GateMarkers.ClearShared();
        }
    }

    /// <summary>Server -> client: the runway strips, one line each as in the runways file.</summary>
    [Preserve]
    public class NetPackageTbmStrips : NetPackage
    {
        private string[] lines = new string[0];

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmStrips Setup(string[] _lines)
        {
            lines = _lines;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            lines = new string[_reader.ReadUInt16()];
            for (var i = 0; i < lines.Length; i++)
            {
                lines[i] = _reader.ReadString();
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write((ushort)lines.Length);
            foreach (var line in lines)
            {
                w.Write(line);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null && Tbm.Joined)
            {
                Runway.Mirror(lines);
            }
        }
    }

    /// <summary>Client -> server: home, name, undo or repair of a runway.</summary>
    [Preserve]
    public class NetPackageTbmStripOrder : NetPackage
    {
        private readonly List<string> words = new List<string>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmStripOrder Setup(List<string> _words)
        {
            words.Clear();
            words.AddRange(_words);
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            words.Clear();
            var n = _reader.ReadByte();
            for (var i = 0; i < n; i++)
            {
                words.Add(_reader.ReadString());
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write((byte)words.Count);
            foreach (var word in words)
            {
                w.Write(word);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null || Sender == null)
            {
                return;
            }

            var text = Runway.Ordered(words);
            Tbm.Log.Out($"{Sender.playerName}: runway order {string.Join(" ", words.ToArray())}: {text}");
            Sender.SendPackage(NetPackageManager.GetPackage<NetPackageTbmSiteSaid>().Setup(text));
        }
    }

    /// <summary>Client -> server: the columns this player has obstruction markers over.</summary>
    [Preserve]
    public class NetPackageTbmMarked : NetPackage
    {
        private List<Vector2i> spots = new List<Vector2i>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmMarked Setup(List<Vector2i> _spots)
        {
            spots = _spots;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            var n = _reader.ReadUInt16();
            spots = new List<Vector2i>(n);
            for (var i = 0; i < n; i++)
            {
                var x = _reader.ReadInt32();
                spots.Add(new Vector2i(x, _reader.ReadInt32()));
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write((ushort)spots.Count);
            foreach (var m in spots)
            {
                w.Write(m.x);
                w.Write(m.y);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null && Sender != null)
            {
                SharedNet.Marked(Sender.entityId, Sender.playerName, spots);
            }
        }
    }

    /// <summary>Client -> server -> the other clients: the survey rings and markers one player has on show.</summary>
    [Preserve]
    public class NetPackageTbmRings : NetPackage
    {
        private int owner;
        private List<GateMarkers.SharedGate> rings = new List<GateMarkers.SharedGate>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.Both;

        internal NetPackageTbmRings Setup(int _owner, List<GateMarkers.SharedGate> _rings)
        {
            owner = _owner;
            rings = _rings;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            owner = _reader.ReadInt32();
            var n = _reader.ReadByte();
            rings = new List<GateMarkers.SharedGate>(n);
            for (var i = 0; i < n; i++)
            {
                var g = new GateMath.Gate { X = _reader.ReadSingle(), Y = _reader.ReadSingle(), Z = _reader.ReadSingle(), NX = _reader.ReadSingle(), NZ = _reader.ReadSingle(), Ring = _reader.ReadBoolean(), Radius = _reader.ReadSingle() };
                rings.Add(new GateMarkers.SharedGate { Gate = g, Colour = _reader.ReadByte(), State = _reader.ReadByte(), Progress = _reader.ReadByte() });
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write(owner);
            w.Write((byte)rings.Count);
            foreach (var r in rings)
            {
                w.Write((float)r.Gate.X);
                w.Write((float)r.Gate.Y);
                w.Write((float)r.Gate.Z);
                w.Write((float)r.Gate.NX);
                w.Write((float)r.Gate.NZ);
                w.Write(r.Gate.Ring);
                w.Write((float)r.Gate.Radius);
                w.Write(r.Colour);
                w.Write(r.State);
                w.Write(r.Progress);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null)
            {
                return;
            }

            var net = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (net.IsServer)
            {
                if (Sender == null)
                {
                    return;
                }

                owner = Sender.entityId;
                foreach (var client in net.Clients.List)
                {
                    if (client.entityId != owner)
                    {
                        client.SendPackage(NetPackageManager.GetPackage<NetPackageTbmRings>().Setup(owner, rings));
                    }
                }
            }

            var me = _world.GetPrimaryPlayer();
            if (me != null && me.entityId != owner)
            {
                GateMarkers.Shared(owner, rings);
            }
        }
    }

    /// <summary>Server -> client: a drone's looping tool sound starts or stops.</summary>
    [Preserve]
    public class NetPackageTbmLoop : NetPackage
    {
        private int entityId;
        private string clip = "";
        private bool on;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmLoop Setup(int _entityId, string _clip, bool _on)
        {
            entityId = _entityId;
            clip = _clip;
            on = _on;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            entityId = _reader.ReadInt32();
            clip = _reader.ReadString();
            on = _reader.ReadBoolean();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (BinaryWriter)_writer;
            w.Write(entityId);
            w.Write(clip);
            w.Write(on);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            var at = _world != null ? _world.GetEntity(entityId) : null;
            if (at != null)
            {
                SharedNet.PlayLoop(at, clip, on);
            }
        }
    }

    /// <summary>Server -> client: the carriers that have a program on them.</summary>
    [Preserve]
    public class NetPackageTbmBusyCarriers : NetPackage
    {
        private List<int> carriers = new List<int>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmBusyCarriers Setup(List<int> _carriers)
        {
            carriers = _carriers;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            carriers = new List<int>();
            for (var n = _reader.ReadInt32(); n > 0; n--)
            {
                carriers.Add(_reader.ReadInt32());
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(carriers.Count);
            foreach (var id in carriers)
            {
                w.Write(id);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            SharedNet.TakeBusy(carriers);
        }
    }
}

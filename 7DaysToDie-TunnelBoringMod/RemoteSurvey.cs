using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// Surveys for a joined player. The survey (its file, the map, the routes) is kept by the player's own game as on a host; only reading the blocks needs the server, since a
    /// joined game holds just the chunks round its player. The reader asks for chunks here; the server loads them, reads them and sends back what each column holds.
    /// </summary>
    internal static class RemoteSurvey
    {
        private const int MostOutstanding = 96;   // chunks asked for and not yet answered
        private const int MostInPacket = 32;
        private const float ClientPatience = 40f; // seconds without any answer before what is asked for is given up
        private const float ServerPatience = 20f; // seconds the server waits for the chunk it is loading
        private const float ViewDim = 6f;
        private const double Budget = 6;          // milliseconds a frame the server spends reading
        private const int Spots = 3;              // places the server keeps loaded at once for one player's survey (each is a square of chunks ViewDim out: memory)

        // ---- the joined player's side ----

        private static readonly HashSet<long> outstanding = new HashSet<long>();
        private static readonly HashSet<long> arrived = new HashSet<long>();
        private static readonly HashSet<long> failed = new HashSet<long>();
        private static readonly List<Wanted> toSend = new List<Wanted>();
        private static float heardAt;

        internal struct Wanted
        {
            public int Cx, Cz;
            public byte Tier;
            public byte Instruments;
            public bool GroundOnly;
        }

        private static long Key(int cx, int cz)
        {
            return ((long)cx << 32) ^ (uint)cz;
        }

        /// <summary>A new survey: chunks that could not be had before are asked for again.</summary>
        public static void Forget()
        {
            outstanding.Clear();
            arrived.Clear();
            failed.Clear();
            toSend.Clear();
        }

        /// <summary>True once the chunk's reading has come from the server and is in the survey; asks for it when that has not been done.</summary>
        public static bool Read(int cx, int cz, int tier, Instrument instruments, bool groundOnly)
        {
            var key = Key(cx, cz);
            if (arrived.Remove(key))
            {
                return true;
            }

            if (!failed.Contains(key) && outstanding.Count < MostOutstanding && outstanding.Add(key))
            {
                if (outstanding.Count == 1)
                {
                    heardAt = Time.time;
                }

                toSend.Add(new Wanted { Cx = cx, Cz = cz, Tier = (byte)tier, Instruments = (byte)instruments, GroundOnly = groundOnly });
            }

            return false;
        }

        /// <summary>The chunk may still come (it has not been given up).</summary>
        public static bool Expected(int cx, int cz)
        {
            return !failed.Contains(Key(cx, cz));
        }

        internal static void Arrived(int cx, int cz, bool ok)
        {
            var key = Key(cx, cz);
            heardAt = Time.time;
            outstanding.Remove(key);
            (ok ? arrived : failed).Add(key);
        }

        // ---- the server's side ----

        private sealed class Spot
        {
            public ChunkManager.ChunkObserver Observer;
            public Wanted Head;
            public bool Has;
            public float Since;
        }

        private sealed class Asker
        {
            public readonly List<Wanted> Queue = new List<Wanted>();
            public readonly Spot[] At = { new Spot(), new Spot(), new Spot() }; // Spots of them
            public float IdleSince, LogAt;
            public int Sent, Given;
        }

        private static readonly Dictionary<int, Asker> askers = new Dictionary<int, Asker>();

        internal static void Ask(int playerId, List<Wanted> wanted)
        {
            Asker a;
            if (!askers.TryGetValue(playerId, out a))
            {
                askers[playerId] = a = new Asker();
            }

            if (a.Queue.Count < MostOutstanding * 4)
            {
                a.Queue.AddRange(wanted);
            }
        }

        public static void Tick()
        {
            if (toSend.Count > 0)
            {
                for (var i = 0; i < toSend.Count; i += MostInPacket)
                {
                    SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                        NetPackageManager.GetPackage<NetPackageTbmRead>().Setup(toSend.GetRange(i, Mathf.Min(MostInPacket, toSend.Count - i))));
                }

                toSend.Clear();
            }

            if (outstanding.Count > 0 && Time.time - heardAt > ClientPatience)
            {
                Tbm.Log.Warning("Survey: the server did not answer for " + outstanding.Count + " chunks; they count as out of reach.");
                failed.UnionWith(outstanding);
                outstanding.Clear();
            }

            if (askers.Count > 0)
            {
                Serve();
            }
        }

        private static void Serve()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            List<int> gone = null;
            foreach (var pair in askers)
            {
                var a = pair.Value;
                var client = SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(pair.Key);
                if (client == null)
                {
                    a.Queue.Clear();
                }

                for (var i = 0; i < a.Queue.Count && clock.Elapsed.TotalMilliseconds < Budget; i++)
                {
                    var w = a.Queue[i];
                    if (world.GetChunkFromWorldPos(new Vector3i(w.Cx * 16 + 8, 64, w.Cz * 16 + 8)) == null)
                    {
                        continue;
                    }

                    a.Queue.RemoveAt(i--);
                    client.SendPackage(NetPackageManager.GetPackage<NetPackageTbmChunkRead>().Setup(w, Survey.ReadForClient(world, w.Cx, w.Cz, w.Tier, (Instrument)w.Instruments, w.GroundOnly)));
                    a.Sent++;
                }

                if (a.Queue.Count == 0)
                {
                    if (client == null || Time.time - a.IdleSince > 10f)
                    {
                        (gone ?? (gone = new List<int>())).Add(pair.Key);
                    }

                    continue;
                }

                a.IdleSince = Time.time;
                Place(a, client);
            }

            if (gone != null)
            {
                foreach (var id in gone)
                {
                    Release(askers[id]);
                    askers.Remove(id);
                }
            }
        }

        /// <summary>Puts the spots on chunks still waited for, each well away from the others, and gives up a chunk that will not load.</summary>
        private static void Place(Asker a, ClientInfo client)
        {
            // a spot stays on its chunk until that one is answered
            foreach (var s in a.At)
            {
                s.Has = s.Has && a.Queue.FindIndex(w => Same(w, s.Head)) >= 0;
                if (s.Has && Time.time - s.Since > ServerPatience)
                {
                    a.Queue.RemoveAt(a.Queue.FindIndex(w => Same(w, s.Head)));
                    client.SendPackage(NetPackageManager.GetPackage<NetPackageTbmChunkRead>().Setup(s.Head, null));
                    s.Has = false;
                    a.Given++;
                }
            }

            foreach (var s in a.At)
            {
                if (s.Has)
                {
                    continue;
                }

                foreach (var w in a.Queue)
                {
                    if (System.Array.Exists(a.At, o => o.Has && Mathf.Abs(o.Head.Cx - w.Cx) <= (int)ViewDim && Mathf.Abs(o.Head.Cz - w.Cz) <= (int)ViewDim))
                    {
                        continue; // it comes with that spot's square
                    }

                    s.Head = w;
                    s.Has = true;
                    s.Since = Time.time;
                    var at = new Vector3(w.Cx * 16 + 8, 64f, w.Cz * 16 + 8);
                    if (s.Observer == null)
                    {
                        s.Observer = GameManager.Instance.AddChunkObserver(at, false, (int)ViewDim, -1);
                    }
                    else
                    {
                        s.Observer.SetPosition(at);
                    }

                    break;
                }

                if (!s.Has)
                {
                    Release(s); // nothing far enough off for it: do not hold its chunks
                }
            }

            if (Time.time >= a.LogAt)
            {
                if (a.LogAt > 0f)
                {
                    Tbm.Log.Out($"Survey reading for a joined player: {a.Sent} chunks sent and {a.Given} given up in 30 s, {a.Queue.Count} waiting, {System.Array.FindAll(a.At, o => o.Has).Length} of {Spots} spots in use");
                }

                a.LogAt = Time.time + 30f;
                a.Sent = a.Given = 0;
            }
        }

        private static bool Same(Wanted a, Wanted b)
        {
            return a.Cx == b.Cx && a.Cz == b.Cz && a.Tier == b.Tier && a.Instruments == b.Instruments && a.GroundOnly == b.GroundOnly;
        }

        private static void Release(Spot s)
        {
            if (s.Observer != null && GameManager.Instance.World != null)
            {
                GameManager.Instance.RemoveChunkObserver(s.Observer);
            }

            s.Observer = null;
            s.Has = false;
        }

        private static void Release(Asker a)
        {
            foreach (var s in a.At)
            {
                Release(s);
            }
        }

        /// <summary>The world is closing.</summary>
        public static void Clear()
        {
            foreach (var a in askers.Values)
            {
                Release(a);
            }

            askers.Clear();
            Forget();
        }
    }

    /// <summary>Client -> server: read these chunks for my survey.</summary>
    [Preserve]
    public class NetPackageTbmRead : NetPackage
    {
        private readonly List<RemoteSurvey.Wanted> wanted = new List<RemoteSurvey.Wanted>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        internal NetPackageTbmRead Setup(List<RemoteSurvey.Wanted> _wanted)
        {
            wanted.Clear();
            wanted.AddRange(_wanted);
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            wanted.Clear();
            var n = _reader.ReadUInt16();
            for (var i = 0; i < n; i++)
            {
                wanted.Add(new RemoteSurvey.Wanted
                {
                    Cx = _reader.ReadInt32(), Cz = _reader.ReadInt32(), Tier = _reader.ReadByte(), Instruments = _reader.ReadByte(), GroundOnly = _reader.ReadBoolean()
                });
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write((ushort)wanted.Count);
            foreach (var c in wanted)
            {
                w.Write(c.Cx);
                w.Write(c.Cz);
                w.Write(c.Tier);
                w.Write(c.Instruments);
                w.Write(c.GroundOnly);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null && Sender != null)
            {
                RemoteSurvey.Ask(Sender.entityId, wanted);
            }
        }
    }

    /// <summary>Server -> client: what one chunk holds, or that it could not be read.</summary>
    [Preserve]
    public class NetPackageTbmChunkRead : NetPackage
    {
        private RemoteSurvey.Wanted what;
        private Survey.ChunkReading reading;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        internal NetPackageTbmChunkRead Setup(RemoteSurvey.Wanted _what, Survey.ChunkReading _reading)
        {
            what = _what;
            reading = _reading;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            what = new RemoteSurvey.Wanted
            {
                Cx = _reader.ReadInt32(), Cz = _reader.ReadInt32(), Tier = _reader.ReadByte(), Instruments = _reader.ReadByte(), GroundOnly = _reader.ReadBoolean()
            };
            reading = _reader.ReadBoolean() ? Survey.ChunkReading.Read(_reader) : null;
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(what.Cx);
            w.Write(what.Cz);
            w.Write(what.Tier);
            w.Write(what.Instruments);
            w.Write(what.GroundOnly);
            w.Write(reading != null);
            reading?.Write(w);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null)
            {
                return;
            }

            if (reading != null)
            {
                Survey.TakeReading(what.Cx, what.Cz, what.Tier, (Instrument)what.Instruments, what.GroundOnly, reading);
            }

            RemoteSurvey.Arrived(what.Cx, what.Cz, reading != null);
        }
    }
}

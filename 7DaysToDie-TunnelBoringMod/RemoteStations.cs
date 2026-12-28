using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// Survey stations for a joined player. The station, its battery and the ground are the server's: it checks the battery, runs the read and reads the disc. The plan, the survey
    /// and the gunpowder are the player's: their game asks, pays once the server agrees, keeps what comes back and works out the placement bonus.
    /// </summary>
    internal static class RemoteStations
    {
        private const float MaxReachSq = 16f * 16f;
        private const float BuryReach = 8f; // the cache goes under the station's marker, a few metres from the station at most

        private sealed class Read
        {
            public int Player, Entity, Radius, Tries;
            public float Seconds, ReadyAt, LastDrain;
            public Vector3 At;
        }

        private static readonly List<Read> reads = new List<Read>();
        private static readonly Dictionary<int, Vector3> finished = new Dictionary<int, Vector3>(); // player -> their last station read, which may have a cache to bury

        private static void Send(int playerId, NetPackage package)
        {
            SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(playerId)?.SendPackage(package);
        }

        private static void Answer(int playerId, int entityId, float seconds, string refusal)
        {
            Send(playerId, NetPackageManager.GetPackage<NetPackageTbmStationStarted>().Setup(entityId, seconds, refusal));
        }

        /// <summary>Server side: a joined player used a station.</summary>
        internal static void Start(World world, int playerId, int entityId, int radius)
        {
            var player = world.GetEntity(playerId) as EntityPlayer;
            var station = world.GetEntity(entityId) as EntitySurveyStation;
            if (player == null || station == null || (player.position - station.position).sqrMagnitude > MaxReachSq)
            {
                Answer(playerId, entityId, 0f, "The station is not in reach.");
                return;
            }

            if (reads.Exists(r => r.Entity == entityId))
            {
                Answer(playerId, entityId, 0f, "The station is reading already.");
                return;
            }

            var refusal = SurveyStations.BatteryRefusal(station);
            if (refusal != null)
            {
                Answer(playerId, entityId, 0f, refusal);
                return;
            }

            var seconds = SurveyStations.SecondsFor(station);
            reads.Add(new Read
            {
                Player = playerId, Entity = entityId, Radius = Mathf.Clamp(radius, 4, 64), Seconds = seconds, ReadyAt = Time.time + seconds, LastDrain = Time.time,
                At = SurveyStations.BlockOf(station.position).ToVector3() + new Vector3(0.5f, 0f, 0.5f)
            });
            Answer(playerId, entityId, seconds, "");
        }

        public static void Tick()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (reads.Count == 0 || world == null)
            {
                return;
            }

            for (var i = reads.Count - 1; i >= 0; i--)
            {
                var r = reads[i];
                var station = world.GetEntity(r.Entity) as EntitySurveyStation;
                var battery = station?.Battery();
                var why = station == null ? "the station is gone" : battery == null ? "no battery" : null;
                if (why == null)
                {
                    var capacity = StationMath.Capacity(Mathf.Max(1, (int)battery.Quality));
                    battery.UseTimes = StationMath.Drain(battery.UseTimes, capacity, Time.time - r.LastDrain, r.Seconds);
                    r.LastDrain = Time.time;
                    why = StationMath.Flat(battery.UseTimes, capacity) && Time.time < r.ReadyAt ? "the battery ran flat" : null;
                }

                if (why != null)
                {
                    reads.RemoveAt(i);
                    Send(r.Player, NetPackageManager.GetPackage<NetPackageTbmStationDone>().Setup(r.Entity, why, null));
                    continue;
                }

                var done = Mathf.Clamp01(1f - (r.ReadyAt - Time.time) / Mathf.Max(0.1f, r.Seconds));
                while (r.Tries < SurveyAmbush.Tries.Length && done >= SurveyAmbush.Tries[r.Tries] && Time.time < r.ReadyAt)
                {
                    SurveyAmbush.Try(world.GetEntity(r.Player) as EntityPlayer, SurveyStations.StationInstruments, "try " + (r.Tries + 1) + " of a station read");
                    r.Tries++;
                }

                if (Time.time < r.ReadyAt)
                {
                    continue;
                }

                reads.RemoveAt(i);
                finished[r.Player] = r.At;
                var chunks = new List<StationChunk>();
                for (var cx = Mathf.FloorToInt((r.At.x - r.Radius) / 16f); cx <= Mathf.FloorToInt((r.At.x + r.Radius) / 16f); cx++)
                {
                    for (var cz = Mathf.FloorToInt((r.At.z - r.Radius) / 16f); cz <= Mathf.FloorToInt((r.At.z + r.Radius) / 16f); cz++)
                    {
                        var loaded = world.GetChunkFromWorldPos(new Vector3i(cx * 16 + 8, 64, cz * 16 + 8)) != null;
                        chunks.Add(new StationChunk
                        {
                            Cx = cx, Cz = cz,
                            Reading = loaded ? Survey.ReadForClient(world, cx, cz, 2, SurveyStations.StationInstruments, false, Survey.Disc(r.At, r.Radius)) : null
                        });
                    }
                }

                Send(r.Player, NetPackageManager.GetPackage<NetPackageTbmStationDone>().Setup(r.Entity, "", chunks));
            }
        }

        /// <summary>Server side: a joined player's read earned a buried cache.</summary>
        internal static void Bury(World world, int playerId, int x, int z)
        {
            Vector3 at;
            if (!finished.TryGetValue(playerId, out at) || Mathf.Abs(x + 0.5f - at.x) > BuryReach || Mathf.Abs(z + 0.5f - at.z) > BuryReach)
            {
                return;
            }

            finished.Remove(playerId); // one cache for one read
            var y = SurveyStations.BuryCache(world, x, z);
            if (y >= 0)
            {
                Send(playerId, NetPackageManager.GetPackage<NetPackageTbmCacheBuried>().Setup(new Vector3i(x, y, z)));
            }
        }

        public static void Clear()
        {
            reads.Clear();
            finished.Clear();
        }
    }

    /// <summary>One chunk of a station's disc, or null where the server did not have it loaded.</summary>
    internal struct StationChunk
    {
        public int Cx, Cz;
        public Survey.ChunkReading Reading;
    }

    /// <summary>Client -> server: start the station's read (<c>radius</c> &gt; 0), or bury the cache its read earned (radius 0: x and z).</summary>
    [Preserve]
    public class NetPackageTbmStation : NetPackage
    {
        private int entityId, radius, x, z;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmStation Setup(int _entityId, int _radius, int _x = 0, int _z = 0)
        {
            entityId = _entityId;
            radius = _radius;
            x = _x;
            z = _z;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            entityId = _reader.ReadInt32();
            radius = _reader.ReadInt32();
            x = _reader.ReadInt32();
            z = _reader.ReadInt32();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(entityId);
            w.Write(radius);
            w.Write(x);
            w.Write(z);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null || Sender == null)
            {
                return;
            }

            if (radius > 0)
            {
                RemoteStations.Start(_world, Sender.entityId, entityId, radius);
            }
            else
            {
                RemoteStations.Bury(_world, Sender.entityId, x, z);
            }
        }
    }

    /// <summary>Server -> client: the read has started, or why not.</summary>
    [Preserve]
    public class NetPackageTbmStationStarted : NetPackage
    {
        private int entityId;
        private float seconds;
        private string refusal = "";

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmStationStarted Setup(int _entityId, float _seconds, string _refusal)
        {
            entityId = _entityId;
            seconds = _seconds;
            refusal = _refusal;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            entityId = _reader.ReadInt32();
            seconds = _reader.ReadSingle();
            refusal = _reader.ReadString();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(entityId);
            w.Write(seconds);
            w.Write(refusal);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null)
            {
                SurveyStations.RemoteStarted(entityId, seconds, refusal);
            }
        }
    }

    /// <summary>Server -> client: what the station read, or why the read was cancelled.</summary>
    [Preserve]
    public class NetPackageTbmStationDone : NetPackage
    {
        private int entityId;
        private string cancelled = "";
        private List<StationChunk> chunks = new List<StationChunk>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        internal NetPackageTbmStationDone Setup(int _entityId, string _cancelled, List<StationChunk> _chunks)
        {
            entityId = _entityId;
            cancelled = _cancelled;
            chunks = _chunks ?? new List<StationChunk>();
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            entityId = _reader.ReadInt32();
            cancelled = _reader.ReadString();
            var n = _reader.ReadUInt16();
            chunks = new List<StationChunk>(n);
            for (var i = 0; i < n; i++)
            {
                var c = new StationChunk { Cx = _reader.ReadInt32(), Cz = _reader.ReadInt32() };
                c.Reading = _reader.ReadBoolean() ? Survey.ChunkReading.Read(_reader) : null;
                chunks.Add(c);
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(entityId);
            w.Write(cancelled);
            w.Write((ushort)chunks.Count);
            foreach (var c in chunks)
            {
                w.Write(c.Cx);
                w.Write(c.Cz);
                w.Write(c.Reading != null);
                c.Reading?.Write(w);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null)
            {
                SurveyStations.RemoteDone(entityId, cancelled, chunks);
            }
        }
    }

    /// <summary>Server -> client: where the cache went, for the map.</summary>
    [Preserve]
    public class NetPackageTbmCacheBuried : NetPackage
    {
        private Vector3i at;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmCacheBuried Setup(Vector3i _at)
        {
            at = _at;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            at = StreamUtils.ReadVector3i(_reader);
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            StreamUtils.Write(_writer, at);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null && !Survey.Caches.Contains(at))
            {
                Survey.Caches.Add(at);
                Survey.Version++;
                Survey.Save();
            }
        }
    }
}

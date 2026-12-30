using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// A joined player's drone on a survey. The drone is the server's: the player's game says where it should go, the server flies it (height, obstacles) and says where it is.
    /// The player's game may not even hold the drone when it is far off, so nothing here needs it to.
    /// </summary>
    internal static class RemoteDrone
    {
        private const float SendEvery = 0.25f;
        private const float Silence = 5f; // the server lets a drone go when its player's game stops talking

        // ---- the joined player's side ----

        private sealed class Seen
        {
            public Vector3 Pos;
            public bool Gone;
            public float SentAt;
        }

        private static readonly Dictionary<int, Seen> seen = new Dictionary<int, Seen>();

        public static void Begin(EntityDrone d)
        {
            seen[d.entityId] = new Seen { Pos = d.position };
        }

        public static Vector3 Position(int id)
        {
            Seen s;
            return seen.TryGetValue(id, out s) ? s.Pos : Vector3.zero;
        }

        /// <summary>The drones the server is flying for this player, where it last said they were: the game unloads them here once they are far off.</summary>
        public static IEnumerable<KeyValuePair<int, Vector3>> Flown()
        {
            foreach (var pair in seen)
            {
                if (!pair.Value.Gone)
                {
                    yield return new KeyValuePair<int, Vector3>(pair.Key, pair.Value.Pos);
                }
            }

            var me = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
            foreach (var job in WorksiteNet.Jobs())
            {
                if (me != null && job.Owner == me.entityId)
                {
                    yield return new KeyValuePair<int, Vector3>(job.Drone, job.Pos);
                }
            }
        }

        /// <summary>The server is flying this drone, so what it says beats what this game holds.</summary>
        public static bool Flies(int id)
        {
            Seen s;
            if (seen.TryGetValue(id, out s) && !s.Gone)
            {
                return true;
            }

            foreach (var flown in Flown())
            {
                if (flown.Key == id)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Server side: a player is flying this drone on a survey.</summary>
        public static bool Piloted(int id)
        {
            return pilots.ContainsKey(id);
        }

        public static bool Gone(int id)
        {
            Seen s;
            return !seen.TryGetValue(id, out s) || s.Gone;
        }

        /// <summary>Send the drone towards the path 8 m ahead, high enough for the stretch round it; hovering keeps it where it is.</summary>
        public static void Fly(int id, ISurveyArea path, double along, float speed, bool hover)
        {
            Seen s;
            if (!seen.TryGetValue(id, out s) || Time.time - s.SentAt < SendEvery)
            {
                return;
            }

            s.SentAt = Time.time;
            double x, z;
            path.PathPoint(along + 8, out x, out z);
            var target = hover ? new Vector2(s.Pos.x, s.Pos.z) : new Vector2((float)x, (float)z);
            var stretch = new List<Vector2>();
            for (var k = -Cruise.Behind; k <= Cruise.Ahead; k += Cruise.Step)
            {
                path.PathPoint(System.Math.Max(0.0, along + k), out x, out z);
                stretch.Add(new Vector2((float)x, (float)z));
            }

            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                NetPackageManager.GetPackage<NetPackageTbmDroneFly>().Setup(id, false, target, speed, DroneLane.Clearance, stretch));
        }

        /// <summary>The flight is over: the drone follows its player again.</summary>
        public static void End(int id)
        {
            if (seen.Remove(id))
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                    NetPackageManager.GetPackage<NetPackageTbmDroneFly>().Setup(id, true, Vector2.zero, 0f, 0f, new List<Vector2>()));
            }
        }

        internal static void At(int id, Vector3 pos, bool gone)
        {
            Seen s;
            if (seen.TryGetValue(id, out s))
            {
                s.Pos = pos;
                s.Gone = gone;
            }
        }

        // ---- the server's side ----

        private sealed class Pilot
        {
            public EntityDrone Drone;
            public int Owner;
            public Vector2 Target;
            public List<Vector2> Stretch;
            public float Speed, Clearance, Heard, Boost, CheckAt, ReportAt;
            public Vector3 CheckedFrom;
            public ChunkManager.ChunkObserver Observer;
            public readonly DroneAvoid Avoid = new DroneAvoid();
            public readonly Cruise Cruise = new Cruise();
            public readonly HashSet<long> Mapped = new HashSet<long>(); // chunks whose map picture this flight has sent
            public float MapAt;
        }

        private static readonly Dictionary<int, Pilot> pilots = new Dictionary<int, Pilot>();

        internal static void Order(World world, int playerId, int droneId, bool end, Vector2 target, float speed, float clearance, List<Vector2> stretch)
        {
            Pilot p;
            pilots.TryGetValue(droneId, out p);
            if (p != null && p.Owner != playerId)
            {
                return;
            }

            if (end)
            {
                if (p != null)
                {
                    End(droneId, p);
                }

                return;
            }

            if (p == null)
            {
                var d = world.GetEntity(droneId) as EntityDrone;
                if (d == null || d.IsDead() || !d.belongsToPlayerId(playerId) || Fleet.JobOf(droneId) != null)
                {
                    Report(playerId, droneId, Vector3.zero, true);
                    return;
                }

                d.SentryMode(); // order Stay: the game does not pull it back to its owner
                d.SpeedFlying = Mathf.Min(speed, 14f);
                pilots[droneId] = p = new Pilot
                {
                    Drone = d, Owner = playerId, CheckedFrom = d.position, CheckAt = Time.time + 1f,
                    Observer = GameManager.Instance.AddChunkObserver(d.position, false, (int)SurveyFlight.DroneView, -1)
                };
            }

            p.Target = target;
            p.Speed = Mathf.Clamp(speed, 0f, 14f);
            p.Clearance = Mathf.Clamp(clearance, 0f, 200f);
            p.Stretch = stretch;
            p.Heard = Time.time;
        }

        /// <summary>Server side: the owner calls this drone home, so stop steering it.</summary>
        internal static void Recall(int droneId, int playerId)
        {
            Pilot p;
            if (pilots.TryGetValue(droneId, out p) && p.Owner == playerId)
            {
                Report(playerId, droneId, p.Drone != null ? p.Drone.position : p.CheckedFrom, true);
                End(droneId, p);
            }
        }

        public static void Tick()
        {
            if (pilots.Count == 0)
            {
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            foreach (var id in new List<int>(pilots.Keys))
            {
                var p = pilots[id];
                var d = p.Drone;
                if (d == null || d.IsDead() || d.GetState() == EntityDrone.State.Shutdown)
                {
                    Report(p.Owner, id, p.CheckedFrom, true);
                    End(id, p);
                    continue;
                }

                if (Time.time - p.Heard > Silence)
                {
                    End(id, p);
                    continue;
                }

                Steer(world, p);
                RevealMap(world, p);
                if (Time.time >= p.ReportAt)
                {
                    p.ReportAt = Time.time + SendEvery;
                    Report(p.Owner, id, d.position, false);
                }
            }
        }

        private static void Steer(World world, Pilot p)
        {
            var d = p.Drone;
            var pos = d.position;
            p.Observer.SetPosition(pos);
            var y = pos.y;
            var aim = new Vector3(p.Target.x, y, p.Target.y);
            if (world.GetChunkFromWorldPos(new Vector3i((int)aim.x, 64, (int)aim.z)) != null)
            {
                var required = -1f;
                if (p.Cruise.Due())
                {
                    var top = DroneAvoid.Top(world, pos.x, pos.z);
                    foreach (var s in p.Stretch)
                    {
                        if (world.GetChunkFromWorldPos(new Vector3i((int)s.x, 64, (int)s.y)) != null)
                        {
                            top = Mathf.Max(top, DroneAvoid.Top(world, s.x, s.y));
                        }
                    }

                    required = top;
                }

                y = p.Cruise.Update(required, p.Clearance) + p.Boost;
            }

            var going = new Vector2(aim.x - pos.x, aim.z - pos.z).magnitude > 2f;
            if (Time.time >= p.CheckAt)
            {
                var moved = (pos - p.CheckedFrom).magnitude;
                p.Boost = going && moved < p.Speed * 0.25f ? Mathf.Min(p.Boost + 6f, 40f) : Mathf.Max(0f, p.Boost - 2f);
                p.CheckedFrom = pos;
                p.CheckAt = Time.time + 1f;
            }

            var step = new Vector3(aim.x, y, aim.z) - pos;
            if (step.magnitude > SurveyFlight.Reach)
            {
                step = step.normalized * SurveyFlight.Reach;
            }

            d.SentryPos = p.Avoid.Steer(d, pos + step, going);
            d.currentSpeedFlying = p.Speed;
        }

        /// <summary>
        /// Uncover the map within four chunks of the drone, as the game does round a player. A joined game has no blocks that far off to draw it from,
        /// so the server notes it in the map it keeps for that player and sends the pictures on.
        /// </summary>
        private static void RevealMap(World world, Pilot p)
        {
            if (Time.time < p.MapAt)
            {
                return;
            }

            p.MapAt = Time.time + 0.5f; // a chunk that is still loading is picked up on a later turn
            var owner = world.GetEntity(p.Owner) as EntityPlayer;
            var client = SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(p.Owner);
            if (owner == null || client == null)
            {
                return;
            }

            var db = owner.ChunkObserver != null ? owner.ChunkObserver.mapDatabase : null;
            var pos = p.Drone.position;
            int cx = World.toChunkXZ((int)pos.x), cz = World.toChunkXZ((int)pos.z);
            var keys = new List<int>();
            var pieces = new List<ushort[]>();
            for (var i = -4; i <= 4; i++)
            {
                for (var j = -4; j <= 4; j++)
                {
                    var key = WorldChunkCache.MakeChunkKey(cx + i, cz + j);
                    if (p.Mapped.Contains(key))
                    {
                        continue;
                    }

                    var chunk = world.GetChunkSync(cx + i, cz + j) as Chunk;
                    if (chunk == null || chunk.NeedsDecoration)
                    {
                        continue;
                    }

                    var colours = chunk.GetMapColors();
                    p.Mapped.Add(key);
                    db?.Add(cx + i, cz + j, colours);
                    keys.Add(IMapChunkDatabase.ToChunkDBKey(cx + i, cz + j));
                    pieces.Add(colours);
                }
            }

            if (keys.Count > 0)
            {
                client.SendPackage(NetPackageManager.GetPackage<NetPackageMapChunks>().Setup(p.Owner, keys, pieces));
            }
        }

        private static void Report(int playerId, int droneId, Vector3 pos, bool gone)
        {
            var client = SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(playerId);
            client?.SendPackage(NetPackageManager.GetPackage<NetPackageTbmDroneAt>().Setup(droneId, pos, gone));
        }

        private static void End(int id, Pilot p)
        {
            pilots.Remove(id);
            if (p.Observer != null && GameManager.Instance.World != null)
            {
                GameManager.Instance.RemoveChunkObserver(p.Observer);
            }

            if (p.Drone != null && !p.Drone.IsDead() && p.Drone.GetState() != EntityDrone.State.Shutdown)
            {
                DroneLane.Release(p.Drone);
                p.Drone.FollowMode(); // the game brings a following drone to its owner from beyond 32 m
            }
        }

        /// <summary>The world is closing.</summary>
        public static void Clear()
        {
            foreach (var id in new List<int>(pilots.Keys))
            {
                End(id, pilots[id]);
            }

            seen.Clear();
        }
    }

    /// <summary>Client -> server: fly my drone towards here (or stop flying it).</summary>
    [Preserve]
    public class NetPackageTbmDroneFly : NetPackage
    {
        private int droneId;
        private bool end;
        private Vector2 target;
        private float speed, clearance;
        private List<Vector2> stretch = new List<Vector2>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmDroneFly Setup(int _droneId, bool _end, Vector2 _target, float _speed, float _clearance, List<Vector2> _stretch)
        {
            droneId = _droneId;
            end = _end;
            target = _target;
            speed = _speed;
            clearance = _clearance;
            stretch = _stretch;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            droneId = _reader.ReadInt32();
            end = _reader.ReadBoolean();
            target = new Vector2(_reader.ReadSingle(), _reader.ReadSingle());
            speed = _reader.ReadSingle();
            clearance = _reader.ReadSingle();
            var n = _reader.ReadByte();
            stretch = new List<Vector2>(n);
            for (var i = 0; i < n; i++)
            {
                stretch.Add(new Vector2(_reader.ReadSingle(), _reader.ReadSingle()));
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(droneId);
            w.Write(end);
            w.Write(target.x);
            w.Write(target.y);
            w.Write(speed);
            w.Write(clearance);
            w.Write((byte)stretch.Count);
            foreach (var s in stretch)
            {
                w.Write(s.x);
                w.Write(s.y);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null && Sender != null)
            {
                RemoteDrone.Order(_world, Sender.entityId, droneId, end, target, speed, clearance, stretch);
            }
        }
    }

    /// <summary>Server -> client: where your drone is.</summary>
    [Preserve]
    public class NetPackageTbmDroneAt : NetPackage
    {
        private int droneId;
        private Vector3 pos;
        private bool gone;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmDroneAt Setup(int _droneId, Vector3 _pos, bool _gone)
        {
            droneId = _droneId;
            pos = _pos;
            gone = _gone;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            droneId = _reader.ReadInt32();
            pos = new Vector3(_reader.ReadSingle(), _reader.ReadSingle(), _reader.ReadSingle());
            gone = _reader.ReadBoolean();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(droneId);
            w.Write(pos.x);
            w.Write(pos.y);
            w.Write(pos.z);
            w.Write(gone);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            RemoteDrone.At(droneId, pos, gone);
        }
    }
}

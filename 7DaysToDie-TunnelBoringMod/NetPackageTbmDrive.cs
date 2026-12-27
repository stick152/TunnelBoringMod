using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>Server -> the player seated on a carrier: the cells dug for it, so that player's game, which simulates the vehicle, can drive it.</summary>
    [Preserve]
    public class NetPackageTbmDrive : NetPackage
    {
        private int carrierId;
        private bool full; // the whole trail still ahead (a new rider), not just the new cells
        private int phase, speed;
        private float offsetY, yaw;
        private readonly List<Vector3> points = new List<Vector3>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmDrive Setup(int _carrierId, bool _full, JobState _phase, int _speed, float _offsetY, float _yaw, List<Vector3> _points)
        {
            carrierId = _carrierId;
            full = _full;
            phase = (int)_phase;
            speed = _speed;
            offsetY = _offsetY;
            yaw = _yaw;
            points.Clear(); // packages are pooled
            points.AddRange(_points);
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            carrierId = _reader.ReadInt32();
            full = _reader.ReadBoolean();
            phase = _reader.ReadByte();
            speed = _reader.ReadInt32();
            offsetY = _reader.ReadSingle();
            yaw = _reader.ReadSingle();
            points.Clear();
            for (var n = _reader.ReadInt32(); n > 0; n--)
            {
                points.Add(new Vector3(_reader.ReadSingle(), _reader.ReadSingle(), _reader.ReadSingle()));
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(carrierId);
            w.Write(full);
            w.Write((byte)phase);
            w.Write(speed);
            w.Write(offsetY);
            w.Write(yaw);
            w.Write(points.Count);
            foreach (var p in points)
            {
                w.Write(p.x);
                w.Write(p.y);
                w.Write(p.z);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            var vehicle = _world?.GetEntity(carrierId) as EntityVehicle;
            if (vehicle != null)
            {
                CarrierDrive.FromServer(vehicle, full, (JobState)phase, speed, offsetY, yaw, points);
            }
        }
    }
}

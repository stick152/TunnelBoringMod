using System.Collections.Generic;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>Server -> client: a player's own work orders on one machine, for the History list of a player who is not the host.</summary>
    [Preserve]
    public class NetPackageTbmHistory : NetPackage
    {
        private int carrierId, diggerId;
        private Vector3i pos;
        private readonly List<HistRecord> records = new List<HistRecord>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmHistory Setup(int _carrierId, int _diggerId, Vector3i _pos, List<HistRecord> _records)
        {
            carrierId = _carrierId;
            diggerId = _diggerId;
            pos = _pos;
            records.Clear(); // packages are pooled
            for (var i = 0; i < _records.Count && i < HistoryLink.MostSent; i++)
            {
                records.Add(_records[i]);
            }

            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            carrierId = _reader.ReadInt32();
            diggerId = _reader.ReadInt32();
            pos = StreamUtils.ReadVector3i(_reader);
            records.Clear();
            for (var n = _reader.ReadInt32(); n > 0; n--)
            {
                var rootId = _reader.ReadInt32();
                var number = _reader.ReadInt32();
                var metres = _reader.ReadInt32();
                var undone = _reader.ReadBoolean();
                var text = _reader.ReadString();
                var detail = _reader.ReadString();
                records.Add(HistRecord.Sent(rootId, number, metres, undone, text, detail));
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(carrierId);
            w.Write(diggerId);
            StreamUtils.Write(_writer, pos);
            w.Write(records.Count);
            foreach (var r in records)
            {
                w.Write(r.RootId);
                w.Write(r.Number);
                w.Write(r.Metres);
                w.Write(r.Undone);
                w.Write(r.Text);
                w.Write(r.Detail);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            HistoryLink.Receive(carrierId, diggerId, pos, records);
        }
    }
}

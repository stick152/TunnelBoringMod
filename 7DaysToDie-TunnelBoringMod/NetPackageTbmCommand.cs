using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>Client -> server: start or stop the boring job of the console at a position.</summary>
    [Preserve]
    public class NetPackageTbmCommand : NetPackage
    {
        private const float MaxReachSq = 16f * 16f;

        private Vector3i pos;
        private bool start;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmCommand Setup(Vector3i _pos, bool _start)
        {
            pos = _pos;
            start = _start;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            pos = StreamUtils.ReadVector3i(_reader);
            start = _reader.ReadBoolean();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            StreamUtils.Write(_writer, pos);
            ((System.IO.BinaryWriter)_writer).Write(start); // cast avoids PooledBinaryWriter overloads that need System.Memory types
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null || Sender == null || !Sender.bAttachedToEntity)
            {
                return;
            }

            var player = _world.GetEntity(Sender.entityId) as EntityPlayer;
            if (player == null || (player.position - pos.ToVector3Center()).sqrMagnitude > MaxReachSq)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Rejected command from {Sender} for {pos}: not in reach");
                return;
            }

            BoringJobs.Handle(_world, pos, start);
        }
    }
}

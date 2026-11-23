using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>Client -> server: start (with a program text and facing) or stop the boring job of the console at a position.</summary>
    [Preserve]
    public class NetPackageTbmCommand : NetPackage
    {
        private const float MaxReachSq = 16f * 16f;

        private Vector3i pos;
        private bool start;
        private string program = "";
        private int yawIndex;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmCommand Setup(Vector3i _pos, bool _start, string _program, int _yawIndex)
        {
            pos = _pos;
            start = _start;
            program = _program ?? "";
            yawIndex = _yawIndex;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            pos = StreamUtils.ReadVector3i(_reader);
            start = _reader.ReadBoolean();
            program = _reader.ReadString();
            yawIndex = _reader.ReadByte();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            StreamUtils.Write(_writer, pos);
            // cast avoids PooledBinaryWriter overloads that need System.Memory types
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(start);
            w.Write(program);
            w.Write((byte)yawIndex);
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

            if (start)
            {
                if (program.Length > BoreProgram.MaxTextLength)
                {
                    return;
                }

                BoringJobs.Start(_world, pos, program, yawIndex, player.entityId);
            }
            else
            {
                BoringJobs.Stop(pos);
            }
        }
    }
}

using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>Server -> client: the live and halted status text of a machine, for the window of a player who is not the host.</summary>
    [Preserve]
    public class NetPackageTbmStatus : NetPackage
    {
        public static int CachedCarrier;
        public static Vector3i CachedPos;
        public static string CachedLive = "", CachedHalted = "";
        public static float CachedProgress;
        public static int CachedControl; // which button the machine's panel should show: 0 Start, 1 Stop, 2 Resume and Discard

        private int carrierId;
        private Vector3i pos;
        private string live = "", halted = "";
        private float progress;
        private int control;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmStatus Setup(int _carrierId, Vector3i _pos, string _live, string _halted, float _progress, int _control)
        {
            carrierId = _carrierId;
            pos = _pos;
            live = _live ?? "";
            halted = _halted ?? "";
            progress = _progress;
            control = _control;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            carrierId = _reader.ReadInt32();
            pos = StreamUtils.ReadVector3i(_reader);
            live = _reader.ReadString();
            halted = _reader.ReadString();
            progress = _reader.ReadSingle();
            control = _reader.ReadByte();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(carrierId);
            StreamUtils.Write(_writer, pos);
            w.Write(live);
            w.Write(halted);
            w.Write(progress);
            w.Write((byte)control);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            CachedCarrier = carrierId;
            CachedPos = pos;
            CachedLive = live;
            CachedHalted = halted;
            CachedProgress = progress;
            CachedControl = control;
        }
    }
}

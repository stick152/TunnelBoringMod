using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>Client -> server: "I am mining, fighting or aiming", so the server keeps my following drone out of the way. No payload: the sender says who.</summary>
    [Preserve]
    public class NetPackageTbmBusy : NetPackage
    {
        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmBusy Setup()
        {
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null && Sender != null)
            {
                DroneCompanion.MarkBusy(Sender.entityId);
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// Client -> server, for a joined player picking up a carrier or digger: first "what does it hold?", then, once the player's backpack is known to have room,
    /// "it is mine now", which empties the server's copy. The server's storage is the real one; the client's copy may never have been filled.
    /// </summary>
    [Preserve]
    public class NetPackageTbmPickup : NetPackage
    {
        private const float MaxReachSq = 16f * 16f;

        private int entityId;
        private bool taken;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmPickup Setup(int _entityId, bool _taken)
        {
            entityId = _entityId;
            taken = _taken;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            entityId = _reader.ReadInt32();
            taken = _reader.ReadBoolean();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(entityId);
            w.Write(taken);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null || Sender == null)
            {
                return;
            }

            var player = _world.GetEntity(Sender.entityId) as EntityPlayer;
            var machine = _world.GetEntity(entityId);
            if (player == null || machine == null || (player.position - machine.position).sqrMagnitude > MaxReachSq)
            {
                return;
            }

            var contents = new List<ItemStack>();
            var refusal = CarrierPickup.ServerTake(machine, taken, contents);
            if (!taken)
            {
                Sender.SendPackage(NetPackageManager.GetPackage<NetPackageTbmPickupContents>().Setup(entityId, refusal, contents));
            }
        }
    }

    /// <summary>Server -> client: what the machine holds, or why it cannot be picked up.</summary>
    [Preserve]
    public class NetPackageTbmPickupContents : NetPackage
    {
        private int entityId;
        private string refusal = "";
        private IList<ItemStack> contents = new List<ItemStack>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmPickupContents Setup(int _entityId, string _refusal, IList<ItemStack> _contents)
        {
            entityId = _entityId;
            refusal = _refusal ?? "";
            contents = _contents;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            entityId = _reader.ReadInt32();
            refusal = _reader.ReadString();
            contents = GameUtils.ReadItemStack(_reader);
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(entityId);
            w.Write(refusal);
            GameUtils.WriteItemStack(_writer, contents);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null)
            {
                CarrierPickup.ContentsArrived(_world, entityId, refusal, contents);
            }
        }
    }
}

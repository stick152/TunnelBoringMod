using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>A joined player calling drones home: the drones are the server's (the unloaded ones are only there), so it does the work and answers.</summary>
    internal static class DroneHome
    {
        internal static string Ask(int droneId, bool all)
        {
            // a survey this game is flying would go on steering the drone
            if (SurveyFlight.Flying && (all || !RemoteDrone.Gone(droneId)))
            {
                SurveyFlight.Cancel();
            }

            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmDroneHome>().Setup(droneId, all, false));
            return "Asked the server.";
        }
    }

    /// <summary>Client -> server: call my drone (or all of them) home.</summary>
    [Preserve]
    public class NetPackageTbmDroneHome : NetPackage
    {
        private int droneId;
        private bool all, fetch;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmDroneHome Setup(int _droneId, bool _all, bool _fetch)
        {
            fetch = _fetch;
            droneId = _droneId;
            all = _all;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            droneId = _reader.ReadInt32();
            all = _reader.ReadBoolean();
            fetch = _reader.ReadBoolean();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(droneId);
            w.Write(all);
            w.Write(fetch);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            var player = _world != null && Sender != null ? _world.GetEntity(Sender.entityId) as EntityPlayer : null;
            if (player == null)
            {
                return;
            }

            var text = all ? DroneLane.CallAllHome(player) : DroneLane.CallHome(player, droneId, fetch);
            Tbm.Log.Out("Player " + Sender.entityId + " calls drones home: " + text);
            Sender.SendPackage(NetPackageManager.GetPackage<NetPackageTbmDroneHomed>().Setup(text));
        }
    }

    /// <summary>Server -> client: what came of calling the drones home.</summary>
    [Preserve]
    public class NetPackageTbmDroneHomed : NetPackage
    {
        private string text = "";

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmDroneHomed Setup(string _text)
        {
            text = _text;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            text = _reader.ReadString();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            ((System.IO.BinaryWriter)_writer).Write(text);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            Tbm.Log.Out("Drones (server): " + text);
            var me = _world != null ? _world.GetPrimaryPlayer() : null;
            if (me != null)
            {
                GameManager.ShowTooltip(me, text);
            }
        }
    }
}

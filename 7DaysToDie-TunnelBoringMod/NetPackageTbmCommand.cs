using FieldbookCore;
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
        private int carrierId;
        private int supportEvery;
        private int torchEvery;
        private int lining;
        private int frame;
        private int size;
        private int tunnel;
        private int jobId; // undo / redo of one history entry
        private int amount; // undo: 0 whole program, -1 last instruction, N metres
        private int action = -1; // 2 resume, 3 clear, 4 status, 5 undo, 6 redo, 7 / 8 undo / redo one work order, 9 speed, 10 / 11 carrier / shaft history; otherwise start / stop by the flag

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmCommand Setup(Vector3i _pos, bool _start, string _program, int _yawIndex, int _carrierId = 0, int _supportEvery = 0, int _torchEvery = 0, int _lining = 0, int _action = -1, int _frame = 0, int _size = 0, int _tunnel = 0, int _amount = 0, int _jobId = 0)
        {
            pos = _pos;
            start = _start;
            program = _program ?? "";
            yawIndex = _yawIndex;
            carrierId = _carrierId;
            supportEvery = _supportEvery;
            torchEvery = _torchEvery;
            lining = _lining;
            frame = _frame;
            size = _size;
            tunnel = _tunnel;
            action = _action;
            amount = _amount;
            jobId = _jobId;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            pos = StreamUtils.ReadVector3i(_reader);
            start = _reader.ReadBoolean();
            program = _reader.ReadString();
            yawIndex = _reader.ReadByte();
            carrierId = _reader.ReadInt32();
            supportEvery = _reader.ReadInt32();
            torchEvery = _reader.ReadInt32();
            lining = _reader.ReadInt32();
            action = _reader.ReadInt32();
            frame = _reader.ReadInt32();
            size = _reader.ReadInt32();
            tunnel = _reader.ReadInt32();
            amount = _reader.ReadInt32();
            jobId = _reader.ReadInt32();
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
            w.Write(carrierId);
            w.Write(supportEvery);
            w.Write(torchEvery);
            w.Write(lining);
            w.Write(action);
            w.Write(frame);
            w.Write(size);
            w.Write(tunnel);
            w.Write(amount);
            w.Write(jobId);
        }

        private static bool HoldsLaptop(EntityPlayer player)
        {
            return Laptop.Holds(player); // the laptop shell says what a laptop is
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null || Sender == null)
            {
                return;
            }

            var player = _world.GetEntity(Sender.entityId) as EntityPlayer;
            var laptop = HoldsLaptop(player); // the handheld laptop controls a carrier from anywhere
            if (!Sender.bAttachedToEntity && !laptop)
            {
                return;
            }

            var target = pos.ToVector3Center();
            if (carrierId != 0)
            {
                var vehicle = _world.GetEntity(carrierId) as EntityVehicle;
                if (vehicle == null)
                {
                    return;
                }

                target = vehicle.position;
            }

            if (player == null || (!laptop && (player.position - target).sqrMagnitude > MaxReachSq))
            {
                Tbm.Log.Warning($"Rejected command from {Sender} for {pos}: not in reach");
                return;
            }

            if (action == HistoryLink.CarrierRequest)
            {
                Sender.SendPackage(NetPackageManager.GetPackage<NetPackageTbmHistory>().Setup(carrierId, 0, pos, HistoryLink.CarrierHere(player.entityId, carrierId)));
            }
            else if (action == HistoryLink.ShaftRequest)
            {
                Sender.SendPackage(NetPackageManager.GetPackage<NetPackageTbmHistory>().Setup(0, jobId, pos, HistoryLink.ShaftHere(player.entityId, pos, jobId)));
            }
            else if (action == 4)
            {
                float progress;
                var live = BoringJobs.DescribeLive(carrierId, pos, out progress);
                var halted = BoringJobs.DescribeHalted(carrierId, pos);
                Sender.SendPackage(NetPackageManager.GetPackage<NetPackageTbmStatus>().Setup(carrierId, pos, live, halted, progress, BoringJobs.ControlState(carrierId, pos)));
            }
            else if (action == 2)
            {
                BoringJobs.Resume(carrierId, pos, player.entityId, program);
            }
            else if (action == 5)
            {
                BoringJobs.UndoLast(carrierId, pos, player.entityId, amount);
            }
            else if (action == 6)
            {
                BoringJobs.RedoLast(carrierId, pos, player.entityId);
            }
            else if (action == 7)
            {
                BoringJobs.UndoJob(player.entityId, carrierId, jobId, amount);
            }
            else if (action == 8)
            {
                BoringJobs.RedoJob(player.entityId, carrierId, jobId);
            }
            else if (action == 9)
            {
                BoringJobs.SetSpeed(carrierId, amount);
            }
            else if (action == 3)
            {
                BoringJobs.ClearHalted(carrierId, pos, player.entityId);
            }
            else if (start)
            {
                if (program.Length > BoreProgram.MaxTextLength)
                {
                    return;
                }

                if (carrierId != 0)
                {
                    BoringJobs.StartCarrier(_world, carrierId, program, player.entityId, supportEvery, torchEvery, lining, frame, size, tunnel);
                }
                else
                {
                    BoringJobs.Start(_world, pos, program, yawIndex, player.entityId, lining, frame, size, tunnel);
                }
            }
            else if (carrierId != 0)
            {
                BoringJobs.StopCarrier(carrierId);
            }
            else
            {
                BoringJobs.Stop(pos);
            }
        }
    }
}

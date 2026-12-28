using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    // Fire on a server. The server runs the fire. A joined player's game sends it the torch and shovel blows, and is told once a second what is
    // burning round that player; it keeps a copy of those fires only to draw and sound them.

    /// <summary>One burning thing as it is sent: a tree or plant, a glowing trunk, a building block or a machine.</summary>
    internal struct FireSeen
    {
        public const byte Plant = 0, Glow = 1, Block = 2, Machine = 3;

        public byte Kind, Fuel;
        public Vector3i Pos;
        public string Name;
        public int Height;
        public float Age, Life, Flare, Peak, Grow; // peak and grow: for the heat of blocks and machines
    }

    internal static class FireNet
    {
        private const float Reach = 220f;       // further than any of it is drawn
        private const float ReachBlows = 8f;
        private static float nextSend;
        private static readonly HashSet<int> Told = new HashSet<int>(); // players last sent something, so they also hear when it is all out

        public static void Clear()
        {
            Told.Clear();
        }

        public static void ServerTick(World world)
        {
            if (!GameManager.IsDedicatedServer && world.Players.list.Count < 2)
            {
                return;
            }

            if (Time.time < nextSend && nextSend - Time.time < 2f)
            {
                return;
            }

            nextSend = Time.time + 1f;
            var all = new List<FireSeen>();
            TreeFire.Seen(all);
            BuildingFire.Seen(all);
            VehicleFire.Seen(all);
            foreach (var player in world.Players.list)
            {
                if (player is EntityPlayerLocal)
                {
                    continue;
                }

                var at = player.position;
                var near = all.FindAll(f => (f.Pos.ToVector3() - at).sqrMagnitude < Reach * Reach);
                if (near.Count == 0 && !Told.Remove(player.entityId))
                {
                    continue;
                }

                if (near.Count > 0)
                {
                    Told.Add(player.entityId);
                }

                Send(player.entityId, NetPackageManager.GetPackage<NetPackageTbmFire>().Setup(near));
            }
        }

        /// <summary>Server side: lightning has struck; let the joined players see and hear it.</summary>
        public static void Struck(Vector3 head)
        {
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendPackage(NetPackageManager.GetPackage<NetPackageTbmStrike>().Setup(head));
        }

        public static void Tell(EntityPlayer player, string text)
        {
            if (player is EntityPlayerLocal local)
            {
                GameManager.ShowTooltip(local, text);
            }
            else if (player != null)
            {
                Send(player.entityId, NetPackageManager.GetPackage<NetPackageTbmSay>().Setup(text, true));
            }
        }

        private static void Send(int playerId, NetPackage package)
        {
            SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(playerId)?.SendPackage(package);
        }

        /// <summary>Server side: a joined player's torch or shovel blow.</summary>
        public static void Blow(World world, int playerId, Vector3i pos, bool shovel)
        {
            if (!(world.GetEntity(playerId) is EntityPlayer player) || (player.position - pos.ToVector3()).magnitude > ReachBlows
                || world.GetChunkFromWorldPos(pos) == null)
            {
                return;
            }

            var hit = world.GetBlock(pos);
            if (hit.ischild)
            {
                pos = hit.Block.multiBlockPos.GetParentPos(pos, hit);
            }

            if (shovel)
            {
                TreeFire.ShovelHit(world, player, pos);
            }
            else if (!BuildingFire.TorchHit(world, player, pos))
            {
                TreeFire.TorchHit(world, player, pos, hit.Block);
            }
        }

        public static void SendBlow(Vector3i pos, bool shovel)
        {
            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmBlow>().Setup(pos, shovel));
        }
    }

    public static partial class TreeFire
    {
        internal static void Seen(List<FireSeen> into)
        {
            foreach (var b in Alight.Values)
            {
                into.Add(new FireSeen { Kind = FireSeen.Plant, Fuel = (byte)b.Fuel, Pos = b.Pos, Name = b.Name, Height = b.Height, Age = b.Age, Life = b.Life });
            }

            foreach (var s in Smoulders)
            {
                into.Add(new FireSeen { Kind = FireSeen.Glow, Pos = s.Pos, Name = s.Name, Life = s.Left });
            }
        }

        private static float clientWeatherAt;

        /// <summary>Joined player's side: what the server says is burning round them.</summary>
        internal static void Take(List<FireSeen> seen)
        {
            var keep = new HashSet<Vector3i>();
            var glow = new HashSet<Vector3i>();
            foreach (var f in seen)
            {
                if (f.Kind == FireSeen.Plant)
                {
                    keep.Add(f.Pos);
                    if (!Alight.TryGetValue(f.Pos, out var b) || b.Name != f.Name)
                    {
                        if (b != null)
                        {
                            Douse(b);
                        }

                        Alight[f.Pos] = b = Make(f.Pos, f.Name, (FireMath.Fuel)f.Fuel, f.Height, f.Life);
                        b.Age = f.Age;
                        b.Flared = f.Age >= 3f;
                    }
                    else if (Math.Abs(b.Age - f.Age) > 1.5f)
                    {
                        b.Age = f.Age;
                    }
                }
                else if (f.Kind == FireSeen.Glow)
                {
                    glow.Add(f.Pos);
                    if (!Smoulders.Exists(s => s.Pos == f.Pos))
                    {
                        Smoulders.Add(new Smoulder { Pos = f.Pos, Name = f.Name, Left = f.Life });
                    }
                }
            }

            var gone = new List<Vector3i>();
            foreach (var pos in Alight.Keys)
            {
                if (!keep.Contains(pos))
                {
                    gone.Add(pos);
                }
            }

            foreach (var pos in gone)
            {
                Douse(Alight[pos], false);
                Alight.Remove(pos);
            }

            for (var i = Smoulders.Count - 1; i >= 0; i--)
            {
                if (!glow.Contains(Smoulders[i].Pos))
                {
                    Smoulders[i].Torch?.Remove(false);
                    Smoulders.RemoveAt(i);
                }
            }

            wait = Math.Min(wait, 0.1f);
        }

        /// <summary>Joined player's side, every frame: age and draw the copies.</summary>
        private static void ClientTick(World world)
        {
            if (Alight.Count == 0 && Smoulders.Count == 0)
            {
                return;
            }

            if (Time.time >= clientWeatherAt)
            {
                clientWeatherAt = Time.time + 1f;
                Weather(world);
            }

            foreach (var b in Alight.Values)
            {
                b.Age += Time.deltaTime;
                Animate(b, Time.deltaTime);
            }

            Glow(Time.deltaTime);
            wait -= Time.deltaTime;
            if (wait <= 0)
            {
                wait = 1f;
                Draw(world);
            }
        }

        /// <summary>Joined player's side: lightning the server says has struck.</summary>
        internal static void ShowStrike(World world, Vector3 head)
        {
            Bolt(head);
            Thunder.Clap(head, world.GetPrimaryPlayer());
        }

        /// <summary>A joined player's torch or shovel blow goes to the server, which holds the fire.</summary>
        [HarmonyPatch(typeof(Block), nameof(Block.DamageBlock))]
        private static class JoinedBlows
        {
            private static bool Prefix(WorldBase _world, BlockValueRef _blockValueRef, BlockValue _blockValue, int _damagePoints,
                int _entityIdThatDamaged, ref int __result)
            {
                if (!(_world is World world) || !world.IsRemote() || _damagePoints <= 0
                    || !(world.GetEntity(_entityIdThatDamaged) is EntityPlayerLocal player) || !_blockValueRef.TryGetBlockPos(out var pos))
                {
                    return true;
                }

                if (player.inventory.holdingItem is ItemClassTorch)
                {
                    FireNet.SendBlow(pos, false);
                }
                else if (Alight.Count > 0 && player.inventory.holdingItem?.ItemTags.Test_AnySet(FastTags<TagGroup.Global>.Parse("shovel")) == true
                    && NearFire(pos))
                {
                    FireNet.SendBlow(pos, true);
                    __result = _blockValue.damage; // beating at a fire digs nothing
                    return false;
                }

                return true;
            }
        }

        private static bool NearFire(Vector3i pos)
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    for (var z = -1; z <= 1; z++)
                    {
                        if (Alight.ContainsKey(pos + new Vector3i(x, y, z)))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }

    internal static partial class BuildingFire
    {
        internal static void Seen(List<FireSeen> into)
        {
            foreach (var b in Alight.Values)
            {
                into.Add(new FireSeen { Kind = FireSeen.Block, Pos = b.Pos, Age = b.Age, Life = b.Life, Peak = (float)b.Peak, Grow = b.Grow });
            }
        }

        internal static void Take(World world, List<FireSeen> seen)
        {
            var keep = new HashSet<Vector3i>();
            foreach (var f in seen)
            {
                if (f.Kind != FireSeen.Block)
                {
                    continue;
                }

                var bv = world.GetBlock(f.Pos);
                if (bv.isair)
                {
                    continue;
                }

                keep.Add(f.Pos);
                if (!Alight.TryGetValue(f.Pos, out var b))
                {
                    Alight[f.Pos] = b = new Burning { Pos = f.Pos, Cells = Cells(world, f.Pos, bv), Life = f.Life, Peak = f.Peak, Grow = f.Grow };
                }

                b.Age = f.Age;
                b.Type = bv.type;
            }

            var gone = new List<Vector3i>();
            foreach (var pos in Alight.Keys)
            {
                if (!keep.Contains(pos))
                {
                    gone.Add(pos);
                }
            }

            foreach (var pos in gone)
            {
                Douse(Alight[pos], false);
                Alight.Remove(pos);
            }
        }

        private static float clientDrawAt;

        private static void ClientTick(World world)
        {
            if (Alight.Count == 0)
            {
                return;
            }

            foreach (var b in Alight.Values)
            {
                b.Age += Time.deltaTime;
                var strength = Mathf.Clamp01(0.25f + b.Age / 4f) * Mathf.Clamp(4f * (1f - b.Age / b.Life), 0.3f, 1f);
                b.Torch?.Step(Time.deltaTime, strength, 1f, 0.5f, b.Smokes, b.Lit, Vector3.zero);
            }

            if (Time.time >= clientDrawAt)
            {
                clientDrawAt = Time.time + 1f;
                Draw(world);
            }
        }
    }

    internal static partial class VehicleFire
    {
        internal static void Seen(List<FireSeen> into)
        {
            foreach (var b in Alight.Values)
            {
                into.Add(new FireSeen { Kind = FireSeen.Machine, Pos = b.Pos, Name = b.Name, Age = b.Age, Life = b.Life, Flare = b.Flare, Peak = (float)b.Peak });
            }
        }

        internal static void Take(World world, List<FireSeen> seen)
        {
            var keep = new HashSet<Vector3i>();
            foreach (var f in seen)
            {
                if (f.Kind != FireSeen.Machine)
                {
                    continue;
                }

                keep.Add(f.Pos);
                if (!Alight.TryGetValue(f.Pos, out var b))
                {
                    Alight[f.Pos] = b = new Burning { Pos = f.Pos, Name = f.Name, Foot = Middle(world, f.Pos), Life = f.Life, Peak = f.Peak };
                }

                if (f.Flare > 0 && b.Flare <= 0)
                {
                    b.Torch?.Flare(2f);
                }

                b.Age = f.Age;
                b.Flare = f.Flare;
            }

            var gone = new List<Vector3i>();
            foreach (var pos in Alight.Keys)
            {
                if (!keep.Contains(pos))
                {
                    gone.Add(pos);
                }
            }

            foreach (var pos in gone)
            {
                Alight[pos].Torch?.Remove(false);
                Alight.Remove(pos);
            }
        }

        private static float clientDrawAt;

        private static void ClientTick(World world)
        {
            if (Alight.Count == 0)
            {
                return;
            }

            foreach (var b in Alight.Values)
            {
                b.Age += Time.deltaTime;
                b.Flare -= Time.deltaTime;
                var strength = Mathf.Clamp01(0.15f + (float)b.Curve) * (b.Flare > 0 ? 1.4f : 1f);
                b.Torch?.Step(Time.deltaTime, strength, b.Flare > 0 ? 1.5f : 1f, 0.8f, true, true, Vector3.zero);
            }

            if (Time.time >= clientDrawAt)
            {
                clientDrawAt = Time.time + 1f;
                Draw(world);
            }
        }
    }

    /// <summary>Server -> client: what is burning round you.</summary>
    [Preserve]
    public class NetPackageTbmFire : NetPackage
    {
        private List<FireSeen> fires = new List<FireSeen>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        internal NetPackageTbmFire Setup(List<FireSeen> _fires)
        {
            fires = _fires;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            var n = _reader.ReadInt32();
            fires = new List<FireSeen>(n);
            for (var i = 0; i < n; i++)
            {
                fires.Add(new FireSeen
                {
                    Kind = _reader.ReadByte(), Fuel = _reader.ReadByte(), Pos = StreamUtils.ReadVector3i(_reader), Name = _reader.ReadString(),
                    Height = _reader.ReadInt16(), Age = _reader.ReadSingle(), Life = _reader.ReadSingle(), Flare = _reader.ReadSingle(),
                    Peak = _reader.ReadSingle(), Grow = _reader.ReadSingle()
                });
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(fires.Count);
            foreach (var f in fires)
            {
                w.Write(f.Kind);
                w.Write(f.Fuel);
                StreamUtils.Write(_writer, f.Pos);
                w.Write(f.Name ?? "");
                w.Write((short)f.Height);
                w.Write(f.Age);
                w.Write(f.Life);
                w.Write(f.Flare);
                w.Write(f.Peak);
                w.Write(f.Grow);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null || !_world.IsRemote())
            {
                return;
            }

            TreeFire.Take(fires);
            BuildingFire.Take(_world, fires);
            VehicleFire.Take(_world, fires);
        }
    }

    /// <summary>Server -> client: lightning struck here.</summary>
    [Preserve]
    public class NetPackageTbmStrike : NetPackage
    {
        private Vector3 head;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmStrike Setup(Vector3 _head)
        {
            head = _head;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            head = StreamUtils.ReadVector3(_reader);
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            StreamUtils.Write(_writer, head);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null && _world.IsRemote())
            {
                TreeFire.ShowStrike(_world, head);
            }
        }
    }

    /// <summary>Client -> server: my torch or shovel struck here.</summary>
    [Preserve]
    public class NetPackageTbmBlow : NetPackage
    {
        private Vector3i pos;
        private bool shovel;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmBlow Setup(Vector3i _pos, bool _shovel)
        {
            pos = _pos;
            shovel = _shovel;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            pos = StreamUtils.ReadVector3i(_reader);
            shovel = _reader.ReadBoolean();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            StreamUtils.Write(_writer, pos);
            ((System.IO.BinaryWriter)_writer).Write(shovel);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world != null && Sender != null)
            {
                FireNet.Blow(_world, Sender.entityId, pos, shovel);
            }
        }
    }
}

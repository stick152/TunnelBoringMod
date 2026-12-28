using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The console commands that look at or change the world itself (tbm forest, trees, mushroom). They run where the world is: a joined player's game sends them to the server,
    /// which runs them round that player, for server admins only. The server's own console has no player, so only the commands that need no place work there.
    /// </summary>
    internal static class WorldCommands
    {
        public static void FromConsole(List<string> p)
        {
            var world = GameManager.Instance.World;
            if (world == null)
            {
                Reply("No world.");
                return;
            }

            if (Tbm.Joined)
            {
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmWorldCmd>().Setup(p));
                return;
            }

            var me = world.GetPrimaryPlayer();
            Reply(Run(world, me, p));
        }

        internal static void Reply(string text)
        {
            SingletonMonoBehaviour<SdtdConsole>.Instance.Output(text);
            Tbm.Log.Out($"console: {text}");
        }

        public static string Run(World world, EntityPlayer who, List<string> p)
        {
            var at = who != null ? who.GetBlockPosition() : (Vector3i?)null;
            const string NeedsPlayer = "That needs a player's position: type it in the game's console (F1), not the server's.";
            var sub = p.Count > 0 ? p[0].ToLowerInvariant() : "";
            var verb = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            var arg = p.Count > 2 ? p[2] : "";
            int number;
            if (sub == "trees")
            {
                // tbm trees grow [radius]: each wild tree near you grows a stage now (a test aid: the real rate is 7 game days)
                if (verb != "grow")
                {
                    return "Usage: tbm trees grow [radius m]";
                }

                if (at == null)
                {
                    return NeedsPlayer;
                }

                return WildTrees.GrowNear(world, at.Value, Mathf.Clamp(int.TryParse(arg, out number) ? number : 10, 1, 60));
            }

            if (sub == "mushroom")
            {
                // tbm mushroom ripen [radius]: each planted mushroom near you moves on a stage now (a test aid: the real stages take about an hour)
                if (verb != "ripen")
                {
                    return "Usage: tbm mushroom ripen [radius m]";
                }

                if (at == null)
                {
                    return NeedsPlayer;
                }

                return MushroomCleanup.RipenNear(world, at.Value, Mathf.Clamp(int.TryParse(arg, out number) ? number : 10, 1, 60));
            }

            // tbm forest [status|here|trees|on|off|speed <n>|skip <days>|fire [small|big]]: the forest cycle (skip and fire are test aids)
            if (sub == "drone")
            {
                GlobalSettings.EnsureLoaded();
                if (int.TryParse(arg, out number))
                {
                    Fleet.MaxDrones = Mathf.Clamp(number, 1, 8);
                    GlobalSettings.Save();
                }

                return "The server now lets each player own up to " + Fleet.MaxDrones + " drones.";
            }

            if (sub == "fire")
            {
                var what = verb.Length > 0 ? verb : "status";
                if (at == null && what != "status" && what != "out" && what != "level" && what != "natural")
                {
                    return NeedsPlayer;
                }

                return TreeFire.Command(world, at ?? Vector3i.zero, what, arg, who);
            }

            float speed;
            if (verb == "skip" && int.TryParse(arg, out number) && number > 0)
            {
                return ForestRecovery.Skip(Mathf.Min(number, 10000));
            }

            if (verb == "speed" && float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out speed))
            {
                return ForestRecovery.SetSpeed(world, Mathf.Clamp(speed, 0.1f, 100f));
            }

            if (verb == "fire" || verb == "trees" || verb == "here")
            {
                if (at == null)
                {
                    return NeedsPlayer;
                }

                if (verb == "fire")
                {
                    return ForestRecovery.Ignite(world, at.Value, arg.ToLowerInvariant() == "big");
                }

                return verb == "trees" ? TreeRecord.Census() + "\n" + TreeRecord.Check(world, at.Value) : ForestRecovery.Here(world, at.Value);
            }

            GlobalSettings.EnsureLoaded();
            if (verb == "on" || verb == "off")
            {
                ForestRecovery.Enabled = verb == "on";
            }

            return ForestRecovery.Status(world);
        }
    }

    /// <summary>Client -> server: run a world command round me (admins only).</summary>
    [Preserve]
    public class NetPackageTbmWorldCmd : NetPackage
    {
        private List<string> words = new List<string>();

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToServer;

        public NetPackageTbmWorldCmd Setup(List<string> _words)
        {
            words = new List<string>(_words);
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            var n = _reader.ReadByte();
            words = new List<string>(n);
            for (var i = 0; i < n; i++)
            {
                words.Add(_reader.ReadString());
            }
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write((byte)words.Count);
            foreach (var s in words)
            {
                w.Write(s);
            }
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            var player = _world != null && Sender != null ? _world.GetEntity(Sender.entityId) as EntityPlayer : null;
            if (player == null)
            {
                return;
            }

            var text = GameManager.Instance.adminTools.Users.GetUserPermissionLevel(Sender) == 0
                ? WorldCommands.Run(_world, player, words)
                : "Only a server admin can use this (the server's serveradmin.xml, permission level 0).";
            Tbm.Log.Out($"{Sender.playerName}: tbm {string.Join(" ", words)}: {text}");
            Sender.SendPackage(NetPackageManager.GetPackage<NetPackageTbmSay>().Setup(text));
        }
    }

    /// <summary>Server -> client: a line for the console, or a tooltip.</summary>
    [Preserve]
    public class NetPackageTbmSay : NetPackage
    {
        private string text = "";
        private bool tooltip;

        public override NetPackageDirection PackageDirection => NetPackageDirection.ToClient;

        public NetPackageTbmSay Setup(string _text, bool _tooltip = false)
        {
            text = _text ?? "";
            tooltip = _tooltip;
            return this;
        }

        public override void read(PooledBinaryReader _reader)
        {
            text = _reader.ReadString();
            tooltip = _reader.ReadBoolean();
        }

        public override void write(PooledBinaryWriter _writer)
        {
            base.write(_writer);
            var w = (System.IO.BinaryWriter)_writer;
            w.Write(text);
            w.Write(tooltip);
        }

        public override void ProcessPackage(World _world, GameManager _callbacks)
        {
            if (_world == null)
            {
                return;
            }

            if (!tooltip)
            {
                WorldCommands.Reply(text);
                return;
            }

            var player = _world.GetPrimaryPlayer();
            if (player != null)
            {
                GameManager.ShowTooltip(player, text);
            }
        }
    }
}

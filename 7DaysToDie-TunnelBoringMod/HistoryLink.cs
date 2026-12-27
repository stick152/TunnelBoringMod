using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A work order as a History list shows it. On the host it wraps the real entry and formats it when asked; a joined player
    /// gets the finished texts from the server, which has the history.
    /// </summary>
    public sealed class HistRecord
    {
        public int RootId, Number, Metres;
        public bool Undone;
        private UndoHistory.Entry source;
        private string text = "", detail = "";

        public string Text { get { return source != null ? XUiC_TbmWindow.HistText(source) : text; } }
        public string Detail { get { return source != null ? XUiC_TbmWindow.HistDetail(source) : detail; } }

        public static HistRecord Of(UndoHistory.Entry e)
        {
            return new HistRecord { RootId = e.RootId, Number = e.Number, Metres = e.Trail.Count, Undone = e.Undone, source = e };
        }

        public static HistRecord Sent(int rootId, int number, int metres, bool undone, string text, string detail)
        {
            return new HistRecord { RootId = rootId, Number = number, Metres = metres, Undone = undone, text = text, detail = detail };
        }
    }

    /// <summary>One player's work orders on a machine: read on the host, asked of the server by a joined player.</summary>
    public static class HistoryLink
    {
        public const int CarrierRequest = 10, ShaftRequest = 11; // actions of NetPackageTbmCommand
        public const int MostSent = 40;    // newest work orders sent to a joined player
        private const float AskEvery = 2f; // seconds between two requests while a list is on show

        private static readonly List<HistRecord> cached = new List<HistRecord>();
        private static int cachedCarrier, cachedDigger;
        private static Vector3i cachedPos;
        private static bool answered;
        private static float askedAt = -10f;

        /// <summary>Counts the server's answers, so a window knows to redraw.</summary>
        public static int Version { get; private set; }

        /// <summary>False on a joined player's game until the server has answered for the machine last asked about.</summary>
        public static bool Answered { get { return IsHost || answered; } }

        private static bool IsHost { get { return SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer; } }

        /// <summary>This player's work orders on a carrier, newest first.</summary>
        public static List<HistRecord> Carrier(int playerId, int carrierId, Vector3i pos)
        {
            return IsHost ? CarrierHere(playerId, carrierId) : Remote(CarrierRequest, carrierId, pos, 0);
        }

        /// <summary>This player's work orders on a shaft digger (a console block, or a deployed rig with its entity id), newest first.</summary>
        public static List<HistRecord> Shaft(int playerId, Vector3i pos, int diggerId)
        {
            return IsHost ? ShaftHere(playerId, pos, diggerId) : Remote(ShaftRequest, 0, pos, diggerId);
        }

        public static List<HistRecord> CarrierHere(int playerId, int carrierId)
        {
            var list = new List<HistRecord>();
            for (var i = UndoHistory.All.Count - 1; i >= 0; i--)
            {
                if (UndoHistory.SameMachine(UndoHistory.All[i], playerId, carrierId))
                {
                    list.Add(HistRecord.Of(UndoHistory.All[i]));
                }
            }

            return list;
        }

        /// <summary>
        /// A console block matches a work order's recorded position exactly; a deployable rig is registered where it was placed, but its jobs record the cell it
        /// stands in (floor of its position, a block lower or off by one), so a rig matches within a block sideways and two up and down.
        /// </summary>
        public static List<HistRecord> ShaftHere(int playerId, Vector3i pos, int diggerId)
        {
            var list = new List<HistRecord>();
            for (var i = UndoHistory.All.Count - 1; i >= 0; i--)
            {
                var e = UndoHistory.All[i];
                var at = e.Console;
                var here = at == pos || (diggerId != 0 && Math.Abs(at.x - pos.x) <= 1 && Math.Abs(at.z - pos.z) <= 1 && Math.Abs(at.y - pos.y) <= 2);
                if (e.OwnerId == playerId && e.CarrierId == 0 && here)
                {
                    list.Add(HistRecord.Of(e));
                }
            }

            return list;
        }

        private static List<HistRecord> Remote(int request, int carrierId, Vector3i pos, int diggerId)
        {
            // A carrier moves as it digs, so it is told apart by its id alone.
            var same = carrierId == cachedCarrier && diggerId == cachedDigger && (carrierId != 0 || pos == cachedPos);
            if (!same)
            {
                cachedCarrier = carrierId;
                cachedDigger = diggerId;
                cachedPos = pos;
                cached.Clear();
                answered = false;
                askedAt = -10f;
            }

            if ((carrierId != 0 || pos != Vector3i.zero) && Time.unscaledTime - askedAt > AskEvery) // no machine yet while a window is being built
            {
                askedAt = Time.unscaledTime;
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                    NetPackageManager.GetPackage<NetPackageTbmCommand>().Setup(pos, false, "", 0, carrierId, 0, 0, 0, request, 0, 0, 0, 0, diggerId));
            }

            return new List<HistRecord>(cached);
        }

        /// <summary>Ask again at once (after an undo or redo).</summary>
        public static void Refresh()
        {
            askedAt = -10f;
        }

        /// <summary>The server's answer; one for a machine no longer on show is dropped.</summary>
        public static void Receive(int carrierId, int diggerId, Vector3i pos, List<HistRecord> records)
        {
            if (carrierId != cachedCarrier || diggerId != cachedDigger || (carrierId == 0 && pos != cachedPos))
            {
                return;
            }

            cached.Clear();
            cached.AddRange(records);
            answered = true;
            Version++;
        }

        /// <summary>A world is closing: entity and job ids do not carry over.</summary>
        public static void Reset()
        {
            cached.Clear();
            cachedCarrier = cachedDigger = 0;
            cachedPos = Vector3i.zero;
            answered = false;
            askedAt = -10f;
        }
    }
}

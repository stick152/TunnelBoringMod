using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The undo/redo stack of this game session (not saved): every program started, with where the carrier and the player who pressed Start
    /// stood at that moment. Undo restores the newest applied program of a machine and puts the carrier and that player back on flat ground at
    /// their recorded spots; redo replays the newest undone one. Starting a new program drops the redo entries of that machine.
    /// </summary>
    public static class UndoHistory
    {
        public sealed class Entry
        {
            public int RootId;
            public int CarrierId;
            public Vector3i Console;
            public string Program;
            public int OwnerId;
            public Vector3 CarrierPos, CarrierRot;
            public Vector3 PlayerPos, PlayerRot;
            public bool HasCarrier, HasPlayer;
            public bool Undone;
            public Vector3 EndCarrierPos, EndCarrierRot, EndPlayerPos, EndPlayerRot;
            public bool HasEndCarrier, HasEndPlayer;
            /// <summary>Supplies this program took from storage, by item name (what undo refunds and redo takes again).</summary>
            public readonly Dictionary<string, int> Spent = new Dictionary<string, int>();
        }

        public static readonly List<Entry> All = new List<Entry>();

        /// <summary>Root job id that the supplies being taken right now are charged to (set where a job reaches for its supply bag).</summary>
        public static int LedgerRoot;

        public static void Record(string itemName, int count)
        {
            foreach (var e in All)
            {
                if (e.RootId == LedgerRoot)
                {
                    int have;
                    e.Spent.TryGetValue(itemName, out have);
                    have += count;
                    if (have > 0)
                    {
                        e.Spent[itemName] = have;
                    }
                    else
                    {
                        e.Spent.Remove(itemName);
                    }

                    return;
                }
            }
        }

        /// <summary>History belongs to the player, not the carrier: picking the carrier up and placing it again gives it a new entity id.</summary>
        private static bool SameMachine(Entry e, int ownerId)
        {
            return e.OwnerId == ownerId;
        }

        /// <summary>Record a started program. Redo entries of the same machine are dropped (a new action ends the redo chain).</summary>
        public static void Begin(World world, BoreJob job)
        {
            for (var i = All.Count - 1; i >= 0; i--)
            {
                if (All[i].Undone && SameMachine(All[i], job.OwnerEntityId))
                {
                    UndoJournal.Discard(All[i].RootId);
                    All.RemoveAt(i);
                }
            }

            var e = new Entry { RootId = job.Id, CarrierId = job.CarrierId, Console = job.ConsolePos, Program = job.Program.ToString(), OwnerId = job.OwnerEntityId };
            var carrier = job.CarrierId != 0 ? world.GetEntity(job.CarrierId) : null;
            if (carrier != null)
            {
                e.HasCarrier = true;
                e.CarrierPos = carrier.position;
                e.CarrierRot = carrier.rotation;
            }

            var player = world.GetEntity(job.OwnerEntityId) as EntityPlayer;
            if (player != null)
            {
                e.HasPlayer = true;
                e.PlayerPos = player.position;
                e.PlayerRot = player.rotation;
            }

            All.Add(e);
        }

        /// <summary>The newest program of this machine that is still applied (null if none).</summary>
        public static Entry LastApplied(int ownerId)
        {
            for (var i = All.Count - 1; i >= 0; i--)
            {
                if (!All[i].Undone && SameMachine(All[i], ownerId))
                {
                    return All[i];
                }
            }

            return null;
        }

        /// <summary>The program to redo: the oldest undone one of this machine (null if none).</summary>
        public static Entry NextRedo(int ownerId)
        {
            foreach (var e in All)
            {
                if (e.Undone && SameMachine(e, ownerId))
                {
                    return e;
                }
            }

            return null;
        }

        public static void Counts(int ownerId, out int undo, out int redo)
        {
            undo = redo = 0;
            foreach (var e in All)
            {
                if (SameMachine(e, ownerId))
                {
                    if (e.Undone)
                    {
                        redo++;
                    }
                    else
                    {
                        undo++;
                    }
                }
            }
        }

        public static void Clear()
        {
            All.Clear();
        }
    }
}

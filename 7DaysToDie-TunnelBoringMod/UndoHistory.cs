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
        public struct TrailPoint
        {
            public Vector3i Cell;
            public int Seg;
            public bool HasCarrier, HasPlayer;
            public Vector3 CarrierPos, CarrierRot, PlayerPos, PlayerRot;
        }

        public struct SpendRec
        {
            public Vector3i Cell;
            public string Name;
            public int Count;
        }

        public sealed class Entry
        {
            public int RootId;
            public int Number;           // work order number, counted up through the session, never reused
            public ulong Started, Ended; // game clock (world time) at the start and when the job ended; Ended 0 = not ended yet
            public string Outcome = "";  // how the job ended: "Done: ...", "Blocked: ...", "Stopped: ..."
            public string Alignment = ""; // project record: the alignment this work order extends (carrier programs only) ...
            public int StartChain;       // ... and the chainage, in metres, where its first step began
            public int CurSeg = -1;      // the program segment the section being built belongs to
            public Section CurSection;   // the section being built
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
            /// <summary>Where the program went, one point per step (carrier and player positions then): lets undo cut the last metres or the last instruction.</summary>
            public readonly List<TrailPoint> Trail = new List<TrailPoint>();
            /// <summary>Supplies this program took from storage and for which cell (what undo refunds and redo takes again).</summary>
            public readonly List<SpendRec> Ledger = new List<SpendRec>();
            /// <summary>Carrier positions along the part of the tunnel an undo keeps, nearest the cut first (places the carrier drove, so they are open and safe).</summary>
            public readonly List<Vector3> SafeSpots = new List<Vector3>();

            /// <summary>The ledger summed by item name.</summary>
            public Dictionary<string, int> Totals()
            {
                var sum = new Dictionary<string, int>();
                foreach (var r in Ledger)
                {
                    int have;
                    sum.TryGetValue(r.Name, out have);
                    sum[r.Name] = have + r.Count;
                }

                var gone = new List<string>();
                foreach (var kv in sum)
                {
                    if (kv.Value <= 0)
                    {
                        gone.Add(kv.Key);
                    }
                }

                foreach (var k in gone)
                {
                    sum.Remove(k);
                }

                return sum;
            }
        }

        public static readonly List<Entry> All = new List<Entry>();

        /// <summary>Root job id and cell that the supplies being taken right now are charged to (set where a job reaches for its supply bag).</summary>
        public static int LedgerRoot;
        public static Vector3i LedgerCell;
        private static int splitCounter = -1000;
        private static int orderCounter;

        /// <summary>Note how a program ended (its root job): the work order is closed with the game clock and the outcome.</summary>
        public static void Close(int rootId, string outcome)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            foreach (var e in All)
            {
                if (e.RootId == rootId)
                {
                    e.Ended = world != null ? world.worldTime : 0UL;
                    e.Outcome = outcome ?? "";
                    return;
                }
            }
        }

        public static int NewSplitId()
        {
            return --splitCounter;
        }

        public static void Record(string itemName, int count)
        {
            foreach (var e in All)
            {
                if (e.RootId == LedgerRoot)
                {
                    e.Ledger.Add(new SpendRec { Cell = LedgerCell, Name = itemName, Count = count });
                    return;
                }
            }
        }

        /// <summary>Note the cell a root job has just bored, with where the carrier and the player are.</summary>
        public static void AddTrail(World world, BoreJob job, Vector3i cell)
        {
            foreach (var e in All)
            {
                if (e.RootId != job.Id)
                {
                    continue;
                }

                var p = new TrailPoint { Cell = cell, Seg = job.Walker != null && job.Walker.StepSegment != null ? job.Program.Segments.IndexOf(job.Walker.StepSegment) : 0 };
                var carrier = job.CarrierId != 0 ? world.GetEntity(job.CarrierId) : null;
                if (carrier != null)
                {
                    p.HasCarrier = true;
                    p.CarrierPos = carrier.position;
                    p.CarrierRot = carrier.rotation;
                }

                var player = world.GetEntity(job.OwnerEntityId) as EntityPlayer;
                if (player != null)
                {
                    p.HasPlayer = true;
                    p.PlayerPos = player.position;
                    p.PlayerRot = player.rotation;
                }

                e.Trail.Add(p);
                ProjectRecords.Step(e, cell, p.Seg, job.Program);
                return;
            }
        }

        /// <summary>Index of the trail point nearest to a cell.</summary>
        public static int NearestTrail(List<TrailPoint> trail, Vector3i c)
        {
            var best = 0;
            var bestD = long.MaxValue;
            for (var i = 0; i < trail.Count; i++)
            {
                long dx = trail[i].Cell.x - c.x, dy = trail[i].Cell.y - c.y, dz = trail[i].Cell.z - c.z;
                var d = dx * dx + dy * dy + dz * dz;
                if (d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>
        /// History belongs to a player and a carrier (0 = any carrier). A carrier picked up and placed again has a new entity id: entries of a
        /// carrier that no longer exists are taken over by the carrier that asks for them first.
        /// </summary>
        public static bool SameMachine(Entry e, int ownerId, int carrierId = 0)
        {
            if (e.OwnerId != ownerId)
            {
                return false;
            }

            if (carrierId == 0 || e.CarrierId == 0 || e.CarrierId == carrierId)
            {
                return true;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world != null && world.GetEntity(e.CarrierId) == null)
            {
                e.CarrierId = carrierId;
                return true;
            }

            return false;
        }

        /// <summary>Record a started program. Redo entries of the same machine are dropped (a new action ends the redo chain).</summary>
        public static void Begin(World world, BoreJob job)
        {
            for (var i = All.Count - 1; i >= 0; i--)
            {
                if (All[i].Undone && SameMachine(All[i], job.OwnerEntityId, job.CarrierId))
                {
                    UndoJournal.Discard(All[i].RootId);
                    All.RemoveAt(i);
                }
            }

            var e = new Entry { RootId = job.Id, Number = ++orderCounter, Started = world.worldTime, CarrierId = job.CarrierId, Console = job.ConsolePos, Program = job.Program.ToString(), OwnerId = job.OwnerEntityId };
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
            ProjectRecords.Begin(world, job, e);
        }

        /// <summary>The newest program of this machine that is still applied (null if none).</summary>
        public static Entry LastApplied(int ownerId, int carrierId = 0)
        {
            for (var i = All.Count - 1; i >= 0; i--)
            {
                if (!All[i].Undone && SameMachine(All[i], ownerId, carrierId))
                {
                    return All[i];
                }
            }

            return null;
        }

        /// <summary>The program to redo: the oldest undone one of this machine (null if none).</summary>
        public static Entry NextRedo(int ownerId, int carrierId = 0)
        {
            foreach (var e in All)
            {
                if (e.Undone && SameMachine(e, ownerId, carrierId))
                {
                    return e;
                }
            }

            return null;
        }

        public static Entry Find(int rootId)
        {
            foreach (var e in All)
            {
                if (e.RootId == rootId)
                {
                    return e;
                }
            }

            return null;
        }

        public static void Counts(int ownerId, out int undo, out int redo, int carrierId = 0)
        {
            undo = redo = 0;
            foreach (var e in All)
            {
                if (SameMachine(e, ownerId, carrierId))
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

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The undo/redo stack of this game session (saved per save game): every program started, with where the carrier and the player who pressed Start
    /// stood at that moment. Undo restores the newest applied program of a machine and puts the carrier and that player back on flat ground at
    /// their recorded spots; redo replays the newest undone one. Starting a new program drops the redo entries of that machine.
    /// Saved with the save game (<c>TunnelBoringMod.history.bin</c>), so the work orders survive a relog.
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
            public int CarrierSerial;    // CarrierIdentity of the carrier (0: no carrier, or recorded before serials)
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

        /// <summary>Set whenever the history changes; the next save writes it out.</summary>
        public static bool Dirty;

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
                    Dirty = true;
                    return;
                }
            }
        }

        public static int NewSplitId()
        {
            Dirty = true;
            return --splitCounter;
        }

        public static void Record(string itemName, int count)
        {
            foreach (var e in All)
            {
                if (e.RootId == LedgerRoot)
                {
                    e.Ledger.Add(new SpendRec { Cell = LedgerCell, Name = itemName, Count = count });
                    Dirty = true;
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
                Dirty = true;
                ProjectRecords.Step(e, cell, p.Seg, job.Program, job.Profile != null ? job.Profile.Height : 0);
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
        /// History belongs to a player and a carrier (0 = any carrier). Carriers are told apart by their serial, which stays with a carrier that is
        /// picked up and placed again; the entry then takes the new entity id.
        /// </summary>
        public static bool SameMachine(Entry e, int ownerId, int carrierId = 0)
        {
            if (e.OwnerId != ownerId)
            {
                return false;
            }

            if (carrierId == 0)
            {
                return true;
            }

            if (e.CarrierSerial == 0 || e.CarrierSerial != CarrierIdentity.Serial(carrierId))
            {
                return false;
            }

            if (e.CarrierId != carrierId)
            {
                e.CarrierId = carrierId;
                Dirty = true;
            }

            return true;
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

            var e = new Entry { RootId = job.Id, Number = ++orderCounter, Started = world.worldTime, CarrierId = job.CarrierId, CarrierSerial = CarrierIdentity.Serial(job.CarrierId), Console = job.Anchor, Program = job.Program.ToString(), OwnerId = job.OwnerEntityId };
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
            Dirty = true;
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
            orderCounter = 0;
            splitCounter = -1000;
            Dirty = false;
        }

        private const int FileVersion = 2; // 2: carrier serials

        private static string FilePath
        {
            get { return Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.history.bin"); }
        }

        private static void W(BinaryWriter w, Vector3 v)
        {
            w.Write(v.x);
            w.Write(v.y);
            w.Write(v.z);
        }

        private static Vector3 RV(BinaryReader r)
        {
            return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        }

        private static void W(BinaryWriter w, Vector3i v)
        {
            w.Write(v.x);
            w.Write(v.y);
            w.Write(v.z);
        }

        private static Vector3i RI(BinaryReader r)
        {
            return new Vector3i(r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
        }

        /// <summary>Write the history next to the save game (only when it changed).</summary>
        public static void SaveIfDirty()
        {
            if (!Dirty)
            {
                return;
            }

            try
            {
                var tmp = FilePath + ".tmp";
                using (var w = new BinaryWriter(File.Create(tmp)))
                {
                    w.Write(FileVersion);
                    w.Write(orderCounter);
                    w.Write(splitCounter);
                    w.Write(All.Count);
                    foreach (var e in All)
                    {
                        w.Write(e.RootId);
                        w.Write(e.Number);
                        w.Write(e.Started);
                        w.Write(e.Ended);
                        w.Write(e.Outcome ?? "");
                        w.Write(e.Alignment ?? "");
                        w.Write(e.StartChain);
                        w.Write(e.CarrierId);
                        w.Write(e.CarrierSerial);
                        W(w, e.Console);
                        w.Write(e.Program ?? "");
                        w.Write(e.OwnerId);
                        W(w, e.CarrierPos);
                        W(w, e.CarrierRot);
                        W(w, e.PlayerPos);
                        W(w, e.PlayerRot);
                        w.Write(e.HasCarrier);
                        w.Write(e.HasPlayer);
                        w.Write(e.Undone);
                        W(w, e.EndCarrierPos);
                        W(w, e.EndCarrierRot);
                        W(w, e.EndPlayerPos);
                        W(w, e.EndPlayerRot);
                        w.Write(e.HasEndCarrier);
                        w.Write(e.HasEndPlayer);
                        w.Write(e.Trail.Count);
                        foreach (var p in e.Trail)
                        {
                            W(w, p.Cell);
                            w.Write(p.Seg);
                            w.Write(p.HasCarrier);
                            w.Write(p.HasPlayer);
                            W(w, p.CarrierPos);
                            W(w, p.CarrierRot);
                            W(w, p.PlayerPos);
                            W(w, p.PlayerRot);
                        }

                        w.Write(e.Ledger.Count);
                        foreach (var l in e.Ledger)
                        {
                            W(w, l.Cell);
                            w.Write(l.Name ?? "");
                            w.Write(l.Count);
                        }

                        w.Write(e.SafeSpots.Count);
                        foreach (var s in e.SafeSpots)
                        {
                            W(w, s);
                        }
                    }
                }

                File.Copy(tmp, FilePath, true);
                File.Delete(tmp);
                Dirty = false;
            }
            catch (Exception ex)
            {
                Tbm.Log.Warning($"Could not save the work order history: {ex.Message}");
            }
        }

        /// <summary>Read the history of this save game (server). Entries of a failed read are dropped, never half-loaded.</summary>
        public static void Load()
        {
            All.Clear();
            orderCounter = 0;
            splitCounter = -1000;
            Dirty = false;
            string path;
            try
            {
                path = FilePath;
                if (!File.Exists(path))
                {
                    return;
                }
            }
            catch (Exception)
            {
                return;
            }

            var loaded = new List<Entry>();
            try
            {
                using (var r = new BinaryReader(File.OpenRead(path)))
                {
                    var version = r.ReadInt32();
                    if (version < 1 || version > FileVersion)
                    {
                        return;
                    }

                    var order = r.ReadInt32();
                    var split = r.ReadInt32();
                    var count = r.ReadInt32();
                    for (var i = 0; i < count; i++)
                    {
                        var e = new Entry
                        {
                            RootId = r.ReadInt32(),
                            Number = r.ReadInt32(),
                            Started = r.ReadUInt64(),
                            Ended = r.ReadUInt64(),
                            Outcome = r.ReadString(),
                            Alignment = r.ReadString(),
                            StartChain = r.ReadInt32(),
                            CarrierId = r.ReadInt32(),
                            CarrierSerial = version >= 2 ? r.ReadInt32() : 0,
                            Console = RI(r),
                            Program = r.ReadString(),
                            OwnerId = r.ReadInt32(),
                            CarrierPos = RV(r),
                            CarrierRot = RV(r),
                            PlayerPos = RV(r),
                            PlayerRot = RV(r),
                            HasCarrier = r.ReadBoolean(),
                            HasPlayer = r.ReadBoolean(),
                            Undone = r.ReadBoolean(),
                            EndCarrierPos = RV(r),
                            EndCarrierRot = RV(r),
                            EndPlayerPos = RV(r),
                            EndPlayerRot = RV(r),
                            HasEndCarrier = r.ReadBoolean(),
                            HasEndPlayer = r.ReadBoolean(),
                        };
                        var trail = r.ReadInt32();
                        for (var k = 0; k < trail; k++)
                        {
                            var p = new TrailPoint { Cell = RI(r), Seg = r.ReadInt32(), HasCarrier = r.ReadBoolean(), HasPlayer = r.ReadBoolean() };
                            p.CarrierPos = RV(r);
                            p.CarrierRot = RV(r);
                            p.PlayerPos = RV(r);
                            p.PlayerRot = RV(r);
                            e.Trail.Add(p);
                        }

                        var ledger = r.ReadInt32();
                        for (var k = 0; k < ledger; k++)
                        {
                            e.Ledger.Add(new SpendRec { Cell = RI(r), Name = r.ReadString(), Count = r.ReadInt32() });
                        }

                        var spots = r.ReadInt32();
                        for (var k = 0; k < spots; k++)
                        {
                            e.SafeSpots.Add(RV(r));
                        }

                        loaded.Add(e);
                    }

                    orderCounter = order;
                    splitCounter = split;
                }
            }
            catch (Exception ex)
            {
                Tbm.Log.Warning($"Could not read the work order history: {ex.Message}");
                return;
            }

            All.AddRange(loaded);
            foreach (var e in All)
            {
                orderCounter = Math.Max(orderCounter, e.Number);
            }

            Tbm.Log.Out($"Restored {All.Count} work order(s)");
        }
    }
}

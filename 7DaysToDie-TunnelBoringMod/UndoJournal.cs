using System;
using System.Collections.Generic;
using System.IO;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the world held before a job touched it, cell by cell (first touch wins), plus what the job last placed there.
    /// Child shaft jobs share their parent's journal. Saved next to the job file; undo (a later step) replays it.
    /// </summary>
    public static class UndoJournal
    {
        public struct Entry
        {
            public uint OldRaw;
            public int OldDamage;
            public sbyte OldDensity;
            public uint PlacedRaw;
            public sbyte PlacedDensity;
        }

        private static readonly Dictionary<int, Dictionary<Vector3i, Entry>> Journals = new Dictionary<int, Dictionary<Vector3i, Entry>>();
        private static readonly HashSet<int> Dirty = new HashSet<int>();

        private static string PathFor(int rootId)
        {
            return Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.undo." + rootId + ".bin");
        }

        public static Dictionary<Vector3i, Entry> Get(int rootId)
        {
            Dictionary<Vector3i, Entry> map;
            if (!Journals.TryGetValue(rootId, out map))
            {
                map = Load(rootId);
                Journals[rootId] = map;
            }

            return map;
        }

        /// <summary>Record the cells about to change: the old state on first touch, and always the state being placed.</summary>
        public static void Record(World world, int rootId, IList<BlockChangeInfo> changes)
        {
            var map = Get(rootId);
            foreach (var c in changes)
            {
                var p = c.blockValueRef.BlockPosition;
                if (world.GetChunkFromWorldPos(p) == null)
                {
                    continue;
                }

                Entry e;
                if (!map.TryGetValue(p, out e))
                {
                    var old = world.GetBlock(p);
                    e.OldRaw = old.rawData;
                    e.OldDamage = old.damage;
                    e.OldDensity = world.GetDensity(p.x, p.y, p.z);
                }

                e.PlacedRaw = c.blockValue.rawData;
                e.PlacedDensity = c.density;
                map[p] = e;
            }

            Dirty.Add(rootId);
        }

        public static void MarkDirty(int rootId)
        {
            Dirty.Add(rootId);
        }

        public static void Discard(int rootId)
        {
            Journals.Remove(rootId);
            Dirty.Remove(rootId);
            try
            {
                File.Delete(PathFor(rootId));
            }
            catch (Exception ex)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not delete undo journal {rootId}: {ex.Message}");
            }
        }

        public static void SaveDirty()
        {
            foreach (var id in new List<int>(Dirty))
            {
                try
                {
                    using (var w = new BinaryWriter(File.Create(PathFor(id))))
                    {
                        var map = Journals[id];
                        w.Write(map.Count);
                        foreach (var kv in map)
                        {
                            w.Write(kv.Key.x);
                            w.Write(kv.Key.y);
                            w.Write(kv.Key.z);
                            w.Write(kv.Value.OldRaw);
                            w.Write(kv.Value.OldDamage);
                            w.Write(kv.Value.OldDensity);
                            w.Write(kv.Value.PlacedRaw);
                            w.Write(kv.Value.PlacedDensity);
                        }
                    }

                    Dirty.Remove(id);
                }
                catch (Exception ex)
                {
                    Log.Warning($"[{TunnelBoringModApi.ModId}] Could not save undo journal {id}: {ex.Message}");
                }
            }
        }

        private static Dictionary<Vector3i, Entry> Load(int rootId)
        {
            var map = new Dictionary<Vector3i, Entry>();
            try
            {
                var path = PathFor(rootId);
                if (!File.Exists(path))
                {
                    return map;
                }

                using (var r = new BinaryReader(File.OpenRead(path)))
                {
                    var n = r.ReadInt32();
                    for (var i = 0; i < n; i++)
                    {
                        var p = new Vector3i(r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
                        var e = new Entry { OldRaw = r.ReadUInt32(), OldDamage = r.ReadInt32(), OldDensity = r.ReadSByte(), PlacedRaw = r.ReadUInt32(), PlacedDensity = r.ReadSByte() };
                        map[p] = e;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not read undo journal {rootId}: {ex.Message}");
            }

            return map;
        }

        public static void Clear()
        {
            Journals.Clear();
            Dirty.Clear();
        }
    }
}

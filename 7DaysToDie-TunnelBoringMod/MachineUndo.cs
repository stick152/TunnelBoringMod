using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Undo for what the machines dig and break, on the boring jobs' journal (UndoJournal). Changes make up a stint, which ends when
    /// nothing has changed for a while; undo puts the newest stint back. Only blocks come back: not what dropped from them, what a
    /// container held, or what the grapple moved.
    /// </summary>
    internal static class MachineUndo
    {
        private const float Gap = 15f;             // seconds without a change that end a stint
        private const int First = -1000000;        // journal ids of our own, well clear of the jobs' and their splits'
        private const int Kept = 20;

        private static float last = float.MinValue, saved;

        private static string ListPath => Path.Combine(Tbm.SaveDir, "tbm-machine-undo.txt");

        private static List<int> Stints() => File.Exists(ListPath) ? File.ReadAllLines(ListPath).Where(l => l.Length > 0).Select(int.Parse).ToList() : new List<int>();

        private static int Current()
        {
            var stints = Stints();
            if (stints.Count > 0 && Time.time - last < Gap && Time.time >= last) { last = Time.time; return stints[stints.Count - 1]; }
            last = Time.time;
            var id = stints.Count > 0 ? stints.Min() - 1 : First;
            UndoJournal.Discard(id);
            stints.Add(id);
            while (stints.Count > Kept)
            {
                UndoJournal.Discard(stints[0]);
                stints.RemoveAt(0);
            }

            File.WriteAllLines(ListPath, stints.Select(s => s.ToString()));
            return id;
        }

        /// <summary>
        /// Call with the cells about to change, then run what it returns once they have. A multiblock is given by its parent cell alone:
        /// putting that back brings the rest.
        /// </summary>
        internal static Action Changing(IEnumerable<Vector3i> cells)
        {
            var world = GameManager.Instance.World;
            var id = Current();
            var map = UndoJournal.Get(id);
            var touched = cells.Distinct().ToList();
            foreach (var p in touched)
            {
                if (map.ContainsKey(p)) continue;
                var old = world.GetBlock(p);
                map[p] = new UndoJournal.Entry { OldRaw = old.rawData, OldDamage = old.damage, OldDensity = world.GetDensity(p.x, p.y, p.z) };
            }

            return () =>
            {
                foreach (var p in touched)
                {
                    var e = map[p];
                    e.PlacedRaw = world.GetBlock(p).rawData;
                    e.PlacedDensity = world.GetDensity(p.x, p.y, p.z);
                    map[p] = e;
                }

                UndoJournal.MarkDirty(id);
                if (Time.time < saved) return;
                saved = Time.time + 2f;
                UndoJournal.SaveDirty();
            };
        }

        internal static string Undo()
        {
            var world = GameManager.Instance?.World;
            if (world == null) return "No world.";
            var stints = Stints();
            if (stints.Count == 0) return "Nothing the machines did is left to undo.";
            var id = stints[stints.Count - 1];
            var map = UndoJournal.Get(id);

            var vehicles = world.Entities.list.OfType<EntityVehicle>().Select(v => v.position).ToList();
            var player = world.GetPrimaryPlayer();
            if (player != null) vehicles.Add(player.position);
            if (map.Any(kv => kv.Value.OldRaw != 0 && vehicles.Any(v => Vector3.Distance(v, kv.Key.ToVector3Center()) < 2f)))
                return "A machine or you are where something would come back: move away and try again.";

            var batch = new List<BlockChangeInfo>();
            var back = new List<Vector3i>();
            var left = 0;
            var away = 0;
            foreach (var kv in map.OrderBy(kv => kv.Key.y))
            {
                if (world.GetChunkFromWorldPos(kv.Key) == null) { away++; continue; }
                var now = world.GetBlock(kv.Key);
                var old = new BlockValue(kv.Value.OldRaw);
                // ours to put back: gone, as we left it, the same thing damaged, or what it breaks down into (a felled tree's stump)
                if (!now.isair && now.rawData != kv.Value.PlacedRaw && now.type != old.type && (old.isair || now.type != old.Block.DowngradeBlock.type))
                {
                    left++;
                    continue;
                }

                old.damage = kv.Value.OldDamage;
                batch.Add(new BlockChangeInfo(kv.Key, old, kv.Value.OldDensity));
                back.Add(kv.Key);
            }

            if (batch.Count > 0) GameManager.Instance.SetBlocksRPC(batch);
            if (away == 0)
            {
                UndoJournal.Discard(id);
                stints.RemoveAt(stints.Count - 1);
                File.WriteAllLines(ListPath, stints.Select(s => s.ToString()));
            }
            else
            {
                foreach (var p in back) map.Remove(p);
                UndoJournal.MarkDirty(id);
                UndoJournal.SaveDirty();
            }

            last = float.MinValue;   // what is done next is a new stint
            var text = $"Machine undo: put back {back.Count} cells, left {left} that changed since" +
                       (away > 0 ? $", {away} are too far off (go nearer and run it again)" : "") + $". {stints.Count} stint(s) left.";
            Tbm.Log.Out(text);
            return text;
        }
    }
}

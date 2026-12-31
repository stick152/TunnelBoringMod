using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using L = TunnelBoringMod.ForkliftLinkage;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: what the forklift carries. The tines have to be slid into a loaded pallet's slots, square enough to miss its blocks, and
    /// raised until they meet the deck: then the pallet, with anything of pallets stacked on it, leaves the world (or a truck's bed) from
    /// exactly where it stands and rides on the tines as a model. Lowered onto a truck's bed it stays on the truck; lowered until it
    /// stands on something else, it is blocks again (on the block grid, at a quarter turn). What is aboard is written to a file in the save. Single player: others don't see a load.
    /// </summary>
    internal class DiggerLoad : MonoBehaviour
    {
        private const int Tallest = 4;
        private const float Clear = 1.8f;   // a block set down has its middle at least this far ahead, out of the body
        private const float Deep = 0.6f;    // the tines at least this far into a pallet
        // the tines from the point followed (the middle of their underside, as modelled), in the model's directions
        private const float Heel = -0.50f, Point = 0.38f, Line = 0.05f, Top = 0.035f;

        private sealed class Seen
        {
            public Vector3i Cell;
            public float[] Points;    // the pallet's mesh, as drawn
            public int[] Triangles;
            public Bounds Box;
            public Vector3 Drawn;     // where its model stood when read
            public PalletStack Aboard;   // and if it is on a truck's bed, what and which
            public DiggerTruck Truck;
        }

        internal float Spread = (float)L.SpreadStart;   // each tine's distance from the middle, set by the forks
        private float slottedSpread;                    // and what it was when last found in the slots
        private Transform vehicle, tines, holder;
        private int layer;
        private readonly List<BlockValue> cargo = new List<BlockValue>();   // bottom first
        private Seen seen;
        private float deck;          // the height the tines' tops meet the deck of the pallet they are in
        private Vector3 slotted;     // where the tines were when last found in the slots
        private bool inSlots, restored;
        private string hint;          // how to get the tines in, when at a pallet and not in
        private float settle;        // a carried pallet's floor above the block floor, less the terrain's offset
        private double lastHeight, entered;   // the fork height when they were first found in the slots

        internal bool Carrying => cargo.Count > 0;

        /// <summary>For the card on screen.</summary>
        internal string Status => Carrying ? hint ?? "Carrying a pallet" : inSlots ? "Forks are in: raise to lift" : hint;

        internal static DiggerLoad On(Transform model, Transform vehicle, Transform tines)
        {
            var load = model.gameObject.AddComponent<DiggerLoad>();
            load.vehicle = vehicle;
            load.tines = tines;
            load.layer = model.gameObject.layer;
            return load;
        }

        private static string FilePath => Path.Combine(Tbm.SaveDir, "tbm-forkload.txt");

        private int Id => vehicle.GetComponentInParent<EntityVehicle>() is EntityVehicle v ? v.entityId : -1;

        private Vector3 At(float x, float y, float z) => tines.position + tines.rotation * new Vector3(x, y, z) + Origin.position;

        /// <summary>Called each frame once the forks have moved, with how high they are.</summary>
        internal void Tick(double height)
        {
            var world = GameManager.Instance?.World;
            if (world == null || tines == null) return;
            if (!restored)
            {
                restored = true;
                lastHeight = height;
                Restore();
                return;
            }

            var lowering = height < lastHeight - 1e-5 || height <= L.LiftBottom + 1e-5;
            lastHeight = height;
            if (Carrying)
            {
                if (lowering) SetDown(world, height <= L.LiftBottom + 1e-5);
                else hint = null;
                return;
            }

            // the deck is felt for from this point, so it has arrived when this point gets there: any higher and it would
            // be past the deck and feeling the next thing up
            var feel = At(0f, Line, 0f);
            var same = inSlots && Spread == slottedSpread && Mathf.Abs(feel.x - slotted.x) + Mathf.Abs(feel.z - slotted.z) < 0.15f;
            if (same && feel.y >= deck - 0.005f)
            {
                if (height > entered + 0.003) Grab(world, Mathf.Max(0f, At(0f, Top, 0f).y - deck));
                return;
            }

            hint = null;
            if (Fits(world, out var ceiling, out _))
            {
                if (!same) entered = height;
                entered = Math.Min(entered, height);
                inSlots = true;
                deck = ceiling;
                slotted = feel;
                slottedSpread = Spread;
            }
            else
            {
                inSlots = false;
            }
        }

        private static bool Pallet(BlockValue b) =>
            !b.isair && !b.ischild && !b.Block.isMultiBlock && b.Block.shape is BlockShapeModelEntity && b.Block.GetBlockName().StartsWith("pallet");

        private static Transform Drawn(World world, Vector3i cell) =>
            (world.GetChunkFromWorldPos(cell) as Chunk)?.GetBlockEntity(cell)?.transform;

        /// <summary>A pallet's mesh as drawn (a block's, or one on a truck), kept while the tines are at the same one.</summary>
        private bool Read(Transform drawn, Vector3i cell)
        {
            if (drawn == null) return false;
            if (seen != null && seen.Cell == cell && seen.Drawn == drawn.position + Origin.position) return true;
            var filter = drawn.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).OrderByDescending(f => f.sharedMesh.vertexCount).FirstOrDefault();
            if (filter == null) return false;
            var points = MeshCopy.Positions(filter.sharedMesh);
            var box = new Bounds();
            for (var i = 0; i < points.Length; i += 3)
            {
                var p = filter.transform.TransformPoint(new Vector3(points[i], points[i + 1], points[i + 2])) + Origin.position;
                points[i] = p.x;
                points[i + 1] = p.y;
                points[i + 2] = p.z;
                if (i == 0) box = new Bounds(p, Vector3.zero);
                else box.Encapsulate(p);
            }

            seen = new Seen { Cell = cell, Points = points, Triangles = MeshCopy.Triangles(filter.sharedMesh), Box = box, Drawn = drawn.position + Origin.position };
            return true;
        }

        private double Hit(Vector3 from, Vector3 along, float max) =>
            PalletFit.Hit(new double[] { from.x, from.y, from.z }, new double[] { along.x, along.y, along.z }, max, seen.Points, seen.Triangles);

        /// <summary>
        /// Are both tines in the slots of a loaded pallet? <paramref name="ceiling"/> is the height at which their tops meet its deck;
        /// <paramref name="why"/> says what is in the way.
        /// </summary>
        private bool Fits(World world, out float ceiling, out string why)
        {
            ceiling = 0f;
            var middle = At(0f, 0f, 0.15f);
            var cell = World.worldToBlockPos(middle);
            bool Level() => middle.y > seen.Box.min.y - 0.2f && middle.y < seen.Box.min.y + 0.4f;
            var found = false;
            foreach (var truck in DiggerSpike.Trucks)
            {
                var stack = truck.At(middle - Origin.position);
                if (stack == null || !Read(stack.Holder.GetChild(0), Vector3i.zero) || !Level()) continue;
                seen.Aboard = stack;
                seen.Truck = truck;
                found = true;
                break;
            }

            for (var up = 1; up >= -1 && !found; up--)
            {
                var c = cell + new Vector3i(0, up, 0);
                var b = world.GetBlock(c);
                found = Pallet(b) && L.IsLoadedPallet(b.Block.GetBlockName()) && Read(Drawn(world, c), c) && Level();
                if (found) seen.Aboard = null;
            }

            why = "no loaded pallet at the tines";
            if (!found) return false;
            var ahead = tines.rotation * Vector3.forward;
            var box = new Bounds(seen.Box.center - Origin.position, seen.Box.size);
            var heel = At(0f, 0f, Heel) - Origin.position;
            var sight = new Ray(new Vector3(heel.x, box.center.y, heel.z), new Vector3(ahead.x, 0f, ahead.z));   // in plan
            var into = box.Contains(sight.origin) ? Point - Heel : box.IntersectRay(sight, out var entry) ? Point - Heel - entry : 0f;
            why = $"the tines are {Mathf.Max(0f, into):0.00} m in, {Deep:0.00} needed";
            if (into < Deep) return false;

            if (!Open(0f, ahead))
            {
                // would they go in a little higher or lower?
                hint = Open(0.05f, ahead) ? "Pallet: raise the forks a little" : Open(-0.05f, ahead) ? "Pallet: lower the forks a little" : "Pallet: line up, or move the tines";
            }

            var lowest = float.MaxValue;
            foreach (var side in new[] { -1f, 1f })
            {
                var name = side < 0f ? "left" : "right";
                var hits = 0;
                foreach (var edge in new[] { -0.03f, 0.03f })
                {
                    var x = side * Spread + edge;
                    why = $"the {name} tine would hit the pallet ({hint})";
                    if (Hit(At(x, Line, Heel), ahead, Point - Heel) >= 0) return false;
                    foreach (var z in new[] { 0.34f, 0.2f, 0.05f, -0.1f, -0.25f })
                    {
                        var up = Hit(At(x, Line, z), Vector3.up, 0.25f);
                        if (up < 0) continue;
                        hits++;
                        lowest = Mathf.Min(lowest, (float)up);
                    }
                }

                why = $"the {name} tine is not under the deck";
                if (hits < 2) return false;
            }

            why = null;
            ceiling = At(0f, Line, 0f).y + lowest;
            return true;
        }

        /// <summary>Would both tines slide in clear, <paramref name="higher"/> than they are?</summary>
        private bool Open(float higher, Vector3 ahead)
        {
            foreach (var side in new[] { -1f, 1f })
            foreach (var edge in new[] { -0.03f, 0.03f })
            {
                if (Hit(At(side * Spread + edge, Line + higher, Heel), ahead, Point - Heel) >= 0) return false;
            }

            return true;
        }

        private void Grab(World world, float risen)
        {
            inSlots = false;
            if (seen.Aboard != null)
            {
                var stack = seen.Aboard;
                seen.Truck.Release(stack);
                cargo.AddRange(stack.Cargo);
                settle = stack.Settle;
                holder = stack.Holder;
                holder.position += Vector3.up * risen;
                holder.SetParent(tines, true);
                seen = null;
                Save();
                Tbm.Log.Out($"Forklift load: took {Names} off the truck");
                return;
            }

            var cell = seen.Cell;
            var changes = new List<BlockChangeInfo>();
            var poses = new List<Transform>();
            for (var i = 0; i < Tallest; i++)
            {
                var p = cell + new Vector3i(0, i, 0);
                var b = world.GetBlock(p);
                if (!Pallet(b)) break;
                cargo.Add(b);
                poses.Add(Drawn(world, p));
                // the terrain under it is left as it is
                changes.Add(new BlockChangeInfo(p, BlockValue.Air));
            }

            if (!Carrying) return;
            settle = seen.Box.min.y - cell.y - world.GetTerrainOffset(cell);
            var foot = new Vector3(cell.x + 0.5f, seen.Box.min.y, cell.z + 0.5f) - Origin.position;
            holder = PalletStack.Show(cargo, foot, poses, layer, settle);
            holder.position += Vector3.up * risen;
            holder.SetParent(tines, true);
            Save();
            GameManager.Instance.SetBlocksRPC(changes);
            Tbm.Log.Out($"Forklift load: picked up {Names} from {cell}");
        }

        private string Names => string.Join(", ", cargo.Select(c => c.Block.GetBlockName()));

        private void SetDown(World world, bool atBottom)
        {
            hint = null;
            foreach (var truck in DiggerSpike.Trucks)
            {
                var stack = new PalletStack { Holder = holder, Cargo = cargo.ToList(), Settle = settle };
                var near = truck.SetDown(stack, out var why);
                if (!near) continue;
                hint = why;
                if (truck.Has(stack))
                {
                    Tbm.Log.Out($"Forklift load: put {Names} on the truck");
                    cargo.Clear();
                    holder = null;
                    seen = null;
                    Save();
                }

                return;   // over a truck: never built into it
            }

            var at = holder.position + Origin.position;
            var cell = World.worldToBlockPos(at + Vector3.up * 0.4f);
            // snapping to the grid must not put it into the forklift: take the next cell out instead
            var forward = vehicle.forward;
            if (Vector3.Dot(new Vector3(cell.x + 0.5f, at.y, cell.z + 0.5f) - (vehicle.position + Origin.position), forward) < Clear)
            {
                cell += Mathf.Abs(forward.x) > Mathf.Abs(forward.z) ? new Vector3i((int)Mathf.Sign(forward.x), 0, 0) : new Vector3i(0, 0, (int)Mathf.Sign(forward.z));
            }

            var down = new Vector3i(0, -1, 0);
            cell.y++;
            for (var i = 0; i < 4 && !Solid(world.GetBlock(cell + down)); i++) cell.y--;
            if (Solid(world.GetBlock(cell))) cell.y++;
            if (!Solid(world.GetBlock(cell + down))) return;   // over a drop: keep hold
            var stands = cell.y + world.GetTerrainOffset(cell) + settle;   // where its floor will be once it is a block
            if (at.y > stands + (atBottom ? 0.5f : 0.01f)) return;
            for (var i = 0; i < cargo.Count; i++)
            {
                if (Solid(world.GetBlock(cell + new Vector3i(0, i, 0)))) return;   // no room: keep hold
            }

            var quarters = Mathf.RoundToInt(holder.eulerAngles.y / 90f) & 3;
            var changes = new List<BlockChangeInfo>();
            for (var i = 0; i < cargo.Count; i++)
            {
                var b = cargo[i];
                changes.Add(new BlockChangeInfo(cell + new Vector3i(0, i, 0), b.Block.shape.RotateY(false, b, quarters)));
            }

            GameManager.Instance.SetBlocksRPC(changes);
            Tbm.Log.Out($"Forklift load: set down {Names} at {cell}");
            cargo.Clear();
            Destroy(holder.gameObject);
            holder = null;
            seen = null;
            Save();
        }

        private static bool Solid(BlockValue b) => !b.isair && b.Block.IsCollideMovement;

        /// <summary>One line a forklift: its id, how the load sits on the tines, then each block's name, rotation and damage.</summary>
        private void Save()
        {
            var id = Id.ToString(CultureInfo.InvariantCulture);
            var lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath).Where(l => l.Split('|')[0] != id).ToList() : new List<string>();
            if (Carrying)
            {
                var p = holder.localPosition;
                var r = holder.localRotation;
                var sits = string.Join(",", new[] { p.x, p.y, p.z, r.x, r.y, r.z, r.w, settle, Spread }.Select(n => n.ToString(CultureInfo.InvariantCulture)));
                lines.Add(string.Join("|", new[] { id, sits }.Concat(PalletStack.Write(cargo))));
            }

            File.WriteAllLines(FilePath, lines);
        }

        private void Restore()
        {
            try
            {
                var id = Id.ToString(CultureInfo.InvariantCulture);
                var line = File.Exists(FilePath) ? File.ReadAllLines(FilePath).FirstOrDefault(l => l.Split('|')[0] == id) : null;
                if (line == null) return;
                var fields = line.Split('|');
                var sits = fields[1].Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
                if (sits.Length < 8) return;
                cargo.AddRange(PalletStack.Read(fields.Skip(2)));

                if (!Carrying) return;
                holder = PalletStack.Show(cargo, tines.position, null, layer, sits[7]);
                holder.SetParent(tines, true);
                holder.localPosition = new Vector3(sits[0], sits[1], sits[2]);
                holder.localRotation = new Quaternion(sits[3], sits[4], sits[5], sits[6]);
                settle = sits[7];
                if (sits.Length > 8) Spread = sits[8];
                Tbm.Log.Out($"Forklift load: still carrying {Names} from last time");
            }
            catch (Exception e)
            {
                Tbm.Log.Out($"Forklift load: could not read {FilePath}: {e.Message}");
            }
        }

        /// <summary>Where the tines are and what keeps them from lifting, for finding out why a load was or wasn't taken.</summary>
        internal string Report()
        {
            var world = GameManager.Instance.World;
            var at = At(0f, 0f, 0f);
            if (Carrying) return $"Tines at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}); carrying {Names}.";
            var fits = Fits(world, out var ceiling, out var why);
            var floor = seen != null ? seen.Box.min.y : 0f;
            return $"Tines at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}), heading {tines.eulerAngles.y:0}; pallet floor {floor:0.00}; "
                + (fits ? $"in the slots, deck {ceiling - At(0f, Top, 0f).y:0.00} above." : why + ".");
        }

        private void OnDestroy()
        {
            if (holder != null) Destroy(holder.gameObject);
        }
    }
}

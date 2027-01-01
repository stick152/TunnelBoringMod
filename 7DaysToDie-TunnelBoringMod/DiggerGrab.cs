using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: what the grapple holds. Loose things (LooseThings) are taken when both jaws touch them as they close, and stay where they
    /// were gripped, riding as their model. Opened a little, the load sags towards hanging; opened wide, it falls and settles as a block
    /// again, which the game keeps level and on the grid. It weighs on the machine where it is. What is held is written to a file in the
    /// save. A container's contents are not kept. Single player: others don't see a load.
    /// </summary>
    internal class DiggerGrab
    {
        private const float Touch = 0.15f;   // metres from a point of a jaw to a surface that counts as on it
        private const float Sags = 60f;      // degrees a second a loose load swings down

        private readonly int layer;
        private readonly Func<int> id;
        private readonly Transform machine;
        private Transform holder;
        private BlockValue held;
        private Bounds box;                  // of the load's model, in the holder's space
        private Vector3 pinch;               // where the jaws have it, in the holder's space
        private double met;                  // the jaws' angle when they met it
        private bool restored, falling;
        private float fallen, speed;
        private string hint = "", state = "";
        private float hintUntil;

        internal DiggerGrab(int layer, Func<int> id, Transform machine)
        {
            this.layer = layer;
            this.id = id;
            this.machine = machine;
        }

        internal bool Carrying => holder != null && !falling;

        /// <summary>The load, kN.</summary>
        internal double Weight => Carrying ? LooseThings.Weight(held.Block.GetBlockName()) : 0;

        internal string Status => Time.time < hintUntil ? hint : state;

        private string Name => held.Block.GetLocalizedBlockName();

        /// <summary>The jaws cannot close further than the thing between them lets them.</summary>
        internal double ShutsAt => Carrying ? met : double.MinValue;

        private void Say(string text)
        {
            if (text != hint || Time.time >= hintUntil) Tbm.Log.Out($"Grapple: {text}");
            hint = text;
            hintUntil = Time.time + 3f;
        }

        private static string FilePath => Path.Combine(Tbm.SaveDir, "tbm-grapple.txt");

        /// <summary>
        /// Once a frame. <paramref name="inner"/> and <paramref name="outer"/> are points of the two jaws and <paramref name="between"/>
        /// the place between their tips, in Unity's coordinates; <paramref name="angle"/> is the jaws'.
        /// </summary>
        internal void Work(Transform jaws, List<Vector3> inner, List<Vector3> outer, Vector3 between, double angle, float moving, double canLift)
        {
            if (falling) { Fall(jaws, angle); return; }
            if (!Carrying)
            {
                state = "";
                if (moving < 0f) Close(jaws, inner, outer, between, angle, canLift);
                return;
            }

            var grip = GripMath.Of(angle, met, ExcavatorLinkage.JawOpen);
            if (grip == GripMath.Grip.Gone) { Release(); return; }
            if (grip == GripMath.Grip.Loose) Sag();
            state = $"{(grip == GripMath.Grip.Loose ? "Loosely holding" : "Gripping")} {Name}, {Weight / 10:F1} t";
        }

        private void Close(Transform jaws, List<Vector3> inner, List<Vector3> outer, Vector3 between, double angle, double canLift)
        {
            var world = GameManager.Instance.World;
            var middle = World.worldToBlockPos(between + Origin.position);
            var seen = new HashSet<Vector3i>();
            for (var x = -4; x <= 4; x++)
            for (var y = -4; y <= 2; y++)
            for (var z = -4; z <= 4; z++)
            {
                var cell = middle + new Vector3i(x, y, z);
                var value = world.GetBlock(cell);
                if (value.isair || LooseThings.Weight(value.Block.GetBlockName()) <= 0) continue;
                var parent = value.ischild && value.Block.isMultiBlock ? value.Block.multiBlockPos.GetParentPos(cell, value) : cell;
                if (!seen.Add(parent)) continue;
                var drawn = (world.GetChunkFromWorldPos(parent) as Chunk)?.GetBlockEntity(parent)?.transform;
                if (drawn == null) continue;
                bool on1 = Touches(inner, drawn), on2 = Touches(outer, drawn);
                if (on1 != on2) state = $"One jaw is on {value.Block.GetLocalizedBlockName()}";
                if (!on1 || !on2) continue;
                Take(jaws, parent, drawn, between, angle, canLift);
                return;
            }
        }

        private static readonly Collider[] Hits = new Collider[16];

        private static bool Touches(List<Vector3> jaw, Transform thing)
        {
            foreach (var point in jaw)
            {
                var count = Physics.OverlapSphereNonAlloc(point, Touch, Hits, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                for (var i = 0; i < count; i++)
                {
                    if (Hits[i].transform.IsChildOf(thing)) return true;
                }
            }

            return false;
        }

        private void Take(Transform jaws, Vector3i found, Transform drawn, Vector3 between, double angle, double canLift)
        {
            var world = GameManager.Instance.World;
            var taken = world.GetBlock(found);
            if (taken.isair || taken.ischild) return;
            if (world.IsWithinTraderArea(found)) { Say("That is a trader's"); return; }
            var weight = LooseThings.Weight(taken.Block.GetBlockName());
            if (weight > canLift) { Say($"Too heavy here: {weight / 10:F1} t, can lift {canLift / 10:F1} t"); return; }

            held = taken;
            met = GripMath.Met(angle, ExcavatorLinkage.JawOpen);
            holder = PalletStack.Show(new List<BlockValue> { held }, new Vector3(found.x + 0.5f, found.y, found.z + 0.5f) - Origin.position,
                new List<Transform> { drawn }, layer, 0f);
            Measure();
            pinch = holder.InverseTransformPoint(between);
            holder.SetParent(jaws, true);
            Save();
            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(found, BlockValue.Air) });
            Say($"Gripped {Name}, {weight / 10:F1} t, at {found}, jaws {angle:F0}");
        }

        /// <summary>The box round the load's model, in the holder's space.</summary>
        private void Measure()
        {
            var first = true;
            box = new Bounds();
            foreach (var filter in holder.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                var mesh = filter.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = mesh.center + Vector3.Scale(mesh.extents, Corner(i));
                    var at = holder.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (first) { box = new Bounds(at, Vector3.zero); first = false; }
                    else box.Encapsulate(at);
                }
            }
        }

        private static Vector3 Corner(int i) => new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1);

        /// <summary>Is any corner of the load at or under what is below it?</summary>
        private bool Grounded()
        {
            for (var i = 0; i < 8; i++)
            {
                var corner = holder.TransformPoint(box.center + Vector3.Scale(box.extents, Corner(i)));
                foreach (var hit in Physics.RaycastAll(corner + Vector3.up * 1.5f, Vector3.down, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    // not the machine, its operator or anything else that moves
                    if (hit.rigidbody == null && !hit.transform.IsChildOf(machine.root) && !hit.transform.IsChildOf(holder)) return true;
                }
            }

            return false;
        }

        /// <summary>Loose in the jaws, it swings about where they have it until its middle is under there, or it touches down.</summary>
        private void Sag()
        {
            var at = holder.TransformPoint(pinch);
            var arm = holder.TransformPoint(box.center) - at;
            if (arm.magnitude < 0.2f || Vector3.Angle(arm, Vector3.down) < 1f) return;
            if (Grounded()) return;
            var turn = Quaternion.FromToRotation(arm, Vector3.down);
            turn.ToAngleAxis(out var angle, out var axis);
            holder.RotateAround(at, axis, Mathf.Min(angle, Sags * Time.deltaTime));
            Save();
        }

        private void Release()
        {
            falling = true;
            fallen = speed = 0f;
            holder.SetParent(null, true);
            state = "";
        }

        private void Fall(Transform jaws, double angle)
        {
            speed += 9.81f * Time.deltaTime;
            var step = speed * Time.deltaTime;
            if (fallen < 20f && !Grounded())
            {
                fallen += step;
                holder.position += Vector3.down * step;
                return;
            }

            falling = false;
            if (Settle()) return;
            holder.SetParent(jaws, true);   // nowhere to put it: still in the jaws
            met = angle - GripMath.HeldTo * 0.5;   // still loosely held: ease shut and open again to try elsewhere
        }

        /// <summary>The fallen load becomes a block again: level, on the grid, at the quarter turn and the free place nearest it.</summary>
        private bool Settle()
        {
            var world = GameManager.Instance.World;
            var quarters = Mathf.RoundToInt(holder.eulerAngles.y / 90f) & 3;
            var turned = held.Block.shape.RotateY(false, held, quarters);
            // where its pivot is when it stands level with its middle where the fallen model's is
            var middle = holder.TransformPoint(box.center);
            var pivot = middle - Quaternion.Euler(0f, quarters * 90f, 0f) * new Vector3(box.center.x, 0f, box.center.z);
            var start = World.worldToBlockPos(pivot + Origin.position);
            foreach (var aside in Aside)
            {
                var cell = start + new Vector3i(aside.x, 2, aside.y);
                var lowest = cell.y - 16;
                while (cell.y > lowest && Fits(world, turned, cell + new Vector3i(0, -1, 0))) cell.y--;
                if (cell.y <= lowest || !Fits(world, turned, cell) || world.IsWithinTraderArea(cell)) continue;
                GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(cell, turned) });
                Say($"Set down {Name} at {cell}");
                UnityEngine.Object.Destroy(holder.gameObject);
                holder = null;
                Save();
                return true;
            }

            Say("No room to put it down there");
            return false;
        }

        private static readonly Vector2Int[] Aside = Enumerable.Range(-3, 7)
            .SelectMany(x => Enumerable.Range(-3, 7).Select(z => new Vector2Int(x, z))).OrderBy(v => v.sqrMagnitude).ToArray();

        /// <summary>
        /// The loose thing with a cell within <paramref name="reach"/> of a point (in the world's coordinates): measured to the cell's
        /// sides, not its middle, since a car's body stands out past the middles of the cells it fills.
        /// </summary>
        internal static bool Near(Vector3 at, float reach, out Vector3i parent)
        {
            var world = GameManager.Instance.World;
            var middle = World.worldToBlockPos(at);
            var span = Mathf.CeilToInt(reach);
            var nearest = float.MaxValue;
            parent = Vector3i.zero;
            for (var x = -span; x <= span; x++)
            for (var y = -span - 1; y <= span; y++)
            for (var z = -span; z <= span; z++)
            {
                var cell = middle + new Vector3i(x, y, z);
                var value = world.GetBlock(cell);
                if (value.isair || LooseThings.Weight(value.Block.GetBlockName()) <= 0) continue;
                if (Away(at, cell) > reach) continue;
                var beside = Away(new Vector3(at.x, cell.y, at.z), cell);
                var score = beside + 0.25f * Mathf.Abs(Mathf.Clamp(at.y, cell.y, cell.y + 1f) - at.y);
                if (score >= nearest) continue;
                nearest = score;
                parent = value.ischild && value.Block.isMultiBlock ? value.Block.multiBlockPos.GetParentPos(cell, value) : cell;
            }

            return nearest < float.MaxValue;
        }

        private static float Away(Vector3 at, Vector3i cell) => Vector3.Distance(at,
            new Vector3(Mathf.Clamp(at.x, cell.x, cell.x + 1f), Mathf.Clamp(at.y, cell.y, cell.y + 1f), Mathf.Clamp(at.z, cell.z, cell.z + 1f)));

        /// <summary>Would every cell the block takes up, standing at <paramref name="cell"/>, be free?</summary>
        private static bool Fits(World world, BlockValue value, Vector3i cell)
        {
            bool Free(Vector3i at)
            {
                var there = world.GetBlock(at);
                if (there.isair) return true;
                if (there.Block.shape.IsTerrain()) return world.GetDensity(at) >= 0;
                return !there.Block.IsCollideMovement;
            }

            var block = value.Block;
            if (!block.isMultiBlock) return Free(cell);
            for (var i = 0; i < block.multiBlockPos.Length; i++)
            {
                if (!Free(cell + block.multiBlockPos.Get(i, value.type, value.rotation))) return false;
            }

            return true;
        }

        private void Save()
        {
            var key = id().ToString(CultureInfo.InvariantCulture);
            var lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath).Where(l => l.Split('|')[0] != key).ToList() : new List<string>();
            if (Carrying)
            {
                var p = holder.localPosition;
                var r = holder.localRotation;
                var sits = string.Join(",", new[] { p.x, p.y, p.z, r.x, r.y, r.z, r.w }.Select(n => n.ToString(CultureInfo.InvariantCulture)));
                lines.Add(string.Join("|", new[] { key, sits }.Concat(PalletStack.Write(new List<BlockValue> { held }))));
            }

            File.WriteAllLines(FilePath, lines);
        }

        /// <summary>Once, brings back what these jaws held when the game was left.</summary>
        internal void Restore(Transform jaws, double angle)
        {
            if (restored || GameManager.Instance?.World == null) return;
            restored = true;
            try
            {
                var key = id().ToString(CultureInfo.InvariantCulture);
                var fields = File.Exists(FilePath) ? File.ReadAllLines(FilePath).FirstOrDefault(l => l.Split('|')[0] == key)?.Split('|') : null;
                if (fields == null) return;
                var sits = fields[1].Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
                var cargo = PalletStack.Read(fields.Skip(2));
                if (cargo.Count == 0 || sits.Length < 7) return;
                held = cargo[0];
                holder = PalletStack.Show(cargo, jaws.position, null, layer, 0f);
                holder.SetParent(jaws, true);
                holder.localPosition = new Vector3(sits[0], sits[1], sits[2]);
                holder.localRotation = new Quaternion(sits[3], sits[4], sits[5], sits[6]);
                Measure();
                pinch = holder.InverseTransformPoint(jaws.position);
                met = GripMath.Met(angle, ExcavatorLinkage.JawOpen);
                Tbm.Log.Out($"Grapple: still holding {Name} from last time");
            }
            catch (Exception e)
            {
                Tbm.Log.Out($"Grapple: could not read {FilePath}: {e.Message}");
            }
        }

        internal void Drop()
        {
            if (holder != null) UnityEngine.Object.Destroy(holder.gameObject);
        }
    }
}

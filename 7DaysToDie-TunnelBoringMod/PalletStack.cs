using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>SPIKE: pallets out of the world, one on top of another, as the blocks' own models: on the forklift's tines or a truck's bed.</summary>
    internal sealed class PalletStack
    {
        internal Transform Holder;          // its origin: the middle of the bottom pallet's floor
        internal List<BlockValue> Cargo;    // bottom first
        internal float Settle;              // that floor above the block floor, less the terrain's offset, once it is blocks again

        internal string Names => string.Join(", ", Cargo.Select(c => c.Block.GetBlockName()));

        /// <summary>The blocks' models, each exactly where it was drawn if that is known, round a point at the bottom one's floor, which is <paramref name="settle"/> above its block's.</summary>
        internal static Transform Show(List<BlockValue> cargo, Vector3 foot, List<Transform> drawn, int layer, float settle)
        {
            var holder = new GameObject("tbmForkLoad").transform;
            holder.position = foot;
            for (var i = 0; i < cargo.Count; i++)
            {
                if (!(cargo[i].Block.shape is BlockShapeModelEntity shape)) continue;
                var part = shape.CloneModel(cargo[i], holder);
                part.name = "tbmForkLoadPart";
                if (drawn != null && drawn[i] != null) part.SetPositionAndRotation(drawn[i].position, drawn[i].rotation);
                // CloneModel places it for a parent at the block's middle, half a block above its floor
                else part.localPosition += Vector3.up * (0.5f - settle + i);
                foreach (var c in part.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            }

            Utils.SetLayerRecursively(holder.gameObject, layer);
            return holder;
        }

        /// <summary>Each block's name, rotation and damage, for a save line.</summary>
        internal static IEnumerable<string> Write(List<BlockValue> cargo) => cargo.Select(c => $"{c.Block.GetBlockName()},{c.rotation},{c.damage}");

        internal static List<BlockValue> Read(IEnumerable<string> fields)
        {
            var cargo = new List<BlockValue>();
            foreach (var one in fields)
            {
                var f = one.Split(',');
                var block = Block.GetBlockByName(f[0]);
                if (block == null) continue;
                var value = block.ToBlockValue();
                value.rotation = byte.Parse(f[1]);
                value.damage = int.Parse(f[2]);
                cargo.Add(value);
            }

            return cargo;
        }
    }
}

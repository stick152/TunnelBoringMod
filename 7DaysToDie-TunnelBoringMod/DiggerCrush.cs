using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: what a heavy machine goes through: cacti, shrubs and small trees give way under its tracks and its arm, as the damage
    /// they are (so they fall and drop what they drop). Boulders and the built world stay.
    /// </summary>
    internal static class DiggerCrush
    {
        private const int Toughest = 600;   // the most a trunk may take and still be pushed over

        /// <summary>Flattens a plant in the cell this point (in the world's coordinates) is in.</summary>
        internal static void At(Vector3 point, int entityId)
        {
            var world = GameManager.Instance.World;
            var cell = World.worldToBlockPos(point);
            var value = world.GetBlock(cell);
            if (value.isair) return;
            var block = value.Block;
            if (block.shape.IsTerrain() || !block.IsCollideMovement) return;
            if (value.ischild)
            {
                if (!block.isMultiBlock) return;   // a part cell of a big rock that is not a multiblock has no parent to look up
                cell = block.multiBlockPos.GetParentPos(cell, value);
                value = world.GetBlock(cell);
                if (value.isair || value.ischild) return;
            }

            var made = block.blockMaterial?.id ?? "";
            var plant = block is BlockModelTree || made.IndexOf("cactus", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        made.IndexOf("tree", System.StringComparison.OrdinalIgnoreCase) >= 0 || made.IndexOf("plant", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (!plant || block.MaxDamage > Toughest || world.IsWithinTraderArea(cell)) return;
            Tbm.Log.Out($"Machine flattens {block.GetBlockName()} at {cell}.");
            block.DamageBlock(world, new BlockValueRef(cell), value, block.MaxDamage, entityId);
        }
    }
}

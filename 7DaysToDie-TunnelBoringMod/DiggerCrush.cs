using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: what a heavy machine goes through: cacti, shrubs and trees give way under its tracks and its arm, as the damage
    /// they are (so they fall and drop what they drop). A big tree takes several blows.
    /// The bucket or claw also pulls down light
    /// building (WreckMath). Boulders, terrain and heavy building stay.
    /// </summary>
    internal static class DiggerCrush
    {
        private const int Toughest = 600;   // a plant with no more health than this goes over at once
        private const int Blow = 60;        // what a bigger tree takes each time: one of 1200 holds out for 2 s of pushing
        private const float Step = 0.4f;    // metres between the places looked at along a part

        private static readonly HashSet<Vector3i> struck = new HashSet<Vector3i>();   // this frame: one blow a plant, however many points meet it
        private static int frame;

        /// <summary>
        /// The cells everywhere along the lines between a part's outermost points (Unity's coordinates), so a trunk can't slip between
        /// them; each with the place it was met.
        /// </summary>
        internal static void Cells(IReadOnlyList<Vector3> corners, Dictionary<Vector3i, Vector3> into)
        {
            for (var a = 0; a < corners.Count; a++)
            for (var b = a; b < corners.Count; b++)
            {
                var steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(corners[a], corners[b]) / Step));
                for (var i = 0; i <= steps; i++)
                {
                    var at = Vector3.Lerp(corners[a], corners[b], (float)i / steps);
                    into[World.worldToBlockPos(at + Origin.position)] = at;
                }
            }
        }

        /// <summary>A block the machine can meet: a plant, or something built.</summary>
        internal struct Thing
        {
            public Vector3i Cell;      // its parent cell
            public BlockValue Value;
            public bool Plant;
            public double Needs;       // kN to break through; infinite for what won't give
        }

        /// <summary>What stands in this cell that a machine runs into; not terrain, things walked through, or what the grapple picks up.</summary>
        internal static bool Find(Vector3i cell, out Thing thing)
        {
            thing = default;
            var world = GameManager.Instance.World;
            var value = world.GetBlock(cell);
            if (value.isair) return false;
            var block = value.Block;
            if (block.shape.IsTerrain() || !block.IsCollideMovement && !(block is BlockModelTree)) return false;
            if (value.ischild)
            {
                if (!block.isMultiBlock) return false;   // a part cell of a big rock that is not a multiblock has no parent to look up
                cell = block.multiBlockPos.GetParentPos(cell, value);
                value = world.GetBlock(cell);
                if (value.isair || value.ischild) return false;
            }

            var made = block.blockMaterial?.id ?? "";
            var plant = block is BlockModelTree || made.IndexOf("cactus", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        made.IndexOf("tree", System.StringComparison.OrdinalIgnoreCase) >= 0 || made.IndexOf("plant", System.StringComparison.OrdinalIgnoreCase) >= 0;
            // what the grapple can pick up it mustn't break by closing on it
            if (!plant && LooseThings.Weight(block.GetBlockName()) > 0) return false;
            var needs = plant && block.MaxDamage > Toughest && !(block is BlockModelTree) || Spared(world, cell)
                ? double.PositiveInfinity
                : WreckMath.Force(made, block.MaxDamage, plant);
            thing = new Thing { Cell = cell, Value = value, Plant = plant, Needs = needs };
            return true;
        }

        /// <summary>Damages it by this much; true when that finished it off.</summary>
        internal static bool Hit(Thing thing, int damage, int entityId)
        {
            var block = thing.Value.Block;
            var gone = thing.Value.damage + damage >= block.MaxDamage;
            if (gone) Tbm.Log.Out($"Machine flattens {block.GetBlockName()} at {thing.Cell}.");
            var changed = MachineUndo.Changing(new[] { thing.Cell });
            block.DamageBlock(GameManager.Instance.World, new BlockValueRef(thing.Cell), thing.Value, damage, entityId);
            changed();
            return gone;
        }

        /// <summary>
        /// Flattens a plant in the cell this point (in the world's coordinates) is in; an <paramref name="arm"/> also wrecks light building.
        /// </summary>
        internal static void At(Vector3 point, int entityId, bool arm = false)
        {
            if (!Find(World.worldToBlockPos(point), out var thing) || double.IsPositiveInfinity(thing.Needs) || !thing.Plant && !arm) return;
            if (frame != Time.frameCount) { frame = Time.frameCount; struck.Clear(); }
            if (!struck.Add(thing.Cell)) return;
            var health = thing.Value.Block.MaxDamage;
            Hit(thing, !thing.Plant || health > Toughest ? Blow : health, entityId);
        }

        private static bool Spared(World world, Vector3i cell)
        {
            var protection = World.SandboxUseTraderArea == TraderAreaStates.Default;
            if (!protection) return false;
            // anyone's claim, the player's own included; claims only count in the game mode that has them
            var claimed = GameStats.GetInt(EnumGameStats.GameModeId) == 1 &&
                          GameManager.Instance.GetPersistentPlayerList().Players.Values.Any(p => world.IsMyLandProtectedBlock(cell, p, true));
            return WreckMath.Spared(protection, world.IsWithinTraderArea(cell), claimed);
        }
    }
}

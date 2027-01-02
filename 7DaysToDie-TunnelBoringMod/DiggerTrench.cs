using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: ground taken out by a bucket. Each column of cells the bucket is down in has its surface lowered to the bucket's lowest
    /// point there. Nothing carried away, nothing undercut; only what the bucket has the force to cut (SoilForce).
    /// </summary>
    internal class DiggerTrench
    {
        private const float Every = 0.15f;      // seconds between changes to the ground
        private const float Least = 0.03f;      // metres: a shallower shave is left

        private readonly Dictionary<Vector2i, float> lowest = new Dictionary<Vector2i, float>();   // by column, the bucket's height in the world
        private float next, logged;
        private int cut;
        private float deepest;
        private string refused = "";

        private readonly Hydraulics machine;
        private readonly string name;

        internal DiggerTrench(Hydraulics machine, string name)
        {
            this.machine = machine;
            this.name = name;
        }

        /// <summary>The teeth are only scraping: soft rock comes off a shave at a time.</summary>
        internal bool Scraping;

        /// <summary>A point of the bucket, in the world's own coordinates, this frame.</summary>
        internal void Touch(Vector3 at)
        {
            var column = new Vector2i(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z));
            if (!lowest.TryGetValue(column, out var was) || at.y < was) lowest[column] = at.y;
        }

        internal void Work()
        {
            if (Time.time < next || lowest.Count == 0) return;
            next = Time.time + (Scraping ? 0.5f : Every);
            var world = GameManager.Instance.World;
            var changes = new List<BlockChangeInfo>();
            foreach (var column in lowest) Column(world, column.Key.x, column.Key.y, column.Value, changes);
            lowest.Clear();
            if (changes.Count > 0)
            {
                var changed = MachineUndo.Changing(changes.Select(c => c.blockValueRef.BlockPosition));
                GameManager.Instance.SetBlocksRPC(changes);
                changed();
            }
            if (Time.time < logged || cut == 0 && refused.Length == 0) return;
            logged = Time.time + 1f;
            Tbm.Log.Out($"{name} trench: {cut} columns cut, deepest shave {deepest:F2} m{(refused.Length == 0 ? "" : "; not cut: " + refused)}.");
            cut = 0;
            deepest = 0f;
            refused = "";
        }

        /// <summary>Lowers one column's surface to <paramref name="height"/>, if the bucket is under it and it is ground it can take.</summary>
        private void Column(World world, int x, int z, float height, List<BlockChangeInfo> changes)
        {
            // the surface: the first ground going down from a little above the bucket
            var top = Mathf.FloorToInt(height) + 5;
            var y = top;
            while (y > top - 9 && !Ground(world, x, y, z)) y--;
            if (!Ground(world, x, y, z) || y >= top || y < 2) return;
            var surface = (float)TerrainCut.Surface(y, world.GetDensity(new Vector3i(x, y, z)), world.GetDensity(new Vector3i(x, y + 1, z)));
            if (surface - height < Least) return;
            if (Scraping && SoilForce.Of(world.GetBlock(new Vector3i(x, y, z)).Block.GetBlockName()) == SoilForce.WeakRock)
                height = Mathf.Max(height, surface - (float)SoilForce.Shave);
            if (world.IsWithinTraderArea(new Vector3i(x, y, z))) { refused = "a trader's ground"; return; }

            TerrainCut.Lower(height, out var carrier, out var solid, out var density);
            var under = solid ? carrier : carrier - 1;   // the ground that is left
            for (var at = y; at >= under; at--)
            {
                var block = world.GetBlock(new Vector3i(x, at, z)).Block;
                if (!block.shape.IsTerrain()) return;   // a room, a pipe or a cave under here
                if (!SoilForce.Cuts(SoilForce.Of(block.GetBlockName()), machine.BucketForce, machine.BucketWide)) { refused = block.GetBlockName(); return; }
            }

            // nothing built may stand on what is taken; grass and shrubs go with it
            var above = world.GetBlock(new Vector3i(x, y + 1, z));
            if (!above.isair && (!above.Block.IsTerrainDecoration || Solid(above) || Camp.IsCampBlock(above.Block))) { refused = above.Block.GetBlockName() + " stands on it"; return; }
            if (!above.isair) changes.Add(new BlockChangeInfo(new Vector3i(x, y + 1, z), BlockValue.Air, MarchingCubes.DensityAir));

            for (var at = y; at > carrier; at--) changes.Add(new BlockChangeInfo(new Vector3i(x, at, z), BlockValue.Air, MarchingCubes.DensityAir));
            if (solid)
            {
                changes.Add(new BlockChangeInfo(new Vector3i(x, carrier, z), world.GetBlock(new Vector3i(x, carrier, z)), density));
            }
            else
            {
                changes.Add(new BlockChangeInfo(new Vector3i(x, carrier, z), BlockValue.Air, density));
                changes.Add(new BlockChangeInfo(new Vector3i(x, under, z), world.GetBlock(new Vector3i(x, under, z)), MarchingCubes.DensityTerrain));
            }

            cut++;
            deepest = Mathf.Max(deepest, surface - height);
        }

        /// <summary>What stops a bucket like rock: a built block, and a boulder, though the game counts that as decoration.</summary>
        private static bool Solid(BlockValue value)
        {
            var block = value.Block;
            if (value.isair || block.shape.IsTerrain() || !block.IsCollideMovement) return false;
            if (!block.IsTerrainDecoration) return true;
            var made = block.blockMaterial?.id ?? "";
            return made.IndexOf("stone", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   made.IndexOf("boulder", System.StringComparison.OrdinalIgnoreCase) >= 0 || made.IndexOf("metal", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// How far under the ground a point (in the world's coordinates) is, and what that ground is. A built block it is inside counts
        /// as rock a metre deep, unless <paramref name="blocks"/> is off: then only the terrain counts.
        /// </summary>
        internal static float Buried(Vector3 at, out SoilForce.Soil soil, bool blocks = true)
        {
            soil = null;
            var world = GameManager.Instance.World;
            var cell = new Vector3i(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y), Mathf.FloorToInt(at.z));
            var here = world.GetBlock(cell);
            if (blocks && Solid(here))
            {
                soil = SoilForce.Rock;
                return 1f;
            }

            var y = cell.y + 5;
            while (y > cell.y - 3 && !Ground(world, cell.x, y, cell.z)) y--;
            if (y < 2 || !Ground(world, cell.x, y, cell.z)) return 0f;
            var surface = (float)TerrainCut.Surface(y, world.GetDensity(new Vector3i(cell.x, y, cell.z)), world.GetDensity(new Vector3i(cell.x, y + 1, cell.z)));
            if (surface <= at.y) return 0f;
            soil = SoilForce.Of(world.GetBlock(new Vector3i(cell.x, y, cell.z)).Block.GetBlockName());
            return surface - at.y;
        }

        /// <summary>The soil under a point, looking a few cells down; topsoil if there is none.</summary>
        internal static SoilForce.Soil Under(Vector3 at)
        {
            var world = GameManager.Instance.World;
            var x = Mathf.FloorToInt(at.x);
            var z = Mathf.FloorToInt(at.z);
            var top = Mathf.FloorToInt(at.y) + 1;
            for (var y = top; y > top - 5 && y > 1; y--)
            {
                if (Ground(world, x, y, z)) return SoilForce.Of(world.GetBlock(new Vector3i(x, y, z)).Block.GetBlockName());
            }

            return SoilForce.Topsoil;
        }

        private static bool Ground(World world, int x, int y, int z) =>
            world.GetBlock(new Vector3i(x, y, z)).Block.shape.IsTerrain() && world.GetDensity(new Vector3i(x, y, z)) < 0;
    }
}

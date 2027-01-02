using System;
using System.Collections.Generic;
using UnityEngine;
using Shape = TunnelBoringMod.Truck4x4PlowShape;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the trial 4x4's plow does to the ground: going forward with it down, the snow under the edge comes off to bare dirt, and snow standing
    /// proud is shaved. Only snow: dirt work was tried and set aside. The load goes off the trailing end in a windrow, or rides ahead of a straight or scooped blade until it is
    /// raised or backed off. Cutting and carrying it hold the truck back. The ground keeps its height where only snow is stripped, as the game's
    /// snow is a whole cell of the ground itself. The game's ground is rigid, so a pile laid here gives way as the truck drives into it: it is
    /// crushed flat just ahead, and drags on the truck for it.
    /// </summary>
    internal class Truck4x4PlowWork
    {
        private const float Every = 0.15f;        // seconds between changes to the ground
        private const float SnowDeep = 0.3f;      // metres of snow a square metre of snowfield is taken to give: chosen, not measured
        private const float Proud = 0.15f;        // metres above the truck's own ground before snow is shaved down, not only stripped
        private const float Shave = 0.3f;         // the most shaved off a heap in one pass
        private const float HighestHeap = 1.8f;   // snow standing higher than this is left: it is a bank, not something to nibble down
        private const float PileHigh = 0.4f;      // the most a square metre is built up above the truck's ground: it can be driven over and plowed again
        private const float Holds = 2.5f;         // m3 carried ahead before it spills round the ends: by eye, no rating found
        private const float Drop = 0.25f;         // m3 gathered before it is put down
        private const float Wide = 2.9f;

        private readonly EntityVehicle vehicle;
        private readonly Transform truck;
        private readonly Dictionary<Vector2i, float> under = new Dictionary<Vector2i, float>();   // by column, the truck's ground there, in the world
        private readonly Dictionary<Vector2i, float> laid = new Dictionary<Vector2i, float>();    // where a windrow was just put, and until when it is left
        // the columns snow has been put down on, by any truck this session, and how high each stood before
        private static readonly Dictionary<Vector2i, float> piles = new Dictionary<Vector2i, float>();
        private float next, logged, load, holding, forcedUntil;
        private int crushed;
        private int stripped, shaved, put;

        internal Truck4x4PlowWork(EntityVehicle vehicle, Transform truck)
        {
            this.vehicle = vehicle;
            this.truck = truck;
        }

        /// <summary>Each frame: notes the ground the edge passes over, and now and then works it.</summary>
        internal void Gather(Transform plow, Vector2 wings, bool down)
        {
            var body = vehicle.vehicleRB;
            var speed = body == null ? 0f : Vector3.Dot(body.velocity, truck.forward);
            if (down && speed > 0.3f && vehicle.GetAttached(0) != null)
            {
                for (var side = 0; side < 2; side++)
                {
                    var edge = Shape.Edge(side == 1, side == 1 ? wings.y : wings.x);
                    for (var i = 0; i <= 8; i++)
                    {
                        var t = i / 8f;
                        float x = Mathf.Lerp(edge.inner.x, edge.tip.x, t), z = Mathf.Lerp(edge.inner.z, edge.tip.z, t);
                        // a little ahead at speed: the ground has to be moved before the truck's rigid parts arrive
                        var at = plow.TransformPoint(new Vector3(x, 0.1f, z)) + truck.forward * (speed * 0.15f) + global::Origin.position;
                        // the ground the truck stands on, carried out to there
                        var ground = truck.TransformPoint(new Vector3(x, 0f, z)) + global::Origin.position;
                        under[new Vector2i(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z))] = ground.y;
                    }
                }
            }

            if (Time.time < next) return;
            next = Time.time + Every;
            var world = GameManager.Instance.World;
            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            var cutting = 0.0;
            var columns = 0;
            foreach (var column in under)
            {
                if (laid.TryGetValue(column.Key, out var until) && Time.time < until) continue;
                var took = Take(world, column.Key.x, column.Key.y, column.Value, changes, out var soil, out var depth);
                if (took <= 0f) continue;
                load += took;
                cutting += SoilForce.Cut(soil, depth, 1);
                columns++;
            }

            under.Clear();
            if (Mathf.Abs(speed) > 0.3f && vehicle.GetAttached(0) != null) Crush(world, speed, changes, ref cutting, ref columns);
            var throws = Shape.Throws(wings.x, wings.y);
            // carried: put down in front when the blade is lifted off or backed away from it, round the ends when it is full
            var leaving = holding > 0f && (!down || speed < -0.3f);
            if (leaving)
            {
                Lay(world, Ahead, holding, changes);
                holding = 0f;
            }

            if (throws == 0)
            {
                holding += load;
                load = 0f;
                if (holding > Holds)
                {
                    load = holding - Holds;
                    holding = Holds;
                    throws = 2;
                }
            }
            else
            {
                load += holding;
                holding = 0f;
            }

            if (load >= Drop && throws != 0)
            {
                var each = throws == 2 ? load / 2f : load;
                if (throws == -1 || throws == 2) Lay(world, LeftOf, each, changes);
                if (throws == 1 || throws == 2) Lay(world, RightOf, each, changes);
                load = 0f;
            }

            if (changes.Count > 0) GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo>(changes.Values));

            if (columns > 0)
            {
                // the width at work is no more than the blade's, however many columns the edge crosses
                forcedUntil = Time.time + 0.3f;
                force = (float)(cutting / columns * Math.Min(columns, Wide));
            }

            if (Time.time < logged || stripped + shaved + put + crushed == 0) return;
            logged = Time.time + 1f;
            Tbm.Log.Out($"4x4 plow: {stripped} columns of snow stripped, {shaved} shaved, {put} windrow columns, {crushed} crushed, carrying {holding:F1} m3, " +
                        $"{force + Carried():F1} kN against, {speed:F1} m/s, truck {body.mass:F0} kg");
            stripped = shaved = put = crushed = 0;
        }

        private float force;

        /// <summary>Flattens what has been piled where the truck is about to go, forward or back.</summary>
        private void Crush(World world, float speed, Dictionary<Vector3i, BlockChangeInfo> changes, ref double cutting, ref int columns)
        {
            if (piles.Count == 0) return;
            var reach = Mathf.Abs(speed) * 0.3f;
            float from = speed > 0f ? 1.5f : -3.6f - reach, to = speed > 0f ? 3.8f + reach : -2.4f;
            var seen = new HashSet<Vector2i>();
            for (var z = from; z <= to; z += 0.5f)
            {
                for (var x = -1.5f; x <= 1.5f; x += 0.5f)
                {
                    var at = truck.TransformPoint(new Vector3(x, 0f, z)) + global::Origin.position;
                    var key = new Vector2i(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z));
                    if (!seen.Add(key) || !piles.TryGetValue(key, out var before)) continue;
                    if (laid.TryGetValue(key, out var until) && Time.time < until) continue;
                    if (!Surface(world, key.x, key.y, at.y + 2.5f, out var y, out var surface) || !Clear(world, key.x, y, key.y)) continue;
                    piles.Remove(key);
                    var high = surface - before;
                    if (high <= 0.04f) continue;
                    SetSurface(world, key.x, key.y, y, before, world.GetBlock(new Vector3i(key.x, y, key.y)), changes);
                    cutting += SoilForce.Cut(SoilForce.Snow, high, 1);
                    columns++;
                    crushed++;
                }
            }
        }

        /// <summary>The carried heap's drag along the ground, kN.</summary>
        private float Carried() => (float)(holding * SoilForce.Snow.Weight * Math.Tan(SoilForce.Snow.Friction * Math.PI / 180));

        /// <summary>Each physics step: what the ground pushes back with, never so much as to send the truck backwards.</summary>
        internal void Resist(float dt)
        {
            var body = vehicle.vehicleRB;
            if (body == null) return;
            var kN = (Time.time < forcedUntil ? force : 0f) + Carried();
            if (kN <= 0f) return;
            var along = Vector3.ProjectOnPlane(body.velocity, truck.up);
            if (Vector3.Dot(along, truck.forward) <= 0f) return;
            var most = along.magnitude * body.mass / dt;
            body.AddForce(-along.normalized * Mathf.Min(kN * 1000f, most));
        }

        /// <summary>Takes what the edge takes from one column, and says how much that is, m3.</summary>
        private float Take(World world, int x, int z, float ground, Dictionary<Vector3i, BlockChangeInfo> changes, out SoilForce.Soil soil, out float depth)
        {
            soil = null;
            depth = 0f;
            if (!Surface(world, x, z, ground + 2.5f, out var y, out var surface)) return 0f;
            var above = surface - ground;
            if (above < -0.5f || above > HighestHeap || !Clear(world, x, y, z)) return 0f;
            var here = new Vector3i(x, y, z);
            if (world.GetBlock(here).Block.GetBlockName() != "terrSnow") return 0f;   // snow only: dirt is left alone
            soil = SoilForce.Snow;

            var grass = new Vector3i(x, y + 1, z);
            if (!world.GetBlock(grass).isair) changes[grass] = new BlockChangeInfo(grass, BlockValue.Air, MarchingCubes.DensityAir);

            // a pile of ours goes back to where the ground stood; other snow standing proud is shaved
            var dirt = Block.GetBlockValue("terrDirt");
            var column = new Vector2i(x, z);
            var piled = piles.TryGetValue(column, out var before) && surface > before + 0.04f;
            if (piled || above > Proud)
            {
                var to = piled ? before : Mathf.Max(ground + 0.05f, surface - Shave);
                piles.Remove(column);
                depth = surface - to;
                SetSurface(world, x, z, y, to, dirt, changes);
                shaved++;
                return depth;
            }

            depth = SnowDeep;
            for (var at = y; at > y - 2; at--)
            {
                var cell = new Vector3i(x, at, z);
                if (world.GetBlock(cell).Block.GetBlockName() == "terrSnow") changes[cell] = new BlockChangeInfo(cell, dirt, world.GetDensity(cell));
            }

            stripped++;
            return SnowDeep;
        }

        // where a load is put down, by the truck (right, up, forward), nearest first: across the front of the blade, and out from each tip
        private static readonly Vector3[] Ahead =
        {
            new Vector3(0f, 0f, 3.9f), new Vector3(-1f, 0f, 3.9f), new Vector3(1f, 0f, 3.9f), new Vector3(0f, 0f, 4.9f), new Vector3(-1f, 0f, 4.9f),
            new Vector3(1f, 0f, 4.9f), new Vector3(-2f, 0f, 3.9f), new Vector3(2f, 0f, 3.9f), new Vector3(-2f, 0f, 4.9f), new Vector3(2f, 0f, 4.9f),
        };
        private static readonly Vector3[] LeftOf = { new Vector3(-2.6f, 0f, 2.2f), new Vector3(-3.6f, 0f, 2.2f), new Vector3(-4.6f, 0f, 2.2f) };
        private static readonly Vector3[] RightOf = { new Vector3(2.6f, 0f, 2.2f), new Vector3(3.6f, 0f, 2.2f), new Vector3(4.6f, 0f, 2.2f) };

        /// <summary>Puts snow down over these places, filling each no higher than can be driven over; what finds no room is gone.</summary>
        private void Lay(World world, Vector3[] places, float volume, Dictionary<Vector3i, BlockChangeInfo> changes)
        {
            var done = new HashSet<Vector2i>();
            foreach (var by in places)
            {
                if (volume <= 0.02f) return;
                var at = truck.TransformPoint(by) + global::Origin.position;
                int x = Mathf.FloorToInt(at.x), z = Mathf.FloorToInt(at.z);
                if (!done.Add(new Vector2i(x, z))) continue;
                if (!Surface(world, x, z, at.y + 2.5f, out var y, out var surface) || !Clear(world, x, y, z)) continue;
                var rise = Mathf.Min(volume, at.y + PileHigh - surface);
                if (rise <= 0.02f) continue;
                SetSurface(world, x, z, y, surface + rise, Block.GetBlockValue("terrSnow"), changes);
                var key = new Vector2i(x, z);
                if (!piles.ContainsKey(key)) piles[key] = surface;
                laid[new Vector2i(x, z)] = Time.time + 4f;
                volume -= rise;
                put++;
            }
        }

        /// <summary>Moves a column's surface, now in the cell at <paramref name="was"/>, up or down, the ground that is left being of this block.</summary>
        private static void SetSurface(World world, int x, int z, int was, float height, BlockValue of, Dictionary<Vector3i, BlockChangeInfo> changes)
        {
            TerrainCut.Lower(height, out var carrier, out var solid, out var density);
            var top = solid ? carrier : carrier - 1;   // the highest cell of ground that is left
            // raised: the old surface cell is filled too, as the same stuff, so no core of what lay there is left standing
            if (top > was) changes[new Vector3i(x, was, z)] = new BlockChangeInfo(new Vector3i(x, was, z), of, MarchingCubes.DensityTerrain);
            for (var at = was; at > carrier; at--) changes[new Vector3i(x, at, z)] = new BlockChangeInfo(new Vector3i(x, at, z), BlockValue.Air, MarchingCubes.DensityAir);
            for (var at = was + 1; at <= top; at++) changes[new Vector3i(x, at, z)] = new BlockChangeInfo(new Vector3i(x, at, z), of, MarchingCubes.DensityTerrain);
            if (solid)
            {
                changes[new Vector3i(x, carrier, z)] = new BlockChangeInfo(new Vector3i(x, carrier, z), of, density);
                return;
            }

            changes[new Vector3i(x, carrier, z)] = new BlockChangeInfo(new Vector3i(x, carrier, z), BlockValue.Air, density);
            changes[new Vector3i(x, top, z)] = new BlockChangeInfo(new Vector3i(x, top, z), of, MarchingCubes.DensityTerrain);
        }

        /// <summary>The first ground going down from a height: its cell, and where its surface stands.</summary>
        private static bool Surface(World world, int x, int z, float from, out int y, out float surface)
        {
            var top = Mathf.FloorToInt(from);
            for (y = top; y > top - 6 && y > 2; y--)
            {
                var cell = new Vector3i(x, y, z);
                if (!world.GetBlock(cell).Block.shape.IsTerrain() || world.GetDensity(cell) >= 0) continue;
                surface = (float)TerrainCut.Surface(y, world.GetDensity(cell), world.GetDensity(new Vector3i(x, y + 1, z)));
                return y < top;
            }

            surface = 0f;
            return false;
        }

        /// <summary>Whether a column's ground may be worked: not a trader's, and nothing built or solid standing on it.</summary>
        private static bool Clear(World world, int x, int y, int z)
        {
            if (world.IsWithinTraderArea(new Vector3i(x, y, z))) return false;
            var above = world.GetBlock(new Vector3i(x, y + 1, z));
            if (above.isair) return true;
            var block = above.Block;
            return block.IsTerrainDecoration && !block.IsCollideMovement && !Camp.IsCampBlock(block);
        }
    }
}

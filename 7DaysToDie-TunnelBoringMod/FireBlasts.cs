using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Things that blow up when shot (LP gas tanks, gas pumps, fuel barrels) also blow up when a fire heats them long
    /// enough. Parked vehicles catch fire instead: <see cref="VehicleFire"/>. The blast is the game's own: the block is destroyed the way a bullet destroys it. Failure times in <see cref="HeatMath"/>,
    /// run on the game's clock like the burning. Runs on the host; not saved. Driven vehicles are entities and are not covered.
    /// </summary>
    internal static class FireBlasts
    {
        private const float Reach = 16f;      // how far from a fire to look

        private static readonly Dictionary<Vector3i, double> Heating = new Dictionary<Vector3i, double>();   // 1 is failure
        private static int blown;
        private static double hottest;

        public static void Clear()
        {
            Heating.Clear();
            blown = 0;
            hottest = 0;
        }

        public static string Status()
        {
            return $"Blasts: {blown} blown, {Heating.Count} heating, {hottest:0} kW/m2 on the hottest tank or vehicle. " + VehicleFire.Status();
        }

        public static void Step(World world, List<FireHarm.Source> fires, float seconds)
        {
            var chunks = new HashSet<Chunk>();
            var looked = new HashSet<Vector2Int>();
            foreach (var f in fires)
            {
                for (var x = World.toChunkXZ((int)(f.Foot.x - Reach)); x <= World.toChunkXZ((int)(f.Foot.x + Reach)); x++)
                {
                    for (var z = World.toChunkXZ((int)(f.Foot.z - Reach)); z <= World.toChunkXZ((int)(f.Foot.z + Reach)); z++)
                    {
                        if (looked.Add(new Vector2Int(x, z)) && world.GetChunkSync(x, z) is Chunk chunk)
                        {
                            chunks.Add(chunk);
                        }
                    }
                }
            }

            // Listed first: a blast changes the chunk's tile entities.
            var tanks = chunks.SelectMany(c => c.GetTileEntities().list)
                .Where(e => e is TileEntityComposite c && c.GetFeature<TEFeatureExplodable>() != null)
                .Select(e => e.ToWorldPos()).ToList();

            hottest = 0;
            var seen = new HashSet<Vector3i>();
            var day = GameStats.GetInt(EnumGameStats.DayNightLength);
            foreach (var pos in tanks)
            {
                var bv = world.GetBlock(pos);
                if (bv.isair || bv.ischild)
                {
                    continue;
                }

                var pressurised = bv.Block.GetBlockName().StartsWith("tankPropane", StringComparison.Ordinal);
                var flux = FluxOn(world, BuildingFire.Cells(world, pos, bv), fires, pressurised);
                hottest = Math.Max(hottest, flux);

                if (VehicleFireMath.IsVehicle(bv.Block.GetBlockName()))
                {
                    VehicleFire.Heat(world, pos, bv, flux, seconds);
                    continue;
                }

                var real = HeatMath.SecondsToFail(flux, pressurised ? 12 : 0.2, pressurised);   // volumes assumed
                Heating.TryGetValue(pos, out var heat);
                if (double.IsPositiveInfinity(real))
                {
                    heat = HeatMath.Cooled(heat, seconds);
                }
                else if (!BuildingFire.Protected(world, pos, bv))
                {
                    heat += seconds / Math.Max(3, HeatMath.OnGameClock(real / 3600, day));
                }

                if (heat >= 1)
                {
                    blown++;
                    bv.Block.OnBlockDamaged(world, pos, bv, bv.Block.MaxDamage, -1, null, false, false);
                }
                else if (heat >= 0.02)
                {
                    Heating[pos] = heat;
                    if (!double.IsPositiveInfinity(real))
                    {
                        PreSmoke.Report(pos.ToVector3() + new Vector3(0.5f, 1.2f, 0.5f), heat, 0.8f);
                    }

                    seen.Add(pos);
                }
            }

            foreach (var pos in Heating.Keys.Where(p => !seen.Contains(p)).ToList())
            {
                Heating.Remove(pos);
            }
        }

        /// <summary>Radiant heat at its middle, plus flames from whatever is burning against any of its cells.</summary>
        private static double FluxOn(World world, List<Vector3i> cells, List<FireHarm.Source> fires, bool pressurised)
        {
            var middle = cells.Aggregate(Vector3.zero, (sum, c) => sum + c.ToVector3()) / cells.Count + new Vector3(0.5f, 0.5f, 0.5f);
            double radiant = 0, touching = 0;
            foreach (var f in fires)
            {
                var away = Distance(middle, f);
                if (away > Reach * 2)
                {
                    continue;
                }

                var one = HeatMath.Flux(f.Kw, Math.Max(away, f.Radius + 1));
                radiant += one < 0.1 ? one : one * HeatShade.From(world, f, middle, cells);
                if (away <= Reach / 2 && cells.Any(c => Distance(c.ToVector3() + new Vector3(0.5f, 0.5f, 0.5f), f) <= f.Radius + 0.7))
                {
                    touching += f.Kw;
                }
            }

            return HeatMath.VesselFlux(radiant, touching, pressurised);
        }

        private static double Distance(Vector3 at, FireHarm.Source f)
        {
            var dx = at.x - f.Foot.x;
            var dz = at.z - f.Foot.z;
            var above = at.y - f.Foot.y;
            var off = above < f.From ? f.From - above : above > f.To ? above - f.To : 0;
            return Math.Sqrt(dx * dx + dz * dz + off * off);
        }
    }
}

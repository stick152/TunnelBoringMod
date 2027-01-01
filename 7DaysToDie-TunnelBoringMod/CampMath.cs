using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The geometry of a worksite camp with no game types: what stands where round the truck, which spots beside a leg's start are tried, and how far a point is from a leg.
    /// "Along" is metres along the leg's heading from its start, "across" is metres to the right of it.
    /// </summary>
    internal static class CampMath
    {
        public enum Kind { Desk, Crate }

        public struct Item
        {
            public Kind Kind;
            public int Along, Across;   // cells from the truck, along the camp's own (quarter-turn) heading; across is away from the leg
            public int Turn;            // quarter turns on top of the camp's heading (the table ends: as the vanilla checkpoint tents pair them)
        }

        /// <summary>The base crate first (the camp's spot), then the two halves of the folding table and two more crates beside it on the side away from the leg.</summary>
        public static readonly Item[] Layout =
        {
            new Item { Kind = Kind.Crate, Along = 0, Across = 0 },
            new Item { Kind = Kind.Desk, Along = -2, Across = 3, Turn = 2 },
            new Item { Kind = Kind.Desk, Along = -1, Across = 3, Turn = 0 },
            new Item { Kind = Kind.Crate, Along = 1, Across = 3 },
            new Item { Kind = Kind.Crate, Along = 3, Across = 3 }
        };

        /// <summary>The ground the camp needs, in cells from the truck: the truck is 3 wide and 7 long, the rest stands to its far side.</summary>
        public const int AlongMin = -3, AlongMax = 3, AcrossMin = -1, AcrossMax = 3;

        /// <summary>The nearest a camp cell may come to the edge of a staked strip.</summary>
        public const float Gap = 1f;

        /// <summary>A heading in degrees as the block rotation (quarter turns) nearest to it.</summary>
        /// <summary>The order to try the containers in when putting an item away. Index 0 is the truck (the base crate); <paramref name="holds"/> says which have some of the item already. Crates that do come first, so a sorted crate wins over the truck; then the truck; then the rest.</summary>
        public static List<int> PutOrder(bool[] holds)
        {
            var order = new List<int>();
            for (var i = 1; i < holds.Length; i++)
            {
                if (holds[i])
                {
                    order.Add(i);
                }
            }

            order.Add(0);
            for (var i = 1; i < holds.Length; i++)
            {
                if (!holds[i])
                {
                    order.Add(i);
                }
            }

            return order;
        }

        public static int Quarter(float heading)
        {
            return (((int)Math.Round(heading / 90f) % 4) + 4) % 4;
        }

        /// <summary>A camp cell's offset from the truck in world x and z; side is +1 when the camp is on the leg's right, -1 on its left.</summary>
        public static void Offset(int quarter, int side, int along, int across, out int x, out int z)
        {
            int ux = quarter == 1 ? 1 : quarter == 3 ? -1 : 0;
            int uz = quarter == 0 ? 1 : quarter == 2 ? -1 : 0;
            x = ux * along + uz * across * side;
            z = uz * along - ux * across * side;
        }

        public struct Spot
        {
            public float Along, Across;

            public int Side { get { return Across < 0f ? -1 : 1; } }
        }

        /// <summary>Where the truck is tried, the best first: just behind the start and beside the strip, then further off.</summary>
        public static List<Spot> Spots(float siteWidth)
        {
            var list = new List<Spot>();
            var costs = new List<float>();
            foreach (var along in new[] { -8f, 4f, -18f, 16f, -30f, 28f, 40f })
            {
                foreach (var extra in new[] { 0f, 6f, 12f, 20f, 30f })
                {
                    foreach (var side in new[] { 1, -1 })
                    {
                        var cost = Math.Abs(along + 8f) + extra * 1.5f + (side < 0 ? 0.5f : 0f);
                        var at = 0;
                        while (at < costs.Count && costs[at] <= cost)
                        {
                            at++;
                        }

                        costs.Insert(at, cost);
                        list.Insert(at, new Spot { Along = along, Across = side * (siteWidth / 2f + 5f + extra) });
                    }
                }
            }

            return list;
        }

        public const string Grapple = "vehicleTbmClawExcavator", Digger = "vehicleTbmExcavator", Backhoe = "vehicleTbmBackhoe", Forklift = "vehicleTbmForklift", Flatbed = "vehicleTbmFarmTruck";

        /// <summary>The machines a stage of the work has on site: the grapple clears, the diggers shape the ground, the truck and forklift bring the surfacing.</summary>
        public static string[] VehiclesFor(WorksiteMath.Stage stage)
        {
            switch (stage)
            {
                case WorksiteMath.Stage.Clear:
                case WorksiteMath.Stage.Obstacles:
                    return new[] { Grapple };
                case WorksiteMath.Stage.Level:
                case WorksiteMath.Stage.Shoulder:
                    return new[] { Digger, Backhoe };
                case WorksiteMath.Stage.Surface:
                case WorksiteMath.Stage.Rails:
                    return new[] { Flatbed, Forklift };
                default:
                    return new string[0];
            }
        }

        /// <summary>The machines a camp has for a leg once the work reaches a stage: the flatbed from the start, and what the stage needs. They stay until the leg is finished.</summary>
        public static string[] Wanted(WorksiteMath.Stage stage)
        {
            var list = new List<string> { Flatbed };
            foreach (var v in VehiclesFor(stage))
            {
                if (v != Flatbed)
                {
                    list.Add(v);
                }
            }

            return list.ToArray();
        }

        /// <summary>Whether the camp moves up to work of this stage. Tree clearing runs down the whole leg in minutes, so the camp waits for the ground work.</summary>
        public static bool Follows(WorksiteMath.Stage stage)
        {
            return stage != WorksiteMath.Stage.Clear;
        }

        /// <summary>The camp moves up when the section being worked is further than this from its truck (metres on the ground).</summary>
        public const float MoveBeyond = 150f;

        public static bool TooFar(float truckX, float truckZ, float workX, float workZ)
        {
            float dx = workX - truckX, dz = workZ - truckZ;
            return dx * dx + dz * dz > MoveBeyond * MoveBeyond;
        }

        /// <summary>A parking space: this far along and across from the truck, away from the leg. It is 11 cells long and 5 wide.</summary>
        public const int ParkAlong = 5, ParkAcross = 2;

        /// <summary>Where a machine is parked, the best first: beside the crates, then further out, then behind and ahead of the camp.</summary>
        public static IEnumerable<(int along, int across)> Parks()
        {
            foreach (var along in new[] { 0, -12, 12, -24, 24 })
            {
                foreach (var across in new[] { 7, 13, 19, 25 })
                {
                    yield return (along, across);
                }
            }
        }

        /// <summary>The distance on the ground from a point to the segment a-b.</summary>
        public static float Distance(float px, float pz, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            var len = dx * dx + dz * dz;
            var t = len < 1e-6f ? 0f : Math.Max(0f, Math.Min(1f, ((px - ax) * dx + (pz - az) * dz) / len));
            float x = ax + dx * t - px, z = az + dz * t - pz;
            return (float)Math.Sqrt(x * x + z * z);
        }
    }
}

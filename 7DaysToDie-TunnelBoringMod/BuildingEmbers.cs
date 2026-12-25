using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// What falls from a building as it burns away: ember piles, which drop to whatever is below (into a basement if the floors are gone),
    /// set light to it and to the plants round them, and burn out. Also remembers the charred blocks left standing, which do not light again.
    /// </summary>
    internal static partial class BuildingFire
    {
        private const int MaxPiles = 30;
        private const float PileBurns = 120f;       // seconds (a choice for play)
        private const double UnderPile = 0.6;       // share of flame contact into what a pile lies on (assumed)
        private const double BesidePile = 0.3;      // and into what stands beside it
        private const double LeftCold = 0.25;       // the share of burnt-out piles that stay as rubble

        private static readonly Dictionary<Vector3i, float> Piles = new Dictionary<Vector3i, float>();       // age in seconds
        private static readonly Dictionary<Vector3i, string> Spent = new Dictionary<Vector3i, string>();     // the block's name
        private static readonly List<Vector3i> Shed = new List<Vector3i>();                                  // where blocks have just burned away

        private static bool IsSpent(Vector3i pos, BlockValue bv)
        {
            return Spent.TryGetValue(pos, out var name) && bv.Block.GetBlockName() == name;
        }

        private static IEnumerable<string> SaveEmbers()
        {
            return Piles.Select(p => FormattableString.Invariant($"P {p.Key.x} {p.Key.y} {p.Key.z} {p.Value:0.#}"))
                .Concat(Spent.Select(s => FormattableString.Invariant($"C {s.Key.x} {s.Key.y} {s.Key.z} {s.Value}")));
        }

        public static void LoadEmbers(Vector3i pos, string[] f)
        {
            if (f.Length < 5)
            {
                return;
            }

            if (f[0] == "P")
            {
                Piles[pos] = float.Parse(f[4], CultureInfo.InvariantCulture);
            }
            else
            {
                Spent[pos] = f[4];
            }
        }

        private static void DropShed(World world)
        {
            foreach (var from in Shed)
            {
                if (Piles.Count < MaxPiles)
                {
                    Fall(world, from, 0f);
                }
            }

            Shed.Clear();
        }

        /// <summary>Lets embers fall from an empty cell onto the first thing below: a plant there catches, anything else gets a pile on it.</summary>
        private static void Fall(World world, Vector3i from, float age)
        {
            var at = from;
            while (at.y > 1 && world.GetBlock(at + Vector3i.down).isair)
            {
                at += Vector3i.down;
            }

            var under = at + Vector3i.down;
            var bv = world.GetBlock(under);
            if (!world.GetBlock(at).isair || world.IsWater(at) || bv.isair || Protected(world, under, bv))
            {
                return;
            }

            var name = bv.Block.GetBlockName();
            if (name.StartsWith("emberPile", StringComparison.Ordinal))
            {
                return;
            }

            if (!bv.Block.shape.IsTerrain() && FireMath.FuelOf(name) != FireMath.Fuel.None)
            {
                TreeFire.Ignite(world, under);
                return;
            }

            var pile = Block.GetBlockValue(Roll.Next(2) == 0 ? "emberPileDeco1" : "emberPileDeco3");
            if (!pile.isair)
            {
                GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(at, pile, true) });
                Piles[at] = age;
            }
        }

        /// <summary>Once a second: live piles heat what they lie on and beside, fall if that has gone, and in time go out.</summary>
        private static void WarmPiles(World world, float seconds)
        {
            var rain = WeatherManager.Instance == null ? 0 : Math.Max(0, WeatherManager.Instance.GetCurrentRainfallPercent());
            foreach (var pos in Piles.Keys.ToList())
            {
                if (!TreeFire.Ready(world, pos))
                {
                    continue;
                }

                var bv = world.GetBlock(pos);
                if (bv.isair || !bv.Block.GetBlockName().StartsWith("emberPile", StringComparison.Ordinal))
                {
                    Piles.Remove(pos);      // mined away or fallen
                    continue;
                }

                var age = Piles[pos] + seconds;
                if (world.GetBlock(pos + Vector3i.down).isair)
                {
                    Piles.Remove(pos);
                    GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(pos, BlockValue.Air, true) });
                    Fall(world, pos, age);
                    continue;
                }

                var open = world.GetChunkFromWorldPos(pos) is Chunk over && pos.y >= over.GetHeight(World.toBlockXZ(pos.x), World.toBlockXZ(pos.z));
                if (age >= PileBurns || (open && Roll.NextDouble() < FireMath.DouseChance(false, rain)))
                {
                    Piles.Remove(pos);
                    var cold = Roll.NextDouble() < LeftCold ? Block.GetBlockValue("emberPileDeco5") : BlockValue.Air;
                    GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(pos, cold, true) });
                    continue;
                }

                Piles[pos] = age;
                Heat(pos + Vector3i.down, UnderPile);
                Heat(pos + new Vector3i(1, 0, 0), BesidePile);
                Heat(pos + new Vector3i(-1, 0, 0), BesidePile);
                Heat(pos + new Vector3i(0, 0, 1), BesidePile);
                Heat(pos + new Vector3i(0, 0, -1), BesidePile);

                // Out on the ground, the grass and bushes round it too.
                if (Math.Abs(pos.y - world.GetTerrainHeight(pos.x, pos.z) - 1) <= 1)
                {
                    TreeFire.CatchRound(world, pos);
                }
            }

            void Heat(Vector3i to, double share)
            {
                var cell = to;
                if (At(world, ref cell, out _) != BuildingFireMath.Fuel.None && !Alight.ContainsKey(cell))
                {
                    Gains.TryGetValue(cell, out var gain);
                    Gains[cell] = gain + share * HeatMath.Contact;
                }
            }
        }
    }
}

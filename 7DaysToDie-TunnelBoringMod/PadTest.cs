using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Developer test of the pad levelling ("tbm pad ..."): "find" puts you (and a deployed digger) beside a sloping spot, "dig" starts the nearest deployed
    /// digger on a down shaft, "up" starts an up shaft from 14 m under the next sloping spot, "look" views the last site from the side.
    /// </summary>
    internal static class PadTest
    {
        private static Vector3i site;

        public static string Run(string what, int x = int.MinValue, int z = 0)
        {
            var world = GameManager.Instance?.World;
            var player = world?.GetPrimaryPlayer();
            if (player == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "tbm pad works in single-player, in the world.";
            }

            if (x != int.MinValue)
            {
                site = new Vector3i(x, BoringJobs.GroundTop(world, x + 6, z), z);
            }

            if (what == "dig")
            {
                Digger unit = null;
                EntityShaftDigger rig = null;
                foreach (var d in ShaftDiggers.List)
                {
                    var e = d.EntityId != 0 ? world.GetEntity(d.EntityId) as EntityShaftDigger : null;
                    if (e != null && (rig == null || e.GetDistanceSq(player) < rig.GetDistanceSq(player)))
                    {
                        unit = d;
                        rig = e;
                    }
                }

                if (rig == null)
                {
                    return "Deploy a digger first.";
                }

                rig.EnsureBag();
                foreach (var kv in new[] { ("resourceForgedIron", 500), ("resourceCobblestones", 6000), ("resourceMetalPipe", 100), ("meleeToolTorch", 10) })
                {
                    rig.bag.AddItem(new ItemStack(ItemClass.GetItem(kv.Item1).Clone(), kv.Item2));
                }

                BoringJobs.Start(world, unit.Pos, "MD8", 0, player.entityId, 1);
                return "Started the digger at " + unit.Pos + ".";
            }

            if (what == "look")
            {
                var at = new Vector3(site.x + 0.5f, BoringJobs.GroundTop(world, site.x, site.z - 9) + 2f, site.z - 8.5f);
                player.TeleportToPosition(at, false, new Vector3(-20f, 0f, 0f));
                return "Looking at " + site + ".";
            }

            if (what == "dump")
            {
                // a west to east section through the last site's centre: T terrain, . air, # other block (with its name), then the density
                var top = BoringJobs.GroundTop(world, site.x + 6, site.z);
                for (var y = top + 3; y >= top - 3; y--)
                {
                    var line = new System.Text.StringBuilder("pad dump y" + y + ":");
                    for (var dx = -6; dx <= 6; dx++)
                    {
                        var c = new Vector3i(site.x + dx, y, site.z);
                        var bv = world.GetBlock(c);
                        var name = bv.isair ? "." : bv.Block.shape.IsTerrain() ? "T" : bv.Block.GetBlockName().Replace("cobblestoneShapes:", "").Replace("cubeQuarter5mRound", "R");
                        line.Append(' ').Append(dx).Append('=').Append(name).Append(world.GetDensity(c.x, c.y, c.z));
                    }

                    Tbm.Log.Out(line.ToString());
                }

                return "Section written to the log.";
            }

            if (what != "find" && what != "up")
            {
                return "tbm pad find | dig | up | look";
            }

            var found = Find(world, new Vector3i(player.position));
            if (!found.HasValue)
            {
                return "No sloping spot within reach.";
            }

            site = found.Value;
            if (what == "find")
            {
                // a digger already deployed comes along, to where its shaft is this spot
                foreach (var d in ShaftDiggers.List)
                {
                    var rig = d.EntityId != 0 ? world.GetEntity(d.EntityId) as EntityShaftDigger : null;
                    if (rig == null)
                    {
                        continue;
                    }

                    var spot = new Vector3(site.x + 0.5f, BoringJobs.GroundTop(world, site.x, site.z - 4) + 1.1f, site.z - 4f);
                    rig.SetPosition(spot);
                    rig.SetRotation(Vector3.zero);
                    rig.transform.position = spot - Origin.position;
                    rig.transform.rotation = Quaternion.identity;
                    break;
                }

                player.TeleportToPosition(new Vector3(site.x + 0.5f, BoringJobs.GroundTop(world, site.x, site.z - 7) + 2f, site.z - 6.5f), false, new Vector3(-35f, 0f, 0f));
                return "Sloping spot at " + site + ": deploy a digger 4.5 m south of it, facing north.";
            }

            RoundShaftTest.Stock(player, "resourceForgedIron", 3000);
            RoundShaftTest.Stock(player, "resourceCobblestones", 6000);
            RoundShaftTest.Stock(player, "meleeToolTorch", 20);
            var pos = new Vector3i(site.x, site.y - 14, site.z);
            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(pos, Block.GetBlockValue("tbmShaftDigger"), MarchingCubes.DensityAir) });
            BoringJobs.Start(world, pos, "M*", 0, player.entityId, 1);
            return "Up shaft started under " + site + ".";
        }

        /// <summary>The nearest spot, 20 m or more away, whose pad area rises 4 to 10 blocks across and could be levelled.</summary>
        private static Vector3i? Find(World world, Vector3i from)
        {
            var owner = GameManager.Instance.GetPersistentPlayerList()?.GetPlayerDataFromEntityID(world.GetPrimaryPlayer().entityId);
            for (var r = 20; r <= 70; r += 5)
            {
                for (var k = 0; k < 16; k++)
                {
                    var x = from.x + Mathf.RoundToInt(Mathf.Sin(k * Mathf.PI / 8f) * r);
                    var z = from.z + Mathf.RoundToInt(Mathf.Cos(k * Mathf.PI / 8f) * r);
                    if (world.GetChunkFromWorldPos(new Vector3i(x, 0, z)) == null || (Math.Abs(x - site.x) < 25 && Math.Abs(z - site.z) < 25))
                    {
                        continue;
                    }

                    var lo = int.MaxValue;
                    var hi = int.MinValue;
                    for (var dx = -4; dx <= 4; dx += 2)
                    {
                        for (var dz = -4; dz <= 4; dz += 2)
                        {
                            var h = BoringJobs.GroundTop(world, x + dx, z + dz);
                            lo = Math.Min(lo, h);
                            hi = Math.Max(hi, h);
                        }
                    }

                    if (hi - lo < 4 || hi - lo > 10)
                    {
                        continue;
                    }

                    var plan = PadLevel.Make(world, x, z, owner, 1);
                    if (plan.Loaded && plan.Problem == null)
                    {
                        Tbm.Log.Out($"pad test: site {x}, {z}: ground {lo}..{hi}, level {plan.Level}");
                        return new Vector3i(x, BoringJobs.GroundTop(world, x, z), z);
                    }
                }
            }

            return null;
        }
    }
}

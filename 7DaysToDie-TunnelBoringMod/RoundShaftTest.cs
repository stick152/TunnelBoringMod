using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Developer test ("tbm round test"): digs four round shafts in a row, one with its ladder on each wall, with the real shaft job;
    /// "tbm round climb n" puts you at the bottom of one, facing its ladder, and logs where you go.
    /// </summary>
    internal static class RoundShaftTest
    {
        private static readonly List<Vector3i> Shafts = new List<Vector3i>(); // the start cell of each test shaft
        private static int testDepth;

        public static string Dig(int depth, string levels)
        {
            var world = GameManager.Instance?.World;
            var player = world?.GetPrimaryPlayer();
            if (player == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "tbm round test works in single-player, in the world.";
            }

            if (!RoundShaft.Enabled)
            {
                return "tbm round on first.";
            }

            // A test block job pays from the player's bag like any other (and so do older test jobs still waiting): stock it, or the shafts stop and wait.
            Stock(player, "resourceForgedIron", 3000);
            Stock(player, "resourceCobblestones", 6000);
            Stock(player, "meleeToolTorch", 40);
            Shafts.Clear();
            testDepth = depth;
            var x0 = Mathf.FloorToInt(player.position.x) - 15;
            var z = Mathf.FloorToInt(player.position.z) + 8;
            for (var i = 0; i < 4; i++)
            {
                var x = x0 + i * 10;
                if (world.GetChunkFromWorldPos(new Vector3i(x, 0, z)) == null)
                {
                    return "Part of the row is not loaded.";
                }

                var pos = new Vector3i(x, BoringJobs.GroundTop(world, x, z) + 1, z);
                var block = Block.GetBlockValue("tbmShaftDigger");
                GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(pos, block, MarchingCubes.DensityAir) });
                BoringJobs.Start(world, pos, "MD" + depth + levels, i * 2, player.entityId, 1); // headings N, E, S, W, so the ladder takes a different wall each time
                Shafts.Add(pos);
                Tbm.Log.Out($"round test: shaft {i} started at {pos}");
            }

            return "Four round shafts, " + depth + " m, digging in a row north of you.";
        }

        /// <summary>"tbm round tunnel F6,MD16": a tunnel from a test block 20 m under the ground north of you, so its manhole spawns a real shaft job.</summary>
        public static string Tunnel(string program)
        {
            var world = GameManager.Instance?.World;
            var player = world?.GetPrimaryPlayer();
            if (player == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "tbm round tunnel works in single-player, in the world.";
            }

            Stock(player, "resourceForgedIron", 3000);
            Stock(player, "resourceCobblestones", 6000);
            Stock(player, "meleeToolTorch", 80);
            var x = Mathf.FloorToInt(player.position.x);
            var z = Mathf.FloorToInt(player.position.z) + 12;
            var pos = new Vector3i(x, BoringJobs.GroundTop(world, x, z) - 20, z);
            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(pos, Block.GetBlockValue("tbmShaftDigger"), MarchingCubes.DensityAir) });
            BoringJobs.Start(world, pos, program, 0, player.entityId, 1);
            return "Tunnel started at " + pos + ".";
        }

        /// <summary>"tbm round map x y z": the blocks of the layers round y, 7 x 7 about (x, z), north up, in the log.</summary>
        public static string Map(int x, int y, int z)
        {
            var world = GameManager.Instance?.World;
            if (world == null)
            {
                return "No world.";
            }

            var at = world.GetPrimaryPlayer()?.position ?? Vector3.zero;
            Tbm.Log.Out($"round map: player at {at.x:0.00} {at.y:0.00} {at.z:0.00}");
            for (var layer = y - 2; layer <= y + 2; layer++)
            {
                Tbm.Log.Out($"round map: layer {layer}");
                for (var dz = 3; dz >= -3; dz--)
                {
                    var row = "";
                    for (var dx = -3; dx <= 3; dx++)
                    {
                        var bv = world.GetBlock(new Vector3i(x + dx, layer, z + dz));
                        var n = bv.isair ? "" : bv.Block.GetBlockName();
                        row += bv.isair ? '.' : n.Contains("5mRound") ? 'R' : n.EndsWith(":cube") ? '#' : n.EndsWith(":plateHalf") ? 'h'
                            : RoundShaft.IsShaftLadder(n) || n.StartsWith("ladder") ? 'L' : n.Contains("orch") ? 'T' : n.StartsWith("terr") ? 'g' : '?';
                    }

                    Tbm.Log.Out("round map: " + row);
                }
            }

            return "Mapped to the log.";
        }

        internal static void Stock(EntityPlayerLocal player, string name, int count)
        {
            var item = ItemClass.GetItem(name);
            var had = player.bag.GetItemCount(item);
            if (had < count)
            {
                player.bag.AddItem(new ItemStack(item.Clone(), count - had));
            }

            Tbm.Log.Out($"round test: {name} in the bag {had} before, {player.bag.GetItemCount(item)} now");
        }

        public static string Climb(int index)
        {
            var world = GameManager.Instance?.World;
            var player = world?.GetPrimaryPlayer();
            if (player == null || index < 0 || index >= Shafts.Count)
            {
                return "tbm round test first.";
            }

            var start = Shafts[index];
            for (var face = 0; face < 4; face++)
            {
                for (var y = start.y - 1; y > start.y - testDepth - 2; y--)
                {
                    var cell = BoringJobs.ShaftCell(start, face, 0, 1, y);
                    var bv = world.GetBlock(cell);
                    if (bv.isair || !RoundShaft.IsShaftLadder(bv.Block.GetBlockName()))
                    {
                        continue;
                    }

                    var bottom = cell.y;
                    while (bottom > 1 && RoundShaft.IsShaftLadder(world.GetBlock(new Vector3i(cell.x, bottom - 1, cell.z)).Block.GetBlockName()))
                    {
                        bottom--;
                    }

                    var towards = new Vector3(cell.x - start.x, 0f, cell.z - start.z);
                    var yaw = Mathf.Atan2(towards.x, towards.z) * Mathf.Rad2Deg;
                    var feet = new Vector3(start.x + 0.5f, bottom + 0.1f, start.z + 0.5f) + towards * 0.3f;
                    Tbm.Log.Out($"round climb {index}: ladder cell {cell}, face {face}, bottom {bottom}, rotation {bv.rotation}");
                    Probe(player, cell, towards);
                    // The test's stand-in digger block ends up on the shaft floor, in the way of the start spot: a real shaft has its rig at the top.
                    for (var y2 = bottom - 1; y2 <= start.y; y2++)
                    {
                        var mid = new Vector3i(start.x, y2, start.z);
                        if (world.GetBlock(mid).Block.GetBlockName() == "tbmShaftDigger")
                        {
                            Tbm.Log.Out($"round climb {index}: taking the test digger block out of {mid}");
                            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(mid, BlockValue.Air, MarchingCubes.DensityAir) });
                        }
                    }
                    Count(world, index, start, bottom, cell.y);
                    Torches(world, start, face, bottom, cell.y);
                    for (var y3 = cell.y; y3 <= cell.y + 4; y3++)
                    {
                        var at = BoringJobs.ShaftCell(start, face, 0, 2, y3);
                        var hatch = world.GetBlock(at);
                        if (hatch.isair || !BoringJobs.IsHatchName(hatch.Block.GetBlockName()))
                        {
                            continue;
                        }

                        if (index == 1) // the second shaft gets the manhole kind, so both are tried
                        {
                            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(at, RoundShaft.Hatch(BoringJobs.HatchBlock, hatch.rotation), MarchingCubes.DensityAir) });
                        }

                        Tbm.Log.Out($"round lid: hatch {hatch.Block.GetBlockName()} at {at}");
                        Lid(player, start, towards, y3);
                        break;
                    }
                    player.TeleportToPosition(feet, false, new Vector3(60f, yaw, 0f));
                    ThreadManager.StartCoroutine(Log(player, index, cell, face));
                    return "At the bottom of shaft " + index + ".";
                }
            }

            return "No shaft ladder found there.";
        }

        /// <summary>Where the solid things are: rays from the ladder cell's middle toward its wall, across the ladder's width.</summary>
        private static void Probe(EntityPlayerLocal player, Vector3i cell, Vector3 towards)
        {
            var across = new Vector3(towards.z, 0f, -towards.x);
            foreach (var side in new[] { -0.4f, -0.2f, 0f, 0.2f, 0.4f })
            {
                var from = new Vector3(cell.x + 0.5f, cell.y + 0.5f, cell.z + 0.5f) + across * side - Origin.position;
                var best = float.MaxValue;
                var what = "nothing";
                foreach (var hit in Physics.RaycastAll(from, towards, 2f))
                {
                    if (hit.distance < best && !hit.collider.transform.IsChildOf(player.RootTransform))
                    {
                        best = hit.distance;
                        what = hit.collider.name + " layer " + hit.collider.gameObject.layer;
                    }
                }

                Tbm.Log.Out($"round probe: across {side:0.0}: {(best < 10f ? best.ToString("0.00") : "-")} m, {what}");
            }
        }

        /// <summary>Rays down onto the lid, along the line from the shaft's middle to the ladder wall: how high the first solid thing is at each distance.</summary>
        private static void Lid(EntityPlayerLocal player, Vector3i start, Vector3 towards, int capY)
        {
            var across = new Vector3(towards.z, 0f, -towards.x);
            for (var d = 0.6f; d < 2.5f; d += 0.2f)
            {
                var from = new Vector3(start.x + 0.5f, capY + 1.5f, start.z + 0.5f) + towards * d + across * 0.1f - Origin.position;
                var best = float.MaxValue;
                foreach (var hit in Physics.RaycastAll(from, Vector3.down, 2.4f))
                {
                    if (hit.distance < best && !hit.collider.transform.IsChildOf(player.RootTransform))
                    {
                        best = hit.distance;
                    }
                }

                Tbm.Log.Out($"round lid: {d:0.0} m from the middle: {(best < 10f ? (1.5f - best).ToString("0.00") + " above the lid's floor" : "open")}");
            }
        }

        /// <summary>How far each side-wall torch's model reaches from the shaft's middle; the round wall is at 2.00.</summary>
        private static void Torches(World world, Vector3i start, int face, int bottom, int top)
        {
            for (var y = bottom; y <= top; y++)
            {
                var cell = BoringJobs.ShaftCell(start, face, 1, 0, y);
                if (world.GetBlock(cell).Block.GetBlockName() != RoundShaft.TorchName)
                {
                    continue;
                }

                var model = (world.GetChunkFromWorldPos(cell) as Chunk)?.GetBlockEntity(cell)?.transform;
                if (model == null)
                {
                    Tbm.Log.Out($"round torch {cell}: no model yet");
                    continue;
                }

                var side = new Vector3(cell.x - start.x, 0f, cell.z - start.z);
                var middle = new Vector3(start.x + 0.5f, 0f, start.z + 0.5f) - Origin.position;
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var a = Vector3.Dot(r.bounds.min - middle, side);
                    var b = Vector3.Dot(r.bounds.max - middle, side);
                    Tbm.Log.Out($"round torch {cell}: {r.name} reaches {Mathf.Min(a, b):0.00} to {Mathf.Max(a, b):0.00} m from the middle toward the wall");
                }
            }
        }

        /// <summary>What stands in the 20 ring cells on each layer of the ladder.</summary>
        private static void Count(World world, int index, Vector3i start, int bottom, int top)
        {
            for (var y = bottom - 1; y <= top + 1; y++)
            {
                var counts = new SortedDictionary<string, int>();
                for (var dx = -2; dx <= 2; dx++)
                {
                    for (var dz = -2; dz <= 2; dz++)
                    {
                        if (RoundShaft.Piece(1, dx, dz).isair)
                        {
                            continue;
                        }

                        var bv = world.GetBlock(new Vector3i(start.x + dx, y, start.z + dz));
                        var name = bv.isair ? "air" : bv.Block.GetBlockName().Contains("cubeQuarter5mRound") ? "ring" : bv.Block.GetBlockName();
                        counts.TryGetValue(name, out var n);
                        counts[name] = n + 1;
                    }
                }

                var parts = new List<string>();
                foreach (var c in counts)
                {
                    parts.Add(c.Key + " x" + c.Value);
                }

                Tbm.Log.Out($"round count {index}: y {y}: {string.Join(", ", parts)}");
            }
        }

        private static System.Collections.IEnumerator Log(EntityPlayerLocal player, int index, Vector3i cell, int face)
        {
            var last = player.position;
            for (var i = 0; i < 300; i++)
            {
                yield return new WaitForSeconds(0.1f);
                var p = player.position;
                if ((p - last).sqrMagnitude < 0.0004f)
                {
                    continue; // only when moving
                }

                last = p;
                Tbm.Log.Out($"round climb {index}: face {face} y {p.y:0.00}, from ladder cell middle x {p.x - cell.x - 0.5f:0.00} z {p.z - cell.z - 0.5f:0.00}, "
                    + $"heading {player.rotation.y:0}, view pitch {player.cameraTransform.eulerAngles.x:0}");
            }
        }
    }
}

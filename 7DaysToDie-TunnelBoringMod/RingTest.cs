using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Developer test ("tbm rings"): round shaft rings of each size with ladders in them, to choose lining shapes and ladders.
    /// The ring layouts and rotations are copied cell for cell from vanilla prefabs (cabin_11, water_tower_03, water_tower_5m, factory_01).
    /// </summary>
    internal static class RingTest
    {
        private sealed class Ring
        {
            public string Name;
            public int Size;
            public string Cells; // "x,z,shape,rotation;..." with shape relative to Prefix
            public string Prefix;
        }

        private static readonly Ring[] Rings =
        {
            new Ring { Name = "3 m", Size = 3, Prefix = "cube3m", Cells =
                "0,0,Corner,3;0,1,Center,3;0,2,Corner,0;1,0,Center,2;1,2,Center,0;2,0,Corner,2;2,1,Center,1;2,2,Corner,1" },
            new Ring { Name = "5 m thick", Size = 5, Prefix = "cube5mRound", Cells =
                "0,0,03,3;0,1,02,3;0,2,01,3;0,3,04,0;0,4,03,0;1,0,04,3;1,4,02,0;2,0,01,2;2,4,01,0;3,0,02,2;3,4,04,1;4,0,03,2;4,1,04,2;4,2,01,1;4,3,02,1;4,4,03,1" },
            new Ring { Name = "5 m thin", Size = 5, Prefix = "cubeQuarter5mRound", Cells =
                "0,0,03,3;0,1,02,3;0,2,01,3;0,3,05,0;0,4,03,0;1,0,05,3;1,1,04,3;1,3,04,0;1,4,02,0;2,0,01,2;2,4,01,0;3,0,02,2;3,1,04,2;3,3,04,1;3,4,05,1;4,0,03,2;4,1,05,2;4,2,01,1;4,3,02,1;4,4,03,1" },
            new Ring { Name = "7 m thick", Size = 7, Prefix = "cube7mRound", Cells =
                "0,1,05,1;0,2,04,1;0,3,03,1;0,4,02,1;0,5,01,1;1,0,01,0;1,6,05,2;2,0,02,0;2,6,04,2;3,0,03,0;3,6,03,2;4,0,04,0;4,6,02,2;5,0,05,0;5,6,01,2;6,1,01,3;6,2,02,3;6,3,03,3;6,4,04,3;6,5,05,3" },
            new Ring { Name = "7 m thin", Size = 7, Prefix = "cubeQuarter7mRound", Cells =
                "0,1,05,1;0,2,04,1;0,3,03,1;0,4,02,1;0,5,01,1;1,0,01,0;1,1,Filler,0;1,5,Filler,1;1,6,05,2;2,0,02,0;2,6,04,2;3,0,03,0;3,6,03,2;4,0,04,0;4,6,02,2;5,0,05,0;5,1,Filler,3;5,5,Filler,2;5,6,01,2;6,1,01,3;6,2,02,3;6,3,03,3;6,4,04,3;6,5,05,3" },
        };

        private static readonly string[] Ladders = { "ladderSteel", "ladderWood", "woodShapes:scaffoldingLadder", "woodShapes:trellisSquare" };

        private const int Spacing = 10;   // cells between ring origins
        private const int LadderFace = 2; // rotation 2: the ladder hugs the +Z (north) side of its cell
        private const int Headroom = 3;   // layers cleared above the surface ring

        private static readonly List<BlockChangeInfo> Before = new List<BlockChangeInfo>();

        public static string Command(List<string> args)
        {
            var world = GameManager.Instance?.World;
            var player = world?.GetPrimaryPlayer();
            if (player == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "tbm rings works in single-player, in the world.";
            }

            if (args.Count > 1 && args[1] == "undo")
            {
                if (Before.Count == 0)
                {
                    return "No rings to undo (the undo is kept only until the game closes).";
                }

                GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo>(Before));
                Before.Clear();
                return "Rings removed.";
            }

            if (args.Count > 1 && args[1] == "measure")
            {
                return Measure();
            }

            // "standoff": one 5 m thin ring with the standoff ladder, deep enough to climb.
            var standoff = args.Count > 1 && args[1] == "standoff";
            var rings = standoff ? System.Array.FindAll(Rings, r => r.Name == "5 m thin") : Rings;
            var ladders = standoff ? new[] { StandoffLadder.BlockName, StandoffLadder.StepsName } : Ladders;
            var depth = standoff ? 4 : 1;
            var depthArg = standoff ? 2 : 1;
            if (args.Count > depthArg && (!int.TryParse(args[depthArg], out depth) || depth < 0 || depth > 8))
            {
                return "Usage: tbm rings [layers underground 0..8] | standoff [0..8] | undo | measure";
            }

            if (Before.Count > 0)
            {
                return "Rings are already placed: tbm rings undo first.";
            }

            var missing = new List<string>();
            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            var startX = Mathf.FloorToInt(player.position.x) - (ladders.Length == 1 ? rings[0].Size / 2 : ladders.Length * Spacing / 2);
            var startZ = Mathf.FloorToInt(player.position.z) + 5;
            for (var row = 0; row < rings.Length; row++)
            {
                for (var col = 0; col < ladders.Length; col++)
                {
                    var ring = rings[row];
                    var x0 = startX + col * Spacing;
                    var z0 = startZ + row * Spacing;
                    var mid = ring.Size / 2;
                    if (world.GetChunkFromWorldPos(new Vector3i(x0, 0, z0)) == null
                        || world.GetChunkFromWorldPos(new Vector3i(x0 + ring.Size - 1, 0, z0 + ring.Size - 1)) == null)
                    {
                        return "Part of the grid is not loaded; nothing placed.";
                    }

                    var ground = BoringJobs.GroundTop(world, x0 + mid, z0 + mid);
                    if (standoff)
                    {
                        Tbm.Log.Out($"rings standoff: ladder cell x={x0 + mid} z={z0 + ring.Size - 2}, floor y={ground + 1 - depth}, top y={ground + 1}");
                        ThreadManager.StartCoroutine(LogClimb(world, new Vector3i(x0 + mid, ground + 1 - depth, z0 + ring.Size - 2)));
                    }

                    Build(changes, ring, ladders[col], x0, ground, z0, depth, missing);
                }
            }

            foreach (var p in changes.Keys)
            {
                Before.Add(new BlockChangeInfo(p, world.GetBlock(p), world.GetDensity(p.x, p.y, p.z)));
            }

            LogGround(world, changes);
            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo>(changes.Values));
            Tbm.Log.Out($"rings: {StaleFalls.Cancel(world, changes.Values)} pending falls cancelled");
            LogBlocks(world, changes, "at once");
            ThreadManager.StartCoroutine(LogLater(world, changes));
            var text = standoff
                ? $"Two 5 m thin rings north (+Z) of you: railed ladder on the west, step irons on the east, {depth} layer(s) underground."
                : "Rings placed north (+Z) of you. Rows going north: " + string.Join(", ", System.Array.ConvertAll(Rings, r => r.Name))
                       + ". Columns going east: " + string.Join(", ", Ladders) + ". Each ladder is on the north wall; " + depth + " layer(s) underground.";
            return missing.Count > 0 ? text + " NOT FOUND: " + string.Join(", ", missing) : text;
        }

        /// <summary>Diagnostics: placed blocks by layer, how many are still there and their stability values.</summary>
        internal static void LogBlocks(World world, Dictionary<Vector3i, BlockChangeInfo> changes, string when)
        {
            var layers = new SortedDictionary<int, SortedDictionary<string, int>>();
            foreach (var c in changes)
            {
                if (c.Value.blockValue.isair)
                {
                    continue;
                }

                if (!layers.TryGetValue(c.Key.y, out var counts))
                {
                    layers[c.Key.y] = counts = new SortedDictionary<string, int>();
                }

                var there = world.GetBlock(c.Key).type == c.Value.blockValue.type;
                var key = there ? "stab" + world.GetStability(c.Key) : "GONE";
                counts.TryGetValue(key, out var n);
                counts[key] = n + 1;
            }

            foreach (var layer in layers)
            {
                var parts = new List<string>();
                foreach (var count in layer.Value)
                {
                    parts.Add(count.Key + " x" + count.Value);
                }

                Tbm.Log.Out($"rings {when}: y={layer.Key}: {string.Join(", ", parts)}");
            }
        }

        /// <summary>Diagnostics: what the ring cells stand on before anything changes.</summary>
        private static void LogGround(World world, Dictionary<Vector3i, BlockChangeInfo> changes)
        {
            var under = new SortedDictionary<string, int>();
            foreach (var c in changes)
            {
                var below = c.Key - Vector3i.up;
                if (c.Value.blockValue.isair || changes.TryGetValue(below, out var b) && !b.blockValue.isair)
                {
                    continue; // only the lowest placed block of each column
                }

                var bv = world.GetBlock(below);
                var key = (bv.isair ? "air" : bv.Block.GetBlockName()) + " stab" + world.GetStability(below);
                under.TryGetValue(key, out var n);
                under[key] = n + 1;
            }

            foreach (var u in under)
            {
                Tbm.Log.Out($"rings ground: {u.Value} columns stand on {u.Key}");
            }
        }

        internal static System.Collections.IEnumerator LogLater(World world, Dictionary<Vector3i, BlockChangeInfo> changes, string when = "after 8s")
        {
            yield return new WaitForSeconds(8f);
            LogBlocks(world, changes, when);
        }

        /// <summary>Mesh facts for each ring and ladder: how far the inner and outer faces are from the axis all the way round.</summary>
        private static string Measure()
        {
            var report = new List<string>();
            foreach (var ring in Rings)
            {
                var tris = new List<Vector3>();
                foreach (var entry in ring.Cells.Split(';'))
                {
                    var f = entry.Split(',');
                    var at = new Vector3(int.Parse(f[0]) + 0.5f - ring.Size / 2f, 0f, int.Parse(f[1]) + 0.5f - ring.Size / 2f);
                    AddTriangles(tris, "concreteShapes:" + ring.Prefix + f[2], byte.Parse(f[3]), at);
                }

                float inMin = 99f, inMax = 0f, outMin = 99f, outMax = 0f;
                var misses = 0;
                var every15 = new List<string>();
                for (var deg = 0; deg < 360; deg += 3)
                {
                    var rad = (deg + 0.5f) * Mathf.Deg2Rad; // off the cell edges
                    if (!Cast(tris, new Vector3(0f, 0.013f, 0f), new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)), out var near, out var far))
                    {
                        misses++;
                        continue;
                    }

                    inMin = Mathf.Min(inMin, near);
                    inMax = Mathf.Max(inMax, near);
                    outMin = Mathf.Min(outMin, far);
                    outMax = Mathf.Max(outMax, far);
                    if (deg <= 90 && deg % 15 == 0)
                    {
                        every15.Add(near.ToString("0.00"));
                    }
                }

                report.Add($"{ring.Name}: inner radius {inMin:0.00}..{inMax:0.00}, outer {outMin:0.00}..{outMax:0.00}, gaps {misses}/120; inner 0..90 deg: {string.Join(" ", every15.ToArray())}");
            }

            foreach (var name in new List<string>(Ladders) { StandoffLadder.BlockName, StandoffLadder.StepsName })
            {
                var tris = new List<Vector3>();
                AddTriangles(tris, name, LadderFace, Vector3.zero);
                if (tris.Count == 0)
                {
                    report.Add(name + ": no mesh");
                    continue;
                }

                var min = tris[0];
                var max = tris[0];
                foreach (var v in tris)
                {
                    min = Vector3.Min(min, v);
                    max = Vector3.Max(max, v);
                }

                report.Add($"{name}: across {min.x:0.00}..{max.x:0.00}, toward the wall {min.z:0.00}..{max.z:0.00} (cell centre = 0, cell face = 0.50)");
            }

            foreach (var line in report)
            {
                Tbm.Log.Out("rings measure: " + line);
            }

            return string.Join("\n", report.ToArray());
        }

        /// <summary>Triangle corners of a shape, rotated and moved to a cell centred on at.</summary>
        internal static void AddTriangles(List<Vector3> tris, string name, byte rotation, Vector3 at)
        {
            var bv = Block.GetBlockValue(name);
            var meshes = bv.isair ? null : (bv.Block.shape as BlockShapeNew)?.visualMeshes;
            if (meshes == null)
            {
                Tbm.Log.Warning("rings measure: no mesh for " + name);
                return;
            }

            var shift = Vector3.one * 0.5f; // the game draws every shape vertex this far back from the cell centre
            var q = BlockShapeNew.rotationsToQuats[rotation];
            foreach (var mesh in meshes)
            {
                if (mesh == null)
                {
                    continue;
                }

                foreach (var i in mesh.Indices)
                {
                    tris.Add(q * (mesh.Vertices[i] - shift) + at);
                }
            }
        }

        /// <summary>Nearest and farthest surface a level ray from the axis crosses, at mid layer height.</summary>
        internal static bool Cast(List<Vector3> tris, Vector3 origin, Vector3 dir, out float near, out float far)
        {
            near = 99f;
            far = 0f;
            for (var i = 0; i + 2 < tris.Count; i += 3)
            {
                var e1 = tris[i + 1] - tris[i];
                var e2 = tris[i + 2] - tris[i];
                var h = Vector3.Cross(dir, e2);
                var det = Vector3.Dot(e1, h);
                if (Mathf.Abs(det) < 1e-6f)
                {
                    continue;
                }

                var o = origin - tris[i];
                var u = Vector3.Dot(o, h) / det;
                var c = Vector3.Cross(o, e1);
                var v = Vector3.Dot(dir, c) / det;
                var t = Vector3.Dot(e2, c) / det;
                if (u >= -1e-4f && v >= -1e-4f && u + v <= 1.0001f && t > 0.01f)
                {
                    near = Mathf.Min(near, t);
                    far = Mathf.Max(far, t);
                }
            }

            return far > 0f;
        }

        /// <summary>Diagnostics for three minutes: where the player is in the ladder cell, and whether they have hold of the ladder.</summary>
        private static System.Collections.IEnumerator LogClimb(World world, Vector3i foot)
        {
            var last = "";
            for (var i = 0; i < 360; i++)
            {
                yield return new WaitForSeconds(0.5f);
                var player = world.GetPrimaryPlayer();
                if (player == null || Mathf.Abs(player.position.x - foot.x - 0.5f) > 2.5f || Mathf.Abs(player.position.z - foot.z + 0.5f) > 2.5f)
                {
                    continue;
                }

                // x and z from the ladder cell's middle; +z is toward the ladder, and past +0.50 is outside the cell
                var line = $"feet y={player.position.y:0.0}, x {player.position.x - foot.x - 0.5f:+0.00;-0.00}, z {player.position.z - foot.z - 0.5f:+0.00;-0.00}, on ladder {player.IsOnLadder()}";
                if (line != last)
                {
                    Tbm.Log.Out("rings climb: " + line);
                    last = line;
                }
            }
        }

        private static void Build(Dictionary<Vector3i, BlockChangeInfo> changes, Ring ring, string ladderName,
            int x0, int ground, int z0, int depth, List<string> missing)
        {
            var cells = new Dictionary<Vector2i, BlockValue>();
            foreach (var entry in ring.Cells.Split(';'))
            {
                var f = entry.Split(',');
                var name = "concreteShapes:" + ring.Prefix + f[2];
                var bv = Find(name, missing);
                bv.rotation = byte.Parse(f[3]);
                cells[new Vector2i(int.Parse(f[0]), int.Parse(f[1]))] = bv;
            }

            var ladder = Find(ladderName, missing);
            ladder.rotation = LadderFace;
            var mid = ring.Size / 2;
            var ladderCell = new Vector2i(mid, ring.Size - 2); // inside the north wall's middle piece

            for (var x = 0; x < ring.Size; x++)
            {
                for (var z = 0; z < ring.Size; z++)
                {
                    var cell = new Vector2i(x, z);
                    var isRing = cells.TryGetValue(cell, out var wall);
                    var inside = !isRing && Between(cells, x, z);
                    for (var y = ground + 1 - depth; y <= ground + 1 + Headroom; y++)
                    {
                        var p = new Vector3i(x0 + x, y, z0 + z);
                        var value = BlockValue.Air;
                        if (y <= ground + 1)
                        {
                            if (isRing)
                            {
                                value = wall;
                            }
                            else if (inside)
                            {
                                value = cell.x == ladderCell.x && cell.y == ladderCell.y ? ladder : BlockValue.Air;
                            }
                            else if (y <= ground)
                            {
                                continue; // the ground outside the circle stays
                            }
                        }

                        changes[p] = new BlockChangeInfo(p, value, MarchingCubes.DensityAir);
                    }
                }
            }
        }

        /// <summary>Is the cell enclosed by ring cells on all four sides (so inside the circle)?</summary>
        private static bool Between(Dictionary<Vector2i, BlockValue> cells, int x, int z)
        {
            bool west = false, east = false, south = false, north = false;
            foreach (var c in cells.Keys)
            {
                west |= c.y == z && c.x < x;
                east |= c.y == z && c.x > x;
                south |= c.x == x && c.y < z;
                north |= c.x == x && c.y > z;
            }

            return west && east && south && north;
        }

        private static BlockValue Find(string name, List<string> missing)
        {
            var bv = Block.GetBlockValue(name);
            if (bv.isair && !missing.Contains(name))
            {
                missing.Add(name);
            }

            return bv;
        }
    }
}

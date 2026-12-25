using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Developer test ("tbm bore test"): short lengths of round tunnel lining with a flat floor, to drive through. The shape is the 7 m thin ring
    /// of "tbm rings" turned on its side. Wider than 7, the ring is split and flat ceiling slabs go between the two halves.
    /// Cross-section cells are (c, r): c across from the left wall, r up from the floor blocks (r = 0).
    /// </summary>
    internal static class BoreTest
    {
        private const string Material = "concreteShapes:";
        private const int Rows = 7;          // the ring's footprint, floor blocks to ceiling
        private const int Ahead = 6;         // cells between the player and the mouth
        private const int Gap = 3;           // cells between the two test pieces
        private const int MaxFill = 8;       // cells filled under the floor where the ground falls away
        private const float ArcCentre = 3.5f; // the circle's centre, across from the left wall and up from the bottom of the floor blocks
        private const float FloorTop = 1f;

        // The 7 m thin ring, "c,r,shape,rotation" as an upright shaft ring ("tbm rings"), without its bottom row (the flat floor takes that place).
        private const string Ring =
            "0,1,05,1;0,2,04,1;0,3,03,1;0,4,02,1;0,5,01,1;1,1,Filler,0;1,5,Filler,1;1,6,05,2;2,6,04,2;3,6,03,2;4,6,02,2;5,1,Filler,3;5,5,Filler,2;5,6,01,2;6,1,01,3;6,2,02,3;6,3,03,3;6,4,04,3;6,5,05,3";

        private struct Piece
        {
            public int C, R;
            public BlockValue Block;
        }

        private static readonly List<BlockChangeInfo> Before = new List<BlockChangeInfo>();

        public static string Command(List<string> args)
        {
            var world = GameManager.Instance?.World;
            var player = world?.GetPrimaryPlayer();
            if (player == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "tbm bore works in single-player, in the world.";
            }

            const string usage = "Usage: tbm bore test [length 2..40] [width 7..21] | undo";
            var verb = args.Count > 1 ? args[1].ToLowerInvariant() : "";
            if (verb == "undo")
            {
                if (Before.Count == 0)
                {
                    return "No bore test to undo (the undo is kept only until the game closes).";
                }

                GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo>(Before));
                Before.Clear();
                return "Bore test removed.";
            }

            var length = 12;
            var width = 0; // 0 = both test widths
            if (verb != "test"
                || args.Count > 2 && (!int.TryParse(args[2], out length) || length < 2 || length > 40)
                || args.Count > 3 && (!int.TryParse(args[3], out width) || width < 7 || width > 21))
            {
                return usage;
            }

            if (Before.Count > 0)
            {
                return "A bore test is already placed: tbm bore undo first.";
            }

            var widths = width > 0 ? new[] { width } : new[] { 7, 11 };
            var heading = Mathf.RoundToInt(player.rotation.y / 90f) & 3;
            var forward = new[] { new Vector3i(0, 0, 1), new Vector3i(1, 0, 0), new Vector3i(0, 0, -1), new Vector3i(-1, 0, 0) }[heading];
            var right = new[] { new Vector3i(1, 0, 0), new Vector3i(0, 0, -1), new Vector3i(-1, 0, 0), new Vector3i(0, 0, 1) }[heading];
            var feet = new Vector3i(Mathf.FloorToInt(player.position.x), 0, Mathf.FloorToInt(player.position.z));

            var total = Gap * (widths.Length - 1);
            foreach (var w in widths)
            {
                total += w;
            }

            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            var report = new List<string>();
            var across = -total / 2;
            foreach (var w in widths)
            {
                var pieces = Section(w, heading, out var error);
                if (pieces == null)
                {
                    return error;
                }

                var mouth = feet + forward * Ahead + right * across;
                for (var s = 0; s < length; s++)
                {
                    for (var c = 0; c < w; c++)
                    {
                        var p = mouth + right * c + forward * s;
                        if (world.GetChunkFromWorldPos(p) == null)
                        {
                            return "Part of the test area is not loaded; nothing placed.";
                        }
                    }
                }

                // The floor is flush with the ground in the middle of the mouth.
                var middle = mouth + right * (w / 2);
                var ground = BoringJobs.GroundTop(world, middle.x, middle.z);
                for (var s = 0; s < length; s++)
                {
                    foreach (var piece in pieces)
                    {
                        var p = mouth + right * piece.C + forward * s;
                        p.y = ground + piece.R;
                        changes[p] = new BlockChangeInfo(p, piece.Block, MarchingCubes.DensityAir);
                        if (piece.R != 0)
                        {
                            continue;
                        }

                        for (var y = Mathf.Max(BoringJobs.GroundTop(world, p.x, p.z) + 1, ground - MaxFill); y < ground; y++)
                        {
                            var under = new Vector3i(p.x, y, p.z);
                            changes[under] = new BlockChangeInfo(under, piece.Block, MarchingCubes.DensityAir);
                        }
                    }
                }

                var shown = $"{w} wide at x={middle.x} y={ground + 1} z={middle.z}";
                Tbm.Log.Out($"bore test: {shown}, heading {heading * 90}, {length} long");
                Measure(w);
                report.Add(shown);
                across += w + Gap;
            }

            foreach (var p in changes.Keys)
            {
                Before.Add(new BlockChangeInfo(p, world.GetBlock(p), world.GetDensity(p.x, p.y, p.z)));
            }

            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo>(changes.Values));
            Tbm.Log.Out($"bore test: {changes.Count} cells, {StaleFalls.Cancel(world, changes.Values)} pending falls cancelled");
            RingTest.LogBlocks(world, changes, "bore at once");
            ThreadManager.StartCoroutine(RingTest.LogLater(world, changes, "bore after 8s"));
            return $"Bore test placed {Ahead} m ahead, {length} m long, left to right: {string.Join("; ", report.ToArray())}. tbm bore undo removes it.";
        }

        /// <summary>One slice of the lining for this width, pointing along the heading (0 north, 1 east, 2 south, 3 west). Air cells are included.</summary>
        private static List<Piece> Section(int width, int heading, out string error)
        {
            error = null;
            var ring = new Dictionary<Vector2i, string[]>();
            foreach (var entry in Ring.Split(';'))
            {
                var f = entry.Split(',');
                ring[new Vector2i(int.Parse(f[0]), int.Parse(f[1]))] = f;
            }

            var floor = Block.GetBlockValue(Material + "cube");
            var slab = CeilingSlab();
            if (floor.isair || width > 7 && slab.isair)
            {
                error = "Bore test: no " + (floor.isair ? "concrete cube" : "quarter-height concrete slab") + " block found.";
                return null;
            }

            // Upright ring to tunnel ring: stand it up (the ring's north becomes up), then turn it to the heading.
            var turn = Quaternion.AngleAxis(heading * 90f, Vector3.up) * Quaternion.AngleAxis(270f, Vector3.right);
            var flat = Mathf.Max(0, width - 8); // columns of flat ceiling; from 8 wide the middle ring column is there twice
            var pieces = new List<Piece>();
            for (var c = 0; c < width; c++)
            {
                // -1 marks a flat column
                var source = width == 7 || c <= 3 ? c : c < 4 + flat ? -1 : c - flat - 1;
                pieces.Add(new Piece { C = c, R = 0, Block = floor });
                for (var r = 1; r < Rows; r++)
                {
                    var block = BlockValue.Air;
                    if (source < 0)
                    {
                        block = r == Rows - 1 ? slab : BlockValue.Air;
                    }
                    else if (ring.TryGetValue(new Vector2i(source, r), out var f))
                    {
                        block = Block.GetBlockValue(Material + "cubeQuarter7mRound" + f[2]);
                        var rotation = Turned(byte.Parse(f[3]), turn);
                        if (block.isair || rotation < 0)
                        {
                            error = "Bore test: ring piece " + f[2] + (block.isair ? " not found." : " has no rotation that stands it up.");
                            return null;
                        }

                        block.rotation = (byte)rotation;
                    }
                    else if (r == Rows - 1 && (source == 0 || source == Rows - 1))
                    {
                        continue; // above the shoulders, outside the circle: left as it is
                    }

                    pieces.Add(new Piece { C = c, R = r, Block = block });
                }
            }

            return pieces;
        }

        /// <summary>The game rotation that equals this one followed by the turn, or -1.</summary>
        private static int Turned(byte rotation, Quaternion turn)
        {
            var wanted = turn * BlockShapeNew.rotationsToQuats[rotation];
            for (var r = 0; r < 24; r++)
            {
                if (Mathf.Abs(Quaternion.Dot(BlockShapeNew.rotationsToQuats[r], wanted)) > 0.999f)
                {
                    return r;
                }
            }

            return -1;
        }

        /// <summary>A slab a quarter block thick, lying at the top of its cell (where the ring's inner face is at the top of the circle).</summary>
        private static BlockValue CeilingSlab()
        {
            foreach (var shape in new[] { "cubeQuarter", "cube0.25m" })
            {
                var bv = Block.GetBlockValue(Material + shape);
                if (bv.isair)
                {
                    continue;
                }

                for (byte r = 0; r < 24; r++)
                {
                    var tris = new List<Vector3>();
                    RingTest.AddTriangles(tris, Material + shape, r, Vector3.zero);
                    if (tris.Count == 0)
                    {
                        break;
                    }

                    var bounds = new Bounds(tris[0], Vector3.zero);
                    foreach (var v in tris)
                    {
                        bounds.Encapsulate(v);
                    }

                    if (bounds.size.x > 0.95f && bounds.size.z > 0.95f && Mathf.Abs(bounds.min.y - 0.25f) < 0.02f && Mathf.Abs(bounds.max.y - 0.5f) < 0.02f)
                    {
                        bv.rotation = r;
                        return bv;
                    }
                }
            }

            return BlockValue.Air;
        }

        /// <summary>Checks the section from the real meshes: ceiling height over the floor across the width, and the floor's width between the walls.</summary>
        private static void Measure(int width)
        {
            var pieces = Section(width, 0, out _);
            var tris = new List<Vector3>();
            foreach (var piece in pieces)
            {
                if (piece.R > 0 && !piece.Block.isair)
                {
                    RingTest.AddTriangles(tris, piece.Block.Block.GetBlockName(), piece.Block.rotation, new Vector3(piece.C + 0.5f, piece.R + 0.5f, 0f));
                }
            }

            var heights = new List<string>();
            var misses = 0;
            for (var u = 1.1f; u < width - 1f; u += 0.4f)
            {
                if (RingTest.Cast(tris, new Vector3(u, ArcCentre, 0.013f), Vector3.up, out var up, out _))
                {
                    heights.Add($"{u:0.0}:{ArcCentre + up - FloorTop:0.00}");
                }
                else
                {
                    misses++;
                }
            }

            var from = new Vector3(width / 2f, FloorTop + 0.02f, 0.013f);
            RingTest.Cast(tris, from, Vector3.left, out var left, out _);
            RingTest.Cast(tris, from, Vector3.right, out var rightWall, out _);
            Tbm.Log.Out($"bore measure {width} wide: floor {left + rightWall:0.00} m between the walls, gaps {misses}, ceiling over the floor (across:height) {string.Join(" ", heights.ToArray())}");
        }
    }
}

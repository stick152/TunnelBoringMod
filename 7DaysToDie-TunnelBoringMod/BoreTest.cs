using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Developer test ("tbm bore test"): short lengths of round tunnel lining with a flat floor, to drive through. The shape is the 7 m thin ring
    /// of "tbm rings" turned on its side. Wider than 7, the ring is split and flat ceiling slabs go between the two halves.
    /// "tbm bore roof" puts ground over one such piece and reports what falls.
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

        private const int Bank = 3;          // roof test: thickness of the stone at each side of a piece built above ground
        private const int RoofLength = 10;

        private static readonly List<BlockChangeInfo> Before = new List<BlockChangeInfo>();
        private static int placement; // goes up with every undo, so a roof test still counting gives up

        public static string Command(List<string> args)
        {
            var world = GameManager.Instance?.World;
            var player = world?.GetPrimaryPlayer();
            if (player == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return "tbm bore works in single-player, in the world.";
            }

            const string usage = "Usage: tbm bore test [length 2..40] [width 7..21] | roof <width 7..21> <cover 1..20> stone|dirt|ground [bare] | undo";
            var verb = args.Count > 1 ? args[1].ToLowerInvariant() : "";
            if (verb == "undo")
            {
                if (Before.Count == 0)
                {
                    return "No bore test to undo (the undo is kept only until the game closes).";
                }

                GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo>(Before));
                StaleFalls.Cancel(world, Before);
                Before.Clear();
                placement++;
                return "Bore test removed.";
            }

            if (verb == "roof")
            {
                return Roof(world, player, args, usage);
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

        /// <summary>
        /// One piece with a chosen amount of ground over it. "stone" and "dirt" build it on the surface between two stone banks and pile that much
        /// on top; "ground" sinks it into the real ground with that many layers over the roof. "bare" leaves the lining out, as the hole is before lining.
        /// </summary>
        private static string Roof(World world, EntityPlayerLocal player, List<string> args, string usage)
        {
            var kind = args.Count > 4 ? args[4].ToLowerInvariant() : "";
            var bare = args.Count > 5 && args[5].ToLowerInvariant() == "bare";
            if (args.Count < 5 || !int.TryParse(args[2], out var width) || width < 7 || width > 21 || !int.TryParse(args[3], out var cover)
                || cover < 1 || cover > 20 || kind != "stone" && kind != "dirt" && kind != "ground" || args.Count > 5 && !bare)
            {
                return usage;
            }

            if (Before.Count > 0)
            {
                return "A bore test is already placed: tbm bore undo first.";
            }

            if (!GameStats.GetBool(EnumGameStats.ChunkStabilityEnabled) || !GameManager.bPhysicsActive)
            {
                return "Block stability is off in this game, so a roof test would tell nothing.";
            }

            var heading = Mathf.RoundToInt(player.rotation.y / 90f) & 3;
            var forward = new[] { new Vector3i(0, 0, 1), new Vector3i(1, 0, 0), new Vector3i(0, 0, -1), new Vector3i(-1, 0, 0) }[heading];
            var right = new[] { new Vector3i(1, 0, 0), new Vector3i(0, 0, -1), new Vector3i(-1, 0, 0), new Vector3i(0, 0, 1) }[heading];
            var mouth = new Vector3i(Mathf.FloorToInt(player.position.x), 0, Mathf.FloorToInt(player.position.z)) + forward * Ahead - right * (width / 2);
            var pieces = Section(width, heading, out var error);
            if (pieces == null)
            {
                return error;
            }

            var stone = Block.GetBlockValue("terrStone");
            var top = Block.GetBlockValue(kind == "dirt" ? "terrDirt" : "terrStone");
            if (stone.isair || top.isair)
            {
                return "Bore test: no terrain block found.";
            }

            var sunk = kind == "ground";
            var middle = mouth + right * (width / 2);
            if (world.GetChunkFromWorldPos(middle) == null)
            {
                return "Part of the test area is not loaded; nothing placed.";
            }

            var ground = BoringJobs.GroundTop(world, middle.x, middle.z);
            var floorY = sunk ? ground - cover - (Rows - 1) : ground;
            var roofY = floorY + Rows - 1; // the layer of the ring's top pieces
            var side = sunk ? 0 : Bank;

            // Everything a collapse could reach, so that undo puts it all back.
            var box = new List<Vector3i>();
            for (var s = -1; s <= RoofLength; s++)
            {
                for (var c = -Bank; c < width + Bank; c++)
                {
                    var column = mouth + right * c + forward * s;
                    if (world.GetChunkFromWorldPos(column) == null)
                    {
                        return "Part of the test area is not loaded; nothing placed.";
                    }

                    var highest = Mathf.Max(roofY + cover, BoringJobs.GroundTop(world, column.x, column.z)) + 2;
                    for (var y = Mathf.Max(1, Mathf.Min(floorY, ground) - MaxFill); y <= highest; y++)
                    {
                        box.Add(new Vector3i(column.x, y, column.z));
                    }
                }
            }

            var changes = new Dictionary<Vector3i, BlockChangeInfo>();
            var lining = new HashSet<Vector3i>();
            for (var s = 0; s < RoofLength; s++)
            {
                var slice = mouth + forward * s;
                foreach (var piece in pieces)
                {
                    var p = slice + right * piece.C;
                    p.y = floorY + piece.R;
                    var block = bare && piece.R > 0 ? BlockValue.Air : piece.Block;
                    changes[p] = new BlockChangeInfo(p, block, MarchingCubes.DensityAir);
                    if (piece.R > 0 && !block.isair)
                    {
                        lining.Add(p);
                    }
                }

                if (sunk)
                {
                    continue;
                }

                for (var c = -side; c < width + side; c++)
                {
                    var column = slice + right * c;
                    var bank = c < 0 || c >= width;
                    var from = Mathf.Max(BoringJobs.GroundTop(world, column.x, column.z) + 1, floorY - MaxFill);
                    for (var y = from; y <= roofY + cover; y++)
                    {
                        var p = new Vector3i(column.x, y, column.z);
                        // The banks, the two shoulders outside the circle, then the cover.
                        var shoulder = y == roofY && (c == 0 || c == width - 1);
                        if (changes.ContainsKey(p) || !bank && !shoulder && y <= roofY && y >= floorY)
                        {
                            continue;
                        }

                        changes[p] = new BlockChangeInfo(p, y > roofY ? top : stone, MarchingCubes.DensityTerrain);
                    }
                }
            }

            foreach (var p in box)
            {
                Before.Add(new BlockChangeInfo(p, world.GetBlock(p), world.GetDensity(p.x, p.y, p.z)));
            }

            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo>(changes.Values));
            StaleFalls.Cancel(world, changes.Values);

            // What should stay up: the lining and all ground above the floor in and beside the piece.
            var watched = new Dictionary<Vector3i, int>();
            foreach (var p in box)
            {
                var bv = world.GetBlock(p);
                if (p.y > floorY && !bv.isair && !bv.ischild && (lining.Contains(p) || bv.Block.shape.IsTerrain()))
                {
                    watched[p] = bv.type;
                }
            }

            var name = $"{width} wide, {cover} {(sunk ? "layers of real ground" : kind)}, {(bare ? "bare" : "lined")}";
            Tbm.Log.Out($"bore roof {name}: floor y={floorY}, ground y={ground}, x={middle.x} z={middle.z}, watching {watched.Count} blocks ({lining.Count} lining)");
            ThreadManager.StartCoroutine(CountFalls(world, name, watched, lining, placement));
            return $"Roof test placed: {name}. The result follows in about 20 s. tbm bore undo removes it.";
        }

        /// <summary>Puts every watched block through the game's weight check (after a big change it only queues 200 itself), then counts what is gone.</summary>
        private static System.Collections.IEnumerator CountFalls(World world, string name, Dictionary<Vector3i, int> watched, HashSet<Vector3i> lining, int mine)
        {
            yield return new WaitForSeconds(4f);
            var calc = world.ChunkCache.stabilityCalcMainThread;
            var atOnce = Gone(world, watched, lining, out var liningAtOnce);
            for (var pass = 0; pass < 2 && mine == placement; pass++)
            {
                foreach (var w in watched)
                {
                    if (world.GetBlock(w.Key).type == w.Value)
                    {
                        calc.queueStabilityAvail.Enqueue(w.Key);
                    }
                }

                for (var i = 0; i < 120 && calc.queueStabilityAvail.Count + calc.queueStabilityEmpty.Count > 0; i++)
                {
                    yield return new WaitForSeconds(0.5f);
                }

                yield return new WaitForSeconds(3f);
            }

            if (mine != placement)
            {
                yield break;
            }

            var gone = Gone(world, watched, lining, out var liningGone);
            var text = $"bore roof result, {name}: {(gone == 0 ? "STOOD" : "FELL")}, {gone} of {watched.Count} blocks gone ({liningGone} of {lining.Count} lining); "
                       + $"before the weight check {atOnce} ({liningAtOnce} lining)";
            Tbm.Log.Out(text);
            var player = world.GetPrimaryPlayer();
            if (player != null)
            {
                GameManager.ShowTooltip(player, text);
            }
        }

        private static int Gone(World world, Dictionary<Vector3i, int> watched, HashSet<Vector3i> lining, out int liningGone)
        {
            var gone = 0;
            liningGone = 0;
            foreach (var w in watched)
            {
                if (world.GetBlock(w.Key).type != w.Value)
                {
                    gone++;
                    liningGone += lining.Contains(w.Key) ? 1 : 0;
                }
            }

            return gone;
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

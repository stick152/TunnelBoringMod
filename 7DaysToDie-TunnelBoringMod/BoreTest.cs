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
        private const int Ahead = 6;         // cells between the player and the mouth
        private const int Gap = 3;           // cells between the two test pieces
        private const int MaxFill = 8;       // cells filled under the floor where the ground falls away
        private const float ArcCentre = 3.5f; // the circle's centre, across from the left wall and up from the bottom of the floor blocks
        private const float FloorTop = 1f;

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

            const string usage = "Usage: tbm bore test [length 2..40] [width 7..21] | roof <width 7..21> <cover 1..20> stone|dirt|ground [bare] | drive <metres 1..200> [cobblestone|concrete|none] [depth 0..30] [7|11|s<size>] | hill | face full|narrow | undo";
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

            if (verb == "face")
            {
                var want = args.Count > 2 ? args[2].ToLowerInvariant() : "";
                if (want != "full" && want != "narrow")
                {
                    return "The mouths of round bores get a " + (RoundPortal.FullFace ? "full" : "narrow") + " face wall. Change with: tbm bore face full|narrow";
                }

                RoundPortal.FullFace = want == "full";
                return "Round bores dug from now get a " + want + " face wall (until the game closes).";
            }

            if (verb == "hill")
            {
                return Hill(world, player);
            }

            if (verb == "drive")
            {
                return Drive(world, player, args, usage);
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
                var pieces = RoundBore.Section(Material, w, heading, out var error);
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

        /// <summary>Finds hillsides in the loaded area to try a portal on: level ground for 10 m, then a rise of at least 8 m within 14 m, to a compass side.</summary>
        private static string Hill(World world, EntityPlayerLocal player)
        {
            var found = new List<KeyValuePair<int, string>>();
            var origin = World.worldToBlockPos(player.position);
            var names = new[] { "north", "east", "south", "west" };
            var ways = new[] { new Vector3i(0, 0, 1), new Vector3i(1, 0, 0), new Vector3i(0, 0, -1), new Vector3i(-1, 0, 0) };
            int? Ground(Vector3i p) => world.GetChunkFromWorldPos(p) == null ? (int?)null : BoringJobs.GroundTop(world, p.x, p.z);
            for (var dx = -200; dx <= 200; dx += 6)
            {
                for (var dz = -200; dz <= 200; dz += 6)
                {
                    var p = origin + new Vector3i(dx, 0, dz);
                    var here = Ground(p);
                    for (var h = 0; h < 4 && here.HasValue; h++)
                    {
                        var back = Ground(p - ways[h] * 10);
                        var mid = Ground(p - ways[h] * 5);
                        var far = Ground(p + ways[h] * 14);
                        var side = new Vector3i(ways[h].z, 0, -ways[h].x) * 5;
                        var left = Ground(p - side);
                        var right = Ground(p + side);
                        if (back.HasValue && mid.HasValue && far.HasValue && left.HasValue && right.HasValue && Mathf.Abs(back.Value - here.Value) <= 1
                            && Mathf.Abs(mid.Value - here.Value) <= 1 && Mathf.Abs(left.Value - here.Value) <= 2 && Mathf.Abs(right.Value - here.Value) <= 2 && far.Value - here.Value >= 8)
                        {
                            var at = p - ways[h] * 10;
                            found.Add(new KeyValuePair<int, string>(far.Value - here.Value, $"rise {far.Value - here.Value} to the {names[h]}: stand at {at.x} {back.Value + 1} {at.z}"));
                        }
                    }
                }
            }

            found.Sort((a, b) => b.Key.CompareTo(a.Key));
            var lines = new List<string>();
            foreach (var f in found)
            {
                if (lines.Count < 5)
                {
                    lines.Add(f.Value);
                    Tbm.Log.Out("bore hill: " + f.Value);
                }
            }

            return lines.Count == 0 ? "No hillside like that in the loaded area." : string.Join("\n", lines.ToArray());
        }

        /// <summary>
        /// Starts a "7 round" or "11 round" job on the nearest carrier without the window: puts one out ahead of the player, square to the compass, when none is near,
        /// and puts the lining material in its storage. The job itself is an ordinary one ("tbm status", "tbm undo").
        /// </summary>
        private static string Drive(World world, EntityPlayerLocal player, List<string> args, string usage)
        {
            var mat = args.Count <= 3 ? 2 : args[3].ToLowerInvariant() == "cobblestone" ? 1 : args[3].ToLowerInvariant() == "none" ? 0 : 2;
            if (args.Count < 3 || !int.TryParse(args[2], out var metres) || metres < 1 || metres > 200
                || args.Count > 3 && mat == 2 && args[3].ToLowerInvariant() != "concrete")
            {
                return usage;
            }

            var depth = 0; // layers of ground over the roof; 0 = on the surface
            if (args.Count > 4 && (!int.TryParse(args[4], out depth) || depth < 0 || depth > 30))
            {
                return usage;
            }

            var width = RoundBore.Width;
            var square = -1; // "s<size>": a square size by its number, to try a mouth without the window
            if (args.Count > 5 && args[5].StartsWith("s"))
            {
                if (!int.TryParse(args[5].Substring(1), out square) || square < 0 || square > BoreProfile.LastSize || BoreProfile.ForSize(square).Round)
                {
                    return usage;
                }
            }
            else if (args.Count > 5 && (!int.TryParse(args[5], out width) || width != RoundBore.Width && width != RoundBore.WideWidth))
            {
                return usage;
            }

            var size = square >= 0 ? square : BoreProfile.RoundSize(width);
            EntityVehicle carrier = null;
            foreach (var entity in world.Entities.list)
            {
                if (entity is EntityVehicle v && EntityClass.list[v.entityClass].entityClassName == CarrierInfo.EntityName
                    && (v.position - player.position).magnitude < 15f && (carrier == null || (v.position - player.position).magnitude < (carrier.position - player.position).magnitude))
                {
                    carrier = depth == 0 ? v : null; // a sunk run gets its own carrier
                }
            }

            var spawned = carrier == null;
            if (spawned)
            {
                var heading = Mathf.RoundToInt(player.rotation.y / 90f) & 3;
                var forward = new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left }[heading];
                var at = player.position + forward * 6f;
                at = new Vector3(Mathf.Floor(at.x) + 0.5f, BoringJobs.GroundTop(world, Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z)) + 1.2f, Mathf.Floor(at.z) + 0.5f);
                if (depth > 0)
                {
                    // A pocket for it to stand in; the job's first stamp digs and lines round it. tbm undo does not fill the pocket.
                    var feet = World.worldToBlockPos(at);
                    feet.y = BoringJobs.GroundTop(world, feet.x, feet.z) - depth - (RoundBore.Rows - 2);
                    var pocket = new List<BlockChangeInfo>();
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        for (var dz = -1; dz <= 1; dz++)
                        {
                            for (var dy = 0; dy < 3; dy++)
                            {
                                pocket.Add(new BlockChangeInfo(feet + new Vector3i(dx, dy, dz), BlockValue.Air, MarchingCubes.DensityAir));
                            }
                        }
                    }

                    GameManager.Instance.SetBlocksRPC(pocket);
                    at.y = feet.y + 0.2f;
                }

                carrier = EntityFactory.CreateEntity(EntityClass.FromString(CarrierInfo.EntityName), at, new Vector3(0f, heading * 90f, 0f)) as EntityVehicle;
                if (carrier == null)
                {
                    return "Could not make a carrier.";
                }

                world.SpawnEntityInWorld(carrier);
            }

            ThreadManager.StartCoroutine(StartLater(world, carrier, player.entityId, metres, mat, size));
            return (spawned ? "Carrier placed ahead of you. " : "Using the carrier beside you. ") + BoreProfile.SizeName(size) + " job, " + metres + " m starts in 3 s.";
        }

        private static System.Collections.IEnumerator StartLater(World world, EntityVehicle carrier, int owner, int metres, int mat, int size)
        {
            yield return new WaitForSeconds(3f);
            var item = ItemClass.GetItem(mat == 1 ? "resourceCobblestones" : "resourceConcreteMix");
            for (var i = 0; i < 8; i++)
            {
                carrier.bag.AddItem(new ItemStack(item.Clone(), 1000));
            }

            carrier.bag.AddItem(new ItemStack(ItemClass.GetItem("meleeToolTorch"), 50));
            carrier.SetBagModified();
            Tbm.Log.Out($"bore drive: carrier {carrier.entityId} at {carrier.position}, yaw {carrier.rotation.y:0}, F{metres}");
            BoringJobs.StartCarrier(world, carrier.entityId, "F" + metres, owner, torchEvery: 6, size: size, tunnel: mat);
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
            var pieces = RoundBore.Section(Material, width, heading, out var error);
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
            var floorY = sunk ? ground - cover - (RoundBore.Rows - 1) : ground;
            var roofY = floorY + RoundBore.Rows - 1; // the layer of the ring's top pieces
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

        /// <summary>Checks the section from the real meshes: ceiling height over the floor across the width, and the floor's width between the walls.</summary>
        private static void Measure(int width)
        {
            var pieces = RoundBore.Section(Material, width, 0, out _);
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

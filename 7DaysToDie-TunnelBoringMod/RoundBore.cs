using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The round bore with a flat floor: the vanilla 7 m thin ring on its side, split with a flat ceiling between the halves when wider.
    /// Used by the carrier's "7 round" and "11 round" sizes and by "tbm bore test".
    /// Cross-section cells are (c, r): c across from the left wall, r up from the floor blocks (r = 0).
    /// </summary>
    internal static class RoundBore
    {
        internal const int Rows = 7;       // the ring's footprint, floor blocks to ceiling
        internal const int Width = 7;      // the plain ring
        internal const int WideWidth = 11; // the ring split, three columns of flat ceiling

        // Our wall torch with the model three quarters of a block further back: the curved wall stands that far beyond the cell the torch is in.
        internal const string TorchName = "tbmBoreTorch";
        internal const int TorchRise = 2;  // layers above the bottom of the bore: where the wall is upright

        /// <summary>Lining cells in one metre: the ring pieces, the flat ceiling slabs and the floor blocks.</summary>
        internal static int CellsPerMetre(int width) => width == Width ? 19 + width : 20 + (width - 8) + width;

        // The 7 m thin ring, "c,r,shape,rotation" as an upright shaft ring ("tbm rings"), without its bottom row (the flat floor takes that place).
        private const string Ring =
            "0,1,05,1;0,2,04,1;0,3,03,1;0,4,02,1;0,5,01,1;1,1,Filler,0;1,5,Filler,1;1,6,05,2;2,6,04,2;3,6,03,2;4,6,02,2;5,1,Filler,3;5,5,Filler,2;5,6,01,2;6,1,01,3;6,2,02,3;6,3,03,3;6,4,04,3;6,5,05,3";

        internal struct Piece
        {
            public int C, R;
            public BlockValue Block;
        }

        /// <summary>
        /// What each cell of the slices the machine is about to reach must hold. cells are the machine's new stamp (level, moving along step);
        /// the result covers the whole cross-section of every slice they touch, floor blocks included, air where the tunnel is open.
        /// The two shoulders outside the circle are left out under ground. A slice outside the tunnel is the paving with open air over it, and
        /// the first and last slices inside carry the headwall (RoundPortal); mouths gets those, with the way out of each, for the site prep.
        /// groundTop gives the highest ground in a column, or null when it is not loaded.
        /// Null when a block is missing, or (with no error) when the ground is not loaded.
        /// </summary>
        internal static Dictionary<Vector3i, BlockValue> Targets(List<Vector3i> cells, Vector3i next, Vector3i step, int halfWidth, int lining,
            Func<int, int, int?> groundTop, List<KeyValuePair<Vector3i, Vector3i>> mouths, out string error)
        {
            var heading = step.z > 0 ? 0 : step.x > 0 ? 1 : step.z < 0 ? 2 : 3;
            var pieces = Section(lining == 2 ? "concreteShapes:" : "cobblestoneShapes:", halfWidth * 2 + 1, heading, out error);
            if (pieces == null)
            {
                return null;
            }

            var right = new Vector3i(step.z, 0, -step.x);
            var slices = new HashSet<int>();
            foreach (var cell in cells)
            {
                slices.Add((cell.x - next.x) * step.x + (cell.z - next.z) * step.z);
            }

            var width = halfWidth * 2 + 1;
            var floorY = next.y - 1;
            var cube = Block.GetBlockValue((lining == 2 ? "concreteShapes:" : "cobblestoneShapes:") + "cube");
            Vector3i At(int c, int r, int along)
            {
                var p = next + right * (c - halfWidth) + step * along;
                p.y = floorY + r;
                return p;
            }

            var loaded = true;
            int Ground(int c, int along)
            {
                var p = At(c, 0, along);
                var top = groundTop(p.x, p.z);
                loaded &= top.HasValue;
                return top ?? 0;
            }

            var covered = new Dictionary<int, bool>();
            bool Covered(int along)
            {
                if (!covered.TryGetValue(along, out var is_))
                {
                    covered[along] = is_ = RoundPortal.Covered(Ground(halfWidth, along), floorY, Rows);
                }

                return is_;
            }

            var targets = new Dictionary<Vector3i, BlockValue>();
            foreach (var along in slices)
            {
                if (!RoundPortal.Inside(Covered, along))
                {
                    foreach (var piece in pieces)
                    {
                        targets[At(piece.C, piece.R, along)] = piece.R == 0 ? piece.Block : BlockValue.Air;
                    }

                    // The corners outside the circle would be left hanging in the open.
                    targets[At(0, Rows - 1, along)] = BlockValue.Air;
                    targets[At(width - 1, Rows - 1, along)] = BlockValue.Air;
                    continue;
                }

                foreach (var piece in pieces)
                {
                    targets[At(piece.C, piece.R, along)] = piece.Block;
                }

                var back = !RoundPortal.Inside(Covered, along - 1);
                var front = !RoundPortal.Inside(Covered, along + 1);
                if (back || front)
                {
                    foreach (var cell in RoundPortal.Headwall(width, Rows))
                    {
                        targets[At(cell.Key, cell.Value, along)] = cube;
                    }

                    var face = At(halfWidth, 0, along);
                    if (back)
                    {
                        mouths.Add(new KeyValuePair<Vector3i, Vector3i>(face, new Vector3i(-step.x, 0, -step.z)));
                    }

                    if (front)
                    {
                        mouths.Add(new KeyValuePair<Vector3i, Vector3i>(face, step));
                    }
                }
            }

            return loaded ? targets : null;
        }

        /// <summary>Whether the lining has a piece directly beside this open cell.</summary>
        internal static bool HasWallBeside(Dictionary<Vector3i, BlockValue> targets, Vector3i cell)
        {
            foreach (var side in new[] { new Vector3i(1, 0, 0), new Vector3i(-1, 0, 0), new Vector3i(0, 0, 1), new Vector3i(0, 0, -1) })
            {
                if (targets.TryGetValue(cell + side, out var beside) && !beside.isair)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Why this program cannot be dug round from this heading, or null when it can: level, straight, and one compass direction.</summary>
        internal static string Refusal(BoreProgram program, double yaw, int tunnelLining)
        {
            if (tunnelLining <= 0)
            {
                return "A round bore is always lined: set Tunnel lining to cobblestone or concrete.";
            }

            var heading = (int)Math.Round(yaw);
            var first = true;
            foreach (var seg in program.Segments)
            {
                if (seg.Disabled)
                {
                    continue;
                }

                var to = seg.Kind != SegmentKind.Go ? -1
                    : seg.Dir == GoDir.Forward ? heading
                    : seg.Dir == GoDir.North ? 0 : seg.Dir == GoDir.East ? 90 : seg.Dir == GoDir.South ? 180 : seg.Dir == GoDir.West ? 270 : -1;
                if (to < 0 || !first && to != heading)
                {
                    return "A round bore only runs straight and level for now: one compass direction, no turns, slopes, shafts or diagonals.";
                }

                if (to % 90 != 0)
                {
                    return "A round bore only runs north, east, south or west: turn the carrier square to the compass.";
                }

                heading = to;
                first = false;
            }

            return null;
        }

        /// <summary>One slice of the lining for this width, pointing along the heading (0 north, 1 east, 2 south, 3 west). Air cells are included.</summary>
        internal static List<Piece> Section(string material, int width, int heading, out string error)
        {
            error = null;
            var ring = new Dictionary<Vector2i, string[]>();
            foreach (var entry in Ring.Split(';'))
            {
                var f = entry.Split(',');
                ring[new Vector2i(int.Parse(f[0]), int.Parse(f[1]))] = f;
            }

            var floor = Block.GetBlockValue(material + "cube");
            var slab = CeilingSlab(material);
            if (floor.isair || width > 7 && slab.isair)
            {
                error = "Round bore: no " + (floor.isair ? "lining cube" : "quarter-height slab") + " block found.";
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
                        block = Block.GetBlockValue(material + "cubeQuarter7mRound" + f[2]);
                        var rotation = Turned(byte.Parse(f[3]), turn);
                        if (block.isair || rotation < 0)
                        {
                            error = "Round bore: ring piece " + f[2] + (block.isair ? " not found." : " has no rotation that stands it up.");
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
        private static BlockValue CeilingSlab(string material)
        {
            foreach (var shape in new[] { "cubeQuarter", "cube0.25m" })
            {
                var bv = Block.GetBlockValue(material + shape);
                if (bv.isair)
                {
                    continue;
                }

                for (byte r = 0; r < 24; r++)
                {
                    var tris = new List<Vector3>();
                    RingTest.AddTriangles(tris, material + shape, r, Vector3.zero);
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
    }
}

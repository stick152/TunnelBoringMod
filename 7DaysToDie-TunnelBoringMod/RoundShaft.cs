using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Round shafts: a shaft, down or up, lined with the vanilla 5 m thin ring (a 4 m round inside, the same 5x5 footprint
    /// as the square shaft) and laddered with our own blocks, which are shaped to that wall. Round only with one level or bedrock chamber at most (its doorways are cut in the round wall). Off unless chosen (the digger panel's Shape box, or "tbm round on").
    /// </summary>
    internal static class RoundShaft
    {
        public static bool Enabled;  // setting: new shafts that qualify are round
        public static bool Rails;    // setting: the railed ladder; else step irons

        // The 20 ring cells of the vanilla prefab's layout, "x,z,shape,rotation" from the footprint's (-2,-2) corner, world aligned.
        public const string Cells =
            "0,0,03,3;0,1,02,3;0,2,01,3;0,3,05,0;0,4,03,0;1,0,05,3;1,1,04,3;1,3,04,0;1,4,02,0;2,0,01,2;2,4,01,0;3,0,02,2;3,1,04,2;3,3,04,1;3,4,05,1;4,0,03,2;4,1,05,2;4,2,01,1;4,3,02,1;4,4,03,1";

        // The lid. The ladder stands close to a wall 0.5 m beyond its cell, so the climber reaches past a hatch in the ladder's cell. Our hatches are the
        // vanilla ones with the model shifted half a block: placed one cell out, over the wall, they open from the middle of the ladder cell to the wall,
        // and a half plate covers the rest of the ladder cell.
        public const string HatchName = "tbmShaftHatch";
        public const string HatchWoodName = "tbmShaftHatchWood";

        /// <summary>The hatch to place in a round shaft for the kind that was paid for.</summary>
        public static BlockValue Hatch(string paid, byte rotation)
        {
            var bv = Block.GetBlockValue(paid == BoringJobs.HatchWoodBlock ? HatchWoodName : HatchName);
            bv.rotation = rotation;
            return bv;
        }

        /// <summary>
        /// The half plate flat on its cell's floor, covering the half away from the wall on the given face. The vanilla "plateHalf" shape stands upright
        /// (x 0..0.5, y 0..1, z 0..0.1), so this takes whichever of the game's rotations puts it there.
        /// </summary>
        public static BlockValue HalfPlate(int lining, int face)
        {
            var bv = Block.GetBlockValue((lining == 2 ? "concreteShapes" : lining == 1 ? "cobblestoneShapes" : "woodShapes") + ":plateHalf");
            if (bv.isair)
            {
                return bv;
            }

            var centre = new Vector3(-0.25f, 0f, -0.45f); // of the upright panel, from the cell's middle
            var wanted = Quaternion.Euler(0f, face * 90f, 0f) * new Vector3(0f, -0.45f, -0.25f);
            for (byte r = 0; r < 24; r++)
            {
                bv.rotation = r;
                if ((bv.Block.shape.GetRotation(bv) * centre - wanted).sqrMagnitude < 0.001f)
                {
                    return bv;
                }
            }

            Tbm.Log.Warning("Round shaft: no rotation lays the half plate flat for face " + face);
            return BlockValue.Air;
        }

        // Our wall torch: the vanilla one with the model half a block further back, so it sits on the curved wall.
        public const string TorchName = "tbmShaftTorch";

        public static string LadderName => Rails ? StandoffLadder.BlockName : StandoffLadder.StepsName;

        public static bool IsShaftLadder(string name)
        {
            return name == StandoffLadder.BlockName || name == StandoffLadder.StepsName;
        }

        /// <summary>True for any ladder a shaft may hold: vanilla or ours.</summary>
        public static bool IsLadder(string name)
        {
            return name.StartsWith("ladder") || IsShaftLadder(name);
        }

        /// <summary>Whether a level gets a square chamber in a round shaft: all but a bare bottom one, which is just the foot of the round shaft.</summary>
        public static bool IsChamber(ShaftLevel level) => !level.Bottom || level.Exits.Count > 0;

        public static bool HasChambers(Segment seg) => seg != null && seg.Levels.Exists(IsChamber);

        /// <summary>For the panel: the shape a new shaft from this plan will be, and why when round is chosen but cannot be had.</summary>
        public static string ShapeText(Segment seg, int lining, bool fromTunnel = false)
        {
            GlobalSettings.EnsureLoaded();
            if (!Enabled || seg == null || !seg.IsManhole)
            {
                return "";
            }

            if (Plans(seg, lining))
            {
                var doorways = 0;
                for (var wall = 0; wall < 4; wall++)
                {
                    doorways += seg.Levels.Exists(lv => lv.ExitOn(wall) != null) ? 1 : 0;
                }

                // Which wall the tunnel's hallway comes in on is only settled when the shaft is started.
                return fromTunnel && doorways >= 3 ? "Shaft shape: round, or square if the hallway takes the last free wall." : "Shaft shape: round.";
            }

            if (seg.Levels.Count > 1)
            {
                return "Shaft shape: square. Only a shaft with one level can be round.";
            }

            return FreeWall(0, seg) < 0 ? "Shaft shape: square. Doorways on all four sides leave no wall for the ladder." : "Shaft shape: square. An unlined shaft cannot be round.";
        }

        /// <summary>Whether a shaft from this program segment could be round: down or up, lined, one level or bedrock chamber at most, and a wall left for the ladder.</summary>
        public static bool Possible(Segment seg, int lining)
        {
            return seg != null && seg.IsManhole && (seg.ManLining >= 0 ? seg.ManLining : lining) > 0 && seg.Levels.Count <= 1 && FreeWall(0, seg) >= 0;
        }

        /// <summary>The wall for a round shaft's ladder: the preferred one, else the next with no doorway (and not the tunnel's hallway); -1 when every wall has one.</summary>
        public static int FreeWall(int preferred, Segment seg, int hallFace = -1)
        {
            foreach (var turn in new[] { 0, 1, 3, 2 })
            {
                var wall = (preferred + turn) & 3;
                if (wall != hallFace && (seg == null || !seg.Levels.Exists(lv => lv.ExitOn(wall) != null)))
                {
                    return wall;
                }
            }

            return -1;
        }

        /// <summary>Whether a new shaft from this program segment is built round: it could be, and the setting is on.</summary>
        public static bool Plans(Segment seg, int lining)
        {
            GlobalSettings.EnsureLoaded();
            return Enabled && Possible(seg, lining);
        }

        /// <summary>The ring piece for the cell at (dx, dz) from the shaft's centre, or air when the ring has none there.</summary>
        public static BlockValue Piece(int lining, int dx, int dz)
        {
            foreach (var entry in Cells.Split(';'))
            {
                var f = entry.Split(',');
                if (int.Parse(f[0]) - 2 != dx || int.Parse(f[1]) - 2 != dz)
                {
                    continue;
                }

                var bv = Block.GetBlockValue((lining == 2 ? "concreteShapes" : "cobblestoneShapes") + ":cubeQuarter5mRound" + f[2]);
                if (bv.isair)
                {
                    Tbm.Log.Warning("Round shaft: ring piece cubeQuarter5mRound" + f[2] + " not found");
                    return bv;
                }

                bv.rotation = byte.Parse(f[3]);
                return bv;
            }

            return BlockValue.Air;
        }
    }
}

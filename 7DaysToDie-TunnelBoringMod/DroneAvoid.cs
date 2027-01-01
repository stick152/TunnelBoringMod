using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Obstacle avoidance for a drone we steer by its sentry point (the survey flight and the lane). Why it is needed: the game's EntityDrone.move does nothing at all when a short ray along
    /// the heading hits something (the mask below, as the drone's own code uses), so a drone beside a wall or a water tower, steered at a point that is ahead and a little higher, never moves,
    /// and lifting the point diagonally does not help because that heading is blocked too.
    /// What this does each frame: it looks along the heading (five rays, to give the drone some width). When blocked it climbs straight up (the one heading that is clear beside a wall)
    /// until the way ahead is clear, goes forward at that height, and keeps the height while there is something under it (a roof), letting it go again when the ground is clear.
    /// If it cannot climb (an overhang) it steps sideways, else back. A stuck detector (no progress for several seconds while it should be moving) lifts it more, and as a last resort moves it up.
    /// One instance per flight.
    /// </summary>
    internal sealed class DroneAvoid
    {
        private const int Mask = 1073807360;    // the layers the drone's own movement test uses
        private const float Probe = 8f;         // metres looked ahead
        private const float Wide = 0.7f;        // rays are offset this far each side and above and below the drone

        private bool climbing;
        private float clearFor, floor, stuckFor, checkAt, nextProbe;
        private float sideSign = 1f;
        private Vector3 checkedFrom;
        private string mode = "";
        private const int MostLifts = 3;        // moves straight up at one spot before giving up: a drone that has not flown sideways by then is not stuck on anything
        private const float Ceiling = 250f;     // the world's blocks end at 255
        private int lifts;
        private Vector3 liftedAt;

        /// <summary>Seconds with no progress while it should have been moving.</summary>
        public float StuckFor { get { return stuckFor; } }

        public string Mode { get { return mode; } }

        private static readonly Dictionary<int, int> treeMetres = new Dictionary<int, int>();

        /// <summary>The metres a tree's model stands above where its block column ends, for the block at <paramref name="y"/> in a column (0 when it is not a tree): the pines are blocks named for their height (treeMountainPine41m, 27m, 31m, 48m) but their column is capped at 20 blocks (MultiBlockDim 1,20,1, "needs to stay under 32"), so the height map stops 7 to 28 m under the top of the model, and the collider goes nearly to the top (the 15:41 screenshot: the tall pine beside the marked one was not seen).</summary>
        public static float TreeExtra(BlockValue b, int y)
        {
            if (b.isair)
            {
                return 0f;
            }

            var block = b.Block;
            int metres;
            if (!treeMetres.TryGetValue(b.type, out metres))
            {
                metres = 0;
                var name = block != null ? block.GetBlockName() : null;
                if (name != null && name.StartsWith("tree") && name.EndsWith("m"))
                {
                    var end = name.Length - 1;
                    var start = end;
                    while (start > 0 && char.IsDigit(name[start - 1]))
                    {
                        start--;
                    }

                    int.TryParse(name.Substring(start, end - start), out metres);
                }

                treeMetres[b.type] = metres;
            }

            if (metres <= 0)
            {
                return 0f;
            }

            var baseY = b.ischild ? y + b.parenty : y;
            return Mathf.Max(0f, baseY + metres - y);
        }

        /// <summary>Whether the block is a standing tree that can be felled (class ModelTree, which every real tree extends: pines, oaks, junipers, dead and burnt trees, planted stages). The NAME is no guide: grass, bushes, shrubs, cactus and stumps are named <c>tree...</c> too (treeShortGrass, treeAzalea, treeCactus01, treeStump). <see cref="TopKind"/> still reads the name for the runway checks (which only need tree-or-plant versus structure, and ignore anything under <see cref="ObstacleMath.MinTree"/>); the worksite clearing uses this.</summary>
        public static bool IsStandingTree(BlockValue b)
        {
            return !b.isair && b.Block is BlockModelTree;
        }

        /// <summary>What stands at the top of a column: 'T' a block NAMED tree... (real trees, but also grass, shrubs, cactus and stumps: see IsStandingTree; the runway tool clears all of them), 'V' a plant (a crop, flower or shrub, cleared as well), 'S' anything else built or placed (a building, utility pole, sign, billboard). <paramref name="name"/> is the top block's name.</summary>
        public static char TopKind(World world, int x, int z, out string name)
        {
            int top = world.GetHeight(x, z);
            for (var y = top; y >= top - 1 && y > 0; y--)
            {
                var b = world.GetBlock(new Vector3i(x, y, z));
                if (b.isair || b.Block == null)
                {
                    continue;
                }

                name = b.Block.GetBlockName();
                if (name != null && name.StartsWith("tree"))
                {
                    return 'T';
                }

                // terrain blocks (terrDirt, terrStone...) are the ground itself, a hill and not a structure: the runway refused a strip for a 5 m terrDirt nobody could see
                if (name != null && name.StartsWith("terr"))
                {
                    return 'G';
                }

                // crops, flowers, shrubs and the like: cleared with the trees, never a structure (a planted chrysanthemum refused a strip)
                return b.Block.IsPlant() || b.Block.IsTerrainDecoration && !Camp.IsCampBlock(b.Block) || (name != null && name.StartsWith("planted")) ? 'V' : 'S';
            }

            name = "";
            return 'S';
        }

        /// <summary>The highest block in a column, with a tree's model counted to its real top: see <see cref="TreeExtra"/>. Unloaded reads as 0.</summary>
        public static float RealTop(World world, int x, int z)
        {
            int top = world.GetHeight(x, z);
            var extra = TreeExtra(world.GetBlock(new Vector3i(x, top, z)), top);
            if (extra <= 0f && top > 0)
            {
                extra = TreeExtra(world.GetBlock(new Vector3i(x, top - 1, z)), top - 1) - 1f;
            }

            return top + Mathf.Max(extra, 0f);
        }

        /// <summary>The height to fly over at a spot: the highest block there and a few metres to each side (trees, buildings, water towers, water), not the bare terrain height the game's GetHeightAt gives. Unloaded chunks read as 0, so the terrain height is the floor.</summary>
        public static float Top(World world, float x, float z)
        {
            float top = 0f;
            for (var i = -1; i <= 1; i++)
            {
                for (var j = -1; j <= 1; j++)
                {
                    top = Mathf.Max(top, RealTop(world, (int)x + i * 4, (int)z + j * 4));
                }
            }

            return top > 0f ? top : world.GetHeightAt(x, z); // not loaded: the terrain generator's height
        }

        private static bool Hit(Vector3 from, Vector3 dir, float len)
        {
            return Physics.Raycast(from - Origin.position, dir, len, Mask);
        }

        private static bool Clear(Vector3 pos, Vector3 dir, float len)
        {
            dir.Normalize();
            var side = Vector3.Cross(dir, Vector3.up);
            side = side.sqrMagnitude < 0.01f ? Vector3.right * Wide : side.normalized * Wide;
            var up = Vector3.up * Wide;
            return !Hit(pos, dir, len) && !Hit(pos + side, dir, len) && !Hit(pos - side, dir, len) && !Hit(pos + up, dir, len) && !Hit(pos - up, dir, len);
        }

        /// <summary>The sentry point to give the drone: the wanted one, or one that gets round what is in the way. expectMove: the drone should be making progress now (not waiting for chunks or the survey).</summary>
        public Vector3 Steer(EntityDrone d, Vector3 want, bool expectMove)
        {
            var pos = d.position;
            var dt = Time.deltaTime;

            // the rays cost frame time: at cruise height nothing is near, so when not already avoiding something they are cast four times a second, not every frame
            if (!climbing && Time.time < nextProbe)
            {
                want.y = Mathf.Max(want.y, floor);
                return want;
            }

            nextProbe = Time.time + 0.25f;

            // a roof or the like under the drone holds its height; with the ground clear again the held height eases away
            if (Hit(pos, Vector3.down, 8f))
            {
                floor = Mathf.Max(floor, pos.y);
            }
            else
            {
                floor = Mathf.Max(0f, floor - 6f * dt);
            }

            want.y = Mathf.Max(want.y, floor);

            if (Time.time >= checkAt)
            {
                var moved = (pos - checkedFrom).magnitude;
                stuckFor = expectMove && moved < 0.5f ? stuckFor + 1f : 0f;
                checkedFrom = pos;
                checkAt = Time.time + 1f;
                if (lifts > 0 && new Vector2(pos.x - liftedAt.x, pos.z - liftedAt.z).magnitude > 5f)
                {
                    lifts = 0; // it got away sideways
                }

                if (stuckFor >= 6f && lifts < MostLifts && pos.y + 10f < Ceiling)
                {
                    floor = Mathf.Max(floor, pos.y) + 6f; // lift the held height whatever the probes say
                    if (stuckFor >= 12f)
                    {
                        Tbm.Log.Out($"Drone avoidance: drone {d.entityId} held {stuckFor:0} s at {pos} ({mode}), moved up 10 m");
                        d.TeleportToPosition(pos + Vector3.up * 10f);
                        stuckFor = 4f;
                        liftedAt = pos;
                        lifts++;
                    }
                }
            }

            var dir = want - pos;
            if (dir.sqrMagnitude < 0.01f)
            {
                return want;
            }

            if (!climbing && !Clear(pos, dir, Probe))
            {
                climbing = true;
                clearFor = 0f;
                Tbm.Log.Out($"Drone avoidance: drone {d.entityId} blocked at {pos} heading {dir.normalized}, climbing");
            }

            if (!climbing)
            {
                mode = "";
                return want;
            }

            var flat = new Vector3(dir.x, 0f, dir.z);
            var forward = flat.sqrMagnitude > 0.01f ? flat.normalized : dir.normalized;
            if (Clear(pos, forward, Probe))
            {
                // clear ahead at this height: go forward at it, and after a second of that the ordinary steering is back
                clearFor += dt;
                mode = "forward";
                if (clearFor > 1f)
                {
                    climbing = false;
                    mode = "";
                    return want;
                }

                return pos + forward * 3.5f;
            }

            clearFor = 0f;
            if (Clear(pos, Vector3.up, 3f))
            {
                mode = "up";
                floor = Mathf.Max(floor, pos.y);
                return pos + Vector3.up * 3.5f;
            }

            // under an overhang: sideways one way or the other, else back
            var across = new Vector3(-forward.z, 0f, forward.x) * sideSign;
            if (!Clear(pos, across, 4f))
            {
                across = -across;
                if (Clear(pos, across, 4f))
                {
                    sideSign = -sideSign;
                }
                else
                {
                    across = -forward;
                }
            }

            mode = "aside";
            return pos + across.normalized * 3.5f;
        }
    }

    /// <summary>
    /// A steady cruise altitude, as a survey aircraft holds one: it is not the ground height plus a gap, it is the height that clears everything in a stretch ahead (and a little behind),
    /// reached early and smoothly. It climbs at a limited rate as soon as the stretch ahead needs more, and comes down only when the need is well below it, slowly.
    /// </summary>
    internal sealed class Cruise
    {
        public const float Behind = 8f, Ahead = 80f, Step = 16f;   // the stretch looked at, in metres along the way
        private const float ClimbRate = 5f, DescendRate = 1.2f, Deadband = 10f;

        private float alt, top, nextSample, lastClearance = -1f;
        private bool retarget;
        private bool set;

        public float Altitude { get { return alt; } }

        public bool Due()
        {
            return Time.time >= nextSample;
        }

        /// <summary>Call with the highest top in the stretch when Due (negative otherwise: keep the last), and the clearance setting, read every frame so a change of it is followed at once.</summary>
        public float Update(float highestTop, float clearance)
        {
            if (highestTop >= 0f)
            {
                top = highestTop;
                nextSample = Time.time + 1f;
            }

            var need = top + clearance;
            if (lastClearance >= 0f && Mathf.Abs(clearance - lastClearance) > 0.01f)
            {
                retarget = true; // the setting was changed: go to the new height at the climb rate, either way
            }

            lastClearance = clearance;
            if (retarget)
            {
                alt = Mathf.MoveTowards(alt, need, ClimbRate * Time.deltaTime);
                retarget = Mathf.Abs(alt - need) > 0.5f;
                set = true;
                return alt;
            }

            if (!set)
            {
                alt = need;
                set = true;
            }
            else if (need > alt)
            {
                alt = Mathf.Min(need, alt + ClimbRate * Time.deltaTime);
            }
            else if (need < alt - Deadband)
            {
                alt = Mathf.Max(need + Deadband * 0.5f, alt - DescendRate * Time.deltaTime);
            }

            return alt;
        }
    }
}

using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Our own ladder meshes for the round (5 m thin) shaft lining, made here when the block loads in place of the vanilla metal ladder's:
    /// "tbmShaftLadder", rails and rungs on brackets with wall plates, and "tbmShaftSteps", manhole step irons set into the wall.
    /// Both take their fixings from the curve of the wall, so nothing hangs in the air.
    /// </summary>
    [HarmonyPatch(typeof(BlockShapeNew), nameof(BlockShapeNew.Init))]
    internal static class StandoffLadder
    {
        public const string BlockName = "tbmShaftLadder";
        public const string StepsName = "tbmShaftSteps";

        // Cell-centred metres at rotation 0: the wall is toward -z, the shaft's axis is 1 m the other way.
        private const float AxisZ = 1f;
        private const float WallRadius = 2f;
        private const float Front = -0.80f;  // where the rungs are
        private const float Stop = -0.96f;   // the face the climber stops against, at the wall: further out, its top edge holds a player over the open hatch
        private const float Embed = 0.03f;   // fixings go this far into the wall
        private const float Rise = 1f / 3f;  // rung spacing, so the blocks stack without a break

        private static readonly System.Collections.Generic.HashSet<BlockShapeNew.MySimpleMesh> Done =
            new System.Collections.Generic.HashSet<BlockShapeNew.MySimpleMesh>();

        private static void Postfix(BlockShapeNew __instance, Block _block)
        {
            var name = _block.GetBlockName();
            if ((name != BlockName && name != StepsName) || __instance.visualMeshes == null)
            {
                return;
            }

            // The new mesh goes where the ladder body was, so it is drawn and hidden with it; the rest is dropped.
            var body = -1;
            for (var i = 0; i < __instance.visualMeshes.Length; i++)
            {
                var mesh = __instance.visualMeshes[i];
                if (mesh != null && (body < 0 || mesh.Vertices.Count > __instance.visualMeshes[body].Vertices.Count))
                {
                    body = i;
                }
            }

            if (body < 0 || Done.Contains(__instance.visualMeshes[body]))
            {
                return;
            }

            var ladder = new BlockShapeNew.MySimpleMesh();
            if (name == BlockName)
            {
                Rails(ladder);
            }
            else
            {
                Steps(ladder);
            }

            // A flat face at the wall, to climb against and to aim at. The climber is then a little past the ladder's cell; ShaftLadderReach keeps them on.
            var collider = new BlockShapeNew.MySimpleMesh();
            Box(collider, new Vector3(0f, 0f, Stop - 0.015f), new Vector3(0.27f, 0f, 0f), new Vector3(0f, 0.5f, 0f), new Vector3(0f, 0f, 0.015f));

            for (var i = 0; i < __instance.visualMeshes.Length; i++)
            {
                __instance.visualMeshes[i] = i == body ? ladder : null;
                if (i < __instance.colliderMeshes.Length)
                {
                    __instance.colliderMeshes[i] = i == body ? collider : null;
                }
            }

            Done.Add(ladder);
            Tbm.Log.Out($"Shaft ladder mesh: {name}, {ladder.Vertices.Count} vertices");
        }

        private static float WallZ(float x) => AxisZ - Mathf.Sqrt(WallRadius * WallRadius - x * x);

        private static void Rails(BlockShapeNew.MySimpleMesh mesh)
        {
            const float side = 0.25f;
            var z = Front - 0.025f;
            for (var s = -1; s <= 1; s += 2)
            {
                var x = s * side;
                Bar(mesh, new Vector3(x, -0.5f, z), new Vector3(x, 0.5f, z), 0.028f);

                // One bracket a metre, between rungs: a flat arm and a plate lying on the curve of the wall.
                var y = -0.5f + Rise;
                var wall = WallZ(x);
                var normal = new Vector3(-x, 0f, AxisZ - wall).normalized; // toward the axis
                var across = Vector3.Cross(Vector3.up, normal);
                var back = (z - wall) * 0.5f + Embed * 0.5f;
                Box(mesh, new Vector3(x, y, z - back), new Vector3(0.012f, 0f, 0f), new Vector3(0f, 0.035f, 0f), new Vector3(0f, 0f, back));
                Box(mesh, new Vector3(x, y, wall) + normal * 0.008f, across * 0.065f, new Vector3(0f, 0.09f, 0f), normal * 0.012f);
            }

            for (var i = 0; i < 3; i++)
            {
                var y = -0.5f + Rise * (i + 0.5f);
                Bar(mesh, new Vector3(-side, y, z), new Vector3(side, y, z), 0.018f);
            }
        }

        private static void Steps(BlockShapeNew.MySimpleMesh mesh)
        {
            const float side = 0.2f;
            const float radius = 0.022f;
            var z = Front - radius;
            for (var i = 0; i < 3; i++)
            {
                var y = -0.5f + Rise * (i + 0.5f);
                Bar(mesh, new Vector3(-side - radius, y, z), new Vector3(side + radius, y, z), radius);
                for (var s = -1; s <= 1; s += 2)
                {
                    var x = s * side;
                    Bar(mesh, new Vector3(x, y, z), new Vector3(x, y, WallZ(x) - Embed), radius);
                    // the raised end that keeps a boot from sliding off
                    Bar(mesh, new Vector3(x, y, z), new Vector3(x, y + 0.06f, z), radius);
                }
            }
        }

        /// <summary>A round bar, eight-sided, closed at both ends.</summary>
        private static void Bar(BlockShapeNew.MySimpleMesh mesh, Vector3 from, Vector3 to, float radius)
        {
            var along = (to - from).normalized;
            var a = Vector3.Cross(along, Mathf.Abs(along.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            var b = Vector3.Cross(along, a);
            for (var i = 0; i < 8; i++)
            {
                var r0 = (a * Mathf.Cos(i * Mathf.PI / 4f) + b * Mathf.Sin(i * Mathf.PI / 4f)) * radius;
                var r1 = (a * Mathf.Cos((i + 1) * Mathf.PI / 4f) + b * Mathf.Sin((i + 1) * Mathf.PI / 4f)) * radius;
                Face(mesh, (r0 + r1).normalized, from + r0, from + r1, to + r1, to + r0);
                Face(mesh, -along, from, from + r1, from + r0, from);
                Face(mesh, along, to, to + r0, to + r1, to);
            }
        }

        private static void Box(BlockShapeNew.MySimpleMesh mesh, Vector3 c, Vector3 x, Vector3 y, Vector3 z)
        {
            Face(mesh, x.normalized, c + x - y - z, c + x + y - z, c + x + y + z, c + x - y + z);
            Face(mesh, -x.normalized, c - x - y - z, c - x - y + z, c - x + y + z, c - x + y - z);
            Face(mesh, y.normalized, c + y - x - z, c + y - x + z, c + y + x + z, c + y + x - z);
            Face(mesh, -y.normalized, c - y - x - z, c - y + x - z, c - y + x + z, c - y - x + z);
            Face(mesh, z.normalized, c + z - x - y, c + z + x - y, c + z + x + y, c + z - x + y);
            Face(mesh, -z.normalized, c - z - x - y, c - z - x + y, c - z + x + y, c - z + x - y);
        }

        /// <summary>A four-cornered face, wound to look along the normal. Corners are cell-centred; mesh vertices start at the cell's low corner.</summary>
        private static void Face(BlockShapeNew.MySimpleMesh mesh, Vector3 normal, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
        {
            var first = (ushort)mesh.Vertices.Count;
            foreach (var p in new[] { p0, p1, p2, p3 })
            {
                mesh.Vertices.Add(p + Vector3.one * 0.5f);
                mesh.Normals.Add(normal);
            }

            mesh.Uvs.Add(new Vector2(0f, 0f));
            mesh.Uvs.Add(new Vector2(1f, 0f));
            mesh.Uvs.Add(new Vector2(1f, 1f));
            mesh.Uvs.Add(new Vector2(0f, 1f));

            var flip = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), normal) < 0f;
            foreach (var i in flip ? new[] { 0, 2, 1, 0, 3, 2 } : new[] { 0, 1, 2, 0, 2, 3 })
            {
                mesh.Indices.Add((ushort)(first + i));
            }
        }
    }

    /// <summary>
    /// The game counts a player as on a ladder only while their middle is in the ladder's cell. Our ladders stand near a round wall 0.5 m past that cell,
    /// where the hatch also opens, so the player in the cell beyond, within reach of the wall, is on the ladder too.
    /// </summary>
    [HarmonyPatch(typeof(EntityAlive), nameof(EntityAlive.CalcIfInElevator))]
    internal static class ShaftLadderReach
    {
        private const float Reach = 0.3f; // past the edge of the ladder's cell, toward its wall

        private static void Postfix(EntityAlive __instance)
        {
            if (!(__instance is EntityPlayerLocal) || __instance.IsInElevator() || __instance.world == null)
            {
                return;
            }

            var x = Utils.Fastfloor(__instance.position.x);
            var y = Utils.Fastfloor(__instance.boundingBox.min.y);
            var z = Utils.Fastfloor(__instance.position.z);
            var chunks = __instance.world.ChunkCache;
            for (var face = 0; face < 4; face++)
            {
                var dx = face == 1 ? 1 : face == 3 ? -1 : 0; // toward the ladder's wall
                var dz = face == 0 ? 1 : face == 2 ? -1 : 0;
                var past = dx * (__instance.position.x - x - 0.5f) + dz * (__instance.position.z - z - 0.5f) + 0.5f; // from the shared edge
                if (past > Reach)
                {
                    continue;
                }

                for (var up = 0; up <= 1; up++)
                {
                    var bv = chunks.GetBlock(new Vector3i(x - dx, y + up, z - dz));
                    if (!bv.isair && bv.rotation == ((face + 2) & 3) && RoundShaft.IsShaftLadder(bv.Block.GetBlockName()))
                    {
                        __instance.SetInElevator(true);
                        return;
                    }
                }
            }
        }
    }
}

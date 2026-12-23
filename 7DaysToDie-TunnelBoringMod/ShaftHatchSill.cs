using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The round shaft's hatch is shifted half a block in from its cell, which leaves the outer half of that cell with no lid: a strip 10 cm below the
    /// plates. Nothing else can go in the cell, so the hatch carries a sill over it.
    /// </summary>
    [HarmonyPatch(typeof(BlockShapeModelEntity), nameof(BlockShapeModelEntity.OnBlockEntityTransformBeforeActivated))]
    internal static class ShaftHatchSill
    {
        private const string SillName = "tbmSill";
        private static readonly Dictionary<string, Mesh> Meshes = new Dictionary<string, Mesh>(); // the sill's mesh for each hatch

        private static void Postfix(Vector3i _blockPos, BlockValue _blockValue, BlockEntityData _ebcd)
        {
            var root = _ebcd?.transform;
            if (root == null)
            {
                return;
            }

            // The game reuses these objects, and the vanilla hatches share the model: take an old sill off first.
            var old = root.Find(SillName);
            if (old != null)
            {
                old.gameObject.SetActive(false);
                old.SetParent(null);
                Object.Destroy(old.gameObject);
            }

            var name = _blockValue.Block.GetBlockName();
            if (name != RoundShaft.HatchName && name != RoundShaft.HatchWoodName)
            {
                return;
            }

            var frame = root.GetComponentInChildren<Renderer>(true); // the manhole's is skinned, the wooden one's is not
            var solid = root.GetComponentInChildren<Collider>(true);
            if (frame == null || solid == null)
            {
                Tbm.Log.Warning($"Shaft hatch sill: {name} at {_blockPos} has no renderer or no collider");
                return;
            }

            // The ladder's wall, from the hatch's rotation (the ladder's own: face + 2).
            var wall = Quaternion.Euler(0f, ((_blockValue.rotation + 2) & 3) * 90f, 0f) * Vector3.forward;
            var sill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sill.name = SillName;
            sill.layer = solid.gameObject.layer;
            sill.tag = solid.gameObject.tag;

            // Placed relative to the hatch object, whose own place is the block's plus the (turned) model offset: its parent may not be in place yet.
            var shape = (BlockShapeModelEntity)_blockValue.Block.shape;
            var turn = shape.GetRotation(_blockValue);
            var back = Quaternion.Inverse(turn);
            sill.transform.SetParent(root, false);
            sill.transform.localPosition = back * (new Vector3(0f, 0.05f, 0f) + wall * 0.25f - shape.GetRotatedOffset(_blockValue.Block, turn));
            sill.transform.localRotation = back * Quaternion.LookRotation(wall);
            sill.transform.localScale = new Vector3(1f, 0.1f, 0.5f);

            var filter = sill.GetComponent<MeshFilter>();
            if (!Meshes.TryGetValue(name, out var mesh))
            {
                mesh = Plain(filter.sharedMesh, root, name);
                Meshes[name] = mesh;
            }

            filter.sharedMesh = mesh;
            sill.GetComponent<MeshRenderer>().sharedMaterial = frame.sharedMaterial;
            root.GetComponent<UpdateLightOnAllMaterials>()?.Reset();
        }

        /// <summary>
        /// The hatch's material is one texture sheet for the whole model. The sill takes the part the frame's outer side is painted with, which is plain:
        /// the cube's texture points are squeezed into it.
        /// </summary>
        private static Mesh Plain(Mesh cube, Transform root, string name)
        {
            var model = root.GetComponentInChildren<SkinnedMeshRenderer>(true)?.sharedMesh ?? root.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
            if (model == null || !model.isReadable)
            {
                Tbm.Log.Warning($"Shaft hatch sill: the model of {name} cannot be read, the sill shows its whole texture");
                return cube;
            }

            var vertices = model.vertices;
            var normals = model.normals;
            var uvs = model.uv;
            var edge = model.bounds.max.x - 0.03f;
            Vector2 lo = Vector2.one, hi = Vector2.zero;
            var found = 0;
            for (var i = 0; i < vertices.Length; i++)
            {
                if (vertices[i].x > edge && normals[i].x > 0.7f)
                {
                    lo = Vector2.Min(lo, uvs[i]);
                    hi = Vector2.Max(hi, uvs[i]);
                    found++;
                }
            }

            if (found < 3)
            {
                Tbm.Log.Warning($"Shaft hatch sill: no outer side found on the model of {name}, the sill shows its whole texture");
                return cube;
            }

            var inset = (hi - lo) * 0.1f;
            lo += inset;
            hi -= inset;
            var long_ = hi.y - lo.y > hi.x - lo.x; // the strip's long way goes along the sill's width
            var copy = Object.Instantiate(cube);
            var points = copy.uv;
            for (var i = 0; i < points.Length; i++)
            {
                var u = long_ ? points[i].y : points[i].x;
                var v = long_ ? points[i].x : points[i].y;
                points[i] = new Vector2(Mathf.Lerp(lo.x, hi.x, u), Mathf.Lerp(lo.y, hi.y, v));
            }

            copy.uv = points;
            Tbm.Log.Out($"Shaft hatch sill: {name} uses the texture from {lo:F3} to {hi:F3} ({found} points of the frame's side)");
            return copy;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the digger models are one mesh each, but their wheels are separate shells. This moves the shells inside each tyre's bounds into a
    /// mesh of their own on a pivot at the tyre's centre, and turns them by the distance the vehicle travels. Looks only: the truck's wheel
    /// colliders still do the driving, and nothing follows the suspension.
    /// </summary>
    internal class DiggerWheels : MonoBehaviour
    {
        private struct Wheel
        {
            public Transform Pivot;
            public Vector3 Axle;      // the vehicle's right, in the pivot's parent
            public float Radius, Angle;
        }

        private readonly List<Wheel> wheels = new List<Wheel>();
        private readonly List<Mesh> made = new List<Mesh>();
        private Transform vehicle;
        private Vector3 last;

        /// <summary>seeds: a point inside each tyre, from the vehicle's origin (right, up, forward) with the model at rest.</summary>
        internal static void Split(Transform model, Transform vehicle, Vector3[] seeds)
        {
            var spinner = model.gameObject.AddComponent<DiggerWheels>();
            spinner.vehicle = vehicle;
            spinner.last = vehicle.position;
            var group = model.GetComponentInChildren<LODGroup>(true);
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                try
                {
                    spinner.Cut(model, filter, group, seeds);
                }
                catch (System.Exception e)
                {
                    Tbm.Log.Out($"Digger spike wheels: {filter.name} could not be cut: {e}");
                }
            }
        }

        private void Cut(Transform model, MeshFilter filter, LODGroup group, Vector3[] seeds)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || mesh.subMeshCount != 1) return;

            var positions = MeshCopy.Positions(mesh);
            var pieces = MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f);

            var boxes = pieces.Select(piece => RestBox(model, filter, piece)).ToList();

            var taken = new HashSet<int>();
            for (var w = 0; w < seeds.Length; w++)
            {
                // the pieces come largest first: the tyre is the first one holding the seed
                var tyre = boxes.FindIndex(b => b.Contains(seeds[w]));
                if (tyre < 0)
                {
                    Tbm.Log.Out($"Digger spike wheels: {filter.name}: no tyre at {seeds[w]}");
                    continue;
                }

                var limit = boxes[tyre];
                limit.Expand(0.06f);
                var corners = new List<int>();
                var count = 0;
                for (var i = 0; i < pieces.Count; i++)
                {
                    if (taken.Contains(i) || !limit.Contains(boxes[i].min) || !limit.Contains(boxes[i].max)) continue;
                    taken.Add(i);
                    corners.AddRange(pieces[i].Corners);
                    count++;
                }

                var p = pieces[tyre];
                var centre = new Vector3((p.Lo[0] + p.Hi[0]) / 2f, (p.Lo[1] + p.Hi[1]) / 2f, (p.Lo[2] + p.Hi[2]) / 2f);
                var pivot = Part(filter, renderer, group, "wheel" + w, centre, Keep(MeshCopy.Subset(mesh, corners, centre, mesh.name + " wheel" + w)));

                var size = boxes[tyre].size;
                wheels.Add(new Wheel { Pivot = pivot, Axle = filter.transform.InverseTransformDirection(vehicle.right), Radius = Mathf.Max(0.1f, (size.y + size.z) / 4f) });
                Tbm.Log.Out($"Digger spike wheels: {filter.name} wheel {w}: {count} pieces, {corners.Count / 3} triangles, tyre {size.x:0.00} wide, {size.y:0.00} high, {size.z:0.00} long, centre ({boxes[tyre].center.x:0.00}, {boxes[tyre].center.y:0.00}, {boxes[tyre].center.z:0.00})");
            }

            var rest = new List<int>();
            for (var i = 0; i < pieces.Count; i++)
            {
                if (!taken.Contains(i)) rest.AddRange(pieces[i].Corners);
            }

            filter.sharedMesh = Keep(MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name + " body"));
        }

        /// <summary>A point of a mesh as the vehicle sees it with the model at rest (right, up, forward), whatever the truck is doing now.</summary>
        internal static Vector3 Rest(Transform model, MeshFilter filter, Vector3 point)
        {
            return model.localPosition + model.localRotation * model.InverseTransformPoint(filter.transform.TransformPoint(point));
        }

        private static Bounds RestBox(Transform model, MeshFilter filter, MeshPieces.Piece piece)
        {
            var box = new Bounds();
            for (var c = 0; c < 8; c++)
            {
                var corner = new Vector3((c & 1) == 0 ? piece.Lo[0] : piece.Hi[0], (c & 2) == 0 ? piece.Lo[1] : piece.Hi[1], (c & 4) == 0 ? piece.Lo[2] : piece.Hi[2]);
                var at = Rest(model, filter, corner);
                if (c == 0) box = new Bounds(at, Vector3.zero);
                else box.Encapsulate(at);
            }

            return box;
        }

        /// <summary>
        /// Turns the pieces that lie wholly inside a box (from the vehicle's origin, at rest) half way round the upright axis at
        /// <paramref name="axis"/>: a swivel seat. Returns how many pieces each mesh gave up.
        /// </summary>
        internal static string Turn(Transform model, Transform vehicle, Bounds limit, float axis)
        {
            var spinner = model.GetComponent<DiggerWheels>();
            if (spinner == null) return "This model has no parts to turn.";
            var group = model.GetComponentInChildren<LODGroup>(true);
            var counts = new List<string>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name.StartsWith("wheel") || filter.name == "turned") continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = filter.sharedMesh;
                if (renderer == null || mesh.subMeshCount != 1) continue;

                var taken = new List<int>();
                var rest = new List<int>();
                var count = 0;
                foreach (var piece in MeshPieces.Find(MeshCopy.Positions(mesh), MeshCopy.Triangles(mesh), 0.001f))
                {
                    var box = RestBox(model, filter, piece);
                    var inside = limit.Contains(box.min) && limit.Contains(box.max);
                    (inside ? taken : rest).AddRange(piece.Corners);
                    if (inside) count++;
                }

                counts.Add(filter.name + " " + count);
                if (count == 0) continue;

                var on = model.TransformPoint(Quaternion.Inverse(model.localRotation) * (new Vector3(0f, limit.center.y, axis) - model.localPosition));
                var centre = filter.transform.InverseTransformPoint(on);
                var part = spinner.Part(filter, renderer, group, "turned", centre, spinner.Keep(MeshCopy.Subset(mesh, taken, centre, mesh.name + " turned")));
                part.localRotation = Quaternion.AngleAxis(180f, filter.transform.InverseTransformDirection(vehicle.up));
                filter.sharedMesh = spinner.Keep(MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name));
            }

            return "Turned: " + string.Join(", ", counts) + " pieces.";
        }

        /// <summary>A child of the mesh's object holding one part of it, shown at the same level of detail.</summary>
        private Transform Part(MeshFilter filter, MeshRenderer renderer, LODGroup group, string name, Vector3 centre, Mesh mesh)
        {
            var part = new GameObject(name).transform;
            part.gameObject.layer = filter.gameObject.layer;
            part.SetParent(filter.transform, false);
            part.localPosition = centre;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = part.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials = renderer.sharedMaterials;
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            r.SetPropertyBlock(properties);
            r.shadowCastingMode = renderer.shadowCastingMode;
            if (group != null)
            {
                var lods = group.GetLODs();
                for (var l = 0; l < lods.Length; l++)
                {
                    if (lods[l].renderers.Contains(renderer)) lods[l].renderers = lods[l].renderers.Append(r).ToArray();
                }

                group.SetLODs(lods);
            }

            return part;
        }

        private Mesh Keep(Mesh mesh)
        {
            made.Add(mesh);
            return mesh;
        }

        private void LateUpdate()
        {
            var moved = vehicle.position - last;
            last = vehicle.position;
            var forward = Vector3.Dot(moved, vehicle.forward);
            if (Mathf.Abs(forward) > 3f) return;   // a teleport or the floating origin moving, not driving

            for (var i = 0; i < wheels.Count; i++)
            {
                var wheel = wheels[i];
                wheel.Angle = Mathf.Repeat(wheel.Angle + forward / wheel.Radius * Mathf.Rad2Deg, 360f);
                wheel.Pivot.localRotation = Quaternion.AngleAxis(wheel.Angle, wheel.Axle);
                wheels[i] = wheel;
            }
        }

        private void OnDestroy()
        {
            foreach (var mesh in made)
            {
                Destroy(mesh);
            }
        }
    }

    /// <summary>Copies an unreadable mesh back from the graphics card, and builds new meshes from parts of it.</summary>
    internal static class MeshCopy
    {
        internal static float[] Positions(Mesh mesh)
        {
            return Attribute(mesh, VertexAttribute.Position, out _);
        }

        internal static int[] Triangles(Mesh mesh)
        {
            byte[] bytes;
            using (var buffer = mesh.GetIndexBuffer())
            {
                bytes = new byte[buffer.count * buffer.stride];
                buffer.GetData(bytes);
            }

            var wide = mesh.indexFormat == IndexFormat.UInt32;
            var triangles = new List<int>();
            for (var m = 0; m < mesh.subMeshCount; m++)
            {
                var part = mesh.GetSubMesh(m);
                if (part.topology != MeshTopology.Triangles) continue;
                for (var i = part.indexStart; i < part.indexStart + part.indexCount; i++)
                {
                    triangles.Add(part.baseVertex + (wide ? System.BitConverter.ToInt32(bytes, i * 4) : System.BitConverter.ToUInt16(bytes, i * 2)));
                }
            }

            return triangles.ToArray();
        }

        /// <summary>A new mesh of the given triangle corners, with its origin moved to <paramref name="origin"/>.</summary>
        internal static Mesh Subset(Mesh source, List<int> corners, Vector3 origin, string name)
        {
            var index = new Dictionary<int, int>();
            var from = new List<int>();
            var triangles = new int[corners.Count];
            for (var i = 0; i < corners.Count; i++)
            {
                if (!index.TryGetValue(corners[i], out var at))
                {
                    index[corners[i]] = at = from.Count;
                    from.Add(corners[i]);
                }

                triangles[i] = at;
            }

            var mesh = new Mesh { name = name };
            if (from.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(Pick(source, VertexAttribute.Position, from).Select(v => (Vector3)v - origin).ToList());
            if (source.HasVertexAttribute(VertexAttribute.Normal)) mesh.SetNormals(Pick(source, VertexAttribute.Normal, from).Select(v => (Vector3)v).ToList());
            if (source.HasVertexAttribute(VertexAttribute.Tangent)) mesh.SetTangents(Pick(source, VertexAttribute.Tangent, from));
            if (source.HasVertexAttribute(VertexAttribute.TexCoord0)) mesh.SetUVs(0, Pick(source, VertexAttribute.TexCoord0, from).Select(v => (Vector2)v).ToList());
            if (source.HasVertexAttribute(VertexAttribute.TexCoord1)) mesh.SetUVs(1, Pick(source, VertexAttribute.TexCoord1, from).Select(v => (Vector2)v).ToList());
            if (source.HasVertexAttribute(VertexAttribute.Color)) mesh.SetColors(Pick(source, VertexAttribute.Color, from).Select(v => (Color)v).ToList());
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static List<Vector4> Pick(Mesh mesh, VertexAttribute attribute, List<int> vertices)
        {
            var values = Attribute(mesh, attribute, out var size);
            return vertices.Select(v => new Vector4(values[v * size], size > 1 ? values[v * size + 1] : 0f, size > 2 ? values[v * size + 2] : 0f, size > 3 ? values[v * size + 3] : 0f)).ToList();
        }

        private static float[] Attribute(Mesh mesh, VertexAttribute attribute, out int size)
        {
            var stream = mesh.GetVertexAttributeStream(attribute);
            var offset = mesh.GetVertexAttributeOffset(attribute);
            var format = mesh.GetVertexAttributeFormat(attribute);
            size = mesh.GetVertexAttributeDimension(attribute);
            var stride = mesh.GetVertexBufferStride(stream);
            var bytes = new byte[mesh.vertexCount * stride];
            using (var buffer = mesh.GetVertexBuffer(stream))
            {
                buffer.GetData(bytes);
            }

            var values = new float[mesh.vertexCount * size];
            for (var v = 0; v < mesh.vertexCount; v++)
            {
                for (var i = 0; i < size; i++)
                {
                    var at = v * stride + offset;
                    float value;
                    switch (format)
                    {
                        case VertexAttributeFormat.Float32: value = System.BitConverter.ToSingle(bytes, at + i * 4); break;
                        case VertexAttributeFormat.Float16: value = Mathf.HalfToFloat(System.BitConverter.ToUInt16(bytes, at + i * 2)); break;
                        case VertexAttributeFormat.UNorm8: value = bytes[at + i] / 255f; break;
                        case VertexAttributeFormat.SNorm8: value = Mathf.Max((sbyte)bytes[at + i] / 127f, -1f); break;
                        case VertexAttributeFormat.UNorm16: value = System.BitConverter.ToUInt16(bytes, at + i * 2) / 65535f; break;
                        case VertexAttributeFormat.SNorm16: value = Mathf.Max(System.BitConverter.ToInt16(bytes, at + i * 2) / 32767f, -1f); break;
                        default: throw new System.NotSupportedException(attribute + " is " + format);
                    }

                    values[v * size + i] = value;
                }
            }

            return values;
        }
    }
}

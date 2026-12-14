using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The drill of a deployable shaft digger, drawn while its job runs: a turning drill head in the cell being dug, a string of pipe sections up to a beam, and a mast on the rig that carries the beam
    /// over the hole (the rig itself stands beside it). One procedural mesh, rebuilt every frame like the gate markers (unlit, vertex colours with the shading baked in, so it needs no game shader).
    /// The head moves smoothly to each new cell, and a section of pipe appears as the head goes down. Local to the machine that runs the job (the host); nothing is sent over the network.
    /// </summary>
    internal static class RigDraw
    {
        private const float HeadHeight = 1.3f, HeadRadius = 1.25f, PipeRadius = 0.22f, CollarRadius = 0.32f, MastTop = 4.2f;
        private static readonly Color Steel = new Color(0.55f, 0.57f, 0.6f);
        private static readonly Color Pipe = new Color(0.72f, 0.5f, 0.18f);
        private static readonly Color Collar = new Color(0.35f, 0.36f, 0.38f);
        private static readonly Color Tooth = new Color(0.9f, 0.85f, 0.7f);
        private static readonly Color Frame = new Color(0.9f, 0.62f, 0.1f);

        private static readonly Dictionary<int, float> Heights = new Dictionary<int, float>();
        private static readonly List<Vector3> verts = new List<Vector3>();
        private static readonly List<Color> cols = new List<Color>();
        private static readonly List<int> tris = new List<int>();
        private static GameObject go;
        private static Mesh mesh;
        private static MeshRenderer renderer;
        private static Material mat;
        private static bool shown;

        public static void Tick()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            var poses = BoringJobs.RigPoses(world);
            var previews = Previews(world);
            if (poses.Count == 0 && previews.Count == 0)
            {
                if (shown)
                {
                    renderer.enabled = false;
                    shown = false;
                    Heights.Clear();
                }

                return;
            }

            if (!Ensure())
            {
                return;
            }

            verts.Clear();
            cols.Clear();
            tris.Clear();
            foreach (var pose in poses)
            {
                Build(pose);
            }

            foreach (var p in previews)
            {
                BuildPreview(p);
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200000f);
            renderer.enabled = true;
            shown = true;
        }

        private static string lastWhy = "";

        private static void Why(string text)
        {
            var key = text.StartsWith("drawing") ? "drawing" : text;
            if (key != lastWhy)
            {
                lastWhy = key;
                Tbm.Log.Out("Rig preview: " + text);
            }
        }

        private struct Preview
        {
            public Vector3 Rig;
            public float Yaw;
            public int Sx, Sz, GroundY;
            public bool HasMarker, Used, Snapped;
            public float Cx, Cz, Off;
        }

        /// <summary>While the local player holds the digger and its placement preview is showing: where the rig would dig. It follows the game's own preview (same position and facing) and is gone once the rig is placed.</summary>
        private static List<Preview> Previews(World world)
        {
            var list = new List<Preview>();
            var me = world.GetPrimaryPlayer();
            if (me == null || me.inventory == null || me.inventory.holdingItem == null || me.inventory.holdingItem.Name != "tbmShaftDiggerUnit")
            {
                Why("not holding the digger");
                return list;
            }

            var actions = me.inventory.holdingItemData != null ? me.inventory.holdingItemData.actionData : null;
            if (actions == null)
            {
                Why("no action data");
                return list;
            }

            foreach (var a in actions)
            {
                var data = a as ItemActionSpawnTurret.ItemActionDataSpawnTurret;
                if (data == null)
                {
                    continue;
                }

                if (data.TurretPreviewT == null || !data.TurretPreviewT.gameObject.activeSelf)
                {
                    Why("holding the digger, game preview not showing (Placing " + data.Placing + ")");
                    continue;
                }

                var pos = data.Position;
                var p = new Preview { Rig = pos, Yaw = me.rotation.y };
                p.HasMarker = RigBonus.Locate(pos, me.rotation.y, out p.Sx, out p.Sz, out p.Cx, out p.Cz, out p.Off, out p.Used);
                if (world.GetChunkFromWorldPos(new Vector3i(p.Sx, (int)pos.y, p.Sz)) == null)
                {
                    Why("shaft cell's chunk not loaded");
                    continue;
                }

                var near = ShaftScan.Find(world, BoringJobs.ShaftAim(pos, me.rotation.y));
                if (near != null && near.Off <= ShaftScan.SnapReach)
                {
                    p.Sx = near.Cx; // the rig snaps to the shaft that is already there
                    p.Sz = near.Cz;
                    p.Snapped = true;
                }

                p.GroundY = BoringJobs.ShaftSurface(world, p.Sx, p.Sz, (int)p.Rig.y);
                list.Add(p);
                Why("drawing: shaft cell " + p.Sx + "," + p.Sz + ", marker " + (p.HasMarker ? p.Off.ToString("0.0") + " m" : "none"));
                break;
            }

            return list;
        }

        /// <summary>A flat frame round the 5 x 5 footprint of the shaft ring, the centre cell filled, a line to it from the rig, and a cross on the marker's centre (green when the shaft is within the tolerance of it).</summary>
        private static void BuildPreview(Preview p)
        {
            var off = Origin.position;
            var y = p.GroundY + 1.06f - off.y;
            var perfect = p.HasMarker && !p.Used && p.Off <= SurveyStations.CacheTolerance;
            var col = p.Snapped ? new Color(0.3f, 0.8f, 1f) : perfect ? new Color(0.2f, 0.9f, 0.3f) : new Color(1f, 0.75f, 0.1f);
            var aim = BoringJobs.ShaftAim(p.Rig, p.Yaw);
            var cx = aim.x - off.x; // the exact aim point, which is what the bonus measures
            var cz = aim.y - off.z;
            var fx = p.Sx + 0.5f - off.x; // the cell that is dug
            var fz = p.Sz + 0.5f - off.z;
            const float t = 0.05f;
            Box(new Vector3(fx, y, fz), new Vector3(0.5f, 0f, 0f), new Vector3(0f, t, 0f), new Vector3(0f, 0f, 0.5f), col); // the cell that is dug
            Box(new Vector3(fx - 2.5f, y, fz), new Vector3(t * 2f, 0f, 0f), new Vector3(0f, t, 0f), new Vector3(0f, 0f, 2.5f), col);
            Box(new Vector3(fx + 2.5f, y, fz), new Vector3(t * 2f, 0f, 0f), new Vector3(0f, t, 0f), new Vector3(0f, 0f, 2.5f), col);
            Box(new Vector3(fx, y, fz - 2.5f), new Vector3(2.5f, 0f, 0f), new Vector3(0f, t, 0f), new Vector3(0f, 0f, t * 2f), col);
            Box(new Vector3(fx, y, fz + 2.5f), new Vector3(2.5f, 0f, 0f), new Vector3(0f, t, 0f), new Vector3(0f, 0f, t * 2f), col);

            Box(new Vector3(cx, y + 3f, cz), new Vector3(0.07f, 0f, 0f), new Vector3(0f, 3f, 0f), new Vector3(0f, 0f, 0.07f), col); // a tall post: where the drill goes down

            var rx = p.Rig.x - off.x;
            var rz = p.Rig.z - off.z;
            var along = new Vector3(cx - rx, 0f, cz - rz);
            if (along.sqrMagnitude > 0.01f)
            {
                var across = Vector3.Cross(Vector3.up, along.normalized) * 0.06f;
                Box(new Vector3((rx + cx) * 0.5f, y, (rz + cz) * 0.5f), along * 0.5f, new Vector3(0f, t, 0f), across, col);
            }

            if (p.HasMarker)
            {
                var mx = p.Cx - off.x;
                var mz = p.Cz - off.z;
                var cyan = new Color(0.2f, 0.85f, 1f);
                Box(new Vector3(mx, y + 0.02f, mz), new Vector3(0.6f, 0f, 0f), new Vector3(0f, t, 0f), new Vector3(0f, 0f, 0.06f), cyan);
                Box(new Vector3(mx, y + 0.02f, mz), new Vector3(0.06f, 0f, 0f), new Vector3(0f, t, 0f), new Vector3(0f, 0f, 0.6f), cyan);
                Box(new Vector3(mx, y + 3f, mz), new Vector3(0.07f, 0f, 0f), new Vector3(0f, 3f, 0f), new Vector3(0f, 0f, 0.07f), cyan); // a tall post on the marker: put the two posts together
            }
        }

        private static bool Ensure()
        {
            if (go == null)
            {
                go = new GameObject("TbmRigDraw");
                mesh = new Mesh { name = "TbmRigDraw", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                Object.DontDestroyOnLoad(go);
            }

            if (mat == null)
            {
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null)
                {
                    Tbm.Log.Out("Rig drawing: shader Hidden/Internal-Colored not found, nothing will be drawn");
                    return false;
                }

                mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                mat.SetInt("_ZWrite", 1);
                mat.renderQueue = 2000;
                renderer.sharedMaterial = mat;
            }

            return true;
        }

        private static void Build(BoringJobs.RigPose pose)
        {
            var off = Origin.position;
            var cx = pose.Head.x + 0.5f - off.x;
            var cz = pose.Head.z + 0.5f - off.z;
            var target = pose.Head.y - off.y;
            float y;
            if (!Heights.TryGetValue(pose.EntityId, out y))
            {
                y = target;
            }

            y = Mathf.Lerp(y, target, Mathf.Clamp01(Time.deltaTime * 3f)); // glide to each new cell
            Heights[pose.EntityId] = y;

            var rig = pose.Rig - off;
            var baseY = pose.Start.y - off.y;
            var crown = baseY + MastTop;
            var spin = pose.Spinning ? Time.time * 240f : 0f;
            var up = pose.Head.y > pose.Start.y + 1;

            // the drill head: a cone of steel with teeth round its lower rim
            Frustum(cx, y, cz, HeadRadius, y + HeadHeight, PipeRadius * 1.6f, 12, spin, Steel);
            for (var i = 0; i < 4; i++)
            {
                var a = (spin + i * 90f) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var side = new Vector3(-dir.z, 0f, dir.x);
                Box(new Vector3(cx, y + 0.12f, cz) + dir * (HeadRadius - 0.1f), dir * 0.22f, Vector3.up * 0.14f, side * 0.14f, Tooth);
            }

            // the string of pipe: down shafts hang it from the beam; an up shaft pushes it up from the rig's level
            var bottom = up ? baseY + 0.3f : y + HeadHeight;
            var top = up ? y : crown;
            for (var yy = bottom; yy < top - 0.01f; yy += 1f)
            {
                var h = Mathf.Min(1f, top - yy);
                Prism(cx, yy, cz, PipeRadius, h, 8, 0f, Pipe);
                Prism(cx, yy + h - 0.1f, cz, CollarRadius, 0.18f, 8, 0f, Collar);
            }

            // the mast on the rig and the beam that carries the pipe over the hole
            Box(new Vector3(rig.x, (baseY + crown) * 0.5f, rig.z), new Vector3(0.2f, 0f, 0f), Vector3.up * ((crown - baseY) * 0.5f + 0.2f), new Vector3(0f, 0f, 0.2f), Frame);
            var mid = new Vector3((rig.x + cx) * 0.5f, crown + 0.1f, (rig.z + cz) * 0.5f);
            var along = new Vector3(cx - rig.x, 0f, cz - rig.z);
            if (along.sqrMagnitude > 0.01f)
            {
                var half = along * 0.5f + along.normalized * 0.3f;
                var across = Vector3.Cross(Vector3.up, along.normalized) * 0.16f;
                Box(mid, half, Vector3.up * 0.16f, across, Frame);
            }
        }

        // ---- shapes (every face has its own vertices, so the baked shading stays flat) ----

        private static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color col)
        {
            var shade = Mathf.Lerp(0.45f, 1f, normal.y * 0.5f + 0.5f) * (0.88f + 0.12f * Mathf.Abs(normal.x));
            var shaded = new Color(col.r * shade, col.g * shade, col.b * shade, 1f);
            var n = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            verts.Add(d);
            for (var i = 0; i < 4; i++)
            {
                cols.Add(shaded);
            }

            tris.Add(n);
            tris.Add(n + 1);
            tris.Add(n + 2);
            tris.Add(n);
            tris.Add(n + 2);
            tris.Add(n + 3);
        }

        /// <summary>A box from its centre and three half-axis vectors.</summary>
        private static void Box(Vector3 c, Vector3 hx, Vector3 hy, Vector3 hz, Color col)
        {
            Face(c, hx, hy, hz, col);
            Face(c, -hx, hy, hz, col);
            Face(c, hy, hx, hz, col);
            Face(c, -hy, hx, hz, col);
            Face(c, hz, hx, hy, col);
            Face(c, -hz, hx, hy, col);
        }

        private static void Face(Vector3 c, Vector3 n, Vector3 u, Vector3 v, Color col)
        {
            var o = c + n;
            Quad(o - u - v, o + u - v, o + u + v, o - u + v, n.sqrMagnitude > 0f ? n.normalized : Vector3.up, col);
        }

        private static void Prism(float x, float y, float z, float r, float h, int sides, float angleDeg, Color col)
        {
            Frustum(x, y, z, r, y + h, r, sides, angleDeg, col);
        }

        /// <summary>A cone frustum standing on y0 (radius r0) up to y1 (radius r1), with both ends closed.</summary>
        private static void Frustum(float x, float y0, float z, float r0, float y1, float r1, int sides, float angleDeg, Color col)
        {
            var h = Mathf.Max(0.0001f, y1 - y0);
            var step = 2f * Mathf.PI / sides;
            var start = angleDeg * Mathf.Deg2Rad;
            var centreBottom = new Vector3(x, y0, z);
            var centreTop = new Vector3(x, y1, z);
            for (var i = 0; i < sides; i++)
            {
                var a0 = start + i * step;
                var a1 = a0 + step;
                var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                var mid = (d0 + d1).normalized;
                var normal = new Vector3(mid.x, (r0 - r1) / h, mid.z).normalized;
                Quad(centreBottom + d0 * r0, centreBottom + d1 * r0, centreTop + d1 * r1, centreTop + d0 * r1, normal, col);
                Quad(centreTop, centreTop + d0 * r1, centreTop + d0 * r1, centreTop + d1 * r1, Vector3.up, col);
                Quad(centreBottom, centreBottom + d1 * r0, centreBottom + d1 * r0, centreBottom + d0 * r0, Vector3.down, col);
            }
        }
    }
}

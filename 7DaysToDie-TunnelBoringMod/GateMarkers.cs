using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Survey gates drawn in the world: a floating "!" over a ring on the ground (walk or drive into it), or a ring in the air (fly through it). First slice: placed with the console
    /// (<c>tbm gate</c>), the pass is registered and shown, nothing else uses it yet. The tests are in <see cref="GateMath"/>; this file draws and reads the player's position.
    /// Local to the player: nothing is sent over the network.
    /// </summary>
    internal static class GateMarkers
    {
        private class Placed
        {
            public GateMath.Gate Gate;
            public float PassedAt = -1f;
        }

        private static readonly List<Placed> Gates = new List<Placed>();
        private static GameObject drawer;
        private static Material mat;
        private static Mesh mesh;
        private static Vector3 eye;
        private static MeshRenderer renderer;
        private static readonly List<Vector3> verts = new List<Vector3>();
        private static readonly List<Color> cols = new List<Color>();
        private static readonly List<int> tris = new List<int>();
        private static Vector3 prev;
        private static bool hasPrev;
        private static readonly HashSet<string> seenCameras = new HashSet<string>();
        private static float missedAt;
        private const float KeepAfterPass = 4f;

        private sealed class Draw : MonoBehaviour
        {
            private void LateUpdate() { GateMarkers.Rebuild(); }
        }

        public static string Command(List<string> p)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return "No player.";
            }

            var what = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (what == "clear")
            {
                Gates.Clear();
                return "Gates cleared.";
            }

            if (what != "ground" && what != "ring")
            {
                return "Usage: tbm gate ground [metres ahead] (a floating ! to walk into), tbm gate ring [metres ahead] [radius] (a ring in the air, facing the way you look, at your height), tbm gate clear. " + Gates.Count + " placed.";
            }

            float ahead, radius;
            if (!(p.Count > 2 && float.TryParse(p[2], out ahead)))
            {
                ahead = what == "ring" ? 60f : 10f;
            }

            if (!(p.Count > 3 && float.TryParse(p[3], out radius)))
            {
                radius = what == "ring" ? 8f : 2.5f;
            }

            // riding: the vehicle's nose (the player's own rotation is relative to the seat there, which put the first ring to the left and behind); on foot: the way you face
            var ride = me.AttachedToEntity;
            var heading = ride != null ? ride.transform.eulerAngles.y : me.rotation.y;
            float nx, nz;
            GateMath.Facing(heading, out nx, out nz);
            var pos = me.position;
            var g = new GateMath.Gate { X = pos.x + nx * ahead, Y = pos.y, Z = pos.z + nz * ahead, NX = nx, NZ = nz, Radius = Mathf.Max(0.5f, radius), Ring = what == "ring" };
            if (!g.Ring)
            {
                RaycastHit hit;
                if (Physics.Raycast(new Vector3(g.X, g.Y + 40f, g.Z) - Origin.position, Vector3.down, out hit, 80f))
                {
                    g.Y = hit.point.y + Origin.position.y;
                }
            }
            else if (me.AttachedToEntity == null)
            {
                g.Y += 2f; // on foot: the ring's centre at about head height
            }

            Gates.Add(new Placed { Gate = g });
            EnsureDrawer();
            Tbm.Log.Out($"Gate placed: {(g.Ring ? "ring" : "ground")} at {g.X:0.0} {g.Y:0.0} {g.Z:0.0}, radius {g.Radius:0.0}");
            return (g.Ring ? "Ring" : "Marker") + " placed " + ahead.ToString("0") + " m ahead.";
        }

        /// <summary>Called every frame: test the player's move since the last frame against every gate that is waiting.</summary>
        public static void Tick()
        {
            if (Gates.Count == 0)
            {
                hasPrev = false;
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return;
            }

            var now = me.position;
            if (hasPrev && (now - prev).sqrMagnitude > 250f * 250f)
            {
                hasPrev = false; // teleport or a world change
            }

            for (var i = Gates.Count - 1; i >= 0; i--)
            {
                var gt = Gates[i];
                if (gt.PassedAt >= 0f)
                {
                    if (Time.time - gt.PassedAt > KeepAfterPass)
                    {
                        Gates.RemoveAt(i);
                    }

                    continue;
                }

                var g = gt.Gate;
                if (!g.Ring)
                {
                    if (GateMath.InsideGround(g, now.x, now.y, now.z))
                    {
                        gt.PassedAt = Time.time;
                        Tbm.Log.Out($"Gate reached: ground marker at {g.X:0.0} {g.Z:0.0}");
                        GameManager.ShowTooltip(me, "Marker reached.");
                    }

                    continue;
                }

                if (!hasPrev)
                {
                    continue;
                }

                float off;
                bool fwd;
                if (GateMath.CrossedRing(g, prev.x, prev.y, prev.z, now.x, now.y, now.z, out off, out fwd))
                {
                    gt.PassedAt = Time.time;
                    Tbm.Log.Out($"Gate passed: ring at {g.X:0.0} {g.Y:0.0} {g.Z:0.0}, {off:0.0} m from the centre, {(fwd ? "forward" : "backward")}");
                    GameManager.ShowTooltip(me, "Ring passed, " + off.ToString("0.0") + " m from the centre" + (fwd ? "." : " (the wrong way)."));
                }
                else
                {
                    var wide = g;
                    wide.Radius = 1e9f;
                    if (GateMath.CrossedRing(wide, prev.x, prev.y, prev.z, now.x, now.y, now.z, out off, out fwd) && Time.time - missedAt > 2f)
                    {
                        missedAt = Time.time;
                        Tbm.Log.Out($"Gate missed: ring at {g.X:0.0} {g.Y:0.0} {g.Z:0.0}, {off:0.0} m from the centre (radius {g.Radius:0.0})");
                        GameManager.ShowTooltip(me, "Missed the ring, " + off.ToString("0.0") + " m from the centre.");
                    }
                }
            }

            prev = now;
            hasPrev = true;
        }

        private static void EnsureDrawer()
        {
            if (drawer == null)
            {
                drawer = new GameObject("TbmGates");
                drawer.AddComponent<Draw>();
                mesh = new Mesh { name = "TbmGates" };
                mesh.MarkDynamic();
                drawer.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = drawer.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                UnityEngine.Object.DontDestroyOnLoad(drawer);
            }

            if (mat == null)
            {
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null)
                {
                    Tbm.Log.Out("Gates: shader Hidden/Internal-Colored not found, nothing will be drawn");
                    return;
                }

                mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
                renderer.sharedMaterial = mat;
            }
        }

        private static readonly Color Waiting = new Color(1f, 0.7f, 0.1f);
        private static readonly Color Done = new Color(0.2f, 1f, 0.35f);

        /// <summary>
        /// Once a frame: rebuild one mesh with every gate in it (a MeshRenderer is drawn by the game's own pipeline for every frame and camera; drawing with GL in OnRenderObject
        /// was skipped on some frames, so the gates flickered). Positions are in the scene's space (world less the floating origin).
        /// </summary>
        private static void Rebuild()
        {
            if (mesh == null)
            {
                return;
            }

            verts.Clear();
            cols.Clear();
            tris.Clear();
            var cam = Camera.main;
            if (Gates.Count > 0 && cam != null)
            {
                Build(cam);
            }

            mesh.Clear();
            if (verts.Count > 0)
            {
                mesh.SetVertices(verts);
                mesh.SetColors(cols);
                mesh.SetTriangles(tris, 0);
            }

            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200000f);
        }

        private static void Build(Camera cam)
        {
            var camPos = cam.transform.position;
            eye = camPos;
            var right = cam.transform.right;
            right.y = 0f;
            right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
            foreach (var gt in Gates)
            {
                var g = gt.Gate;
                var c = new Vector3(g.X, g.Y, g.Z) - Origin.position;
                var scale = Mathf.Max(1f, (c - camPos).magnitude / 80f);
                var col = gt.PassedAt >= 0f ? Done : Waiting;
                if (g.Ring)
                {
                    var n = new Vector3(g.NX, 0f, g.NZ);
                    var u = Vector3.Cross(Vector3.up, n);
                    Tube(c, u, Vector3.up, g.Radius, 0.3f * scale, WithAlpha(col, 0.9f));
                    DiscFill(c, u, Vector3.up, g.Radius, WithAlpha(col, 0.10f));
                }
                else
                {
                    var bob = Mathf.Sin(Time.time * 2f) * 0.2f;
                    var ringAt = c + Vector3.up * 0.1f;
                    var ringCol = new Color(col.r * 0.6f, col.g * 0.6f, col.b * 0.6f, 0.16f); // darker, and the same opacity as the upright beam, so it does not outshine the upright
                    Tube(ringAt, Vector3.right, Vector3.forward, g.Radius, 0.06f * scale, ringCol, 1);
                    var beam = WithAlpha(col, 0.16f);
                    var bw = Mathf.Min(g.Radius, 0.8f * scale);
                    Quad(c + Vector3.right * bw, c - Vector3.right * bw, c - Vector3.right * bw + Vector3.up * 10f * scale, c + Vector3.right * bw + Vector3.up * 10f * scale, beam);
                    Quad(c + Vector3.forward * bw, c - Vector3.forward * bw, c - Vector3.forward * bw + Vector3.up * 10f * scale, c + Vector3.forward * bw + Vector3.up * 10f * scale, beam);
                    // the "!", facing the camera: a bar wide at the top and narrowing to the bottom, over a dot
                    var h = 1.5f * scale;
                    var w = 0.3f * scale;
                    var baseP = c + Vector3.up * (2.4f * scale + bob);
                    var solid = WithAlpha(col, 1f);
                    var barLow = baseP + Vector3.up * (0.55f * scale);
                    var barHigh = barLow + Vector3.up * h;
                    Quad(barLow + right * (-w * 0.5f), barLow + right * (w * 0.5f), barHigh + right * w, barHigh + right * -w, solid);
                    Quad(baseP + right * (-w * 0.5f), baseP + right * (w * 0.5f), baseP + right * (w * 0.5f) + Vector3.up * (0.4f * scale), baseP + right * (-w * 0.5f) + Vector3.up * (0.4f * scale), solid);
                    Tube(ringAt, Vector3.right, Vector3.forward, g.Radius, 0.06f * scale, ringCol, 2);
                }
            }

        }

        private static Color WithAlpha(Color c, float a) { return new Color(c.r, c.g, c.b, a); }

        private static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {
            var i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }

        private static void DiscFill(Vector3 c, Vector3 u, Vector3 v, float r, Color col)
        {
            const int N = 32;
            for (var i = 0; i < N; i += 2)
            {
                var a0 = i * 2f * Mathf.PI / N;
                var a1 = (i + 1) * 2f * Mathf.PI / N;
                var a2 = (i + 2) * 2f * Mathf.PI / N;
                Quad(c, c + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * r, c + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * r, c + (u * Mathf.Cos(a2) + v * Mathf.Sin(a2)) * r, col);
            }
        }

        /// <summary>A ring of radius r in the plane of u and v with a square-ish cross-section of half-width t (a band across both faces and the rim).</summary>
        private static void Tube(Vector3 c, Vector3 u, Vector3 v, float r, float t, Color col, int half = 0)
        {
            const int N = 48;
            var nrm = Vector3.Cross(u, v);
            for (var i = 0; i < N; i++)
            {
                var a0 = i * 2f * Mathf.PI / N;
                var a1 = (i + 1) * 2f * Mathf.PI / N;
                if (half != 0)
                {
                    // 1 = only the half of the ring away from the eye, 2 = only the near half: the pieces drawn in between (the upright, the "!") then blend in the right order
                    var am = (a0 + a1) * 0.5f;
                    var near = Vector3.Dot(u * Mathf.Cos(am) + v * Mathf.Sin(am), eye - c) > 0f;
                    if (near != (half == 2))
                    {
                        continue;
                    }
                }

                var d0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0);
                var d1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);
                var o0 = c + d0 * (r + t); var o1 = c + d1 * (r + t);
                var i0 = c + d0 * (r - t); var i1 = c + d1 * (r - t);
                Quad(o0 + nrm * t, o1 + nrm * t, i1 + nrm * t, i0 + nrm * t, col);   // the front face
                Quad(o0 - nrm * t, o1 - nrm * t, i1 - nrm * t, i0 - nrm * t, col);   // the back face
                Quad(o0 + nrm * t, o1 + nrm * t, o1 - nrm * t, o0 - nrm * t, col);   // the rim
                Quad(i0 + nrm * t, i1 + nrm * t, i1 - nrm * t, i0 - nrm * t, col);   // the inside
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Spike d of the worksite plan (Documentation/Worksites.md): a staked-out work section drawn as a translucent coloured box standing on the ground. One mesh, one
    /// MeshRenderer, rebuilt every frame (the same way <see cref="GateMarkers"/> draws), local to this player and not networked. <c>tbm stake box [length width]</c> puts one in front of you,
    /// <c>tbm stake grid n</c> a row of n boxes (cost test), <c>tbm stake state 0..3</c> recolours them (staked, working, done, blocked), <c>tbm stake clear</c>, <c>tbm stake stats</c>
    /// the average frame time since the last stats call. A throwaway helper; the real boxes will come from the worksite record.
    /// </summary>
    internal static class StakeBoxes
    {
        private sealed class Box
        {
            public Vector3 Center;     // world position of the middle of the base
            public float Yaw;          // degrees about the vertical
            public float Length, Width, Height;
            public int State;
            public int Nx, Nz;         // cells along the width (x) and length (z)
            public float[] Ground;     // terrain height at each grid corner, (Nx+1) x (Nz+1), refreshed about once a second
            public float NextRefresh;
            public string Key;         // set for boxes a worksite owns (see Put); null for the console's test boxes
        }

        private sealed class Draw : MonoBehaviour
        {
            private void LateUpdate() { Rebuild(); }
        }

        private static readonly List<Box> Boxes = new List<Box>();
        private static readonly List<Vector3> verts = new List<Vector3>();
        private static readonly List<Color> cols = new List<Color>();
        private static readonly List<int> tris = new List<int>();
        private static GameObject drawer;
        private static Mesh mesh;
        private static Material mat;
        public static float WallHeight = 1f;
        /// <summary>The design (finished) level in world y; NaN = none. Drawn as a second, bluer plane over the footprint.</summary>
        public static float Level = float.NaN;
        private const float Cell = 2f;
        private static double frameSum;
        private static int frames;

        private static readonly Color[] Fill =
        {
            new Color(0f, 0.8f, 0f, 0.10f),   // staked
            new Color(1f, 0.75f, 0f, 0.10f),      // being worked
            new Color(0f, 0.15f, 1f, 0.10f),     // done
            new Color(1f, 0f, 0f, 0.10f)      // blocked
        };

        public static string Command(List<string> p)
        {
            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return "No player.";
            }

            var verb = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            switch (verb)
            {
                case "box":
                {
                    float len = 20f, wid = 10f;
                    if (p.Count > 2) float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out len);
                    if (p.Count > 3) float.TryParse(p[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out wid);
                    var fwd = Flat(me.transform.forward);
                    Add(world, me.position + fwd * (len * 0.5f + 3f), Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg, len, wid);
                    return "Staked a " + len + " x " + wid + " m box ahead of you. " + Boxes.Count + " box(es).";
                }
                case "grid":
                {
                    var n = 50;
                    if (p.Count > 2) int.TryParse(p[2], out n);
                    var fwd = Flat(me.transform.forward);
                    var side = new Vector3(fwd.z, 0f, -fwd.x);
                    for (var i = 0; i < n; i++)
                    {
                        Add(world, me.position + fwd * (14f + (i / 10) * 12f) + side * ((i % 10 - 5) * 12f), Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg, 10f, 10f);
                    }

                    return Boxes.Count + " boxes.";
                }
                case "state":
                {
                    var s = 0;
                    if (p.Count > 2) int.TryParse(p[2], out s);
                    foreach (var b in Boxes) b.State = Mathf.Clamp(s, 0, Fill.Length - 1);
                    return "All boxes set to state " + s + ".";
                }
                case "height":
                {
                    float h;
                    if (p.Count > 2 && float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out h))
                    {
                        WallHeight = Mathf.Clamp(h, 0.2f, 20f);
                        foreach (var b in Boxes) b.Height = WallHeight;
                    }

                    return "Wall height " + WallHeight + " m. tbm stake height <0.2-20>";
                }
                case "level":
                {
                    float y;
                    if (p.Count > 2 && p[2] == "off")
                    {
                        Level = float.NaN;
                    }
                    else if (p.Count > 2 && p[2] == "here")
                    {
                        Level = Mathf.Round(me.position.y);
                    }
                    else if (p.Count > 2 && float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y))
                    {
                        Level = y;
                    }

                    return float.IsNaN(Level) ? "No design level. tbm stake level <y>|here|off" : "Design level y = " + Level + " (you stand at " + me.position.y.ToString("0.0") + ").";
                }
                case "clear":
                    Boxes.Clear();
                    return "Cleared.";
                case "stats":
                {
                    var avg = frames > 0 ? frameSum / frames * 1000.0 : 0.0;
                    var msg = Boxes.Count + " boxes, " + verts.Count + " vertices, average frame " + avg.ToString("0.00") + " ms over " + frames + " frames (" + (avg > 0 ? (1000.0 / avg).ToString("0") : "?") + " fps).";
                    frameSum = 0;
                    frames = 0;
                    Tbm.Log.Out("stake stats: " + msg);
                    return msg;
                }
            }

            return "tbm stake box [length width] | grid n | height h | level y|here|off | state 0..3 | clear | stats. " + Boxes.Count + " boxes.";
        }

        /// <summary>Stakes (or updates) the box a worksite section owns, by key. Centre is the middle of the footprint (y is taken from the ground), yaw the heading in degrees, state 0 to 3.</summary>
        internal static void Put(string key, Vector3 centre, float yaw, float len, float wid, int state)
        {
            var world = GameManager.Instance.World;
            foreach (var b in Boxes)
            {
                if (b.Key == key)
                {
                    b.Center = new Vector3(centre.x, world.GetHeightAt(centre.x, centre.z), centre.z);
                    b.Yaw = yaw;
                    b.State = Mathf.Clamp(state, 0, Fill.Length - 1);
                    return;
                }
            }

            Add(world, centre, yaw, len, wid);
            var added = Boxes[Boxes.Count - 1];
            added.Key = key;
            added.State = Mathf.Clamp(state, 0, Fill.Length - 1);
        }

        /// <summary>Removes the box with this key, if there is one.</summary>
        internal static void Remove(string key)
        {
            Boxes.RemoveAll(b => b.Key == key);
        }

        /// <summary>Removes every box whose key starts with the prefix.</summary>
        internal static void RemoveKeys(string prefix)
        {
            Boxes.RemoveAll(b => b.Key != null && b.Key.StartsWith(prefix));
        }

        /// <summary>Hits credited per box by the intercept test (box index to count).</summary>
        public static readonly Dictionary<int, int> Credit = new Dictionary<int, int>();

        /// <summary>Stakes a box at a world position (test helper).</summary>
        internal static void AddAt(Vector3 at, float yaw, float len, float wid)
        {
            Add(GameManager.Instance.World, at, yaw, len, wid);
        }

        /// <summary>Index of the first box whose footprint holds this world position (horizontal test only), or -1.</summary>
        public static int Inside(Vector3 world)
        {
            for (var i = 0; i < Boxes.Count; i++)
            {
                var b = Boxes[i];
                var d = Quaternion.Inverse(Quaternion.Euler(0f, b.Yaw, 0f)) * (world - b.Center);
                if (Mathf.Abs(d.x) <= b.Width * 0.5f && Mathf.Abs(d.z) <= b.Length * 0.5f)
                {
                    return i;
                }
            }

            return -1;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-4f ? Vector3.forward : v.normalized;
        }

        private static void Add(World world, Vector3 at, float yaw, float len, float wid)
        {
            at.y = world.GetHeightAt(at.x, at.z);
            Boxes.Add(new Box { Center = at, Yaw = yaw, Length = len, Width = wid, Height = WallHeight, Nx = Mathf.Max(1, Mathf.CeilToInt(wid / Cell)), Nz = Mathf.Max(1, Mathf.CeilToInt(len / Cell)) });
            EnsureDrawer();
        }

        private static void EnsureDrawer()
        {
            if (drawer == null)
            {
                drawer = new GameObject("TbmStakes");
                drawer.AddComponent<Draw>();
                mesh = new Mesh { name = "TbmStakes" };
                mesh.MarkDynamic();
                drawer.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = drawer.AddComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                Object.DontDestroyOnLoad(drawer);
                var shader = Shader.Find("Hidden/Internal-Colored");
                mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
                r.sharedMaterial = mat;
            }
        }

        private static void Rebuild()
        {
            frameSum += Time.unscaledDeltaTime;
            frames++;
            if (mesh == null)
            {
                return;
            }

            verts.Clear();
            cols.Clear();
            tris.Clear();
            var origin = Origin.position;
            foreach (var b in Boxes)
            {
                Build(b, origin);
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

        private static float Ground(Box b, int ix, int iz)
        {
            return b.Ground[iz * (b.Nx + 1) + ix];
        }

        private static void Refresh(Box b)
        {
            var world = GameManager.Instance.World;
            var q = Quaternion.Euler(0f, b.Yaw, 0f);
            if (b.Ground == null)
            {
                b.Ground = new float[(b.Nx + 1) * (b.Nz + 1)];
            }

            for (var iz = 0; iz <= b.Nz; iz++)
            {
                for (var ix = 0; ix <= b.Nx; ix++)
                {
                    var w = b.Center + q * new Vector3((ix / (float)b.Nx - 0.5f) * b.Width, 0f, (iz / (float)b.Nz - 0.5f) * b.Length);
                    b.Ground[iz * (b.Nx + 1) + ix] = world.GetHeightAt(w.x, w.z);
                }
            }

            b.NextRefresh = Time.unscaledTime + 1f;
        }

        /// <summary>The box lies on the ground: a skin that follows the terrain cell by cell, a skirt up the edge and a ribbon along its top, posts at the corners; plus a flat design plane if a level is set.</summary>
        private static void Build(Box b, Vector3 origin)
        {
            if (b.Ground == null || Time.unscaledTime >= b.NextRefresh)
            {
                Refresh(b);
            }

            var q = Quaternion.Euler(0f, b.Yaw, 0f);
            var o = b.Center - origin;
            var fill = Fill[b.State];
            var edge = new Color(fill.r, fill.g, fill.b, 0.8f);
            Vector3 P(int ix, int iz, float up)
            {
                return o + q * new Vector3((ix / (float)b.Nx - 0.5f) * b.Width, 0f, (iz / (float)b.Nz - 0.5f) * b.Length) + Vector3.up * (Ground(b, ix, iz) - b.Center.y + up);
            }

            for (var iz = 0; iz < b.Nz; iz++)
            {
                for (var ix = 0; ix < b.Nx; ix++)
                {
                    Quad(P(ix, iz, 0.12f), P(ix + 1, iz, 0.12f), P(ix + 1, iz + 1, 0.12f), P(ix, iz + 1, 0.12f), fill);
                }
            }

            for (var ix = 0; ix < b.Nx; ix++)
            {
                Wall(P(ix, 0, 0.12f), P(ix + 1, 0, 0.12f), b.Height, fill, edge);
                Wall(P(ix + 1, b.Nz, 0.12f), P(ix, b.Nz, 0.12f), b.Height, fill, edge);
            }

            for (var iz = 0; iz < b.Nz; iz++)
            {
                Wall(P(b.Nx, iz, 0.12f), P(b.Nx, iz + 1, 0.12f), b.Height, fill, edge);
                Wall(P(0, iz + 1, 0.12f), P(0, iz, 0.12f), b.Height, fill, edge);
            }

            Strip(P(0, 0, 0.12f), P(0, 0, b.Height), edge);
            Strip(P(b.Nx, 0, 0.12f), P(b.Nx, 0, b.Height), edge);
            Strip(P(b.Nx, b.Nz, 0.12f), P(b.Nx, b.Nz, b.Height), edge);
            Strip(P(0, b.Nz, 0.12f), P(0, b.Nz, b.Height), edge);

            if (!float.IsNaN(Level))
            {
                var lv = new Color(0f, 0.15f, 1f, 0.14f);
                var le = new Color(0f, 0.15f, 1f, 0.9f);
                Vector3 L(int ix, int iz) { return o + q * new Vector3((ix / (float)b.Nx - 0.5f) * b.Width, 0f, (iz / (float)b.Nz - 0.5f) * b.Length) + Vector3.up * (Level - b.Center.y); }
                Quad(L(0, 0), L(b.Nx, 0), L(b.Nx, b.Nz), L(0, b.Nz), lv);
                Strip(L(0, 0), L(b.Nx, 0), le); Strip(L(b.Nx, 0), L(b.Nx, b.Nz), le); Strip(L(b.Nx, b.Nz), L(0, b.Nz), le); Strip(L(0, b.Nz), L(0, 0), le);
            }
        }

        /// <summary>One cell of skirt: a quad of the given height standing on the edge a to b, with a ribbon along its top.</summary>
        private static void Wall(Vector3 a, Vector3 b, float height, Color fill, Color edge)
        {
            var up = Vector3.up * height;
            Quad(a, b, b + up, a + up, fill);
            Strip(a + up, b + up, edge);
            Strip(a, b, edge);
        }

        /// <summary>A thin ribbon along an edge, 0.12 m wide, turned toward the eye so it has width from any side.</summary>
        private static void Strip(Vector3 from, Vector3 to, Color col)
        {
            var cam = Camera.main;
            var eye = cam != null ? cam.transform.position : Vector3.zero;
            var dir = to - from;
            var side = Vector3.Cross(dir, eye - (from + to) * 0.5f);
            side = side.sqrMagnitude < 1e-6f ? Vector3.up * 0.06f : side.normalized * 0.06f;
            Quad(from - side, from + side, to + side, to - side, col);
        }

        private static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {
            var i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }
    }
}

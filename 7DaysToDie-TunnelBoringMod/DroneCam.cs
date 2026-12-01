using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Prototype: a second camera on the drone renders into a RenderTexture, drawn as a picture-in-picture in the corner of the screen (IMGUI, for the test). The same texture is what a
    /// tablet screen would show later (an XUi texture or a quad in front of the player). The player's body and camera are untouched.
    /// </summary>
    public class DroneCam : MonoBehaviour
    {
        private const int Width = 512, Height = 288;

        private static DroneCam instance;
        private Camera cam;
        private RenderTexture target;
        private EntityDrone drone;
        private float nextLog;
        private ChunkManager.ChunkObserver view;
        private bool occlusionWas, occlusionSet;
        private const int ViewChunks = 5; // chunks either way of the drone that are drawn (meshes cost: raise to see further)

        public static bool Active { get { return instance != null; } }

        public static string Show(EntityPlayerLocal who)
        {
            Hide();
            var d = DroneLane.Nearest(who);
            if (d == null)
            {
                return "No drone of yours in the world.";
            }

            var main = Camera.main;
            if (main == null)
            {
                return "No main camera to copy the view settings from.";
            }

            var go = new GameObject("TbmDroneCam");
            var c = go.AddComponent<DroneCam>();
            c.drone = d;
            c.target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            c.target.name = "TbmDroneCam";
            var camGo = new GameObject("TbmDroneCam|Camera");
            // not a child of the drone: its transform was found a fixed 130 m or so from where the drone is (the game moves its scene origin, and the drone's position is what is true), so the
            // camera is put at the drone's world position, less the origin, every frame
            camGo.transform.position = d.position - Origin.position;
            c.cam = camGo.AddComponent<Camera>();
            c.cam.CopyFrom(main);
            c.cam.targetTexture = c.target;
            c.cam.depth = main.depth - 10f;
            c.cam.rect = new Rect(0, 0, 1, 1);
            c.cam.nearClipPlane = 0.02f; // the eye is a hair behind the camera: nothing of the drone is near enough to show
            c.cam.enabled = true;

            // the first person arms, held item and body hang under the player's own camera on the HoldingItem layer: left out, the drone sees the world and not a copy of the player's view
            var held = LayerMask.NameToLayer("HoldingItem");
            if (held >= 0)
            {
                c.cam.cullingMask &= ~(1 << held);
            }

            // the game's occlusion culling is worked out from the player's own view and switches the renderers of chunks (and props, such as a camp's blocks) off for every camera when they
            // are hidden from it, which left holes in the picture: forced visible while the drone cam is on (the game's own "occlusion toggleVisible"); costs frame rate
            var occlusion = OcclusionManager.Instance;
            if (occlusion != null)
            {
                c.occlusionWas = occlusion.forceAllVisible;
                occlusion.forceAllVisible = true;
                c.occlusionSet = true;
            }

            c.FindEye(d);
            // chunks get their meshes (what a camera draws) only round an observer that builds them: the survey's observer loads the voxels and builds no mesh, which left holes in the picture
            c.view = GameManager.Instance.AddChunkObserver(d.position, true, ViewChunks, -1);
            instance = c;
            Log.Out($"[{TunnelBoringModApi.ModId}] Drone cam on drone {d.entityId}: {Width}x{Height}, culling mask {c.cam.cullingMask}, fov {c.cam.fieldOfView}, clear {c.cam.clearFlags}, far {c.cam.farClipPlane}");
            return null;
        }

        public static void Hide()
        {
            var me = instance;
            if (me == null)
            {
                return;
            }

            instance = null; // first: whatever fails below must not be tried again every frame (a world that is closing has no chunk manager to give the observer back to)
            try
            {
                if (me.view != null && GameManager.Instance != null && GameManager.Instance.World != null)
                {
                    GameManager.Instance.RemoveChunkObserver(me.view);
                }
            }
            catch (System.Exception e)
            {
                Log.Out($"[{TunnelBoringModApi.ModId}] Drone cam: the chunk observer was not given back ({e.GetType().Name}); the world is probably closing");
            }

            me.view = null;
            try
            {
                var occlusion = OcclusionManager.Instance;
                if (occlusion != null && me.occlusionSet)
                {
                    occlusion.forceAllVisible = me.occlusionWas;
                }
            }
            catch (System.Exception)
            {
            }

            if (me.cam != null)
            {
                Destroy(me.cam.gameObject);
            }

            if (me.target != null)
            {
                me.target.Release();
            }

            if (me.mapTex != null)
            {
                Destroy(me.mapTex);
            }

            Destroy(me.gameObject);
        }

        // ---- the minimap: the map the player has uncovered (the game's own map colours), centred on the drone, north up, with the survey's lanes and the drone and the player on it ----
        private const int MapSize = 256;   // blocks across, one pixel each
        public static bool ShowMap = true;
        private Texture2D mapTex;
        private Color32[] mapPixels;
        private float nextMap;

        private void RedrawMap()
        {
            var world = GameManager.Instance.World;
            var me = world.GetPrimaryPlayer();
            var db = me != null && me.ChunkObserver != null ? me.ChunkObserver.mapDatabase : null;
            if (mapTex == null)
            {
                mapTex = new Texture2D(MapSize, MapSize, TextureFormat.RGBA32, false);
                mapTex.filterMode = FilterMode.Point;
                mapPixels = new Color32[MapSize * MapSize];
            }

            var dark = new Color32(18, 18, 22, 255);
            for (var i = 0; i < mapPixels.Length; i++)
            {
                mapPixels[i] = dark;
            }

            int ox = (int)drone.position.x - MapSize / 2, oz = (int)drone.position.z - MapSize / 2; // the world block at pixel (0, 0)
            if (db != null)
            {
                for (int cx = ox >> 4; cx <= (ox + MapSize) >> 4; cx++)
                {
                    for (int cz = oz >> 4; cz <= (oz + MapSize) >> 4; cz++)
                    {
                        var key = WorldChunkCache.MakeChunkKey(cx, cz);
                        if (!db.Contains(key))
                        {
                            continue;
                        }

                        var colours = db.GetMapColors(key);
                        if (colours == null)
                        {
                            continue;
                        }

                        var done = Survey.Has && Survey.Covered.Contains(((long)cx << 32) ^ (uint)cz);
                        for (var k = 0; k < 256; k++)
                        {
                            int px = cx * 16 + (k % 16) - ox, pz = cz * 16 + (k / 16) - oz;
                            if (px < 0 || pz < 0 || px >= MapSize || pz >= MapSize)
                            {
                                continue;
                            }

                            var c = Utils.FromColor5To32(colours[k]);
                            if (done)
                            {
                                c = new Color32((byte)(c.r * 0.6f), (byte)(c.g * 0.6f + 70f), (byte)(c.b * 0.6f), 255); // surveyed ground is tinted green
                            }

                            mapPixels[pz * MapSize + px] = c;
                        }
                    }
                }
            }

            // the survey's lane path near the flight (the lanes are what the drone flies; the box is outlined by the covered tint)
            if (Survey.Has && Survey.PathLength > 0 && SurveyFlight.Flying)
            {
                var here = SurveyFlight.Along;
                for (var a = System.Math.Max(0.0, here - 160); a < System.Math.Min(Survey.PathLength, here + 160); a += 2)
                {
                    double x, z;
                    Survey.PathPoint(a, out x, out z);
                    Dot((int)x - ox, (int)z - oz, a < here ? new Color32(80, 220, 255, 255) : new Color32(255, 220, 60, 255), 1);
                }
            }

            if (me != null)
            {
                Dot((int)me.position.x - ox, (int)me.position.z - oz, new Color32(255, 60, 60, 255), 3);
            }

            Dot(MapSize / 2, MapSize / 2, new Color32(255, 255, 255, 255), 4);
            Dot(MapSize / 2 + Mathf.RoundToInt(Mathf.Sin(yaw * Mathf.Deg2Rad) * 8f), MapSize / 2 + Mathf.RoundToInt(Mathf.Cos(yaw * Mathf.Deg2Rad) * 8f), new Color32(0, 200, 255, 255), 2);
            mapTex.SetPixels32(mapPixels);
            mapTex.Apply(false);
        }

        private void Dot(int x, int z, Color32 c, int r)
        {
            for (var i = -r; i <= r; i++)
            {
                for (var j = -r; j <= r; j++)
                {
                    int px = x + i, pz = z + j;
                    if (px >= 0 && pz >= 0 && px < MapSize && pz < MapSize)
                    {
                        mapPixels[pz * MapSize + px] = c;
                    }
                }
            }
        }

        private Vector3 eye = new Vector3(0f, -0.2f, 0.3f); // the eye, in the drone's own frame (the body's forward is z)

        /// <summary>
        /// The eye is the drone's Head part (the game takes the eye height from it): the camera goes at its middle (its x and y), at the front of the head's meshes, a hair in front so none of
        /// the eye is in the picture. The numbers are logged so they can be checked.
        /// </summary>
        private void FindEye(EntityDrone d)
        {
            var head = d.transform.FindInChilds("Head");
            if (head == null)
            {
                Log.Out($"[{TunnelBoringModApi.ModId}] Drone cam: no Head part on the drone; the camera stays at the nose");
                return;
            }

            var inv = d.transform;
            var local = inv.InverseTransformPoint(head.position);
            var front = float.MinValue;
            var any = false;
            Bounds box = new Bounds();
            foreach (var r in head.GetComponentsInChildren<Renderer>())
            {
                var b = r.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var lc = inv.InverseTransformPoint(corner);
                    front = Mathf.Max(front, lc.z);
                    if (!any) { box = new Bounds(lc, Vector3.zero); any = true; } else { box.Encapsulate(lc); }
                }

                Log.Out($"[{TunnelBoringModApi.ModId}] Drone cam: head renderer {r.name}, size {r.bounds.size}, in the drone's frame centre {inv.InverseTransformPoint(r.bounds.center)}");
            }

            eye = new Vector3(local.x, local.y, any ? front + 0.03f : local.z + 0.2f);
            eye = Vector3.Scale(eye, d.transform.lossyScale); // local units to metres
            Log.Out($"[{TunnelBoringModApi.ModId}] Drone cam: Head at {local} in the drone's frame, its meshes span {(any ? box.min.ToString() + " to " + box.max.ToString() : "none")}; the camera is put at {eye}, scale {d.transform.lossyScale}");
        }

        private readonly System.Collections.Generic.List<Renderer> hidden = new System.Collections.Generic.List<Renderer>();
        private float nextList;

        private void OnEnable()
        {
            Camera.onPreCull += HideDrone;
            Camera.onPostRender += ShowDrone;
        }

        private void OnDisable()
        {
            Camera.onPreCull -= HideDrone;
            Camera.onPostRender -= ShowDrone;
            ShowDrone(cam);
        }

        /// <summary>The drone's own meshes are switched off for the length of this camera's render only (the camera is at the eye, and the mesh bobs about it as the drone hovers).</summary>
        private void HideDrone(Camera c)
        {
            if (c != cam || drone == null)
            {
                return;
            }

            if (Time.time >= nextList)
            {
                nextList = Time.time + 2f; // mods fitted or taken off change what is on it
                ShowDrone(c);
                hidden.Clear();
                foreach (var r in drone.transform.GetComponentsInChildren<Renderer>())
                {
                    hidden.Add(r);
                }
            }

            foreach (var r in hidden)
            {
                if (r != null)
                {
                    r.forceRenderingOff = true;
                }
            }
        }

        private void ShowDrone(Camera c)
        {
            if (c != cam)
            {
                return;
            }

            foreach (var r in hidden)
            {
                if (r != null)
                {
                    r.forceRenderingOff = false;
                }
            }
        }

        /// <summary>How many of the chunks within the observer's reach are loaded and how many of those have meshes (displayed), and how many are within 2 of the drone.</summary>
        private string Meshes()
        {
            var world = GameManager.Instance.World;
            int cx = World.toChunkXZ((int)drone.position.x), cz = World.toChunkXZ((int)drone.position.z);
            int loaded = 0, shown = 0, nearLoaded = 0, nearShown = 0;
            for (var i = -ViewChunks; i <= ViewChunks; i++)
            {
                for (var j = -ViewChunks; j <= ViewChunks; j++)
                {
                    var chunk = world.GetChunkSync(cx + i, cz + j) as Chunk;
                    if (chunk == null)
                    {
                        continue;
                    }

                    loaded++;
                    shown += chunk.IsDisplayed ? 1 : 0;
                    if (Mathf.Abs(i) <= 2 && Mathf.Abs(j) <= 2)
                    {
                        nearLoaded++;
                        nearShown += chunk.IsDisplayed ? 1 : 0;
                    }
                }
            }

            return $"chunks within {ViewChunks}: {loaded} loaded of {(2 * ViewChunks + 1) * (2 * ViewChunks + 1)}, {shown} with meshes; within 2: {nearLoaded} loaded, {nearShown} with meshes";
        }

        private const float Pitch = 25f;    // looking this far down
        private Vector3 last;
        private Vector3 flat;               // the horizontal speed, smoothed
        private float yaw = float.NaN;
        private float yawSpeed;

        /// <summary>
        /// The camera looks the way the drone is going, not the way its body points: the game turns the body slowly (not at all when the target is straight behind it), so on a lane turn the
        /// body lags and the camera on it looked to the side. At rest it keeps the last heading (the first is the body's own).
        /// </summary>
        private void LateUpdate()
        {
            if (drone == null || cam == null)
            {
                return;
            }

            var pos = drone.position;
            if (float.IsNaN(yaw))
            {
                yaw = drone.transform.eulerAngles.y;
                last = pos;
            }

            var v = (pos - last) / Mathf.Max(Time.deltaTime, 0.001f);
            last = pos;
            v.y = 0f;
            flat = Vector3.Lerp(flat, v, Mathf.Clamp01(Time.deltaTime * 4f));
            if (flat.magnitude > 1.5f)
            {
                var want = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                yaw = Mathf.SmoothDampAngle(yaw, want, ref yawSpeed, 0.35f);
            }

            var look = Quaternion.Euler(Pitch, yaw, 0f);
            cam.transform.SetPositionAndRotation(pos - Origin.position + Quaternion.Euler(0f, yaw, 0f) * eye, look);
        }

        private void Update()
        {
            if (drone == null || drone.IsDead() || GameManager.Instance.World == null)
            {
                Hide();
                return;
            }

            if (view != null)
            {
                view.SetPosition(drone.position);
            }

            if (ShowMap && Time.time >= nextMap)
            {
                nextMap = Time.time + 0.5f;
                RedrawMap();
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 3f;
                Log.Out($"[{TunnelBoringModApi.ModId}] Drone cam: drone at {drone.position}, camera at {cam.transform.position + Origin.position} (world), facing {cam.transform.forward}, FPS {1f / Time.smoothDeltaTime:0}, {Meshes()}");
            }
        }

        private const string PosKey = "TunnelBoringMod.DroneCam";
        private const float Bar = 20f;
        private Vector2 where = new Vector2(float.NaN, 0f);
        private bool dragging;
        private Vector2 grab;

        private void OnGUI()
        {
            if (target == null)
            {
                return;
            }

            var w = Width * 0.75f;
            var h = Height * 0.75f;
            if (float.IsNaN(where.x))
            {
                where = new Vector2(PlayerPrefs.GetFloat(PosKey + ".x", Screen.width - w - 12f), PlayerPrefs.GetFloat(PosKey + ".y", 12f));
            }

            where.x = Mathf.Clamp(where.x, 0f, Mathf.Max(0f, Screen.width - w));
            where.y = Mathf.Clamp(where.y, 0f, Mathf.Max(0f, Screen.height - h - Bar - (ShowMap ? w + 4f : 0f)));

            // the title bar is the drag border: drag it to move the window; the place is kept for next time
            var bar = new Rect(where.x, where.y, w, Bar);
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && bar.Contains(e.mousePosition))
            {
                dragging = true;
                grab = e.mousePosition - where;
                e.Use();
            }
            else if (dragging && e.type == EventType.MouseDrag)
            {
                where = e.mousePosition - grab;
                e.Use();
            }
            else if (dragging && e.type == EventType.MouseUp)
            {
                dragging = false;
                PlayerPrefs.SetFloat(PosKey + ".x", where.x);
                PlayerPrefs.SetFloat(PosKey + ".y", where.y);
                PlayerPrefs.Save();
                e.Use();
            }

            GUI.DrawTexture(bar, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0f, new Color(0.1f, 0.1f, 0.1f, 0.85f), 0f, 0f);
            GUI.Label(new Rect(bar.x + 4f, bar.y + 1f, bar.width, Bar), "DRONE " + drone.entityId + "   (drag here)");
            GUI.DrawTexture(new Rect(where.x, where.y + Bar, w, h), target, ScaleMode.StretchToFill, false);
            if (ShowMap && mapTex != null)
            {
                var m = new Rect(where.x, where.y + Bar + h + 4f, w, w); // square, under the picture, as wide
                GUI.DrawTexture(m, mapTex, ScaleMode.StretchToFill, false);
                GUI.Label(new Rect(m.x + 4f, m.y + 2f, 120f, 20f), "N");
            }
        }
    }
}

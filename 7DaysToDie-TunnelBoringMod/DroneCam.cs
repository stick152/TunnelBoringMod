using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Prototype: a second camera on the drone renders into a RenderTexture, drawn as a picture-in-picture in the corner of the screen (IMGUI, for the test). The same texture is what a
    /// laptop screen would show later (an XUi texture or a quad in front of the player). The player's body and camera are untouched.
    /// </summary>
    public class DroneCam : MonoBehaviour
    {
        /// <summary>The picture's width in pixels (the Picture size setting; the height is 9/16 of it). Changed while the view is open, the render texture is made again.</summary>
        public static int PictureWidth = 512;
        private static int Width { get { return PictureWidth; } }
        private static int Height { get { return PictureWidth * 9 / 16; } }

        private static DroneCam instance;
        private Camera cam;
        private RenderTexture target;
        private EntityDrone drone;
        private float nextLog;
        /// <summary>Metres behind the drone in third person (the + and - in the view's heading, or Follow distance in Settings).</summary>
        public static float FollowDistance = 1.8f;
        public static bool ThirdPerson;                 // the view is from behind the drone, not from its eye
        public static KeyCode Key = KeyCode.F7;         // opens and closes the drone view (tbm drone key <name>)
        private bool closeRequested;
        private ChunkManager.ChunkObserver view;
        private bool occlusionWas, occlusionSet;
        /// <summary>Chunks either way of the drone that are drawn (the View distance setting, 2 to 8; meshes cost: raise to see further). Changed while the view is open, the observer is made again at the new size.</summary>
        public static int ViewChunks = 5;
        private int viewDim;

        public static bool Active { get { return instance != null; } }

        /// <summary>The drone's picture and the minimap, for the laptop's drone app to show (null when the view is closed or the map is off).</summary>
        public static Texture PictureTexture { get { return instance != null ? instance.target : null; } }
        public static Texture MapTexture { get { return instance != null && ShowMap ? instance.mapTex : null; } }
        public static int DroneId { get { return instance != null && instance.drone != null ? instance.drone.entityId : 0; } }

        /// <summary>The old floating drone window (drawn with IMGUI over the game). Off: the view is a laptop app now, and the window kept coming back when a map closed the laptop. Set true to bring it back.</summary>
        public const bool FloatingWindow = false;
        private static int laptopFrame = -10;
        /// <summary>The laptop calls this every frame while its drone app shows the picture; the floating window then keeps out of the way.</summary>
        public static void LaptopShows()
        {
            laptopFrame = Time.frameCount;
        }

        public static void Follow(int direction)
        {
            FollowDistance = direction > 0 ? Mathf.Min(MaxFollow, FollowDistance + 0.5f) : Mathf.Max(MinFollow, FollowDistance - 0.5f);
        }

        public static void Zoom(int direction)
        {
            MapBlocks = direction > 0 ? Mathf.Max(MinBlocks, MapBlocks / 2) : Mathf.Min(MaxBlocks, MapBlocks * 2);
            if (instance != null)
            {
                instance.nextMap = 0f;
            }
        }

        /// <summary>The key (or the map menu): opens the drone view when it is closed, closes it when open.</summary>
        public static string Toggle(EntityPlayerLocal who)
        {
            if (Active)
            {
                Hide();
                return null;
            }

            return Show(who);
        }

        /// <summary>Every frame: the key that opens and closes the drone view (not while typing).</summary>
        public static void KeyTick()
        {
            if (!Input.GetKeyDown(Key) || GameManager.Instance == null || GameManager.Instance.World == null)
            {
                return;
            }

            var me = GameManager.Instance.World.GetPrimaryPlayer();
            var ui = me != null ? LocalPlayerUI.GetUIForPlayer(me) : null;
            if (ui == null || ui.windowManager.IsInputActive())
            {
                return;
            }

            var said = Toggle(me);
            if (said != null)
            {
                GameManager.ShowTooltip(me, said);
            }
        }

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
            c.viewDim = ViewChunks;
            c.view = GameManager.Instance.AddChunkObserver(d.position, true, c.viewDim, -1);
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

        public static int MapBlocks = 256;     // blocks across the minimap: 64 to 1024 (zoom), always MapSize pixels
        private const int MinBlocks = 64, MaxBlocks = 1024;
        public const float MinFollow = 0.5f, MaxFollow = 8f;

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

            var scale = MapBlocks / (float)MapSize;          // blocks per pixel
            var dark = new Color32(18, 18, 22, 255);
            var ox = drone.position.x - MapBlocks / 2f;      // the world block at pixel (0, 0)
            var oz = drone.position.z - MapBlocks / 2f;
            var cacheKey = long.MinValue;
            ushort[] colours = null;
            var done = false;
            for (var pz = 0; pz < MapSize; pz++)
            {
                for (var px = 0; px < MapSize; px++)
                {
                    int wx = Mathf.FloorToInt(ox + px * scale), wz = Mathf.FloorToInt(oz + pz * scale);
                    int cx = wx >> 4, cz = wz >> 4;
                    var key = WorldChunkCache.MakeChunkKey(cx, cz);
                    if (key != cacheKey)
                    {
                        cacheKey = key;
                        colours = db != null && db.Contains(key) ? db.GetMapColors(key) : null;
                        done = colours != null && Survey.Has && Survey.Covered.Contains(((long)cx << 32) ^ (uint)cz);
                    }

                    if (colours == null)
                    {
                        mapPixels[pz * MapSize + px] = dark;
                        continue;
                    }

                    var c = Utils.FromColor5To32(colours[(wz & 15) * 16 + (wx & 15)]);
                    if (done)
                    {
                        c = new Color32((byte)(c.r * 0.6f), (byte)(c.g * 0.6f + 70f), (byte)(c.b * 0.6f), 255); // surveyed ground is tinted green
                    }

                    mapPixels[pz * MapSize + px] = c;
                }
            }

            // the survey's lane path near the flight
            if (Survey.Has && Survey.PathLength > 0 && SurveyFlight.Flying)
            {
                var here = SurveyFlight.Along;
                var reach = MapBlocks * 0.6;
                var step = System.Math.Max(2.0, scale * 1.5);
                for (var a = System.Math.Max(0.0, here - reach); a < System.Math.Min(Survey.PathLength, here + reach); a += step)
                {
                    double x, z;
                    Survey.PathPoint(a, out x, out z);
                    Dot(Mathf.RoundToInt((float)(x - ox) / scale), Mathf.RoundToInt((float)(z - oz) / scale), a < here ? new Color32(80, 220, 255, 255) : new Color32(255, 220, 60, 255), 1);
                }
            }

            if (me != null)
            {
                Dot(Mathf.RoundToInt((me.position.x - ox) / scale), Mathf.RoundToInt((me.position.z - oz) / scale), new Color32(255, 60, 60, 255), 3);
            }

            Dot(MapSize / 2, MapSize / 2, new Color32(255, 255, 255, 255), 4);
            Dot(MapSize / 2 + Mathf.RoundToInt(Mathf.Sin(yaw * Mathf.Deg2Rad) * 10f), MapSize / 2 + Mathf.RoundToInt(Mathf.Cos(yaw * Mathf.Deg2Rad) * 10f), new Color32(0, 200, 255, 255), 2);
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
        private readonly System.Collections.Generic.List<Renderer> body = new System.Collections.Generic.List<Renderer>();
        private float nextBody;
        private string bodyState = "";

        /// <summary>Third person: the drone's meshes have been seen to vanish once it is out of the player's sight. Keep them on, and log what they were (once per change) to find who turns them off.</summary>
        private void KeepBodyOn(Vector3 real, Vector3 drawn)
        {
            if (Time.time >= nextBody)
            {
                nextBody = Time.time + 1f;
                body.Clear();
                body.AddRange(drone.transform.GetComponentsInChildren<Renderer>(true));
            }

            // The game fades a creature's model out when it is more than 90 m from the player (EntityAlive.VisiblityCheck), which is the vanishing drone: hold it fully visible while we look at it.
            if (drone.renderFadeTarget != drone.renderFadeMax)
            {
                drone.renderFadeTarget = drone.renderFadeMax;
            }

            if (drone.emodel != null && !drone.emodel.visible)
            {
                drone.renderFade = drone.renderFadeMax;
                drone.emodel.SetFade(drone.renderFadeMax);
                drone.emodel.SetVisible(true);
            }

            int disabled = 0, forced = 0, hiddenByLod = 0;
            foreach (var r in body)
            {
                if (r == null)
                {
                    continue;
                }

                if (!r.enabled) { disabled++; r.enabled = true; }
                if (r.forceRenderingOff) { forced++; r.forceRenderingOff = false; }
                if (!r.isVisible) { hiddenByLod++; }
            }

            var model = drone.emodel != null ? drone.emodel.GetModelTransform() : null;
            var lod = model != null ? model.GetComponentInChildren<LODGroup>(true) : null;
            var state = $"{body.Count} renderers, {disabled} were disabled, {forced} forced off, {hiddenByLod} not drawn by any camera; model visible {(drone.emodel != null && drone.emodel.visible)}; object active {drone.gameObject.activeInHierarchy}; drawn {((drawn - real).magnitude < 3f ? "at" : "away from")} its position; LOD group {(lod == null ? "none" : "enabled " + lod.enabled + ", fade " + lod.fadeMode)}";
            if (state != bodyState)
            {
                bodyState = state;
                Log.Out($"[{TunnelBoringModApi.ModId}] Drone third person: {state}");
            }
        }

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
            if (c != cam || drone == null || ThirdPerson)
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
        private Vector3 followPos;
        private Vector3 followVel;
        private bool followSet;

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

            if (ThirdPerson)
            {
                // behind and above the drone: follows what is drawn (its transform) when that agrees with its position, eased so its bobbing does not shake the view
                var real = pos - Origin.position;
                var drawn = drone.transform.position;
                var target = (drawn - real).magnitude < 3f ? drawn : real;
                KeepBodyOn(real, drawn);
                var behind = Quaternion.Euler(0f, yaw, 0f);
                var want3 = target - behind * Vector3.forward * FollowDistance + Vector3.up * 0.8f;
                if (!followSet || (want3 - followPos).magnitude > 20f)
                {
                    followPos = want3;
                    followSet = true;
                }

                followPos = Vector3.SmoothDamp(followPos, want3, ref followVel, 0.2f);
                cam.transform.SetPositionAndRotation(followPos, Quaternion.LookRotation(target + Vector3.up * 0.3f - followPos));
            }
            else
            {
                var look = Quaternion.Euler(Pitch, yaw, 0f);
                cam.transform.SetPositionAndRotation(pos - Origin.position + Quaternion.Euler(0f, yaw, 0f) * eye, look);
            }
        }

        private void Update()
        {
            if (closeRequested)
            {
                Hide();
                return;
            }

            if (drone == null || drone.IsDead() || GameManager.Instance.World == null)
            {
                Hide();
                return;
            }

            if (target != null && (target.width != Width || target.height != Height))
            {
                var old = target;
                target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
                target.name = "TbmDroneCam";
                cam.targetTexture = target;
                old.Release();
            }

            if (view != null && viewDim != ViewChunks)
            {
                // the setting was changed: the observer's size is fixed when it is made, so it is given back and made again
                GameManager.Instance.RemoveChunkObserver(view);
                viewDim = ViewChunks;
                view = GameManager.Instance.AddChunkObserver(drone.position, true, viewDim, -1);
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
            if (!FloatingWindow || target == null || Time.frameCount - laptopFrame <= 2)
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
            where.y = Mathf.Clamp(where.y, 0f, Mathf.Max(0f, Screen.height - h - Bar - (ShowMap ? w + 4f + Bar : 0f)));

            // the title bar is the drag border: drag it to move the window; the place is kept for next time
            var bar = new Rect(where.x, where.y, w, Bar);
            var icons = new Rect(bar.xMax - 5 * 30f, bar.y, 5 * 30f, Bar);
            var mapBar = new Rect(where.x, where.y + Bar + h + 4f, w, Bar); // the minimap's own header, with its zoom
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && bar.Contains(e.mousePosition) && !icons.Contains(e.mousePosition))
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
            GUI.Label(new Rect(bar.x + 4f, bar.y + 1f, bar.width - icons.width, Bar), "DRONE " + drone.entityId + "   (drag here)   follow " + FollowDistance.ToString("0.0") + " m");
            var small = new GUIStyle(GUI.skin.button) { fontSize = 11, padding = new RectOffset(0, 0, 0, 0) };
            if (GUI.Button(new Rect(icons.x + 2f, icons.y + 1f, 28f, Bar - 2f), ThirdPerson ? "3rd" : "1st", small))
            {
                ThirdPerson = !ThirdPerson; // first person: from the drone's eye; third: from behind it
            }

            if (GUI.Button(new Rect(icons.x + 32f, icons.y + 1f, 28f, Bar - 2f), ShowMap ? "map" : "Map", small))
            {
                ShowMap = !ShowMap;
            }

            if (GUI.Button(new Rect(icons.x + 62f, icons.y + 1f, 28f, Bar - 2f), "+", small))
            {
                FollowDistance = Mathf.Min(MaxFollow, FollowDistance + 0.5f); // + : further behind the drone
            }

            if (GUI.Button(new Rect(icons.x + 92f, icons.y + 1f, 28f, Bar - 2f), "-", small))
            {
                FollowDistance = Mathf.Max(MinFollow, FollowDistance - 0.5f); // - : closer
            }

            if (GUI.Button(new Rect(icons.x + 122f, icons.y + 1f, 28f, Bar - 2f), "X", small))
            {
                closeRequested = true;
            }

            GUI.DrawTexture(new Rect(where.x, where.y + Bar, w, h), target, ScaleMode.StretchToFill, false);
            if (ShowMap && mapTex != null)
            {
                GUI.DrawTexture(mapBar, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0f, new Color(0.1f, 0.1f, 0.1f, 0.85f), 0f, 0f);
                GUI.Label(new Rect(mapBar.x + 4f, mapBar.y + 1f, mapBar.width - 70f, Bar), "MINIMAP   " + MapBlocks + " m across");
                if (GUI.Button(new Rect(mapBar.xMax - 62f, mapBar.y + 1f, 28f, Bar - 2f), "+", small))
                {
                    MapBlocks = Mathf.Max(MinBlocks, MapBlocks / 2); // zoom in: fewer blocks across
                    nextMap = 0f;
                }

                if (GUI.Button(new Rect(mapBar.xMax - 32f, mapBar.y + 1f, 28f, Bar - 2f), "-", small))
                {
                    MapBlocks = Mathf.Min(MaxBlocks, MapBlocks * 2);
                    nextMap = 0f;
                }

                var m = new Rect(where.x, mapBar.yMax, w, w); // square, under its header, as wide as the picture
                GUI.DrawTexture(m, mapTex, ScaleMode.StretchToFill, false);
                GUI.Label(new Rect(m.x + 4f, m.y + 2f, 40f, 20f), "N");
            }
        }
    }
}

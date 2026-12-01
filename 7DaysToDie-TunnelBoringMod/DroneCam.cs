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
            camGo.transform.SetParent(d.transform, false);
            camGo.transform.localPosition = new Vector3(0f, -0.2f, 0.3f);
            camGo.transform.localRotation = Quaternion.Euler(30f, 0f, 0f); // looking forward and down
            c.cam = camGo.AddComponent<Camera>();
            c.cam.CopyFrom(main);
            c.cam.targetTexture = c.target;
            c.cam.depth = main.depth - 10f;
            c.cam.rect = new Rect(0, 0, 1, 1);
            c.cam.enabled = true;
            instance = c;
            Log.Out($"[{TunnelBoringModApi.ModId}] Drone cam on drone {d.entityId}: {Width}x{Height}, culling mask {c.cam.cullingMask}, fov {c.cam.fieldOfView}, clear {c.cam.clearFlags}, far {c.cam.farClipPlane}");
            return null;
        }

        public static void Hide()
        {
            if (instance == null)
            {
                return;
            }

            if (instance.cam != null)
            {
                Destroy(instance.cam.gameObject);
            }

            if (instance.target != null)
            {
                instance.target.Release();
            }

            Destroy(instance.gameObject);
            instance = null;
        }

        private void Update()
        {
            if (drone == null || drone.IsDead() || GameManager.Instance.World == null)
            {
                Hide();
                return;
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 10f;
                Log.Out($"[{TunnelBoringModApi.ModId}] Drone cam: drone at {drone.position}, camera at {cam.transform.position}, facing {cam.transform.forward}, FPS {1f / Time.smoothDeltaTime:0}");
            }
        }

        private void OnGUI()
        {
            if (target == null)
            {
                return;
            }

            var rect = new Rect(Screen.width - Width * 0.75f - 12f, 12f, Width * 0.75f, Height * 0.75f);
            GUI.DrawTexture(rect, target, ScaleMode.StretchToFill, false);
            GUI.Label(new Rect(rect.x + 4f, rect.y + 2f, rect.width, 20f), "DRONE " + drone.entityId);
        }
    }
}

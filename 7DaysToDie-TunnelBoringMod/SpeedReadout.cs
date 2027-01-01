using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The speed in mph, on screen while the player is in any vehicle.</summary>
    internal class SpeedReadout : MonoBehaviour
    {
        private const float MphPerMs = 2.23694f;

        private GUIStyle style;

        internal static void Start()
        {
            var holder = new GameObject("tbmSpeedReadout");
            DontDestroyOnLoad(holder);
            holder.AddComponent<SpeedReadout>();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var game = GameManager.Instance;
            var player = game != null && game.World != null ? game.World.GetPrimaryPlayer() : null;
            var vehicle = player != null ? player.AttachedToEntity as EntityVehicle : null;
            // not over the inventory, the map or a menu
            if (vehicle == null || player.PlayerUI.windowManager.IsModalWindowOpen()) return;

            var going = vehicle.GetVehicle().CurrentVelocity;
            going.y = 0f;
            if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            style.fontSize = Mathf.Clamp(Screen.height / 40, 16, 48);
            var text = $"{going.magnitude * MphPerMs:0} mph";
            var size = new Vector2(style.fontSize * 7f, style.fontSize * 1.6f);
            // above the toolbelt, in the middle
            var at = new Rect((Screen.width - size.x) / 2f, Screen.height * 0.8f, size.x, size.y);
            style.normal.textColor = Color.black;
            GUI.Label(new Rect(at.x + 2f, at.y + 2f, at.width, at.height), text, style);
            style.normal.textColor = Color.white;
            GUI.Label(at, text, style);
        }
    }
}

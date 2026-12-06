using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// A machine's on-device terminal: its own window (windowTbmUnit) in a plain industrial housing, showing the machine's panel for that one machine and no other.
    /// It is a host for the panel (IPanelHost) and knows nothing of the laptop. It opens only while the player is at the unit, and closes when they walk away.
    /// First slice: the carrier. XML: Config/XUi_InGame (window group "tbmUnit"; the panel is the shared template tbmCarrierPanel).
    /// </summary>
    [Preserve]
    public class XUiC_TbmUnit : XUiController, IPanelHost
    {
        public const string Group = "tbmUnit";
        private const float Reach = 12f;

        // The hand-over from OpenCarrier to OnOpen (the window is opened by name, so it cannot be given arguments).
        private static int pendingCarrier;
        private static EntityPlayerLocal pendingPlayer;

        private int carrierId;
        private EntityPlayerLocal player;
        private XUiC_TbmWindow panel;
        private string title = "";
        private bool showSettings; // the machine settings page is over the panel

        /// <summary>Open the terminal of a carrier.</summary>
        public static void OpenCarrier(EntityPlayerLocal player, int entityId)
        {
            if (player == null)
            {
                return;
            }

            pendingCarrier = entityId;
            pendingPlayer = player;
            if (!player.PlayerUI.windowManager.IsWindowOpen(Group))
            {
                player.PlayerUI.windowManager.Open(Group, true);
            }
        }

        public override void Init()
        {
            base.Init();
            panel = GetChildById("pnlCarrier") as XUiC_TbmWindow;
            var close = GetChildById("btnUnitClose") as XUiC_SimpleButton;
            if (close != null)
            {
                close.OnPressed += (_, _2) => RequestClose();
            }

            var ico = GetChildById("icoUnitSet");
            var tv = ico != null ? ico.ViewComponent as XUiV_Texture : null;
            if (tv != null)
            {
                tv.Texture = PanelIcons.Cog();
            }

            var set = GetChildById("btnUnitSet") as XUiC_SimpleButton;
            if (set != null)
            {
                set.OnPressed += (_, _2) => { showSettings = !showSettings; RefreshBindings(); };
            }

            Log.Out($"[{TunnelBoringModApi.ModId}] Unit terminal ready: panel {(panel != null ? "found" : "MISSING")}");
        }

        public override void OnOpen()
        {
            base.OnOpen();
            carrierId = pendingCarrier;
            player = pendingPlayer;
            var vehicle = Carrier();
            if (panel == null || vehicle == null || player == null)
            {
                RequestClose();
                return;
            }

            showSettings = false;
            title = "CARRIER " + carrierId + "   ON-UNIT TERMINAL";
            panel.Attach(player, vehicle);
            RefreshBindings();
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            var vehicle = Carrier();
            if (vehicle == null || player == null)
            {
                RequestClose();
                return;
            }

            if (Vector3.Distance(player.position, vehicle.position) > Reach)
            {
                GameManager.ShowTooltip(player, "You are too far from the unit's terminal.");
                RequestClose();
            }
        }

        private EntityVehicle Carrier()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            return world != null ? world.GetEntity(carrierId) as EntityVehicle : null;
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            if (bindingName == "tbmunittitle")
            {
                value = title;
                return true;
            }

            if (bindingName == "tbmunitset")
            {
                value = showSettings ? "true" : "false";
                return true;
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }

        // The terminal as a host of the machine panel.
        bool IPanelHost.ManagesPanel { get { return true; } }

        int IPanelHost.ListIdOffset { get { return 1; } }

        bool IPanelHost.IsShown(PanelKind kind)
        {
            return true;
        }

        public void RequestClose()
        {
            xui.playerUI.windowManager.Close(Group);
        }

        bool IPanelHost.ShowMap(float x, float z, float extent)
        {
            return false;
        }
    }
}

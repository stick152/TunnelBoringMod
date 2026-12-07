using UnityEngine;
using UnityEngine.Scripting;
using TbmKernel;

namespace TunnelBoringMod
{
    /// <summary>
    /// A machine's on-device terminal (a carrier or a shaft digger): its own window (windowTbmUnit) in a plain industrial housing, showing the machine's panel for that one machine and no other.
    /// It is a host for the panel (IPanelHost) and knows nothing of the laptop. It opens only while the player is at the unit, and closes when they walk away.
    /// Hosts the carrier panel or the shaft digger panel (one window; the one not in use is hidden). XML: Config/XUi_InGame (window group "tbmUnit"; the panel is the shared template tbmCarrierPanel).
    /// </summary>
    [Preserve]
    public class XUiC_TbmUnit : XUiController, IPanelHost
    {
        public const string Group = "tbmUnit";
        private const float Reach = 12f;

        // The hand-over from OpenCarrier to OnOpen (the window is opened by name, so it cannot be given arguments).
        private static bool pendingDigger;
        private static int pendingId;
        private static EntityPlayerLocal pendingPlayer;
        private bool digger;             // the terminal of a shaft digger (else of a carrier)
        private int carrierId;           // the carrier's entity id, or the digger's id
        private EntityPlayerLocal player;
        private XUiC_TbmWindow panel;
        private XUiC_TbmShaftPanel diggerPanel;
        private string title = "";
        private bool showSettings; // the machine settings page is over the panel
        private bool running;      // the RUN lamp as last shown

        /// <summary>Open the terminal of a carrier.</summary>
        public static void OpenCarrier(EntityPlayerLocal player, int entityId)
        {
            Open(player, false, entityId);
        }

        /// <summary>Open the terminal of a shaft digger.</summary>
        public static void OpenDigger(EntityPlayerLocal player, int diggerId)
        {
            Open(player, true, diggerId);
        }

        private static void Open(EntityPlayerLocal player, bool forDigger, int id)
        {
            if (player == null)
            {
                return;
            }

            pendingDigger = forDigger;
            pendingId = id;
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
            diggerPanel = GetChildById("pnlShaft") as XUiC_TbmShaftPanel;
            var close = GetChildById("btnUnitClose") as XUiC_SimpleButton;
            if (close != null)
            {
                close.OnPressed += (_, _2) => RequestClose();
            }

            var set = GetChildById("btnUnitSet") as XUiC_SimpleButton;
            if (set != null)
            {
                set.OnPressed += (_, _2) => { showSettings = !showSettings; RefreshBindings(); };
            }

            Log.Out($"[{TunnelBoringModApi.ModId}] Unit terminal ready: carrier panel {(panel != null ? "found" : "MISSING")}, digger panel {(diggerPanel != null ? "found" : "MISSING")}");
        }

        public override void OnOpen()
        {
            base.OnOpen();
            digger = pendingDigger;
            carrierId = pendingId;
            player = pendingPlayer;
            showSettings = false;
            if (player == null || !Present(digger))
            {
                RequestClose();
                return;
            }

            if (digger)
            {
                title = "SHAFT DIGGER " + carrierId + "   ON-UNIT TERMINAL";
                diggerPanel.Attach(ShaftDiggers.ById(carrierId));
            }
            else
            {
                title = "CARRIER " + carrierId + "   ON-UNIT TERMINAL";
                panel.Attach(player, Carrier());
            }

            ShowPanels();
            RefreshBindings();
        }

        /// <summary>Show the panel in use and hide the other, directly (the bindings say the same; this does not wait for them).</summary>
        private void ShowPanels()
        {
            SetVisible("grpUnitCar", !digger);
            SetVisible("grpUnitDig", digger);
        }

        private void SetVisible(string id, bool on)
        {
            var c = GetChildById(id);
            var v = c != null ? c.ViewComponent : null;
            if (v != null)
            {
                v.IsVisible = on;
            }
            else
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Unit terminal: no group '{id}' to show or hide");
            }
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            if (player == null || !Present(digger))
            {
                RequestClose();
                return;
            }

            if (Vector3.Distance(player.position, MachinePosition()) > Reach)
            {
                GameManager.ShowTooltip(player, "You are too far from the unit's terminal.");
                RequestClose();
                return;
            }

            if (Running() != running)
            {
                RefreshBindings(); // the RUN LED
            }
        }

        /// <summary>The RUN lamp: a carrier is boring. (A digger has no per-digger job lookup yet, so its lamp stays off.)</summary>
        private bool Running()
        {
            return !digger && BoringJobs.CarrierRunning(carrierId);
        }

        /// <summary>The machine is still there (and the panel for it is in the window).</summary>
        private bool Present(bool forDigger)
        {
            if (forDigger)
            {
                var d = ShaftDiggers.ById(carrierId);
                return diggerPanel != null && d != null && !d.Spawned;
            }

            return panel != null && Carrier() != null;
        }

        private Vector3 MachinePosition()
        {
            if (digger)
            {
                var d = ShaftDiggers.ById(carrierId);
                return d != null ? new Vector3(d.Pos.x + 0.5f, d.Pos.y, d.Pos.z + 0.5f) : player.position;
            }

            var v = Carrier();
            return v != null ? v.position : player.position;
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

            if (bindingName == "tbmunitcar" || bindingName == "tbmunitdig")
            {
                value = digger == (bindingName == "tbmunitdig") ? "true" : "false";
                return true;
            }

            if (bindingName == "tbmunitrun")
            {
                running = Running();
                value = running ? "true" : "false";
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
        bool IPanelHost.IsShown(PanelKind kind)
        {
            return kind == (digger ? PanelKind.Digger : PanelKind.Carrier); // the other panel in the window is hidden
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

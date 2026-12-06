namespace TunnelBoringMod
{
    /// <summary>Which machine panel is asking its host a question.</summary>
    public enum PanelKind
    {
        Carrier,
        Digger,
    }

    /// <summary>
    /// What a machine panel (the carrier panel, the shaft panel) needs from whatever shows it: the laptop's apps, a window of its own, or (later) a machine's
    /// on-device terminal. The panel never looks at a host's own state or opens windows; it asks here. A host is found once, by the nearest ancestor
    /// controller that implements this, and a panel with no such ancestor gets a <see cref="WindowHost"/>.
    /// </summary>
    public interface IPanelHost
    {
        /// <summary>True when the host keeps the panel open and points it at machines itself (Attach); false when the panel is its own window and opens and closes with it.</summary>
        bool ManagesPanel { get; }

        /// <summary>
        /// Which set of list ids the panel's XML uses in this host: 0 in the panel's own window (windowTbm, ids 6 and 8), 1 in the shared panel block (ids 7 and 9).
        /// Goes away when windowTbm is retired.
        /// </summary>
        int ListIdOffset { get; }

        /// <summary>The panel is on show and should work (not minimized, not behind a settings page, not closed).</summary>
        bool IsShown(PanelKind kind);

        /// <summary>The panel's own close.</summary>
        void RequestClose();

        /// <summary>Show a place on the host's map. False when the host has no map (the panel hides nothing: it falls back to its own behaviour).</summary>
        bool ShowMap(float x, float z, float extent);
    }

    /// <summary>The host of a panel that is a window of its own: always shown, closes its window group, has no map of ours.</summary>
    public sealed class WindowHost : IPanelHost
    {
        private readonly XUiController panel;

        public WindowHost(XUiController panel)
        {
            this.panel = panel;
        }

        public bool ManagesPanel { get { return false; } }

        public int ListIdOffset { get { return 0; } }

        public bool IsShown(PanelKind kind)
        {
            return true;
        }

        public void RequestClose()
        {
            panel.xui.playerUI.windowManager.Close(panel.WindowGroup);
        }

        public bool ShowMap(float x, float z, float extent)
        {
            return false;
        }
    }
}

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
    /// controller that implements this. A panel is never a window of its own.
    /// </summary>
    public interface IPanelHost
    {
        /// <summary>The panel is on show and should work (not minimized, not behind a settings page, not closed).</summary>
        bool IsShown(PanelKind kind);

        /// <summary>The panel's own close.</summary>
        void RequestClose();

        /// <summary>Show a place on the host's map. False when the host has no map (the panel hides nothing: it falls back to its own behaviour).</summary>
        bool ShowMap(float x, float z, float extent);
    }
}

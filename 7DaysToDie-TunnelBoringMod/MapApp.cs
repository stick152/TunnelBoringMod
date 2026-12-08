namespace TunnelBoringMod
{
    /// <summary>The Map app of the laptop: the terminal map (its own class) in its window, kept in step with the window being shown, hidden or closed.</summary>
    internal sealed class MapApp : LaptopAppUi
    {
        private static MapApp active;
        private TerminalMap map;
        private bool mapWasShown;

        public override LaptopApp App => LaptopApps.Map;

        /// <summary>The terminal map itself (null until the laptop window is built).</summary>
        public TerminalMap Terminal => map;

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            map = new TerminalMap(host.Controller, host.Xui, host.CloseLaptop);
            active = this;
        }

        /// <summary>Shows the terminal map app centred on a place, <paramref name="extent"/> metres across.</summary>
        public static bool ShowAt(float x, float z, float extent)
        {
            if (active == null || active.map == null)
            {
                return false;
            }

            active.map.CenterOn(x, z, extent);
            LaptopWindows.Show(LaptopApps.Map.Index);
            return true;
        }

        public override void Update()
        {
            if (map == null)
            {
                return;
            }

            var shown = LaptopWindows.Open[LaptopApps.Map.Index] && !LaptopWindows.Min[LaptopApps.Map.Index];
            if (shown && !mapWasShown)
            {
                map.Opened();
            }
            else if (!LaptopWindows.Open[LaptopApps.Map.Index] && mapWasShown)
            {
                map.Closed(); // a plan being placed is dropped
            }

            mapWasShown = shown || (LaptopWindows.Open[LaptopApps.Map.Index] && mapWasShown);
            if (shown)
            {
                map.Update();
            }

            LaptopZoom.Tick(host.Xui, shown && map.Hovered);
        }

        public override bool Binding(string name, ref string value)
        {
            switch (name)
            {
                case "tbmmapctx":
                    value = map != null && map.MenuOpen ? "true" : "false";
                    return true;
                case "tbmmapcursor":
                    value = map != null ? map.CursorText : "";
                    return true;
                case "tbmmapread":
                    value = map != null ? map.ReadText : "";
                    return true;
                case "tbmmapstatus":
                    value = map != null ? map.StatusText : "";
                    return true;
            }

            return false;
        }
    }
}

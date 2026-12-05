using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The industrial look of a machine's own panel: the tabs go onto a rail down the left side (where the laptop shows the list of machines, which a panel does not need)
    /// and the START, STOP, RESUME and CLEAR buttons become one wide rail along the bottom. The layout is the laptop's, moved at runtime (so the XML is shared) and
    /// put back when the panel closes.
    /// </summary>
    internal static class UnitSkin
    {
        private struct Spot
        {
            public string Id;
            public int X, Y, W, H;
            public bool Button;
        }

        private struct Saved
        {
            public Vector2i Pos, Size;
            public bool Visible;
        }

        private static readonly List<Spot> Spots = new List<Spot>();
        private static readonly List<string> Hidden = new List<string> { "btnRowUp1", "btnRowDn1", "lblRange1", "lblText1", "btnRowUp2", "btnRowDn2", "lblRange2" };
        private static readonly Dictionary<string, Saved> Originals = new Dictionary<string, Saved>();

        static UnitSkin()
        {
            // the carrier panel (coordinates inside pnlCarrier; the laptop's list pane is the 232 to its left)
            var rail = new[] { 0, 2, 3, 4, 5 }; // the tab numbers in rail order (1, the machine tab, moved to the carrier settings page)
            for (var i = 0; i < rail.Length; i++)
            {
                Spots.Add(new Spot { Id = "btnTab" + rail[i], X = -224, Y = -14 - 64 * i, W = 208, H = 56, Button = true });
                Spots.Add(new Spot { Id = "tabBar" + rail[i], X = -12, Y = -14 - 64 * i, W = 8, H = 56 });
            }

            Spots.Add(new Spot { Id = "btnStart", X = 12, Y = -562, W = 148, H = 72, Button = true });
            Spots.Add(new Spot { Id = "btnStop", X = 168, Y = -562, W = 148, H = 72, Button = true });
            Spots.Add(new Spot { Id = "btnResume", X = 324, Y = -562, W = 168, H = 72, Button = true });
            Spots.Add(new Spot { Id = "btnClear", X = 500, Y = -562, W = 128, H = 72, Button = true });

            // the shaft digger panel (inside pnlShaft; its buttons sit in grpShButtons)
            for (var i = 0; i < 3; i++)
            {
                Spots.Add(new Spot { Id = "btnShTab" + (i + 1), X = -228, Y = -14 - 64 * i, W = 208, H = 56, Button = true });
            }

            Spots.Add(new Spot { Id = "btnShStart", X = 10, Y = -520, W = 140, H = 72, Button = true });
            Spots.Add(new Spot { Id = "btnShStop", X = 156, Y = -520, W = 140, H = 72, Button = true });
            Spots.Add(new Spot { Id = "btnShResume", X = 302, Y = -520, W = 160, H = 72, Button = true });
            Spots.Add(new Spot { Id = "btnShClear", X = 470, Y = -520, W = 136, H = 72, Button = true });
        }

        public static void Apply(XUiController root, bool on)
        {
            foreach (var s in Spots)
            {
                var c = root.GetChildById(s.Id);
                var v = c != null ? c.ViewComponent : null;
                if (v == null)
                {
                    continue;
                }

                if (!Originals.ContainsKey(s.Id))
                {
                    Originals[s.Id] = new Saved { Pos = v.Position, Size = v.Size, Visible = v.IsVisible };
                }

                var o = Originals[s.Id];
                if (on)
                {
                    Place(c, s.Button, s.X, s.Y, s.W, s.H);
                }
                else
                {
                    Place(c, s.Button, o.Pos.x, o.Pos.y, o.Size.x, o.Size.y);
                }
            }

            foreach (var id in Hidden)
            {
                var c = root.GetChildById(id);
                var v = c != null ? c.ViewComponent : null;
                if (v != null)
                {
                    if (!Originals.ContainsKey(id))
                    {
                        Originals[id] = new Saved { Pos = v.Position, Size = v.Size, Visible = v.IsVisible };
                    }

                    v.IsVisible = on ? false : Originals[id].Visible;
                }
            }
        }

        /// <summary>Moves and resizes a view; a simple button also resizes its border, face and caption (the template bakes the size into them).</summary>
        private static void Place(XUiController c, bool button, int x, int y, int w, int h)
        {
            var v = c.ViewComponent;
            v.Position = new Vector2i(x, y);
            v.Size = new Vector2i(w, h);
            if (!button)
            {
                return;
            }

            Fit(c.GetChildById("border"), w, h, 0);
            Fit(c.GetChildById("clickable"), w, h, 0);
            Fit(c.GetChildById("btnLabel"), w, h, 2);
        }

        private static void Fit(XUiController part, int w, int h, int trim)
        {
            var v = part != null ? part.ViewComponent : null;
            if (v == null)
            {
                return;
            }

            v.Size = new Vector2i(w, h - trim);
            v.Position = new Vector2i(0, -h / 2);
        }
    }
}

using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE for a fully internal map: a full-screen terminal window (XML: window group "tbmMap") whose map is a texture painted here from the
    /// player's explored map data, with our own pan (drag), zoom (wheel, about the cursor) and a large cursor readout. It answers: does a XUi texture
    /// get hover, drag, wheel and press events, can the cursor be mapped to a world position exactly, and what does a full repaint cost. Opened with
    /// <c>tbm screen</c>. The readout panel shows the event counters and the paint time so they can be checked.
    /// </summary>
    [Preserve]
    public class XUiC_TbmMap : XUiController
    {
        public const string Group = "tbmMap";
        private const int W = 900, H = 600;     // the picture, in pixels (the element shows it at its own size)

        /// <summary>The map picture once the window has been opened (the held laptop shows it on its screen).</summary>
        public static Texture2D Shared;

        private XUiV_Texture view;
        private XUiController viewController;
        private Texture2D tex;
        private Color32[] pixels;
        private float cx, cz;                   // the world position at the middle of the picture
        private float scale = 2f;               // blocks per picture pixel
        private bool dirty = true, hover, dragging, placed;
        private Vector2 dragFrom;
        private bool dragFresh;
        private float repaintAt;
        private double paintMs;
        private int hoverEvents, scrollEvents, dragEvents, pressEvents;
        private Vector2 mouseFraction;          // the cursor in the picture: 0..1 from the left, 0..1 from the bottom
        private Vector2 lastDelta;
        private string cursorText = "", readText = "", statusText = "";

        public override void Init()
        {
            base.Init();
            viewController = GetChildById("mapView");
            view = viewController != null ? viewController.ViewComponent as XUiV_Texture : null;
            if (viewController == null || view == null)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Map spike: the map view is missing from the window XML");
                return;
            }

            viewController.OnHover += (_, over) => { hover = over; hoverEvents++; };
            viewController.OnScroll += (_, delta) => { scrollEvents++; Zoom(delta); };
            viewController.OnPress += (_, button) => { pressEvents++; };
            viewController.OnDrag += (_, type, delta) =>
            {
                dragEvents++;
                lastDelta = delta;
                dragging = type != EDragType.DragEnd;
                if (type == EDragType.DragStart)
                {
                    dragFresh = true; // Update takes the starting point from the cursor itself on its first frame of the drag
                }
            };

            var close = GetChildById("btnClose") as XUiC_SimpleButton;
            if (close != null)
            {
                close.OnPressed += (_, _2) => xui.playerUI.windowManager.Close(WindowGroup);
            }
        }

        public override void OnClose()
        {
            base.OnClose();
            if (TbmMode.ReturnToLaptop)
            {
                TbmMode.ReturnToLaptop = false;
                TbmMode.PendingLaptop = true; // opened by TbmMode.Watch on the next frame
            }
        }

        public override void OnOpen()
        {
            base.OnOpen();
            var me = xui.playerUI.entityPlayer;
            if (!placed && me != null)
            {
                cx = me.position.x;
                cz = me.position.z;
                placed = true;
            }

            dirty = true;
        }

        /// <summary>The picture's rectangle on the screen, in screen pixels (min is the bottom left).</summary>
        private bool ScreenRect(out Vector2 min, out Vector2 size)
        {
            min = size = Vector2.zero;
            if (view == null || view.UiTransform == null)
            {
                return false;
            }

            var b = xui.GetXUiWindowScreenBounds(view.UiTransform);
            min = new Vector2(b.min.x, b.min.y);
            size = new Vector2(b.max.x - b.min.x, b.max.y - b.min.y);
            return size.x > 1f && size.y > 1f;
        }

        private Vector2 FractionOf(Vector2 screen)
        {
            Vector2 min, size;
            return ScreenRect(out min, out size) ? new Vector2((screen.x - min.x) / size.x, (screen.y - min.y) / size.y) : new Vector2(0.5f, 0.5f);
        }

        private Vector2 WorldAt(Vector2 fraction)
        {
            return new Vector2(cx + (fraction.x - 0.5f) * W * scale, cz + (fraction.y - 0.5f) * H * scale);
        }

        private void Zoom(float delta)
        {
            var at = FractionOf(Input.mousePosition);
            var before = WorldAt(at);
            scale = Mathf.Clamp(scale * (delta > 0f ? 0.8f : 1.25f), 0.25f, 24f);
            var after = WorldAt(at);
            cx += before.x - after.x; // the block under the cursor stays under it
            cz += before.y - after.y;
            dirty = true;
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            if (view == null)
            {
                return;
            }

            if (dragging)
            {
                if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
                {
                    dragging = false;
                }
                else
                {
                    Vector2 min, size;
                    var now = (Vector2)Input.mousePosition;
                    if (dragFresh)
                    {
                        dragFresh = false;
                        dragFrom = now;
                    }
                    else if (ScreenRect(out min, out size))
                    {
                        var move = now - dragFrom;
                        dragFrom = now;
                        cx = Mathf.Clamp(cx - move.x / size.x * W * scale, -9000f, 9000f);
                        cz = Mathf.Clamp(cz - move.y / size.y * H * scale, -9000f, 9000f);
                        dirty = true;
                    }
                }
            }

            mouseFraction = FractionOf(Input.mousePosition);
            if (dirty || Time.time - repaintAt > 1f)
            {
                Paint();
            }

            Describe();
            RefreshBindings();
        }

        private void Paint()
        {
            var watch = Stopwatch.StartNew();
            repaintAt = Time.time;
            dirty = false;
            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            var db = me != null && me.ChunkObserver != null ? me.ChunkObserver.mapDatabase : null;
            if (tex == null)
            {
                tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.MapSpike" };
                pixels = new Color32[W * H];
                view.Texture = tex;
                Shared = tex;
            }

            var dark = new Color32(8, 14, 10, 255);
            var ox = cx - W * scale / 2f;
            var oz = cz - H * scale / 2f;
            var key = long.MinValue;
            ushort[] colours = null;
            var surveyed = false;
            for (var pz = 0; pz < H; pz++)
            {
                for (var px = 0; px < W; px++)
                {
                    int wx = Mathf.FloorToInt(ox + px * scale), wz = Mathf.FloorToInt(oz + pz * scale);
                    var k = WorldChunkCache.MakeChunkKey(wx >> 4, wz >> 4);
                    if (k != key)
                    {
                        key = k;
                        colours = db != null && db.Contains(k) ? db.GetMapColors(k) : null;
                        surveyed = colours != null && Survey.Has && Survey.Covered.Contains(((long)(wx >> 4) << 32) ^ (uint)(wz >> 4));
                    }

                    if (colours == null)
                    {
                        pixels[pz * W + px] = dark;
                        continue;
                    }

                    var c = Utils.FromColor5To32(colours[(wz & 15) * 16 + (wx & 15)]);
                    // the screen look: the colours pulled toward green, surveyed ground brighter
                    var g = (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f);
                    pixels[pz * W + px] = surveyed ? new Color32((byte)(g * 0.4f), (byte)Mathf.Min(255f, g * 0.9f + 50f), (byte)(g * 0.5f), 255) : new Color32((byte)(g * 0.35f), (byte)(g * 0.8f), (byte)(g * 0.45f), 255);
                }
            }

            Grid(ox, oz);
            Marks(world, me, ox, oz);
            tex.SetPixels32(pixels);
            tex.Apply(false);
            paintMs = watch.Elapsed.TotalMilliseconds;
        }

        /// <summary>Faint grid lines at a spacing that suits the zoom (100, 500 or 1000 blocks).</summary>
        private void Grid(float ox, float oz)
        {
            var step = scale < 1.5f ? 100 : scale < 6f ? 500 : 1000;
            var line = new Color32(30, 90, 55, 255);
            for (var gx = Mathf.CeilToInt(ox / step) * step; gx < ox + W * scale; gx += step)
            {
                var px = Mathf.RoundToInt((gx - ox) / scale);
                if (px < 0 || px >= W)
                {
                    continue; // rounding can land on the picture's edge
                }

                for (var pz = 0; pz < H; pz++)
                {
                    pixels[pz * W + px] = line;
                }
            }

            for (var gz = Mathf.CeilToInt(oz / step) * step; gz < oz + H * scale; gz += step)
            {
                var pz = Mathf.RoundToInt((gz - oz) / scale);
                if (pz < 0 || pz >= H)
                {
                    continue;
                }

                for (var px = 0; px < W; px++)
                {
                    pixels[pz * W + px] = line;
                }
            }
        }

        private void Marks(World world, EntityPlayer me, float ox, float oz)
        {
            foreach (var p in ProjectRecords.Plans)
            {
                Dot(p.Start.x, p.Start.z, ox, oz, new Color32(255, 200, 40, 255), 4);
                if (p.HasEnd)
                {
                    Dot(p.End.x, p.End.z, ox, oz, new Color32(255, 140, 40, 255), 4);
                    var n = 80;
                    for (var i = 1; i < n; i++)
                    {
                        var t = i / (float)n;
                        Dot(Mathf.Lerp(p.Start.x, p.End.x, t), Mathf.Lerp(p.Start.z, p.End.z, t), ox, oz, new Color32(255, 200, 40, 255), 0);
                    }
                }
            }

            foreach (var e in world.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v != null && CarrierInfo.IsCarrier(v))
                {
                    Dot(v.position.x, v.position.z, ox, oz, new Color32(80, 220, 255, 255), 4);
                }
            }

            var vm = VehicleManager.Instance;
            if (vm != null)
            {
                foreach (var u in vm.vehiclesUnloaded)
                {
                    EntityClass ec;
                    if (EntityClass.list.TryGetValue(u.entityClass, out ec) && ec.entityClassName == CarrierInfo.EntityName)
                    {
                        Dot(u.pos.x, u.pos.z, ox, oz, new Color32(40, 120, 150, 255), 4);
                    }
                }
            }

            if (me != null)
            {
                Dot(me.position.x, me.position.z, ox, oz, new Color32(255, 60, 60, 255), 5);
            }
        }

        private void Dot(float wx, float wz, float ox, float oz, Color32 c, int r)
        {
            int x = Mathf.RoundToInt((wx - ox) / scale), z = Mathf.RoundToInt((wz - oz) / scale);
            for (var i = -r; i <= r; i++)
            {
                for (var j = -r; j <= r; j++)
                {
                    int px = x + i, pz = z + j;
                    if (px >= 0 && pz >= 0 && px < W && pz < H)
                    {
                        pixels[pz * W + px] = c;
                    }
                }
            }
        }

        private void Describe()
        {
            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            var at = WorldAt(mouseFraction);
            var inside = hover || dragging;
            if (inside)
            {
                var chunk = world.GetChunkSync(World.toChunkXZ(Mathf.FloorToInt(at.x)), World.toChunkXZ(Mathf.FloorToInt(at.y))) as Chunk;
                var ground = chunk != null ? world.GetHeightAt(at.x, at.y).ToString("0") : "not loaded";
                var away = me != null ? Mathf.RoundToInt(Vector2.Distance(at, new Vector2(me.position.x, me.position.z))) + " m from you" : "";
                cursorText = "X " + Mathf.RoundToInt(at.x) + "   Z " + Mathf.RoundToInt(at.y) + "   GROUND " + ground + "   " + away;
            }
            else
            {
                cursorText = "CURSOR OFF THE MAP";
            }

            var s = new StringBuilder();
            s.Append("VIEW CENTRE  ").Append(Mathf.RoundToInt(cx)).Append(", ").Append(Mathf.RoundToInt(cz)).Append('\n');
            s.Append("ZOOM  1 px = ").Append(scale.ToString("0.00")).Append(" blocks\n");
            s.Append("SPAN  ").Append(Mathf.RoundToInt(W * scale)).Append(" x ").Append(Mathf.RoundToInt(H * scale)).Append(" blocks\n");
            s.Append("PAINT  ").Append(paintMs.ToString("0.0")).Append(" ms\n\n");
            s.Append("EVENTS (spike check)\n");
            s.Append("hover ").Append(hoverEvents).Append("  over ").Append(hover).Append('\n');
            s.Append("wheel ").Append(scrollEvents).Append("  drag ").Append(dragEvents).Append("  press ").Append(pressEvents).Append('\n');
            s.Append("drag delta ").Append(lastDelta.x.ToString("0.0")).Append(", ").Append(lastDelta.y.ToString("0.0")).Append('\n');
            s.Append("cursor in picture ").Append(mouseFraction.x.ToString("0.000")).Append(", ").Append(mouseFraction.y.ToString("0.000"));
            readText = s.ToString();
            statusText = "DRAG: PAN    WHEEL: ZOOM    ESC: CLOSE    " + ProjectRecords.Plans.Count + " PLAN(S)    SURVEY " + (Survey.Has ? "LOADED" : "NONE");
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            switch (bindingName)
            {
                case "tbmmapcursor":
                    value = cursorText;
                    return true;
                case "tbmmapread":
                    value = readText;
                    return true;
                case "tbmmapstatus":
                    value = statusText;
                    return true;
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

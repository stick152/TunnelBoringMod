using System.Collections.Generic;
using System.Text;
using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The Carriers app of the laptop: the list of carriers in the world, the carrier panel inside its window, and the note about carriers too far away to be loaded.</summary>
    internal sealed class CarriersApp : LaptopAppUi
    {
        /// <summary>The chosen row (an index into the carriers in the world). Static: the terminal map chooses a carrier before the laptop is open.</summary>
        public static int Sel;

        private RowList carRows;
        private XUiC_TbmWindow carPanel;          // the carrier panel inside the Carriers app
        private bool carPanelWasShown;

        private static CarriersApp instance;

        public override LaptopApp App => TbmApps.Carriers;

        /// <summary>The window grew or shrank (a real maximize): when it is wide enough, a live column to the right of the carrier panel shows supplies and the route beside whichever tab is open.</summary>
        public static void Relayout(float w, float h)
        {
            if (instance != null)
            {
                instance.ApplyWide(w, h);
            }
        }

        private void ApplyWide(float w, float h)
        {
            // the panel takes the window height (608 at the normal size): its frame grows and the status strip and START drop to its bottom edge
            var hp = Mathf.Max(608, Mathf.RoundToInt(h - 54));
            var drop = hp - 608;
            foreach (var id in new[] { "pnlCarrier", "pnlBg", "pnlEdge" })
            {
                var pv = host.Controller.GetChildById(id);
                if (pv != null && pv.ViewComponent != null)
                {
                    pv.ViewComponent.Size = new Vector2i(640, hp);
                }
            }

            var act = host.Controller.GetChildById("grpCarAct");
            if (act != null && act.ViewComponent != null)
            {
                act.ViewComponent.Position = new Vector2i(0, -drop);
            }

            var shade = host.Controller.GetChildById("shadeBot");
            if (shade != null && shade.ViewComponent != null)
            {
                shade.ViewComponent.Position = new Vector2i(0, -556 - drop);
            }

            const int paneRight = 232 + 640 + 8;
            var colW = Mathf.RoundToInt(w - paneRight - 8);
            var live = host.Controller.GetChildById("grpCarLive");
            if (live == null || live.ViewComponent == null)
            {
                return;
            }

            var on = colW >= 240;
            if (carPanel != null)
            {
                carPanel.SetWide(drop > 0, drop); // the lists grow with any extra height, the live column needs width too
            }

            wideDrop = drop;
            GrowList();

            live.ViewComponent.IsVisible = on;
            if (!on)
            {
                return;
            }

            var colH = hp;
            live.ViewComponent.Size = new Vector2i(colW, colH);
            foreach (var id in new[] { "livBg", "livEdge" })
            {
                var v = host.Controller.GetChildById(id);
                if (v != null && v.ViewComponent != null)
                {
                    v.ViewComponent.Size = new Vector2i(colW, colH);
                }
            }

            // the route mirror takes the height the rows below it can spare: 6 rows at least, up to 16; the queue line and RECENT WORK move down with it
            var mirror = Mathf.Max(6, Mathf.Min(16, (colH - 616) / 26));
            if (carPanel != null)
            {
                carPanel.SetMirrorRows(mirror);
            }

            var down = (mirror - 6) * 26;
            Place("lblLiveQueue", 10, -(492 + down));
            Place("lblLiveRecent", 10, -(600 + down));
            for (var i = 0; i < 3; i++)
            {
                Place("lblLiveHist" + i, 10, -(632 + 46 * i + down));
            }

            var ids = new List<string> { "lblLiveTally", "lblLiveQueue", "lblLiveHist0", "lblLiveHist1", "lblLiveHist2" };
            for (var i = 0; i < 16; i++)
            {
                ids.Add("lblLiveRow" + i);
            }

            foreach (var id in ids)
            {
                var v = host.Controller.GetChildById(id);
                if (v != null && v.ViewComponent != null)
                {
                    v.ViewComponent.Size = new Vector2i(colW - 20, v.ViewComponent.Size.y);
                }
            }
        }

        private const int BaseRows = 7; // 7 rows end above the arrows; the 8th overlapped them
        private int wideDrop, listN = BaseRows;

        private void Place(string id, int x, int y)
        {
            var v = host.Controller.GetChildById(id);
            if (v != null && v.ViewComponent != null)
            {
                v.ViewComponent.Position = new Vector2i(x, y);
            }
        }

        /// <summary>The carrier list shows more rows with the extra height of a maximized window (up to 16); the arrows and the lines under it move down.</summary>
        private void GrowList()
        {
            if (carRows == null)
            {
                return;
            }

            var want = wideDrop > 0 ? Mathf.Max(BaseRows, Mathf.Min(Mathf.Min(16, BaseRows + wideDrop / 62), Carriers().Count)) : BaseRows;
            if (want == listN)
            {
                return;
            }

            listN = want;
            carRows.SetRows(listN);
            var extra = (listN - BaseRows) * 62;
            Place("btnRowUp1", 14, -(482 + extra));
            Place("btnRowDn1", 120, -(482 + extra));
            Place("lblRange1", 14, -(520 + extra));
            Place("lblText1", 14, -(544 + extra));
            carRows.Refresh();
            host.RefreshBindings();
        }

        /// <summary>The window has been built (the rows exist).</summary>
        public bool Ready => carRows != null;

        /// <summary>The Carriers app with this carrier chosen.</summary>
        public static void Choose(int entityId)
        {
            var at = Carriers().FindIndex(v => v.entityId == entityId);
            if (at >= 0)
            {
                Sel = at;
            }
        }

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            host.Setting("cbxAway", OnOff, () => BoringJobs.KeepRunningAway ? 1 : 0, v => BoringJobs.KeepRunningAway = v != 0);
            carRows = new RowList(host.Controller, 1, BaseRows, CarrierRows, () => Sel, n => Sel = n);
            carRows.Wire(host.Controller, () => { carRows.Refresh(); host.Captions(); host.RefreshBindings(); });
            carRows.Refresh();
            carPanel = host.Controller.GetChildById("pnlCarrier") as XUiC_TbmWindow;
            instance = this;
        }

        public override void Refresh()
        {
            GrowList();
            carRows.Refresh();
        }

        public override string Text()
        {
            return CarriersText();
        }

        public override bool Binding(string name, ref string value)
        {
            if (name == "tbmcarhas" || name == "tbmcarnone")
            {
                value = (SelectedCarrier() != null) == (name == "tbmcarhas") ? "true" : "false";
                return true;
            }

            return false;
        }

        public override void Update()
        {
            var carShown = carPanel != null && LaptopWindows.Open[TbmApps.Carriers.Index] && !LaptopWindows.Min[TbmApps.Carriers.Index];
            if (carShown)
            {
                var chosen = SelectedCarrier();
                // also when the app has just been shown (the carrier chosen then was not loaded into the panel yet), and after the carrier's own window was used on another one
                if (chosen != null && (!carPanelWasShown || carPanel.CarrierId != chosen.entityId))
                {
                    carPanel.Attach(host.Player, chosen);
                }
            }

            carPanelWasShown = carShown;
        }

        public override void GoTo(LaptopItem it)
        {
            if (it.App == TbmApps.Carriers)
            {
                var at = Carriers().FindIndex(v => v.entityId == (int)it.Data);
                if (at >= 0)
                {
                    Sel = at;
                }
            }
        }

        public override void AddItems(List<LaptopItem> all)
        {
            var me = host.Player;
            foreach (var v in Carriers())
            {
                float progress;
                var live = BoringJobs.DescribeLive(v.entityId, new Vector3i(v.position), out progress);
                var halted = BoringJobs.DescribeHalted(v.entityId, new Vector3i(v.position));
                var state = live.Length > 0 ? live.Replace("\n", " ") : halted.Length > 0 ? halted : "idle";
                var away = me != null ? Mathf.RoundToInt(Vector3.Distance(v.position, me.position)) + " m away, " : "";
                all.Add(new LaptopItem { App = TbmApps.Carriers, Data = v.entityId, Text = "[ffc828]Carrier " + v.entityId + "[-]  " + away + state, Find = "carrier " + v.entityId + " " + state });
            }

            var vm = VehicleManager.Instance;
            if (vm != null)
            {
                foreach (var e in vm.vehiclesUnloaded)
                {
                    EntityClass ec;
                    if (EntityClass.list.TryGetValue(e.entityClass, out ec) && ec.entityClassName == CarrierInfo.EntityName)
                    {
                        all.Add(new LaptopItem { App = TbmApps.Carriers, Data = e.id, Text = "[ffc828]Carrier " + e.id + "[-]  not loaded, at " + Pos(e.pos), Find = "carrier " + e.id + " not loaded" });
                    }
                }
            }
        }

        private static int hasCarrierFrame = -1;
        private static bool hasCarrier;

        /// <summary>Whether any carrier is loaded (worked out once a frame: the window scale asks every frame).</summary>
        internal static bool HasCarrier()
        {
            if (hasCarrierFrame != Time.frameCount)
            {
                hasCarrierFrame = Time.frameCount;
                hasCarrier = Carriers().Count > 0;
            }

            return hasCarrier;
        }

        internal static List<EntityVehicle> Carriers()
        {
            var list = new List<EntityVehicle>();
            var world = GameManager.Instance.World;
            if (world != null)
            {
                foreach (var e in world.Entities.list)
                {
                    var v = e as EntityVehicle;
                    if (v != null && CarrierInfo.IsCarrier(v))
                    {
                        list.Add(v);
                    }
                }
            }

            return list;
        }

        internal static EntityVehicle SelectedCarrier()
        {
            var list = Carriers();
            return list.Count == 0 ? null : list[Mathf.Clamp(Sel, 0, list.Count - 1)];
        }

        /// <summary>The rows of the Carriers app: one per carrier in the world, with its distance and a short state, and a bar for the program's progress.</summary>
        private List<RowList.Row> CarrierRows()
        {
            var rows = new List<RowList.Row>();
            var me = host.Player;
            foreach (var v in Carriers())
            {
                float progress;
                var live = BoringJobs.DescribeLive(v.entityId, new Vector3i(v.position), out progress);
                var halted = BoringJobs.DescribeHalted(v.entityId, new Vector3i(v.position));
                var state = live.Length > 0 ? live.Split(' ')[0] + (progress > 0f ? "  " + Mathf.RoundToInt(progress * 100f) + "%" : "") : halted.Length > 0 ? halted.Split(' ')[0].ToUpperInvariant() : "idle";
                var away = me != null ? Mathf.RoundToInt(Vector3.Distance(v.position, me.position)) + " m" : "";
                rows.Add(new RowList.Row { Text = "[ffc828]Carrier " + v.entityId + "[-]   " + away + "\n" + state, Progress = live.Length > 0 ? progress : -1f, Led = BoringJobs.CarrierLed(v.entityId) });
            }

            return rows;
        }

        /// <summary>The note under the carrier list: none in the world, or how many are not loaded.</summary>
        private string CarriersText()
        {
            var s = new StringBuilder();
            var unloaded = 0;
            var vm = VehicleManager.Instance;
            if (vm != null)
            {
                foreach (var e in vm.vehiclesUnloaded)
                {
                    EntityClass ec;
                    if (EntityClass.list.TryGetValue(e.entityClass, out ec) && ec.entityClassName == CarrierInfo.EntityName)
                    {
                        unloaded++;
                    }
                }
            }

            if (unloaded > 0)
            {
                s.Append((s.Length > 0 ? " " : "") + unloaded + (unloaded == 1 ? " more is" : " more are") + " too far away to be loaded (the dim dots on the map: right-click one and choose Load it).");
            }

            return s.ToString();
        }

        private static string Pos(Vector3 p)
        {
            return Mathf.RoundToInt(p.x) + ", " + Mathf.RoundToInt(p.z);
        }
    }
}

using System.Collections.Generic;
using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The Shafts app of the laptop: the list of shaft diggers and the digger's panel inside its window.</summary>
    internal sealed class ShaftsApp : LaptopAppUi
    {
        /// <summary>The chosen row (an index into the diggers). Static: the maps choose a digger before the laptop is open.</summary>
        public static int Sel;

        private RowList shaftRows;
        private XUiC_TbmShaftPanel shaftPanel;      // the shaft digger panel inside the Shafts app
        private bool shaftPanelWasShown;

        public override LaptopApp App => TbmApps.Shafts;

        /// <summary>The Shafts app with this digger chosen.</summary>
        public static void Choose(int diggerId)
        {
            var at = Diggers().FindIndex(d => d.Id == diggerId);
            if (at >= 0)
            {
                Sel = at;
            }
        }

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            shaftRows = new RowList(host.Controller, 2, 8, ShaftRows, () => Sel, n => Sel = n);
            shaftRows.Wire(host.Controller, () => { shaftRows.Refresh(); host.Captions(); host.RefreshBindings(); });
            shaftRows.Refresh();
            shaftPanel = host.Controller.GetChildById("pnlShaft") as XUiC_TbmShaftPanel;
        }

        public override void Refresh()
        {
            shaftRows.Refresh();
        }

        public override void Update()
        {
            var shaftShown = shaftPanel != null && LaptopWindows.Open[TbmApps.Shafts.Index] && !LaptopWindows.Min[TbmApps.Shafts.Index];
            if (shaftShown)
            {
                var chosen = SelectedDigger();
                if (!shaftPanelWasShown || shaftPanel.Current != chosen)
                {
                    shaftPanel.Attach(chosen);
                }
            }

            shaftPanelWasShown = shaftShown;
        }

        public override void GoTo(LaptopItem it)
        {
            if (it.App == TbmApps.Shafts)
            {
                Choose((int)it.Data);
            }
        }

        public override void AddItems(List<LaptopItem> all)
        {
            var me = host.Player;
            foreach (var g in Diggers())
            {
                float gp;
                var gstate = BoringJobs.DescribeShaft(g.Pos, out gp);
                var gaway = me != null ? Mathf.RoundToInt(Vector3.Distance(new Vector3(g.Pos.x, g.Pos.y, g.Pos.z), me.position)) + " m away, " : "";
                all.Add(new LaptopItem { App = TbmApps.Shafts, Data = g.Id, Text = "[ffc828]Shaft digger " + g.Id + "[-]" + (g.Spawned ? " (tunnel)" : "") + "  " + gaway + gstate, Find = "shaft digger " + g.Id + " " + gstate });
            }
        }

        /// <summary>The shaft diggers, in the order of their ids.</summary>
        private static List<Digger> Diggers()
        {
            var list = new List<Digger>(ShaftDiggers.List);
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }

        private static Digger SelectedDigger()
        {
            var list = Diggers();
            return list.Count == 0 ? null : list[Mathf.Clamp(Sel, 0, list.Count - 1)];
        }

        private List<RowList.Row> ShaftRows()
        {
            var rows = new List<RowList.Row>();
            var me = host.Player;
            foreach (var d in Diggers())
            {
                float progress;
                var state = BoringJobs.DescribeShaft(d.Pos, out progress, d.EntityId);
                var away = me != null ? Mathf.RoundToInt(Vector3.Distance(new Vector3(d.Pos.x, d.Pos.y, d.Pos.z), me.position)) + " m" : "";
                rows.Add(new RowList.Row { Text = "[ffc828]Shaft digger " + d.Id + "[-]" + (d.Spawned ? " (tunnel)" : "") + "   " + away + "\n" + state, Progress = progress > 0f ? progress : -1f, Led = BoringJobs.ShaftLed(d.Pos, d.EntityId) });
            }

            return rows;
        }
    }
}

using System;
using System.Collections.Generic;
using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The Everything app of the laptop: one searchable list of what every other app has (plans, carriers, shaft diggers, drones, surveys), and GO TO, which jumps to the app the chosen item belongs to.</summary>
    internal sealed class EverythingApp : LaptopAppUi
    {
        private static int allSel;
        private RowList allRows;
        private XUiC_TextInput txtSearch;

        public override LaptopApp App => LaptopApps.Everything;

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            txtSearch = (XUiC_TextInput)host.Controller.GetChildById("searchInput");
            if (txtSearch != null)
            {
                txtSearch.OnChangeHandler += (_, text, fromCode) =>
                {
                    allSel = 0;
                    host.RefreshBindings();
                };
            }

            allRows = new RowList(host.Controller, 5, 7, AllRows, () => allSel, n => allSel = n);
            allRows.Wire(host.Controller, () => { allRows.Refresh(); host.Captions(); host.RefreshBindings(); });
            allRows.Refresh();
            host.Press("btnAllGo", GoToItem);
        }

        public override void Refresh()
        {
            allRows.Refresh();
        }

        public override string Text()
        {
            return Items().Count > 0 ? "" : txtSearch != null && txtSearch.Text.Length > 0 ? "Nothing matches that." : "Nothing planned or deployed yet.";
        }

        /// <summary>Everything the apps list, narrowed by the words in the search box (each word has to be somewhere in the line).</summary>
        private List<LaptopItem> Items()
        {
            var all = new List<LaptopItem>();
            foreach (var app in host.Apps)
            {
                app.AddItems(all);
            }

            var words = (txtSearch != null ? txtSearch.Text : "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return words.Length == 0 ? all : all.FindAll(it =>
            {
                var hay = it.Find.ToLowerInvariant();
                foreach (var w in words)
                {
                    if (!hay.Contains(w))
                    {
                        return false;
                    }
                }

                return true;
            });
        }

        /// <summary>GO TO: jump to the app the chosen item belongs to, with it selected there.</summary>
        private void GoToItem()
        {
            var list = Items();
            if (list.Count == 0)
            {
                return;
            }

            var it = list[Mathf.Clamp(allSel, 0, list.Count - 1)];
            if (it.Plan != null && it.Plan != ProjectRecords.ActivePlan)
            {
                ProjectRecords.SelectPlan(it.Plan);
                RoutePreview.Clear(); // the proposals on show belonged to the plan before
                RouteMap.Invalidate();
            }

            foreach (var app in host.Apps)
            {
                app.GoTo(it);
            }

            LaptopWindows.Show(it.Tab);
            LaptopWindows.Settings[it.Tab] = false;
        }

        private List<RowList.Row> AllRows()
        {
            var list = Items();
            if (list.Count > 0)
            {
                allSel = Mathf.Clamp(allSel, 0, list.Count - 1);
            }

            return list.ConvertAll(it => new RowList.Row { Text = it.Text, Progress = -1f });
        }
    }
}

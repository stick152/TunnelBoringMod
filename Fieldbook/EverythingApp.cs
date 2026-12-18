using System;
using System.Collections.Generic;
using FieldbookCore;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>The Everything app of the laptop: one searchable list of what every other app has (plans, carriers, shaft diggers, drones, surveys), and GO TO, which jumps to the app the chosen item belongs to.</summary>
    internal sealed class EverythingApp : LaptopAppUi
    {
        private static int allSel, kindSel;
        private static readonly string[][] Kinds = { null, new[] { "plans", "map", "surveys" }, new[] { "carriers" }, new[] { "drones" }, new[] { "shafts" } };
        private RowList allRows;
        private XUiC_TextInput txtSearch;

        public override LaptopApp App => FbApps.Everything;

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

            allRows = new RowList(host.Controller, 5, 8, AllRows, () => allSel, n => allSel = n);
            allRows.Wire(host.Controller, () => { allRows.Refresh(); host.Captions(); host.RefreshBindings(); });
            allRows.Refresh();
            allRows.DoubleClick = GoToItem;
            host.Press("btnAllGo", GoToItem);
            for (var k = 0; k < Kinds.Length; k++)
            {
                var kind = k;
                host.Press("btnEvSg" + k, () =>
                {
                    kindSel = kind;
                    allSel = 0;
                    host.RefreshBindings();
                });
            }
        }

        public override void Refresh()
        {
            allRows.Refresh();
        }

        public override bool Binding(string name, ref string value)
        {
            if (name.Length == 7 && name.StartsWith("tbmevl", StringComparison.Ordinal) && name[6] >= '0' && name[6] < '0' + Kinds.Length)
            {
                value = kindSel == name[6] - '0' ? "true" : "false";
                return true;
            }

            return false;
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

            if (kindSel > 0)
            {
                all = all.FindAll(it => Array.IndexOf(Kinds[kindSel], it.App.Id) >= 0);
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
            foreach (var app in host.Apps)
            {
                app.GoTo(it);
            }

            LaptopWindows.Show(it.Tab);
            LaptopWindows.Settings[it.Tab] = false;
        }

        /// <summary>The kind word at the front of a row (written by each app in the old selection yellow) takes the colour of the app it belongs to.</summary>
        private static string Tinted(LaptopItem it)
        {
            var a = it.App.AccentNow();
            return a == null ? it.Text : it.Text.Replace("[ffc828]", "[" + a[0].ToString("x2") + a[1].ToString("x2") + a[2].ToString("x2") + "]");
        }

        private List<RowList.Row> AllRows()
        {
            var list = Items();
            if (list.Count > 0)
            {
                allSel = Mathf.Clamp(allSel, 0, list.Count - 1);
            }

            return list.ConvertAll(it => new RowList.Row { Text = Tinted(it), Progress = -1f });
        }
    }
}

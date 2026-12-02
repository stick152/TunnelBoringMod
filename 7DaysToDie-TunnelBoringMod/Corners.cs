using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Four small panels floating in the corners of the map, shown in TBM mode only: the plan card (top left), the survey card (top right), the legend
    /// (bottom left) and the key hints (bottom right). Each is a dark backing and a label that copies the font of the map's own cursor line.
    /// </summary>
    public static class Corners
    {
        private sealed class Panel
        {
            public GameObject Root;
            public UITexture Back;
            public UILabel Label;
            public string Text = "";
        }

        private static readonly Panel[] Panels = new Panel[4]; // 0 top left, 1 top right, 2 bottom left, 3 bottom right
        private static Texture2D backTex;
        private static float nextBuild;
        private const int Margin = 6, Pad = 6, Side = 712;

        private static XUiC_MapStats stats; // the game's own clock, elevation and trader block in the bottom left

        public static void Hide()
        {
            if (stats != null && stats.ViewComponent != null && !stats.ViewComponent.IsVisible)
            {
                stats.ViewComponent.IsVisible = true; // give the map back its own corner
            }

            foreach (var p in Panels)
            {
                if (p != null && p.Root != null && p.Root.activeSelf)
                {
                    p.Root.SetActive(false);
                }
            }
        }

        public static void Tick(XUiC_MapArea area)
        {
            var source = area.uiLblCursorPos != null ? area.uiLblCursorPos.label : null;
            if (source == null)
            {
                return;
            }

            if (stats == null)
            {
                stats = area.GetChildByType<XUiC_MapStats>();
            }

            if (stats != null && stats.ViewComponent != null && stats.ViewComponent.IsVisible)
            {
                stats.ViewComponent.IsVisible = false; // our map: the bottom left shows what the route work needs instead
            }

            if (Time.time >= nextBuild)
            {
                nextBuild = Time.time + 0.4f;
                Set(area, source, 0, PlanCard());
                Set(area, source, 1, SurveyCard());
                Set(area, source, 2, Legend());
                Set(area, source, 3, Hints());
            }
        }

        private static string PlanCard()
        {
            var plan = ProjectRecords.ActivePlan ?? ProjectRecords.Plans.FindLast(p => p.HasEnd);
            if (plan == null)
            {
                return "";
            }

            var s = new StringBuilder("[ffc828]" + plan.Name + "[-]");
            if (!plan.HasEnd)
            {
                return s + "\nSTART placed, END to place";
            }

            double dx = plan.End.x - plan.Start.x, dz = plan.End.z - plan.Start.z;
            s.Append("   " + System.Math.Sqrt(dx * dx + dz * dz).ToString("0") + " m, ground " + plan.Start.y + " to " + plan.End.y);
            for (var i = 0; i < RoutePreview.Alts.Count; i++)
            {
                var a = RoutePreview.Alts[i];
                var c = RoutePreview.ColorOf(a.Name);
                var tag = "[" + c.r.ToString("x2") + c.g.ToString("x2") + c.b.ToString("x2") + "]";
                s.Append("\n" + (RoutePreview.Proposal && i == RoutePreview.Active ? "> " : "   ") + tag + a.Name + "[-]  " + a.Cells.Count + " m");
            }

            if (RouteProfile.Active)
            {
                foreach (var a in RouteProfile.BuiltRoutes())
                {
                    s.Append("\n" + (a.Id == RouteProfile.CurrentId ? "> " : "   ") + a.Id + "  " + a.Length + " m (built)");
                }
            }

            return s.ToString();
        }

        public static string SurveyCardText()
        {
            return SurveyCard();
        }

        private static string SurveyCard()
        {
            if (!Survey.Has)
            {
                return "";
            }

            var s = new StringBuilder("[ffc828]Survey[-] " + Survey.PlanName + " (" + (Survey.Tier >= 2 ? "deep" : "basic") + ")");
            var age = Survey.AgeText();
            if (age.Length > 0)
            {
                s.Append("\n" + age);
            }

            s.Append("\n" + (Survey.Columns - Survey.Unreadable) + " of " + Survey.Columns + " columns read");
            if (Survey.Unreadable > 0)
            {
                s.Append(", " + (100 * Survey.Unreadable / System.Math.Max(1, Survey.Columns)) + "% not loaded");
            }

            Line(s, HazardKind.Void);
            Line(s, HazardKind.Structure);
            if (Survey.Tier >= 2)
            {
                Line(s, HazardKind.Water);
                for (var i = 0; i < Survey.OreNames.Length; i++)
                {
                    if (Survey.OreCounts[i] > 0)
                    {
                        var oc = Survey.OreColors[i];
                        var on = Survey.OreFilter < 0 || Survey.OreFilter == i;
                        var hex = on ? oc.r.ToString("x2") + oc.g.ToString("x2") + oc.b.ToString("x2") : "606060"; // an ore the filter leaves out is greyed
                        s.Append("\n[" + hex + "]" + (Survey.OreFilter == i ? "> " : "") + Survey.OreNames[i] + "[-]  " + Survey.OreCounts[i]);
                    }
                }
            }

            return s.ToString();
        }

        private static void Line(StringBuilder s, HazardKind k)
        {
            var c = Survey.ColorOf(k);
            s.Append("\n[" + c.r.ToString("x2") + c.g.ToString("x2") + c.b.ToString("x2") + "]" + Survey.Name(k) + "[-]  " + Survey.Counts[(int)k]);
        }

        private static string Legend()
        {
            var s = new StringBuilder("[5ae66e]START[-]  [f0463c]END[-]  [ffbe28]plan line[-]");
            if (RoutePreview.Alts.Count > 0 || RoutePreview.Has)
            {
                s.Append("\n[ff9628]fastest[-]  [6edc6e]safest[-]  [be8cff]level[-]");
                if (RoutePreview.Alts.Exists(a => a.Name == "Richest"))
                {
                    s.Append("  [ffdc3c]richest[-]");
                }
            }

            var world = GameManager.Instance.World;
            if (world != null)
            {
                foreach (var e in world.Entities.list)
                {
                    var v = e as EntityVehicle;
                    if (v != null && CarrierInfo.IsCarrier(v))
                    {
                        s.Append("\nCarrier " + v.entityId + ": " + CarrierMarks.Status(v, false));
                    }
                }
            }

            return s.ToString();
        }

        private static string Hints()
        {
            if (RouteProfile.Active)
            {
                return "Top View: Home\nLength / Depth: End\nNext / Prev Route: , or .\nProgram Window: " + TbmKey.Key;
            }

            return "Menu: right-click\nSide View: Home (on a START\nor END: that plan)\nProgram Window: " + TbmKey.Key + (RoutePreview.Alts.Count > 1 ? "\nNext / Prev Route: , or ." : "");
        }

        private static void Set(XUiC_MapArea area, UILabel source, int index, string text)
        {
            var p = Panels[index];
            if (text.Length == 0)
            {
                if (p != null && p.Root != null && p.Root.activeSelf)
                {
                    p.Root.SetActive(false);
                }

                return;
            }

            if (p == null || p.Root == null)
            {
                p = Panels[index] = Make(area, source, index);
            }

            if (!p.Root.activeSelf)
            {
                p.Root.SetActive(true);
            }

            if (p.Text != text)
            {
                p.Text = text;
                p.Label.text = text;
                p.Label.MakePixelPerfect();
            }

            var size = p.Label.printedSize;
            var w = Mathf.CeilToInt(size.x) + 2 * Pad;
            var h = Mathf.CeilToInt(size.y) + 2 * Pad;
            p.Back.width = w;
            p.Back.height = h;
            var right = index == 1 || index == 3;
            var bottom = index >= 2;
            // the map's own space: its top left is (0, 0), x runs right and y runs down as negative numbers
            var x = right ? Side - Margin - w : Margin;
            var y = bottom ? -(Side - Margin - h) : -Margin;
            p.Root.transform.localPosition = new Vector3(x, y, 0f);
            p.Label.transform.localPosition = new Vector3(Pad, -Pad, 0f);
        }

        private static Panel Make(XUiC_MapArea area, UILabel source, int index)
        {
            if (backTex == null)
            {
                backTex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "TunnelBoringMod.CornerBack" };
                backTex.SetPixels32(new[] { new Color32(12, 10, 8, 190), new Color32(12, 10, 8, 190), new Color32(12, 10, 8, 190), new Color32(12, 10, 8, 190) });
                backTex.Apply();
            }

            var p = new Panel();
            p.Root = new GameObject("TunnelBoringModCorner" + index);
            p.Root.layer = area.transformSpritesParent.gameObject.layer;
            p.Root.transform.SetParent(area.transformSpritesParent, false);
            p.Back = p.Root.AddComponent<UITexture>();
            p.Back.mainTexture = backTex;
            p.Back.pivot = UIWidget.Pivot.TopLeft;
            p.Back.depth = 40;

            var labelObject = new GameObject("Label");
            labelObject.layer = p.Root.layer;
            labelObject.transform.SetParent(p.Root.transform, false);
            p.Label = labelObject.AddComponent<UILabel>();
            p.Label.pivot = UIWidget.Pivot.TopLeft;
            p.Label.depth = 41;
            p.Label.overflowMethod = UILabel.Overflow.ResizeFreely;
            p.Label.alignment = NGUIText.Alignment.Left;
            p.Label.bitmapFont = source.bitmapFont;
            p.Label.fontSize = 18; // small: four cards share a map 712 wide
            p.Label.color = new Color32(230, 226, 214, 255);
            p.Label.supportEncoding = true;
            return p;
        }
    }
}

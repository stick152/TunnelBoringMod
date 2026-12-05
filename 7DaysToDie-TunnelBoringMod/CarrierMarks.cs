using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The carriers on the top view of the map: a red diamond with a white edge at each one (the game only marks the player, who may be sitting on
    /// one). While a carrier is boring, the map is also kept on it: when it has been off the edge of the view for a moment, the map pans to it.
    /// </summary>
    public static class CarrierMarks
    {
        private sealed class Mark
        {
            public GameObject Root;
            public UITexture Widget;
        }

        private static readonly List<Mark> Marks = new List<Mark>();
        private static Texture2D tex;
        private static float offSince = -1f;
        private const int Size = 15, Edge = 40, FlightEdge = 140, View = 712;

        public static Digger HoveredDigger; // the shaft digger under the cursor (an orange square)
        private static readonly List<Mark> DigMarks = new List<Mark>();
        private static Texture2D digTex;
        private const int DigSize = 13;

        public static EntityVehicle Hovered; // the carrier under the cursor: P or the X button opens its program window from here

        /// <summary>One line of what a carrier is doing: boring (with its progress), stopped or blocked, or idle.</summary>
        public static string Status(EntityVehicle v, bool full)
        {
            float progress;
            var pos = new Vector3i(v.position);
            var live = BoringJobs.DescribeLive(v.entityId, pos, out progress);
            if (live.Length > 0)
            {
                return full ? live.Replace("\n", "  ") : live.Substring(0, Math.Max(0, live.IndexOf(' ') < 0 ? live.Length : live.IndexOf(' ')));
            }

            var halted = BoringJobs.DescribeHalted(v.entityId, pos);
            if (halted.Length > 0)
            {
                return full ? halted : halted.StartsWith("Blocked") ? "BLOCKED" : "STOPPED";
            }

            return "IDLE";
        }

        public static void Hide()
        {
            Hovered = null;
            HoveredDigger = null;
            foreach (var m in Marks.Concat(DigMarks))
            {
                if (m.Root != null && m.Root.activeSelf)
                {
                    m.Root.SetActive(false);
                }
            }

            offSince = -1f;
        }

        public static void Tick(XUiC_MapArea area)
        {
            var world = GameManager.Instance.World;
            if (world == null)
            {
                return;
            }

            var k = RouteMap.PixelsPerMetre / area.zoomScale;
            var used = 0;
            Hovered = null;
            var cursor = area.xui.playerUI.CursorController.GetScreenPosition();
            var at = area.screenPosToWorldPos((Vector3)cursor, false);
            var reach = 12.0 * area.zoomScale / RouteMap.PixelsPerMetre;
            var best = double.MaxValue;
            EntityVehicle follow = null;
            var me = world.GetPrimaryPlayer();
            var ridden = me != null ? me.AttachedToEntity as EntityVehicle : null;
            foreach (var e in world.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v == null || !CarrierInfo.IsCarrier(v))
                {
                    continue;
                }

                if (follow == null && BoringJobs.CarrierRunning(v.entityId) && (ridden == null || v == ridden || !BoringJobs.CarrierRunning(ridden.entityId)))
                {
                    follow = v;
                }

                if (area.bMouseOverMap)
                {
                    var dx = at.x - v.position.x;
                    var dz = at.z - v.position.z;
                    var d = Math.Sqrt(dx * dx + dz * dz);
                    if (d <= reach && d < best)
                    {
                        best = d;
                        Hovered = v;
                    }
                }

                var x = (v.position.x - area.mapMiddlePosPixel.x) * k + area.cTexMiddle.x;
                var y = (v.position.z - area.mapMiddlePosPixel.y) * k - area.cTexMiddle.y;
                var m = Get(area, used++);
                m.Root.SetActive(true);
                m.Widget.width = m.Widget.height = Size;
                m.Root.transform.localPosition = new Vector3(x, y, 0f);
            }

            // shaft diggers: an orange square each (the registry is on the host, so a client sees none)
            HoveredDigger = null;
            var digUsed = 0;
            var digBest = double.MaxValue;
            foreach (var dg in ShaftDiggers.List)
            {
                if (area.bMouseOverMap && Hovered == null)
                {
                    var ddx = at.x - (dg.Pos.x + 0.5f);
                    var ddz = at.z - (dg.Pos.z + 0.5f);
                    var dd = Math.Sqrt(ddx * ddx + ddz * ddz);
                    if (dd <= reach && dd < digBest)
                    {
                        digBest = dd;
                        HoveredDigger = dg;
                    }
                }

                var dm = GetDig(area, digUsed++);
                dm.Root.SetActive(true);
                dm.Widget.width = dm.Widget.height = DigSize;
                dm.Root.transform.localPosition = new Vector3((dg.Pos.x + 0.5f - area.mapMiddlePosPixel.x) * k + area.cTexMiddle.x, (dg.Pos.z + 0.5f - area.mapMiddlePosPixel.y) * k - area.cTexMiddle.y, 0f);
            }

            for (var i = digUsed; i < DigMarks.Count; i++)
            {
                if (DigMarks[i].Root != null && DigMarks[i].Root.activeSelf)
                {
                    DigMarks[i].Root.SetActive(false);
                }
            }

            if (HoveredDigger != null)
            {
                if (Input.GetKeyDown(TbmKey.Key) || InControl.InputManager.ActiveDevice.Action3.WasPressed)
                {
                    var ui2 = area.xui.playerUI;
                    var id = HoveredDigger.Id;
                    ui2.windowManager.Close("map");
                    XUiC_TbmLaptop.ShowDigger(id, ui2.entityPlayer as EntityPlayerLocal);
                    return;
                }

                if (area.uiLblCursorPos != null)
                {
                    float prog;
                    area.uiLblCursorPos.Text = "Shaft digger " + HoveredDigger.Id + "   " + BoringJobs.DescribeShaft(HoveredDigger.Pos, out prog) + "   (" + TbmKey.Key + " or X: open in Shafts)";
                    area.uiLblCursorPos.IsVisible = true;
                }
            }

            if (Hovered != null && (Input.GetKeyDown(TbmKey.Key) || InControl.InputManager.ActiveDevice.Action3.WasPressed))
            {
                var ui = area.xui.playerUI;
                Log.Out($"[{TunnelBoringModApi.ModId}] Program key on the map: carrier {Hovered.entityId}");
                var target = Hovered;
                ui.windowManager.Close("map");
                XUiC_TbmLaptop.OpenCarrier(ui.entityPlayer as EntityPlayerLocal, target.entityId);
                return;
            }

            if (Hovered != null && area.uiLblCursorPos != null)
            {
                area.uiLblCursorPos.Text = "Carrier " + Hovered.entityId + "   " + Status(Hovered, true) + "   (" + TbmKey.Key + " or X: program window)";
                area.uiLblCursorPos.IsVisible = true;
            }

            for (var i = used; i < Marks.Count; i++)
            {
                if (Marks[i].Root != null && Marks[i].Root.activeSelf)
                {
                    Marks[i].Root.SetActive(false);
                }
            }

            // keep what is being followed in view: a boring carrier, or the player on a survey flight. A short wait off the edge for a carrier (so a drag across
            // it is not fought), none for the flight, which keeps a wider margin; then the map pans to it
            var flying = SurveyFlight.Flying && me != null;
            if ((follow == null && !flying) || Input.GetMouseButton(0))
            {
                offSince = -1f;
                return;
            }

            var focus = flying ? SurveyFlight.Focus(me) : follow.position;
            var edge = flying ? FlightEdge : Edge;
            var fx = (focus.x - area.mapMiddlePosPixel.x) * k + area.cTexMiddle.x;
            var fy = (focus.z - area.mapMiddlePosPixel.y) * k - area.cTexMiddle.y;
            var outside = fx < edge || fx > View - edge || fy > -edge || fy < -(View - edge);
            if (!outside)
            {
                offSince = -1f;
                return;
            }

            if (offSince < 0f)
            {
                offSince = Time.time;
            }
            else if (flying || Time.time - offSince > 1f)
            {
                area.PositionMapAt(new Vector3(focus.x, 0f, focus.z));
                offSince = -1f;
            }
        }

        private static Mark GetDig(XUiC_MapArea area, int index)
        {
            while (DigMarks.Count <= index)
            {
                DigMarks.Add(new Mark());
            }

            var m = DigMarks[index];
            if (m.Root != null)
            {
                return m;
            }

            if (digTex == null)
            {
                digTex = new Texture2D(DigSize, DigSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.DiggerMark" };
                var px = new Color32[DigSize * DigSize];
                for (var y = 0; y < DigSize; y++)
                {
                    for (var x = 0; x < DigSize; x++)
                    {
                        var edge = x == 0 || y == 0 || x == DigSize - 1 || y == DigSize - 1;
                        var centre = x >= 4 && x <= DigSize - 5 && y >= 4 && y <= DigSize - 5;
                        px[y * DigSize + x] = edge ? new Color32(255, 255, 255, 255) : centre ? new Color32(40, 25, 10, 255) : new Color32(255, 150, 30, 255);
                    }
                }

                digTex.SetPixels32(px);
                digTex.Apply();
            }

            m.Root = new GameObject("TunnelBoringModDiggerMark" + index);
            m.Root.layer = area.transformSpritesParent.gameObject.layer;
            m.Root.transform.SetParent(area.transformSpritesParent, false);
            m.Widget = m.Root.AddComponent<UITexture>();
            m.Widget.depth = 30;
            m.Widget.mainTexture = digTex;
            return m;
        }

        private static Mark Get(XUiC_MapArea area, int index)
        {
            while (Marks.Count <= index)
            {
                Marks.Add(new Mark());
            }

            var m = Marks[index];
            if (m.Root != null)
            {
                return m;
            }

            if (tex == null)
            {
                tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.CarrierMark" };
                var px = new Color32[Size * Size];
                var mid = Size / 2;
                for (var y = 0; y < Size; y++)
                {
                    for (var x = 0; x < Size; x++)
                    {
                        var d = Math.Abs(x - mid) + Math.Abs(y - mid);
                        px[y * Size + x] = d <= mid - 1 ? (d >= mid - 2 ? new Color32(255, 255, 255, 255) : new Color32(235, 60, 50, 255)) : new Color32(0, 0, 0, 0);
                    }
                }

                tex.SetPixels32(px);
                tex.Apply();
            }

            m.Root = new GameObject("TunnelBoringModCarrierMark" + index);
            m.Root.layer = area.transformSpritesParent.gameObject.layer;
            m.Root.transform.SetParent(area.transformSpritesParent, false);
            m.Widget = m.Root.AddComponent<UITexture>();
            m.Widget.depth = 30;
            m.Widget.mainTexture = tex;
            return m;
        }
    }
}

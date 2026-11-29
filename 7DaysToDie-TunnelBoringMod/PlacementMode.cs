using System;
using HarmonyLib;
using InControl;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Placing a point with a line that follows the cursor from the plan's START: the map's own press (right click, or A on a controller)
    /// places the END where the line ends. Snapping makes the line run along a compass heading in steps of 45 degrees and a length in
    /// steps of 10 m, held with Left Shift or toggled with the right thumb stick press on a controller. Backspace or X on a controller cancels.
    /// Built to be used again for nodes and for moving a point (pick up, move the cursor, put down).
    /// </summary>
    public static class PlacementMode
    {
        private static Plan plan;
        private static bool padSnap;
        private static GameObject lineRoot, markRoot;
        private static UITexture lineWidget, markWidget;
        private static Texture2D lineTex, markTex;
        private static Vector3i snapped;

        public static bool Active { get { return plan != null; } }

        public static void Begin(Plan p)
        {
            plan = p;
            padSnap = false;
        }

        public static void Cancel()
        {
            plan = null;
            Hide();
        }

        public static void Hide()
        {
            if (lineRoot != null)
            {
                lineRoot.SetActive(false);
            }

            if (markRoot != null)
            {
                markRoot.SetActive(false);
            }
        }

        private static bool Snapping()
        {
            return padSnap || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }

        /// <summary>The point under the cursor, or the nearest point on a 45 degree heading, 10 m steps, when snapping.</summary>
        private static Vector3i Aim(XUiC_MapArea area)
        {
            var cursor = area.xui.playerUI.CursorController.GetScreenPosition();
            var at = area.screenPosToWorldPos((Vector3)cursor, false);
            double x = at.x, z = at.z;
            if (Snapping())
            {
                double dx = x - plan.Start.x, dz = z - plan.Start.z;
                var dist = Math.Sqrt(dx * dx + dz * dz);
                var heading = Math.Round(Math.Atan2(dx, dz) * 180.0 / Math.PI / 45.0) * 45.0 * Math.PI / 180.0;
                dist = Math.Max(10.0, Math.Round(dist / 10.0) * 10.0);
                x = plan.Start.x + Math.Sin(heading) * dist;
                z = plan.Start.z + Math.Cos(heading) * dist;
            }

            var world = GameManager.Instance.World;
            var ix = (int)Math.Floor(x);
            var iz = (int)Math.Floor(z);
            return new Vector3i(ix, world != null ? (int)world.GetHeightAt(ix + 0.5f, iz + 0.5f) : plan.Start.y, iz);
        }

        /// <summary>Called every frame the top view shows. Returns after drawing the line and the readout.</summary>
        public static void Tick(XUiC_MapArea area)
        {
            if (plan == null)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Backspace) || InputManager.ActiveDevice.Action3.WasPressed)
            {
                var cancelled = plan;
                Cancel();
                MapMenu.DiscardPlan(area, cancelled);
                GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, cancelled.Name + " cancelled.");
                return;
            }

            if (InputManager.ActiveDevice.RightStickButton.WasPressed)
            {
                padSnap = !padSnap;
            }

            snapped = Aim(area);
            Draw(area);
            area.uiLblCursorPos.Text = RouteInfo.Describe(plan.Name + " END", plan.Start, snapped) + (Snapping() ? "   SNAP" : "") + "   (press to place, Backspace or X cancels, Shift or right stick snaps)";
            area.uiLblCursorPos.IsVisible = true;
        }

        private static void Make(XUiC_MapArea area)
        {
            if (lineRoot != null)
            {
                return;
            }

            lineTex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, name = "TunnelBoringMod.PlaceLine" };
            lineTex.SetPixels32(new[] { new Color32(255, 190, 40, 230), new Color32(255, 190, 40, 230), new Color32(255, 190, 40, 230), new Color32(255, 190, 40, 230) });
            lineTex.Apply();
            lineRoot = new GameObject("TunnelBoringModPlaceLine");
            lineRoot.layer = area.transformSpritesParent.gameObject.layer;
            lineRoot.transform.SetParent(area.transformSpritesParent, false);
            lineWidget = lineRoot.AddComponent<UITexture>();
            lineWidget.depth = 1;
            lineWidget.mainTexture = lineTex;

            markTex = new Texture2D(11, 11, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, name = "TunnelBoringMod.PlaceMark" };
            var px = new Color32[11 * 11];
            for (var y = 0; y < 11; y++)
            {
                for (var x = 0; x < 11; x++)
                {
                    var edge = x == 0 || y == 0 || x == 10 || y == 10 || x == 1 || y == 1 || x == 9 || y == 9;
                    px[y * 11 + x] = edge ? new Color32(255, 190, 40, 255) : new Color32(18, 16, 14, 255);
                }
            }

            markTex.SetPixels32(px);
            markTex.Apply();
            markRoot = new GameObject("TunnelBoringModPlaceMark");
            markRoot.layer = area.transformSpritesParent.gameObject.layer;
            markRoot.transform.SetParent(area.transformSpritesParent, false);
            markWidget = markRoot.AddComponent<UITexture>();
            markWidget.depth = 2;
            markWidget.mainTexture = markTex;
        }

        private static Vector3 Screen(XUiC_MapArea area, double wx, double wz, float k)
        {
            return new Vector3((float)((wx - area.mapMiddlePosPixel.x) * k + area.cTexMiddle.x), (float)((wz - area.mapMiddlePosPixel.y) * k - area.cTexMiddle.y), 0f);
        }

        private static void Draw(XUiC_MapArea area)
        {
            Make(area);
            var k = RouteMap.PixelsPerMetre / area.zoomScale;
            double ax = plan.Start.x + 0.5, az = plan.Start.z + 0.5, bx = snapped.x + 0.5, bz = snapped.z + 0.5;
            var length = Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
            lineRoot.SetActive(true);
            lineWidget.width = Math.Max(1, (int)Math.Round(length * k));
            lineWidget.height = 3;
            lineRoot.transform.localPosition = Screen(area, (ax + bx) / 2, (az + bz) / 2, k);
            lineRoot.transform.localEulerAngles = new Vector3(0f, 0f, (float)(Math.Atan2(bz - az, bx - ax) * 180.0 / Math.PI));
            markRoot.SetActive(true);
            markWidget.width = 13;
            markWidget.height = 13;
            markRoot.transform.localPosition = Screen(area, bx, bz, k);
        }

        /// <summary>The map's own press (right click, A) while placing: put the END where the line ends.</summary>
        public static void Commit(XUiC_MapArea area)
        {
            var p = plan;
            var at = snapped;
            Cancel();
            ProjectRecords.SetPlanEnd(p, at);
            MapMenu.AddWaypoint(area, at, "TBM " + p.Name + " END");
            RouteMap.Invalidate();
        }
    }

    /// <summary>While a point is being placed the map's press places it instead of opening the menu.</summary>
    [HarmonyPatch(typeof(XUiC_MapArea), "OpenWaypointPopup")]
    public static class PlacementPressPatch
    {
        public static bool Prefix(XUiC_MapArea __instance)
        {
            if (PlacementMode.Active && !RouteProfile.Active)
            {
                PlacementMode.Commit(__instance);
                return false;
            }

            return true;
        }
    }
}

using Audio;
using Platform;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Entries this mod adds to the map's right-click (keyboard) or A (controller) popup, <c>mapAreaSetWaypoint</c> in the game's windows.xml:
    /// the rows are appended by this mod's windows.xml, and the game only wires up its own first two, so the handlers are attached here.
    /// The popup is the game's, so mouse, keyboard and controller navigation of the rows are the game's too.
    /// </summary>
    public static class MapMenu
    {
        private static XUiController profileEntry, viewEntry;
        private static NavObject lastPin;
        private static float lastPinAt;

        /// <summary>A moment after a pin was placed: is it on the map? If the map has not made its icon, ask it to, and say what was found.</summary>
        public static void CheckPin(XUiC_MapArea area)
        {
            if (lastPin == null || Time.time - lastPinAt < 1.5f)
            {
                return;
            }

            var nav = lastPin;
            lastPin = null;
            var onMap = area.keyToNavObject.ContainsKey(nav.Key);
            Log.Out($"[{TunnelBoringModApi.ModId}] Pin check: nav object {nav.Key} on the map {onMap}, hidden {nav.hiddenOnMap}, active {nav.IsActive}, map settings {(nav.CurrentMapSettings != null)}");
            if (!onMap)
            {
                area.updateNavObjectList();
                Log.Out($"[{TunnelBoringModApi.ModId}] Pin check: asked the map to refresh, now on the map {area.keyToNavObject.ContainsKey(nav.Key)}");
            }
        }

        private static XUiC_MapArea AreaOf(XUiController any)
        {
            var window = any.xui.GetWindow("mapArea");
            return window != null ? window.Controller as XUiC_MapArea : null;
        }

        public static void Attach(XUiC_MapPopupList list)
        {
            profileEntry = list.GetChildById("optTbmProfile");
            Log.Out($"[{TunnelBoringModApi.ModId}] Map menu: profile entry {(profileEntry != null ? "found" : "NOT found")}, popup has {list.Children.Count} rows");
            if (profileEntry != null)
            {
                profileEntry.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        area.closeAllPopups();
                        RouteProfile.Toggle(area);
                    }
                };
            }

            var pin = list.GetChildById("optTbmPin");
            if (pin != null)
            {
                pin.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        PlacePin(area);
                    }
                };
            }

            var clear = list.GetChildById("optTbmClear");
            if (clear != null)
            {
                clear.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        ClearPins(area);
                    }
                };
            }

            viewEntry = list.GetChildById("optTbmView");
            if (viewEntry != null)
            {
                viewEntry.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        area.closeAllPopups();
                        RouteProfile.ToggleView(area);
                    }
                };
            }

            var next = list.GetChildById("optTbmNext");
            if (next != null)
            {
                next.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        area.closeAllPopups();
                        RouteProfile.Next(area);
                    }
                };
            }
        }

        private const string PinPrefix = "TBM ";
        private const string PinIcon = "ui_game_symbol_map_cave";

        private static bool IsPin(Waypoint w)
        {
            return w.name.Text != null && w.name.Text.StartsWith(PinPrefix);
        }

        /// <summary>A saved waypoint named "TBM n" where the popup was opened. Not in the profile, where the map does not show the world.</summary>
        private static void PlacePin(XUiC_MapArea area)
        {
            area.closeAllPopups();
            if (RouteProfile.Active)
            {
                GameManager.ShowTooltip(GameManager.Instance.World.GetPrimaryPlayer(), "Pins go on the plan view: switch with TBM PLAN first.");
                return;
            }

            var player = area.xui.playerUI.entityPlayer;
            var number = 1;
            foreach (var w in player.Waypoints.Collection.list)
            {
                if (IsPin(w) && int.TryParse(w.name.Text.Substring(PinPrefix.Length), out var k) && k >= number)
                {
                    number = k + 1;
                }
            }

            var wp = new Waypoint();
            wp.pos = World.worldToBlockPos(area.screenPosToWorldPos(area.nextMarkerMousePosition, true));
            wp.icon = PinIcon;
            wp.name.Update(PinPrefix + number, PlatformManager.MultiPlatform.User.PlatformUserId);
            player.Waypoints.Collection.Add(wp);
            wp.navObject = NavObjectManager.Instance.RegisterNavObject("waypoint", wp.pos.ToVector3(), wp.icon);
            wp.navObject.IsActive = false;
            wp.navObject.name = wp.name.Text;
            wp.navObject.hiddenOnMap = false;
            lastPin = wp.navObject;
            lastPinAt = Time.time;
            Log.Out($"[{TunnelBoringModApi.ModId}] Pin {wp.name.Text} placed at {wp.pos}, nav object {wp.navObject.Key}");
            var list = area.Parent.GetChildById("waypointList") as XUiC_MapWaypointList;
            if (list != null)
            {
                list.UpdateWaypointsList();
            }

            Manager.PlayInsidePlayerHead("ui_waypoint_add");
        }

        private static void ClearPins(XUiC_MapArea area)
        {
            area.closeAllPopups();
            var player = area.xui.playerUI.entityPlayer;
            var gone = player.Waypoints.Collection.list.FindAll(IsPin);
            foreach (var w in gone)
            {
                player.Waypoints.Collection.Remove(w);
                if (w.navObject != null)
                {
                    NavObjectManager.Instance.UnRegisterNavObject(w.navObject);
                }
            }

            var list = area.Parent.GetChildById("waypointList") as XUiC_MapWaypointList;
            if (list != null)
            {
                list.UpdateWaypointsList();
            }

            Manager.PlayInsidePlayerHead(gone.Count > 0 ? "ui_waypoint_delete" : "ui_denied");
        }

        /// <summary>The popup opens: the first entry reads PLAN while the profile shows, PROFILE otherwise.</summary>
        public static void Refresh()
        {
            if (profileEntry == null)
            {
                return;
            }

            var name = profileEntry.GetChildById("Name");
            var label = name != null ? name.ViewComponent as XUiV_Label : null;
            if (label != null)
            {
                label.Text = RouteProfile.Active ? "TBM PLAN" : "TBM PROFILE";
            }

            var view = viewEntry != null ? viewEntry.GetChildById("Name") : null;
            var viewLabel = view != null ? view.ViewComponent as XUiV_Label : null;
            if (viewLabel != null)
            {
                viewLabel.Text = RouteProfile.DepthView ? "TBM LENGTH" : "TBM DEPTH";
            }
        }
    }

    [HarmonyPatch(typeof(XUiC_MapPopupList), "Init")]
    public static class MapPopupInitPatch
    {
        public static void Postfix(XUiC_MapPopupList __instance)
        {
            MapMenu.Attach(__instance);
        }
    }

    [HarmonyPatch(typeof(XUiC_MapArea), "OpenWaypointPopup")]
    public static class MapPopupOpenPatch
    {
        public static void Postfix()
        {
            MapMenu.Refresh();
        }
    }
}

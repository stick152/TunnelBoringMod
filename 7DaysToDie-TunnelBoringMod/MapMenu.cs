using System;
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
        private static XUiController profileEntry, viewEntry, planEntry, proposeEntry, carStopEntry, digStopEntry;
        private static Plan menuPlan;            // what the popup was opened on: a plan's START or END,
        private static Digger menuDigger; // a shaft digger's mark
        private static EntityVehicle menuCarrier; // or a carrier's mark (both when a carrier stands on the START); neither on bare ground
        private static XUiC_MapPopupList popupList;
        private static readonly string[] EntryIds = { "optTbmProfile", "optTbmNext", "optTbmView", "optTbmPlan", "optTbmPropose", "optTbmSurvey", "optTbmUse", "optTbmDrone", "optTbmOre", "optTbmCarOpen", "optTbmCarStop", "optTbmDigOpen", "optTbmDigStop", "optTbmPlanDel" };
        private static XUiC_MapArea AreaOf(XUiController any)
        {
            var window = any.xui.GetWindow("mapArea");
            return window != null ? window.Controller as XUiC_MapArea : null;
        }

        public static void Attach(XUiC_MapPopupList list)
        {
            popupList = list;
            profileEntry = list.GetChildById("optTbmProfile");
            Tbm.Log.Out($"Map menu: profile entry {(profileEntry != null ? "found" : "NOT found")}, popup has {list.Children.Count} rows");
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

            planEntry = list.GetChildById("optTbmPlan");
            if (planEntry != null)
            {
                planEntry.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        PlanPoint(area);
                    }
                };
            }

            proposeEntry = list.GetChildById("optTbmPropose");
            if (proposeEntry != null)
            {
                proposeEntry.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        area.closeAllPopups();
                        PlanActions.Propose(area.xui);
                    }
                };
            }

            var planDel = list.GetChildById("optTbmPlanDel");
            if (planDel != null)
            {
                planDel.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    var plan = menuPlan;
                    if (area != null && plan != null)
                    {
                        area.closeAllPopups();
                        var name = plan.Name;
                        DiscardPlan(area, plan);
                        menuPlan = null;
                        GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, name + " deleted.");
                    }
                };
            }

            var carOpen = list.GetChildById("optTbmCarOpen");
            if (carOpen != null)
            {
                carOpen.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    var car = menuCarrier;
                    if (area != null && car != null)
                    {
                        var ui = area.xui.playerUI;
                        area.closeAllPopups();
                        ui.windowManager.Close("map");
                        LaptopLink.OpenCarrier(ui.entityPlayer as EntityPlayerLocal, car.entityId);
                    }
                };
            }

            carStopEntry = list.GetChildById("optTbmCarStop");
            if (carStopEntry != null)
            {
                carStopEntry.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    var car = menuCarrier;
                    if (area != null && car != null)
                    {
                        area.closeAllPopups();
                        var at = new Vector3i(car.position);
                        if (BoringJobs.CarrierRunning(car.entityId))
                        {
                            BoringService.RequestStop(at, car.entityId);
                            GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, "Stop sent to carrier " + car.entityId + ".");
                        }
                        else
                        {
                            BoringService.RequestHalted(at, area.xui.playerUI.entityPlayer as EntityPlayerLocal, car.entityId, 2);
                            GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, "Resume sent to carrier " + car.entityId + ".");
                        }
                    }
                };
            }

            var digOpen = list.GetChildById("optTbmDigOpen");
            if (digOpen != null)
            {
                digOpen.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    var dg = menuDigger;
                    if (area != null && dg != null)
                    {
                        var ui = area.xui.playerUI;
                        area.closeAllPopups();
                        ui.windowManager.Close("map");
                        LaptopLink.ShowDigger(dg.Id, ui.entityPlayer as EntityPlayerLocal);
                    }
                };
            }

            digStopEntry = list.GetChildById("optTbmDigStop");
            if (digStopEntry != null)
            {
                digStopEntry.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    var dg = menuDigger;
                    if (area != null && dg != null)
                    {
                        area.closeAllPopups();
                        if (DiggerRunning(dg))
                        {
                            BoringService.RequestStop(dg.Pos);
                            GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, "Stop sent to digger " + dg.Id + ".");
                        }
                        else
                        {
                            BoringService.RequestHalted(dg.Pos, area.xui.playerUI.entityPlayer as EntityPlayerLocal, 0, 2);
                            GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, "Resume sent to digger " + dg.Id + ".");
                        }
                    }
                };
            }

            var droneRow = list.GetChildById("optTbmDrone");
            if (droneRow != null)
            {
                droneRow.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        area.closeAllPopups();
                        var said = DroneCam.Toggle(area.xui.playerUI.entityPlayer as EntityPlayerLocal);
                        if (said != null)
                        {
                            GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, said);
                        }
                    }
                };
            }

            var oreRow = list.GetChildById("optTbmOre");
            if (oreRow != null)
            {
                oreRow.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        area.closeAllPopups();
                        Survey.NextOre();
                        GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, "Showing ore: " + Survey.OreFilterName().ToLowerInvariant());
                    }
                };
            }

            var use = list.GetChildById("optTbmUse");
            if (use != null)
            {
                use.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        area.closeAllPopups();
                        PlanActions.UseRoute(area.xui, menuCarrier);
                    }
                };
            }

            var survey = list.GetChildById("optTbmSurvey");
            if (survey != null)
            {
                survey.OnPress += (_, __) =>
                {
                    var area = AreaOf(list);
                    if (area != null)
                    {
                        area.closeAllPopups();
                        PlanActions.RunSurvey(area.xui);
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

        /// <summary>Cancelling a plan being laid: the plan and its START waypoint go (a START cannot be moved yet, so there is nothing to keep it for).</summary>
        public static void DiscardPlan(XUiC_MapArea area, Plan plan)
        {
            Survey.Forget(plan);
            ProjectRecords.RemovePlan(plan);
            PlanActions.DropProposal();
            RouteMap.Invalidate();
            var list = area.Parent.GetChildById("waypointList") as XUiC_MapWaypointList;
            if (list != null)
            {
                list.UpdateWaypointsList();
            }

            Manager.PlayInsidePlayerHead("ui_waypoint_delete");
        }

        /// <summary>NEW PLAN: a plan starts where the popup was opened (a START waypoint) and the line to its END follows the cursor; PLAN END (after a cancel): the line comes back; once the END is placed the next use starts another plan.</summary>
        private static void PlanPoint(XUiC_MapArea area)
        {
            area.closeAllPopups();
            if (RouteProfile.Active)
            {
                GameManager.ShowTooltip(GameManager.Instance.World.GetPrimaryPlayer(), "Plans are laid on the top view: switch with TBM TOP VIEW first.");
                return;
            }

            var pos = World.worldToBlockPos(area.screenPosToWorldPos(area.nextMarkerMousePosition, true));
            var plan = ProjectRecords.ActivePlan;
            if (plan == null || plan.HasEnd)
            {
                plan = ProjectRecords.NewPlan(pos);
                RouteMap.Invalidate(); // the START marker is drawn on the plan layer
                PlacementMode.Begin(plan);
                GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, "Move the cursor and press to place the END of " + plan.Name + ". Hold Shift (or press the right stick) to snap, Backspace (or X) to cancel.");
            }
            else
            {
                // a plan with a START only (placing was cancelled): the line comes back, and the next press places the END
                PlacementMode.Begin(plan);
                GameManager.ShowTooltip(area.xui.playerUI.entityPlayer, "Move the cursor and press to place the END of " + plan.Name + ". Hold Shift (or press the right stick) to snap, Backspace (or X) to cancel.");
            }

            RouteMap.Invalidate();
        }

        /// <summary>
        /// Before the popup opens: our rows are shown only in TBM mode, and the window is the game's own size without them (two rows), so a player who
        /// is not using the mod sees the game's popup unchanged.
        /// </summary>
        private static bool loggedKids;

        private static void Fit(XUiController c, int h)
        {
            var v = c.ViewComponent;
            if (v != null)
            {
                if (!loggedKids)
                {
                    Tbm.Log.Out($"popup part {c.GetType().Name} / {v.GetType().Name} {v.Size}");
                }

                v.Size = new Vector2i(v.Size.x, h);
            }

            foreach (var k in c.Children)
            {
                Fit(k, h);
            }
        }

        /// <summary>Which entries make sense now: the menu shows only those (a side view row is not offered in the top view, and so on).</summary>
        private static bool Applies(string id)
        {
            // plan actions need a plan under the click (the side view works on the plan on show)
            var plan = menuPlan ?? (RouteProfile.Active ? ProjectRecords.ActivePlan : null);
            var hasPlan = plan != null && plan.HasEnd;
            var flying = SurveyFlight.Flying;
            switch (id)
            {
                case "optTbmPlanDel": return menuPlan != null && !flying && !RouteProfile.Active;
                case "optTbmCarOpen": return menuCarrier != null;
                case "optTbmCarStop": return menuCarrier != null && (BoringJobs.CarrierRunning(menuCarrier.entityId) || BoringJobs.DescribeHalted(menuCarrier.entityId, new Vector3i(menuCarrier.position)).Length > 0);
                case "optTbmDigOpen": return menuDigger != null;
                case "optTbmDigStop": return menuDigger != null && (DiggerRunning(menuDigger) || BoringJobs.DescribeHalted(0, menuDigger.Pos).Length > 0);
                case "optTbmNext": return (RoutePreview.Proposal && RoutePreview.Alts.Count > 1 && hasPlan) || RouteProfile.Active;
                case "optTbmView": return RouteProfile.Active;
                case "optTbmPlan": return !RouteProfile.Active && !flying;
                case "optTbmPropose": return hasPlan && !flying;
                case "optTbmSurvey": return hasPlan && (!flying || PlanActions.FlyingFor(plan));
                case "optTbmOre": return Survey.Has && Survey.Tier >= 2 && System.Array.Exists(Survey.OreCounts, n => n > 0);
                case "optTbmDrone": return DroneCam.Active || DroneLane.Nearest(GameManager.Instance.World.GetPrimaryPlayer()) != null;
                case "optTbmUse": return hasPlan && RoutePreview.Proposal && RoutePreview.Alts.Count > 0 && !flying;
                default: return true; // the side/top view switch
            }
        }

        private static bool DiggerRunning(Digger d)
        {
            float p;
            var s = BoringJobs.DescribeShaft(d.Pos, out p);
            return s.StartsWith("Digging") || s.StartsWith("Waiting");
        }

        /// <summary>The popup is opening: what is under the cursor decides the rows. A plan clicked becomes the plan on show (the proposals on the map belonged to the one before, so they go).</summary>
        public static void Pick()
        {
            menuPlan = RouteInfo.Hovered;
            menuCarrier = CarrierMarks.Hovered;
            menuDigger = CarrierMarks.HoveredDigger;
            if (menuPlan != null && menuPlan != ProjectRecords.ActivePlan)
            {
                ProjectRecords.SelectPlan(menuPlan);
                RoutePreview.Clear();
                RouteMap.Invalidate();
            }
        }

        public static void ApplyMode()
        {
            if (popupList == null)
            {
                return;
            }

            var on = TbmMode.Active;
            var shown = 0;
            foreach (var id in EntryIds)
            {
                var entry = popupList.GetChildById(id);
                if (entry != null && entry.ViewComponent != null)
                {
                    var visible = on && Applies(id);
                    entry.ViewComponent.IsVisible = visible;
                    shown += visible ? 1 : 0;
                }
            }

            var window = popupList.xui.GetWindow("mapAreaSetWaypoint");
            if (window != null)
            {
                var h = 98 + 43 * shown; // the game's window is 98 high with its two rows; each of ours that applies adds 43
                window.Size = new Vector2i(window.Size.x, h);
                var content = window.Controller != null ? window.Controller.GetChildById("content") : null;
                if (content != null && content.ViewComponent != null)
                {
                    content.ViewComponent.Size = new Vector2i(content.ViewComponent.Size.x, h);
                    // the frame and background sprites keep the height the XML gave them unless they are resized too
                    foreach (var child in content.Children)
                    {
                        if (child != popupList)
                        {
                            Fit(child, h);
                        }
                    }
                }

                loggedKids = true;

                // hidden rows must not keep their place in the grid
                var gridView = popupList.ViewComponent;
                var grid = gridView != null && gridView.UiTransform != null ? gridView.UiTransform.GetComponent<UIGrid>() : null;
                if (grid != null)
                {
                    grid.hideInactive = true;
                    grid.repositionNow = true;
                }
            }
        }

        /// <summary>The popup opens: the first entry reads PLAN while the profile shows, PROFILE otherwise.</summary>
        public static void Refresh()
        {
            if (profileEntry == null || !TbmMode.Active)
            {
                return;
            }

            var name = profileEntry.GetChildById("Name");
            var label = name != null ? name.ViewComponent as XUiV_Label : null;
            if (label != null)
            {
                label.Text = RouteProfile.Active ? "TBM TOP VIEW" : "TBM SIDE VIEW";
            }

            var plan = planEntry != null ? planEntry.GetChildById("Name") : null;
            var planLabel = plan != null ? plan.ViewComponent as XUiV_Label : null;
            if (planLabel != null)
            {
                var active = ProjectRecords.ActivePlan;
                planLabel.Text = active == null || active.HasEnd ? "NEW PLAN" : "PLAN END";
            }

            var propose = proposeEntry != null ? proposeEntry.GetChildById("Name") : null;
            var proposeLabel = propose != null ? propose.ViewComponent as XUiV_Label : null;
            if (proposeLabel != null)
            {
                proposeLabel.Text = "PLAN ROUTE";
            }

            var stopName = carStopEntry != null ? carStopEntry.GetChildById("Name") : null;
            var stopLabel = stopName != null ? stopName.ViewComponent as XUiV_Label : null;
            if (stopLabel != null)
            {
                stopLabel.Text = menuCarrier != null && BoringJobs.CarrierRunning(menuCarrier.entityId) ? "STOP CARRIER" : "RESUME CARRIER";
            }

            var digStopName = digStopEntry != null ? digStopEntry.GetChildById("Name") : null;
            var digStopLabel = digStopName != null ? digStopName.ViewComponent as XUiV_Label : null;
            if (digStopLabel != null)
            {
                digStopLabel.Text = menuDigger != null && DiggerRunning(menuDigger) ? "STOP DIGGER" : "RESUME DIGGER";
            }

            var surveyName = popupList != null ? popupList.GetChildById("optTbmSurvey") : null;
            var surveyLabelOwner = surveyName != null ? surveyName.GetChildById("Name") : null;
            var surveyLabel = surveyLabelOwner != null ? surveyLabelOwner.ViewComponent as XUiV_Label : null;
            if (surveyLabel != null)
            {
                surveyLabel.Text = PlanActions.FlyingFor(menuPlan ?? ProjectRecords.ActivePlan) ? "CANCEL SURVEY" : "SURVEY";
            }

            var droneEntry = popupList != null ? popupList.GetChildById("optTbmDrone") : null;
            var droneNameOwner = droneEntry != null ? droneEntry.GetChildById("Name") : null;
            var droneLabel = droneNameOwner != null ? droneNameOwner.ViewComponent as XUiV_Label : null;
            if (droneLabel != null)
            {
                droneLabel.Text = DroneCam.Active ? "CLOSE DRONE VIEW" : "DRONE VIEW";
            }

            var oreEntry = popupList != null ? popupList.GetChildById("optTbmOre") : null;
            var oreNameOwner = oreEntry != null ? oreEntry.GetChildById("Name") : null;
            var oreLabel = oreNameOwner != null ? oreNameOwner.ViewComponent as XUiV_Label : null;
            if (oreLabel != null)
            {
                oreLabel.Text = "ORE: " + Survey.OreFilterName();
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
        public static void Prefix()
        {
            MapMenu.Pick();
            MapMenu.ApplyMode();
        }

        public static void Postfix()
        {
            MapMenu.Refresh();
        }
    }
}

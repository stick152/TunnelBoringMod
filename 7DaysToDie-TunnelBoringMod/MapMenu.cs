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
        private static XUiController profileEntry, viewEntry, planEntry, proposeEntry;
        private static XUiC_MapPopupList popupList;
        private static readonly string[] EntryIds = { "optTbmProfile", "optTbmNext", "optTbmClear", "optTbmView", "optTbmPlan", "optTbmPropose", "optTbmSurvey", "optTbmUse" };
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
            popupList = list;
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
                        Propose(area);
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
                        UseRoute(area);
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
                        RunSurvey(area);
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
            int k;
            return w.name.Text != null && w.name.Text.StartsWith(PinPrefix) && int.TryParse(w.name.Text.Substring(PinPrefix.Length), out k);
        }

        /// <summary>Any waypoint of this mod: a numbered pin, or a plan's START or END.</summary>
        private static bool IsTbm(Waypoint w)
        {
            return w.name.Text != null && w.name.Text.StartsWith(PinPrefix);
        }

        public static void AddWaypoint(XUiC_MapArea area, Vector3i pos, string name)
        {
            var player = area.xui.playerUI.entityPlayer;
            var wp = new Waypoint();
            wp.pos = pos;
            wp.icon = PinIcon;
            wp.name.Update(name, PlatformManager.MultiPlatform.User.PlatformUserId);
            player.Waypoints.Collection.Add(wp);
            wp.navObject = NavObjectManager.Instance.RegisterNavObject("waypoint", wp.pos.ToVector3(), wp.icon);
            wp.navObject.IsActive = false;
            wp.navObject.name = wp.name.Text;
            wp.navObject.hiddenOnMap = false;
            lastPin = wp.navObject;
            lastPinAt = Time.time;
            Log.Out($"[{TunnelBoringModApi.ModId}] Waypoint {wp.name.Text} placed at {wp.pos}, nav object {wp.navObject.Key}");
            var list = area.Parent.GetChildById("waypointList") as XUiC_MapWaypointList;
            if (list != null)
            {
                list.UpdateWaypointsList();
            }

            Manager.PlayInsidePlayerHead("ui_waypoint_add");
        }

        /// <summary>Cancelling a plan being laid: the plan and its START waypoint go (a START cannot be moved yet, so there is nothing to keep it for).</summary>
        public static void DiscardPlan(XUiC_MapArea area, Plan plan)
        {
            var player = area.xui.playerUI.entityPlayer;
            var name = PinPrefix + plan.Name + " START";
            var gone = player.Waypoints.Collection.list.FindAll(w => w.name.Text == name);
            foreach (var w in gone)
            {
                player.Waypoints.Collection.Remove(w);
                if (w.navObject != null)
                {
                    NavObjectManager.Instance.UnRegisterNavObject(w.navObject);
                }
            }

            ProjectRecords.RemovePlan(plan);
            DropProposal();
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
                AddWaypoint(area, pos, PinPrefix + plan.Name + " START");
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

        /// <summary>USE ROUTE: the proposal on show becomes the queue of the carrier standing at the plan's START, ready to Start from the TBM window.</summary>
        private static void UseRoute(XUiC_MapArea area)
        {
            area.closeAllPopups();
            var player = area.xui.playerUI.entityPlayer;
            var plan = ProjectRecords.ActivePlan;
            var chosen = RoutePreview.Proposal && RoutePreview.Active < RoutePreview.Alts.Count ? RoutePreview.Alts[RoutePreview.Active] : null;
            if (plan == null || !plan.HasEnd || chosen == null)
            {
                GameManager.ShowTooltip(player, "Work out the routes for a plan first (PLAN ROUTE).");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            // the program is walked from where the carrier stands, so the carrier has to be at the START
            EntityVehicle best = null;
            var bestDist = double.MaxValue;
            foreach (var e in GameManager.Instance.World.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v != null && CarrierInfo.IsCarrier(v))
                {
                    var d = Math.Sqrt(Math.Pow(v.position.x - (plan.Start.x + 0.5), 2) + Math.Pow(v.position.z - (plan.Start.z + 0.5), 2));
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = v;
                    }
                }
            }

            if (best == null || bestDist > 6.0)
            {
                GameManager.ShowTooltip(player, best == null ? "No TBM carrier found. Park one at the START of " + plan.Name + "." : "The nearest carrier is " + (int)bestDist + " m from the START of " + plan.Name + ". Park it within 6 m.");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            if (BoringJobs.CarrierHasJob(best.entityId))
            {
                GameManager.ShowTooltip(player, "That carrier is boring already.");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            XUiC_TbmWindow.QueueProgram(best.entityId, chosen.Program);
            ProjectRecords.ChoosePlan(plan);
            RoutePreview.Set(best.entityId, chosen.Program);
            RouteMap.Invalidate();
            Log.Out($"[{TunnelBoringModApi.ModId}] {plan.Name} sent to carrier {best.entityId}: {chosen.Name} {chosen.Program}");
            GameManager.ShowTooltip(player, plan.Name + " is on the carrier's queue. Open the TBM window at the carrier to check and start it.");
        }

        /// <summary>SURVEY: read the ground along the active plan (basic first; pressing again on the same plan reads it deep).</summary>
        private static void RunSurvey(XUiC_MapArea area)
        {
            area.closeAllPopups();
            var player = area.xui.playerUI.entityPlayer;
            var plan = ProjectRecords.ActivePlan ?? ProjectRecords.Plans.FindLast(p => p.HasEnd);
            if (plan == null || !plan.HasEnd)
            {
                GameManager.ShowTooltip(player, "Make a plan with a START and an END first (NEW PLAN).");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            var tier = Survey.PlanName == plan.Name && Survey.Tier == 1 ? 2 : 1;
            GameManager.ShowTooltip(player, Survey.Read(plan, tier) + " Orange: voids, pink: structures" + (tier >= 2 ? ", blue: water, yellow: ore" : "") + ". Hover the map for details.");
            RouteMap.Invalidate();
        }

        /// <summary>The proposal on the map belonged to a plan that is gone.</summary>
        private static void DropProposal()
        {
            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }

            Survey.Clear();
        }

        /// <summary>PROPOSE: lay a route for the active plan from its START to its END, fastest first, then safest on the next press, shown as the ghost route.</summary>
        private static void Propose(XUiC_MapArea area)
        {
            area.closeAllPopups();
            var player = area.xui.playerUI.entityPlayer;
            var plan = ProjectRecords.ActivePlan;
            if (plan == null || !plan.HasEnd)
            {
                GameManager.ShowTooltip(player, "Make a plan with a START and an END first (NEW PLAN).");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            // all the proposals at once: fastest, safest and a level cut, each walked and kept, the first that works is shown
            var height = RoutePreview.Height;
            RoutePreview.BeginProposals();
            string why = null;
            var line = "";
            for (var mode = 0; mode < 3; mode++)
            {
                var result = RouteSearch.Make(plan, mode, height);
                if (result.Program != null && RoutePreview.SetProposal(plan.Start, result.Program, height))
                {
                    RouteSearch.Describe(result, plan, height);
                    result.Summary += Survey.Crosses(RoutePreview.Cells, height, 1);
                }

                if (result.Failure != null)
                {
                    why = why ?? result.Name + ": " + result.Failure;
                    continue;
                }

                RoutePreview.KeepProposal(result.Name, result.Program, result.Summary);
                Log.Out($"[{TunnelBoringModApi.ModId}] Proposal for {plan.Name}: {result.Summary}");
                line += (line.Length > 0 ? "   " : "") + result.Name + " " + result.Length + " m";
            }

            if (RoutePreview.Alts.Count == 0)
            {
                RoutePreview.Clear();
                GameManager.ShowTooltip(player, why ?? "No route fits between the START and END.");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            RoutePreview.Select(0);
            GameManager.ShowTooltip(player, plan.Name + ": " + line + ". Fastest is orange, safest green, level violet. Press . or , (or NEXT ROUTE) to choose, then USE ROUTE.");
            RouteMap.Invalidate();
        }

        private static void ClearPins(XUiC_MapArea area)
        {
            area.closeAllPopups();
            var player = area.xui.playerUI.entityPlayer;
            var gone = player.Waypoints.Collection.list.FindAll(IsTbm);
            foreach (var w in gone)
            {
                player.Waypoints.Collection.Remove(w);
                if (w.navObject != null)
                {
                    NavObjectManager.Instance.UnRegisterNavObject(w.navObject);
                }
            }

            var drafts = ProjectRecords.Plans.FindAll(p => p.Status == "draft").Count;
            ProjectRecords.ClearDraftPlans();
            DropProposal();
            RouteMap.Invalidate();
            var list = area.Parent.GetChildById("waypointList") as XUiC_MapWaypointList;
            if (list != null)
            {
                list.UpdateWaypointsList();
            }

            Manager.PlayInsidePlayerHead(gone.Count + drafts > 0 ? "ui_waypoint_delete" : "ui_denied");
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
                    Log.Out($"[{TunnelBoringModApi.ModId}] popup part {c.GetType().Name} / {v.GetType().Name} {v.Size}");
                }

                v.Size = new Vector2i(v.Size.x, h);
            }

            foreach (var k in c.Children)
            {
                Fit(k, h);
            }
        }

        public static void ApplyMode()
        {
            if (popupList == null)
            {
                return;
            }

            var on = TbmMode.Active;
            foreach (var id in EntryIds)
            {
                var entry = popupList.GetChildById(id);
                if (entry != null && entry.ViewComponent != null)
                {
                    entry.ViewComponent.IsVisible = on;
                }
            }

            var window = popupList.xui.GetWindow("mapAreaSetWaypoint");
            if (window != null)
            {
                var h = on ? 442 : 98; // the game's window is 98 high with its two rows; ours has ten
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
            MapMenu.ApplyMode();
        }

        public static void Postfix()
        {
            MapMenu.Refresh();
        }
    }
}

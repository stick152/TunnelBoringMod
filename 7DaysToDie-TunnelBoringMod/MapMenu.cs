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
        private static string proposalText = "";
        private static int proposalShown; // 0 none, 1 fastest, 2 safest: what the ghost shows for the active plan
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
            if (plan == null || !plan.HasEnd || !RoutePreview.Proposal || proposalText.Length == 0)
            {
                GameManager.ShowTooltip(player, "Propose a route for a plan first (PROPOSE).");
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

            XUiC_TbmWindow.QueueProgram(best.entityId, proposalText);
            ProjectRecords.ChoosePlan(plan);
            RoutePreview.Set(best.entityId, proposalText);
            proposalShown = 0;
            RouteMap.Invalidate();
            Log.Out($"[{TunnelBoringModApi.ModId}] {plan.Name} sent to carrier {best.entityId}: {proposalText}");
            GameManager.ShowTooltip(player, plan.Name + " is on the carrier's queue. Open the TBM window at the carrier to check and start it.");
        }

        /// <summary>The proposal on the map belonged to a plan that is gone.</summary>
        private static void DropProposal()
        {
            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }

            proposalShown = 0;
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

            var safest = proposalShown == 1;
            var height = RoutePreview.Height;
            var result = RouteSearch.Make(plan, safest, height);
            if (result.Program != null && RoutePreview.SetProposal(plan.Start, result.Program, height))
            {
                RouteSearch.Describe(result, plan, height);
            }

            if (result.Failure != null)
            {
                GameManager.ShowTooltip(player, result.Failure);
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            proposalShown = safest ? 2 : 1;
            proposalText = result.Program;
            Log.Out($"[{TunnelBoringModApi.ModId}] Proposal for {plan.Name}: {result.Summary}");
            GameManager.ShowTooltip(player, plan.Name + " - " + result.Summary);
            RouteMap.Invalidate();
        }

        /// <summary>A saved waypoint named "TBM n" where the popup was opened. Not in the profile, where the map does not show the world.</summary>
        private static void PlacePin(XUiC_MapArea area)
        {
            area.closeAllPopups();
            if (RouteProfile.Active)
            {
                GameManager.ShowTooltip(GameManager.Instance.World.GetPrimaryPlayer(), "Pins go on the top view: switch with TBM TOP VIEW first.");
                return;
            }

            var player = area.xui.playerUI.entityPlayer;
            var number = 1;
            foreach (var w in player.Waypoints.Collection.list)
            {
                int k;
                if (IsPin(w) && int.TryParse(w.name.Text.Substring(PinPrefix.Length), out k) && k >= number)
                {
                    number = k + 1;
                }
            }

            AddWaypoint(area, World.worldToBlockPos(area.screenPosToWorldPos(area.nextMarkerMousePosition, true)), PinPrefix + number);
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
                label.Text = RouteProfile.Active ? "TBM TOP VIEW" : "TBM PROFILE";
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
                if (!RoutePreview.Proposal)
                {
                    proposalShown = 0;
                }

                proposeLabel.Text = proposalShown == 1 ? "PROPOSE SAFE" : "PROPOSE FAST";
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

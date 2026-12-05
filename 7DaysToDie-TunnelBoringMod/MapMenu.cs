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
        private static readonly string[] EntryIds = { "optTbmProfile", "optTbmNext", "optTbmClear", "optTbmView", "optTbmPlan", "optTbmPropose", "optTbmSurvey", "optTbmUse", "optTbmDrone", "optTbmOre", "optTbmCarOpen", "optTbmCarStop", "optTbmDigOpen", "optTbmDigStop", "optTbmPlanDel" };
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
                        area.closeAllPopups();
                        Propose(area.xui);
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
                        XUiC_TbmLaptop.OpenCarrier(ui.entityPlayer as EntityPlayerLocal, car.entityId);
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
                        XUiC_TbmLaptop.ShowDigger(dg.Id, ui.entityPlayer as EntityPlayerLocal);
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
                        UseRoute(area.xui, menuCarrier);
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
                        RunSurvey(area.xui);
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

        /// <summary>Cancelling a plan being laid: the plan and its START waypoint go (a START cannot be moved yet, so there is nothing to keep it for).</summary>
        public static void DiscardPlan(XUiC_MapArea area, Plan plan)
        {
            Survey.Forget(plan);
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

        /// <summary>USE ROUTE: the proposal on show becomes the queue of the carrier standing at the plan's START, ready to Start from the TBM window.</summary>
        internal static void UseRoute(XUi xui, EntityVehicle prefer = null)
        {
            var player = xui.playerUI.entityPlayer;
            var plan = ProjectRecords.ActivePlan;
            var chosen = RoutePreview.Proposal && RoutePreview.Active < RoutePreview.Alts.Count ? RoutePreview.Alts[RoutePreview.Active] : null;
            var program = chosen != null ? chosen.Program : plan != null && plan.HasEnd && !Started(plan) && !string.IsNullOrEmpty(plan.Route) ? plan.Route : null; // else the route the plan already has
            var chosenName = chosen != null ? chosen.Name : plan != null ? plan.Name : "";
            if (plan == null || !plan.HasEnd || program == null)
            {
                GameManager.ShowTooltip(player, plan != null && Started(plan) ? plan.Name + " is already being dug." : "Work out the routes for a plan first (PLAN ROUTE).");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            // the program is walked from where the carrier stands, so the carrier has to be at the START
            EntityVehicle best = null;
            var bestDist = double.MaxValue;
            foreach (var e in GameManager.Instance.World.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v != null && (prefer == null || v == prefer) && CarrierInfo.IsCarrier(v)) // the carrier clicked on, if one was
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
                // no carrier at the START yet: the route waits on the plan, the START is marked in the world, and the first carrier placed there takes it
                ProjectRecords.SetPlanRoute(plan, program, program);
                ProjectRecords.ChoosePlan(plan);
                RoutePreview.ShowAssigned(plan.Start, program, RoutePreview.Height); // the other proposals go: a new PLAN ROUTE is needed to change it
                StartMarker.Sync(player);
                RouteMap.Invalidate();
                GameManager.ShowTooltip(player, plan.Name + ": no carrier at the START yet. The route is saved and the START is marked on the compass and the map. Place a carrier within 6 m of it.");
                return;
            }

            if (BoringJobs.CarrierHasJob(best.entityId))
            {
                GameManager.ShowTooltip(player, "That carrier is boring already.");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            XUiC_TbmWindow.QueueProgram(best.entityId, program);
            ProjectRecords.SetPlanRoute(plan, program, "");
            ProjectRecords.ChoosePlan(plan);
            RoutePreview.Set(best.entityId, program);
            RouteMap.Invalidate();
            Log.Out($"[{TunnelBoringModApi.ModId}] {plan.Name} sent to carrier {best.entityId}: {chosenName} {program}");
            GameManager.ShowTooltip(player, plan.Name + " is on the carrier's queue. Open the TBM window at the carrier to check and start it.");
        }

        /// <summary>Some of the plan's route has been dug (a carrier has recorded sections for it): it can no longer be re-planned.</summary>
        internal static bool Started(Plan p)
        {
            return p != null && ProjectRecords.Alignments.Exists(a => ProjectRecords.Sections.Exists(s => s.Alignment == a.Id) && ProjectRecords.RouteOfPlan(a, p));
        }

        /// <summary>Show the route assigned to a plan (not yet dug) as the one ghost, unless something else is already on show.</summary>
        internal static void ShowAssigned(Plan p)
        {
            if (p != null && p.HasEnd && !string.IsNullOrEmpty(p.Route) && !RoutePreview.Has && !Started(p))
            {
                RoutePreview.ShowAssigned(p.Start, p.Route, RoutePreview.Height);
                RouteMap.Invalidate();
            }
        }

        /// <summary>A survey flight is on this plan (the one flight belongs to one plan; with more drones this becomes a lookup by plan).</summary>
        internal static bool FlyingFor(Plan p)
        {
            return SurveyFlight.Flying && p != null && Survey.PlanId == p.Id;
        }

        /// <summary>SURVEY: read the ground along the active plan; every press reads the strip afresh.</summary>
        internal static void RunSurvey(XUi xui)
        {
            var player = xui.playerUI.entityPlayer;
            var plan = ProjectRecords.ActivePlan ?? ProjectRecords.Plans.FindLast(p => p.HasEnd);
            if (SurveyFlight.Flying)
            {
                if (FlyingFor(plan))
                {
                    SurveyFlight.Cancel();
                }
                else
                {
                    GameManager.ShowTooltip(player, "The survey drone is busy with another plan.");
                    Manager.PlayInsidePlayerHead("ui_denied");
                }

                return;
            }

            if (plan == null || !plan.HasEnd)
            {
                GameManager.ShowTooltip(player, "Make a plan with a START and an END first (NEW PLAN).");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            // One press reads everything the player is entitled to (the tier is what a later cost or progression gate will set); pressing again reads the strip afresh
            // the deepest survey on offer that the player can pay for: paper for the sheets, and gunpowder for the charges of a deep one
            var tier = Survey.AvailableTier;
            int paper, powder;
            Survey.Cost(plan, tier, out paper, out powder);
            while (tier > 1 && !Survey.CanAfford(player, paper, powder))
            {
                tier--;
                Survey.Cost(plan, tier, out paper, out powder);
            }

            if (!Survey.CanAfford(player, paper, powder))
            {
                int deepPaper, deepPowder;
                Survey.Cost(plan, Survey.AvailableTier, out deepPaper, out deepPowder);
                GameManager.ShowTooltip(player, "A survey of " + plan.Name + " needs " + Survey.CostText(paper, 0) + (deepPowder > 0 ? " (" + Survey.CostText(deepPaper, deepPowder) + " for the deep one, with water and ore)" : "") + ".");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            Survey.Pay(player, paper, powder);
            var cost = Survey.Charge ? " It cost " + Survey.CostText(paper, powder) + "." : "";
            if (SurveyFlight.Enabled)
            {
                var local = player as EntityPlayerLocal;
                if (!SurveyFlight.DroneAvailable(local))
                {
                    xui.playerUI.windowManager.Close("map"); // the player flies it: the map is put away so the view is free (a drone's flight is watched on the map)
                }

                int chunks, missing;
                Survey.Chunks(plan, out chunks, out missing);
                var carryOn = Survey.Resumable(plan, tier) ? " Carrying on: " + (chunks - missing) + " of " + chunks + " chunks are surveyed already." : "";
                var failed = local != null ? SurveyFlight.Start(local, plan, tier) : "Only the player at the map can fly a survey.";
                GameManager.ShowTooltip(player, failed ?? "Surveying " + plan.Name + " from the air." + carryOn + cost + " Backspace cancels.");
                return;
            }

            GameManager.ShowTooltip(player, Survey.Read(plan, tier) + cost + " Orange: voids, pink: structures" + (tier >= 2 ? ", blue: water, yellow: ore" : "") + ". Hover the map for details; SURVEY again reads it afresh (and pays again).");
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
        internal static void Propose(XUi xui)
        {
            var player = xui.playerUI.entityPlayer;
            var plan = ProjectRecords.ActivePlan;
            if (plan == null || !plan.HasEnd)
            {
                GameManager.ShowTooltip(player, "Make a plan with a START and an END first (NEW PLAN).");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            if (Started(plan))
            {
                GameManager.ShowTooltip(player, plan.Name + " is already being dug. Changing the part not dug yet is not possible for now.");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            // all the proposals at once: fastest, safest and a level cut, each walked and kept, the first that works is shown
            var height = RoutePreview.Height;
            RoutePreview.BeginProposals();
            string why = null;
            var line = "";
            for (var mode = 0; mode < 4; mode++)
            {
                var result = RouteSearch.Make(plan, mode, height);
                if (result.Program != null && RoutePreview.SetProposal(plan.Start, result.Program, height))
                {
                    RouteSearch.Describe(result, plan, height);
                    result.Summary += Survey.Crosses(RoutePreview.Cells, height, 1);
                }
                else if (result.Program != null && result.Failure == null)
                {
                    // a proposal that cannot be read back must not stand in for the one before it on the map
                    BoreProgram unread;
                    string error;
                    BoreProgram.TryParse(result.Program, out unread, out error);
                    result.Failure = "The route found could not be read back (" + (error ?? "not the host") + ").";
                    Log.Warning($"[{TunnelBoringModApi.ModId}] {result.Name} route rejected: {error}; {result.Program.Length} characters: {result.Program}");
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

            if (!string.IsNullOrEmpty(plan.Route) || !string.IsNullOrEmpty(plan.Program))
            {
                ProjectRecords.SetPlanRoute(plan, "", ""); // planning again takes the route assigned before away
                StartMarker.Sync(player);
            }

            RoutePreview.Select(0);
            GameManager.ShowTooltip(player, plan.Name + ": " + line + ". Fastest is orange, safest green, level violet, richest gold. Press . or , (or NEXT ROUTE) to choose, then USE ROUTE.");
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
            foreach (var draft in ProjectRecords.Plans.FindAll(p => p.Status == "draft"))
            {
                Survey.Forget(draft);
            }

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
                case "optTbmClear": return AnyPins();
                case "optTbmView": return RouteProfile.Active;
                case "optTbmPlan": return !RouteProfile.Active && !flying;
                case "optTbmPropose": return hasPlan && !flying;
                case "optTbmSurvey": return hasPlan && (!flying || FlyingFor(plan));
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

        private static bool AnyPins()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            return (player != null && player.Waypoints.Collection.list.Exists(IsTbm)) || ProjectRecords.Plans.Exists(p => p.Status == "draft");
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
                surveyLabel.Text = FlyingFor(menuPlan ?? ProjectRecords.ActivePlan) ? "CANCEL SURVEY" : "SURVEY";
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

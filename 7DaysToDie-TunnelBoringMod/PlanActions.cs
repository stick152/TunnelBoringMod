using System;
using Audio;

namespace TunnelBoringMod
{
    /// <summary>What a plan can be told to do (route it, send it to a carrier, survey it), whichever surface asks: the terminal map, the Projects and Surveys apps.</summary>
    internal static class PlanActions
    {
        /// <summary>USE ROUTE: the proposal on show becomes the queue of the carrier standing at the plan's START, ready to Start from the TBM window.</summary>
        internal static void UseRoute(XUi xui, EntityVehicle prefer = null)
        {
            var player = xui.playerUI.entityPlayer;
            var plan = ProjectRecords.ActivePlan;
            if (RoadAlts.CountFor(plan) > 1 && plan.Status != "built")
            {
                // the road on show is laid on the plan already: choosing it is putting the others away
                var kept = RoadAlts.Alts[RoadAlts.Active].Name;
                RoadAlts.Clear();
                GameManager.ShowTooltip(player, plan.Name + ": " + kept + " route chosen. BUILD ROAD builds it; PLAN AGAIN brings the choice back.");
                return;
            }

            if (plan != null && plan.Kind == ChainLeg.Road && plan.HasEnd && !plan.IsSite)
            {
                var nextOpen = plan.Chain.NextOpenLeg();
                if (plan.Status == "built" && nextOpen >= 0)
                {
                    ProjectRecords.SelectLeg(plan, nextOpen); // the road is done: the button goes on to the next leg
                    GameManager.ShowTooltip(player, plan.Name + ": leg " + (nextOpen + 1) + " of " + plan.LegCount + " selected.");
                    return;
                }

                GameManager.ShowTooltip(player, plan.Status == "built" ? RoadBuild.Undo(plan) : RoadBuild.Build(plan));
                return;
            }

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
                GameManager.ShowTooltip(player, plan.Name + ": no carrier at the START yet. The route is saved and the START is marked on the compass and the map. Place a carrier within 6 m of it.");
                return;
            }

            if (NoLink(player, best.position, "that carrier"))
            {
                return;
            }

            if (BoringJobs.CarrierHasJob(best.entityId))
            {
                GameManager.ShowTooltip(player, "That carrier is boring already.");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            TieIns.LoadInto(best.entityId, plan);
            CarrierQueue.Queue(best.entityId, program);
            ProjectRecords.SetPlanRoute(plan, program, "");
            ProjectRecords.ChoosePlan(plan);
            RoutePreview.Set(best.entityId, program);
            Tbm.Log.Out($"{plan.Name} sent to carrier {best.entityId}: {chosenName} {program}");
            GameManager.ShowTooltip(player, plan.Name + " is on the carrier's queue. Open the TBM window at the carrier to check and start it.");
        }

        /// <summary>A command from the laptop to a machine needs the radio link to it; says so and returns true when there is none.</summary>
        private static bool NoLink(EntityPlayer player, UnityEngine.Vector3 at, string who)
        {
            if (FieldbookCore.LaptopDevices.Link(at) > 0f)
            {
                return false;
            }

            GameManager.ShowTooltip(player as EntityPlayerLocal, "No radio link to " + who + ". Move closer.");
            Manager.PlayInsidePlayerHead("ui_denied");
            return true;
        }

        /// <summary>Some of the plan's route has been dug (a carrier has recorded sections for it): it can no longer be re-planned.</summary>
        internal static bool Started(Plan p)
        {
            return p != null && ProjectRecords.Alignments.Exists(a => ProjectRecords.Sections.Exists(s => s.Alignment == a.Id) && ProjectRecords.RouteOfPlan(a, p));
        }

        /// <summary>How far the carrier has got along the current leg's route: -1 when nothing is dug for it, 0 when the dig reached the leg END (within 4 m, or past it), else the metres still to go in a straight line from where it stopped. Running is true while a carrier is still boring it.</summary>
        internal static int DigRemaining(Plan p, out bool running)
        {
            running = false;
            if (p == null || !p.HasEnd)
            {
                return -1;
            }

            Alignment best = null;
            foreach (var a in ProjectRecords.RoutesOfPlan(p))
            {
                if (ProjectRecords.LiveMetres(a) > 0 && (best == null || a.Length > best.Length))
                {
                    best = a;
                }
            }

            if (best == null)
            {
                return -1;
            }

            running = best.Carrier != 0 && BoringJobs.CarrierHasJob(best.Carrier);
            // metres still to go along the leg: a dig that ran past the END (the program's own climb carries on) is done
            double lx = p.End.x - p.Start.x, lz = p.End.z - p.Start.z;
            var len = Math.Sqrt(lx * lx + lz * lz);
            if (len < 1)
            {
                return 0;
            }

            var along = ((best.EndCell.x - p.Start.x) * lx + (best.EndCell.z - p.Start.z) * lz) / len;
            var left = len - along;
            return left <= 4 ? 0 : (int)Math.Round(left);
        }

        /// <summary>A tunnel leg whose dig reached its END is marked dug (a built leg), so the next leg becomes the one to work on. True when that was done now.</summary>
        internal static bool SyncDug(Plan p)
        {
            if (p == null || !p.HasEnd || p.Kind != ChainLeg.Tunnel || p.Chain.Legs[p.CurrentLegIndex].IsBuilt)
            {
                return false;
            }

            bool running;
            if (DigRemaining(p, out running) != 0 || running)
            {
                return false;
            }

            return ProjectRecords.MarkLegDug(p);
        }

        /// <summary>What the next-step line and the route selector say of a leg being dug or dug.</summary>
        internal static string DigText(Plan p)
        {
            bool running;
            var left = DigRemaining(p, out running);
            if (left < 0)
            {
                return "";
            }

            if (left == 0)
            {
                return running ? "BEING DUG: NEARLY AT THE END" : "DUG: THE TUNNEL REACHES THE END";
            }

            return running ? "BEING DUG: " + left + " M TO GO" : "DIG STOPPED " + left + " M SHORT OF THE END (SLOPE OR OBSTACLE)";
        }

        /// <summary>Show the route assigned to a plan (not yet dug) as the one ghost, unless something else is already on show.</summary>
        internal static void ShowAssigned(Plan p)
        {
            if (p != null && p.HasEnd && !string.IsNullOrEmpty(p.Route) && !RoutePreview.Has && !Started(p))
            {
                RoutePreview.ShowAssigned(p.Start, p.Route, RoutePreview.Height);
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
            SurveyFlight.Normalise();
            if (SurveyFlight.Flying)
            {
                if (FlyingFor(plan))
                {
                    SurveyFlight.Cancel();
                }
                else
                {
                    var onPlan = ProjectRecords.Plans.Find(q => q.Id == Survey.PlanId);
                    GameManager.ShowTooltip(player, SurveyFlight.FlierName + " is surveying " + (onPlan != null ? onPlan.Name : "another plan") + ". One survey flies at a time: cancel it first (SURVEY on that plan, or CANCEL in the Drones app).");
                    Manager.PlayInsidePlayerHead("ui_denied");
                }

                return;
            }

            if (plan == null || !plan.Surveyable)
            {
                GameManager.ShowTooltip(player, "Make a plan with a START and an END first (NEW), or mark a site.");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            // From the ground, SURVEY reads nothing and costs nothing: it puts out the gates along the route, and the ground is read by survey stations (or by a flight)
            if (!SurveyFlight.Enabled)
            {
                if (plan.IsArea)
                {
                    var markers = GameManager.Instance.World != null ? GateMarkers.ForSite(GameManager.Instance.World, plan) : 0;
                    GameManager.ShowTooltip(player, plan.Name + ": " + markers + " station markers are out over it (" + SurveyStations.Radius + " m read round each). Set a survey station in each and use it, or fly a survey.");
                    return;
                }

                if (plan.IsSite)
                {
                    GameManager.ShowTooltip(player, plan.Name + ": read the ground within " + plan.SiteRadius + " m with a survey station set at the site, or fly a survey.");
                    return;
                }

                if (plan.IsRunway)
                {
                    GameManager.ShowTooltip(player, plan.Name + ": walk the one line of survey markers, green first (the spots of the strip).");
                    return;
                }

                var laneGates = player is EntityPlayerLocal ? GateMarkers.ForSurvey((EntityPlayerLocal)player, plan) : null;
                GameManager.ShowTooltip(player, (laneGates ?? "Survey route for " + plan.Name + ": nothing to mark.") + " Read the ground with survey stations placed along it, or fly a survey.");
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

            if (SurveyFlight.Enabled && SurveyFlight.Gyro)
            {
                var stop = SurveyFlight.GyroCheck(player as EntityPlayerLocal); // checked before paying
                if (stop != null)
                {
                    GameManager.ShowTooltip(player, stop);
                    Manager.PlayInsidePlayerHead("ui_denied");
                    return;
                }
            }

            if (SurveyFlight.Enabled)
            {
                var flier =SurveyFlight.DroneAvailable(player as EntityPlayerLocal) ? Fleet.Drone(player as EntityPlayerLocal) : null;
                if (flier != null && NoLink(player, flier.position, "your drone")) // checked before paying
                {
                    return;
                }
            }

            Survey.Pay(player, paper, powder);
            var cost = Survey.Charge ? " It cost " + Survey.CostText(paper, powder) + "." : "";
            var local = player as EntityPlayerLocal;
            if (!SurveyFlight.DroneAvailable(local))
            {
                xui.playerUI.windowManager.Close("map"); // the player flies it: the map is put away so the view is free (a drone's flight is watched on the map)
            }

            int chunks, missing;
            Survey.Chunks(plan, tier, out chunks, out missing);
            var carryOn = Survey.Resumable(plan, tier) ? " Carrying on: " + (chunks - missing) + " of " + chunks + " chunks are surveyed already." : "";
            var swarm = local != null && SurveySwarm.Wanted(local);
            var failed = local == null ? "Only the player at the map can fly a survey." : swarm ? SurveySwarm.Start(local, plan, tier, Survey.SwarmDrones) : SurveyFlight.Start(local, plan, tier);
            var gates = failed == null && SurveyFlight.Gyro && local != null && !plan.IsRunway ? GateMarkers.ForSurvey(local, plan, swarm ? null : Survey.FlownPath, swarm ? 0 : Math.Max(0.0, Survey.ReadFront - 30), !swarm) : null; // from where a carried-on flight picks up (SurveyFlight goes there the same way)
            GameManager.ShowTooltip(player, failed ?? (swarm ? SurveySwarm.Reading + " of your drones are surveying " + plan.Name + "." : "Surveying " + plan.Name + " from the air.") + carryOn + cost + " Backspace cancels." + (!swarm && SurveyFlight.Gyro && failed == null ? " Cruise altitude " + (SurveyFlight.CruiseFloor + DroneLane.Clearance).ToString("0") + " m." : "") + (gates != null ? " " + gates : ""));
            return;
        }

        /// <summary>The proposal on the map belonged to a plan that is gone.</summary>
        internal static void DropProposal()
        {
            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }
        }

        private static Vector3i OnGround(World world, Vector3i p)
        {
            int h;
            if (world.GetChunkFromWorldPos(new Vector3i(p.x, 64, p.z)) == null && Survey.GroundAt(p.x, p.z, out h) && Math.Abs(h - p.y) > 2)
            {
                p.y = h;
            }

            return p;
        }

        /// <summary>PROPOSE: lay a route for the active plan from its START to its END, fastest first, then safest on the next press, shown as the ghost route.</summary>
        internal static void Propose(XUi xui)
        {
            var player = xui.playerUI.entityPlayer;
            var plan = ProjectRecords.ActivePlan;
            if (plan != null && plan.IsArea && SitePurposes.IsAirport(plan.Purpose))
            {
                // an airport area: the longest strip that fits inside the outline, approach and departure lanes included; the strip alone when no lane fits
                double areaLength, areaWidth;
                SitePurposes.Size(plan.Purpose, out areaLength, out areaWidth);
                var withLanes = true;
                var areaText = RidgeScan.Run(plan, areaLength, areaWidth, 0, RidgeScan.AreaLengths, true);
                if (RidgeScan.Sites.Count == 0)
                {
                    withLanes = false;
                    areaText = RidgeScan.Run(plan, areaLength, areaWidth, 0, RidgeScan.AreaLengths, false);
                }

                var areaBreak = areaText.IndexOf('\n');
                GameManager.ShowTooltip(player, RidgeScan.Sites.Count > 0
                    ? "Longest strip: " + Math.Round(RidgeScan.Sites[0].Length) + " m" + (withLanes ? ", approach and departure lanes inside the area." : ", but its approach and departure lanes do not fit inside the area.") + " " + RidgeScan.Sites.Count + " shown on the map. Right click one to put a runway plan on it."
                    : (areaBreak > 0 ? areaText.Substring(0, areaBreak) : areaText));
                return;
            }

            if (plan != null && plan.IsSite && SitePurposes.IsAirport(plan.Purpose))
            {
                // an airport site: look through the ground read within its radius for strips of the size it asks for
                double siteLength, siteWidth;
                SitePurposes.Size(plan.Purpose, out siteLength, out siteWidth);
                var siteText = RidgeScan.Run(plan, siteLength, siteWidth, 2);
                var siteBreak = siteText.IndexOf('\n');
                GameManager.ShowTooltip(player, RidgeScan.Sites.Count > 0 ? RidgeScan.Sites.Count + " runway sites shown on the map, best first. Right click one to put a runway plan on it." : (siteBreak > 0 ? siteText.Substring(0, siteBreak) : siteText));
                return;
            }

            if (plan == null || !plan.HasEnd)
            {
                GameManager.ShowTooltip(player, "Make a plan with a START and an END first (NEW).");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            if (Started(plan))
            {
                GameManager.ShowTooltip(player, plan.Name + " is already being dug. Changing the part not dug yet is not possible for now.");
                Manager.PlayInsidePlayerHead("ui_denied");
                return;
            }

            if (plan.IsRunway)
            {
                // a runway has no route: the button looks through the plan's survey area for the best strips of its own size
                var dx = plan.End.x - plan.Start.x;
                var dz = plan.End.z - plan.Start.z;
                var len = Math.Sqrt((double)dx * dx + (double)dz * dz);
                var text = RidgeScan.Run(plan, len >= 60 && len <= 400 ? Math.Round(len) : 120, plan.Width > 0f ? plan.Width : Runway.DefaultWidth, 2);
                var nl = text.IndexOf('\n');
                GameManager.ShowTooltip(player, RidgeScan.Sites.Count > 0 ? RidgeScan.Sites.Count + " runway sites shown on the map, best first. Hover one for its numbers." : (nl > 0 ? text.Substring(0, nl) : text));
                return;
            }

            if (plan.Kind == ChainLeg.Road)
            {
                RoutePreview.Clear();
                GameManager.ShowTooltip(player, RoadPlanner.Plan(plan));
                return;
            }

            // a point placed beyond the loaded chunks may have been given the player's height: put it on the ground the survey knows
            var world = GameManager.Instance.World;
            plan.Start = OnGround(world, plan.Start);
            plan.End = OnGround(world, plan.End);
            Tbm.Log.Out($"Propose {plan.Name}: START {plan.Start} (ground {Survey.GroundHeight(world, plan.Start.x + 0.5f, plan.Start.z + 0.5f)}), END {plan.End}");

            if (RoadAlts.For(plan))
            {
                RoadAlts.Clear(); // a tunnel leg of a road plan: the arrows now step through this leg's routes, not the road's
            }

            // all the proposals at once: fastest, safest and a level cut, each walked and kept, the first that works is shown
            var spec = TieIns.SpecOf(plan.CurrentLegIndex < 0 ? null : plan.Chain.Legs[plan.CurrentLegIndex]);
            var height = RoutePreview.Height = BoreProfile.ForSize(spec.Size).Height; // cover is kept over the plan's own bore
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
                    Tbm.Log.Warning($"{result.Name} route rejected: {error}; {result.Program.Length} characters: {result.Program}");
                }

                if (result.Failure != null)
                {
                    why = why ?? result.Name + ": " + result.Failure;
                    continue;
                }

                RoutePreview.KeepProposal(result.Name, result.Program, result.Summary);
                Tbm.Log.Out($"Proposal for {plan.Name}: {result.Summary}");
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
            GameManager.ShowTooltip(player, plan.Name + ": " + line + ". Fastest is orange, safest green, level violet, richest gold. Choose with the route arrows or click a route on the map, then USE ROUTE.");
        }
    }
}

using System.Collections.Generic;
using System.Text;
using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The Surveys app of the laptop: the list of surveyed plans, the survey card text, the SURVEY AGAIN, DELETE and ORE buttons.</summary>
    internal sealed class SurveysApp : LaptopAppUi
    {
        private RowList surveyRows;
        private XUiC_SimpleButton btnSurveyAgain, btnOre;

        public override LaptopApp App => TbmApps.Surveys;

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            host.Setting("cbxFlight", v => v == 0 ? "read from the ground (gates to walk or drive)" : v == 1 ? "flown by your drone" : "flown by your gyrocopter (gates to fly)", () => { SurveyFlight.Normalise(); return !SurveyFlight.Enabled ? 0 : SurveyFlight.Gyro ? 2 : 1; }, v =>
            {
                SurveyFlight.Enabled = v != 0;
                SurveyFlight.Drone = v == 1;
                SurveyFlight.Gyro = v == 2;
            });
            host.Setting("cbxCost", v => v == 0 ? "free" : "paper and gunpowder", () => Survey.Charge ? 1 : 0, v => Survey.Charge = v != 0);
            host.Setting("cbxTier", v => v == 1 ? "basic (voids, structures)" : "deep (adds water and ore)", () => Survey.AvailableTier, v => Survey.AvailableTier = v);
            host.Setting("cbxPattern", v => v == 0 ? "corridor along the plan line" : v == 1 ? "box round START and END" : "single pass along the plan line", () => Survey.Pattern, v =>
            {
                Survey.Pattern = Mathf.Clamp(v, 0, 2);
                host.RefreshBindings();
            });
            host.Setting("cbxLanes", v => v + (v == 1 ? " lane" : " lanes") + " each side of the line (" + (2 * v) + " passes)", () => Survey.SideLanes, v => Survey.SideLanes = Mathf.Clamp(v, 1, 4));
            host.Setting("cbxStRadius", v => v + " m round each station", () => SurveyStations.Radius, v => SurveyStations.Radius = v);
            host.Setting("cbxStOverlap", v => v + "% of a disc read twice (stations " + GateMath.StationSpacing(SurveyStations.Radius, v / 100f).ToString("0") + " m apart)", () => Mathf.RoundToInt(SurveyStations.Overlap * 100f), v => SurveyStations.Overlap = v / 100f);
            host.Setting("cbxStCache", v => v == 0 ? "off: no buried cache for a perfect placement" : v + "% chance of a buried cache on a perfect placement", () => SurveyStations.CachePercent, v => SurveyStations.CachePercent = v);
            host.Setting("cbxStTolerance", v => "within " + (v / 10f).ToString("0.0") + " m of a marker's centre", () => Mathf.RoundToInt(SurveyStations.CacheTolerance * 10f), v => SurveyStations.CacheTolerance = v / 10f);
            btnOre = (XUiC_SimpleButton)host.Controller.GetChildById("btnOre");

            surveyRows = new RowList(host.Controller, 3, 4, SurveyRows, () => SurveyedPlans().IndexOf(ProjectRecords.ActivePlan), n =>
            {
                var list = SurveyedPlans();
                if (n >= 0 && n < list.Count)
                {
                    ProjectRecords.SelectPlan(list[n]);
                }
            });
            surveyRows.Wire(host.Controller, () => { surveyRows.Refresh(); host.Captions(); host.RefreshBindings(); });
            surveyRows.Refresh();
            btnSurveyAgain = host.Controller.GetChildById("btnSurveyAgain") as XUiC_SimpleButton;
            host.Press("btnSurveyAgain", () => { if (ProjectRecords.ActivePlan != null || SurveyFlight.Flying) { PlanActions.RunSurvey(host.Xui); } });
            host.Press("btnSurveyDelete", () =>
            {
                var plan = ProjectRecords.ActivePlan;
                if (plan == null || !Survey.HasFile(plan) && !(Survey.Has && Survey.PlanId == plan.Id))
                {
                    host.Say("Pick a survey first.");
                }
                else if (host.Confirmed("delSurvey" + plan.Id, "delete the survey of " + plan.Name))
                {
                    Survey.Forget(plan);
                    Survey.DropEarlier(plan.Id);
                    host.Say("Survey of " + plan.Name + " deleted.");
                    ProjectsApp.RereadActive();
                    surveyRows.Refresh();
                    host.RefreshBindings();
                }
            });
            host.Press("btnSurveyMap", () =>
            {
                var plan = ProjectRecords.ActivePlan;
                if (plan == null || !Survey.HasFile(plan) && !(Survey.Has && Survey.PlanId == plan.Id))
                {
                    host.Say("Pick a survey first.");
                    return;
                }

                var end = plan.HasEnd ? plan.End : plan.Start; // the map shows the survey of the plan chosen here
                MapApp.ShowAt((plan.Start.x + end.x) / 2f + 0.5f, (plan.Start.z + end.z) / 2f + 0.5f, Mathf.Max(Mathf.Abs(end.x - plan.Start.x), Mathf.Abs(end.z - plan.Start.z)) + 160f);
            });
            host.Press("btnOre", Survey.NextOre);
        }

        public override void Captions()
        {
            var flownHere = PlanActions.FlyingFor(ProjectRecords.ActivePlan);
            if (btnSurveyAgain != null)
            {
                btnSurveyAgain.Text = flownHere ? "CANCEL SURVEY" : "SURVEY AGAIN";
            }

            btnOre.Text = "ORE: " + Survey.OreFilterName();
        }

        public override void Refresh()
        {
            surveyRows.Refresh();
        }

        public override string Text()
        {
            return SurveysText();
        }

        public override bool Binding(string name, ref string value)
        {
            if (name == "tbmcorridor")
            {
                value = (Survey.Pattern == 0).ToString().ToLowerInvariant();
                return true;
            }

            if (name == "tbmore")
            {
                value = "ORE: " + Survey.OreFilterName();
                return true;
            }

            return false;
        }

        public override void AddItems(List<LaptopItem> all)
        {
            if (Survey.Has)
            {
                var plan = ProjectRecords.Plans.Find(p => p.Id == Survey.PlanId);
                var name = plan != null ? plan.Name : "a plan";
                var depth = Survey.Tier >= 2 ? "deep" : "basic";
                all.Add(new LaptopItem { App = TbmApps.Surveys, Data = plan, Text = "[ffc828]Survey[-]  " + name + ", " + depth, Find = "survey " + name + " " + depth });
            }
        }

        /// <summary>The plans that have a survey (on file, or the one in memory).</summary>
        private static List<Plan> SurveyedPlans()
        {
            return ProjectRecords.Plans.FindAll(p => Survey.HasFile(p) || Survey.Has && Survey.PlanId == p.Id);
        }

        /// <summary>The rows of the Surveys app: one per surveyed plan, with how deep it is, how many columns and how old.</summary>
        private static List<RowList.Row> SurveyRows()
        {
            return SurveyedPlans().ConvertAll(p =>
            {
                int tier, columns;
                ulong time;
                var info = Survey.Peek(p, out tier, out columns, out time)
                    ? (tier >= 2 ? "deep" : "basic") + ", " + columns + " columns" + (time > 0 ? ", read day " + GameUtils.WorldTimeToDays(time) : "")
                    : "being read";
                return new RowList.Row { Text = "[ffc828]" + (string.IsNullOrEmpty(p.Name) ? p.Id : p.Name) + "[-]   " + info, Progress = -1f };
            });
        }

        internal static string SurveysText()
        {
            if (!SurveyFlight.Flying)
            {
                Survey.Follow(ProjectRecords.ActivePlan); // the survey shown is the one of the plan chosen, not the last one read
            }

            var card = MapShared.SurveyCardText();
            if (card.Length == 0)
            {
                return "No survey for this plan.\n\nPlan a route on the map and choose SURVEY.";
            }

            // the window is short: the three heading lines stay, the counts go two to a line (the ORE button names the filter)
            var lines = card.Split('\n');
            var sb = new StringBuilder();
            for (var i = 0; i < lines.Length; i++)
            {
                if (i < 3)
                {
                    sb.Append(lines[i]).Append('\n');
                }
                else if ((i - 3) % 2 == 0)
                {
                    sb.Append(lines[i]);
                    sb.Append(i + 1 < lines.Length ? "      " : "\n");
                }
                else
                {
                    sb.Append(lines[i]).Append('\n');
                }
            }

            return sb.ToString().TrimEnd('\n');
        }
    }
}

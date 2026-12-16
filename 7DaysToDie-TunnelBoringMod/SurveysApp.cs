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

        /// <summary>The choices of the flight box: 0 is the player's own read from the ground, then each drone of theirs, then the gyrocopter (listed even when they are not in it, with what is missing).</summary>
        private static List<Flier> Choices()
        {
            var me = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
            var list = Fleet.List(me);
            if (!list.Exists(f => f.IsGyro))
            {
                EntityVGyroCopter g;
                list.Add(new Flier { IsGyro = true, Name = "gyrocopter", Loadout = SurveyDrone.Current, Unavailable = GyroAuto.SurveyCheck(me, out g) });
            }

            return list;
        }

        private string FlightText(long v)
        {
            if (v == 0)
            {
                return "read from the ground (gates to walk or drive)";
            }

            var list = Choices();
            if (v > list.Count)
            {
                return "";
            }

            var f = list[(int)v - 1];
            var why = f.Unavailable == null ? "" : ", " + f.Unavailable.Replace("A survey flown by the gyrocopter ", "").TrimEnd('.');
            return f.IsGyro ? "gyrocopter (gates to fly), tier " + f.Loadout.MaxTier + why : f.Name + ": " + f.Loadout.Name + ", tier " + f.Loadout.MaxTier;
        }

        private int FlightIndex()
        {
            SurveyFlight.Normalise();
            var list = Choices();
            var box = host.Controller.GetChildById("cbxFlight") as XUiC_ComboBoxInt;
            if (box != null)
            {
                box.Max = list.Count;   // the list changes as drones come and go
            }

            if (!SurveyFlight.Enabled)
            {
                return 0;
            }

            if (SurveyFlight.Gyro)
            {
                return list.FindIndex(f => f.IsGyro) + 1;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var cur = world != null ? Fleet.Current(world.GetPrimaryPlayer()) : null;
            var at = cur != null ? list.FindIndex(f => f.Id == cur.Id) : list.FindIndex(f => !f.IsGyro);
            return at < 0 ? 0 : at + 1;
        }

        private static void FlightPick(int v)
        {
            var list = Choices();
            SurveyFlight.Enabled = v != 0 && v <= list.Count;
            if (!SurveyFlight.Enabled)
            {
                return;
            }

            var f = list[v - 1];
            SurveyFlight.Gyro = f.IsGyro;
            SurveyFlight.Drone = !f.IsGyro;
            if (!f.IsGyro)
            {
                Fleet.Selected = f.Id;
            }
        }

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            host.Setting("cbxFlight", FlightText, FlightIndex, FlightPick);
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
                if (plan == null || !Survey.HasFor(plan))
                {
                    host.Say("Pick a survey first.");
                }
                else if (host.Confirmed("delSurvey" + plan.Id, "forget the survey along " + plan.Name + " (ground it shares with other plans goes too)"))
                {
                    var forgotten = Survey.ForgetArea(plan);
                    host.Say("Survey along " + plan.Name + " forgotten (" + forgotten + " chunks).");
                    ProjectsApp.RereadActive();
                    surveyRows.Refresh();
                    host.RefreshBindings();
                }
            });
            host.Press("btnSurveyMap", () =>
            {
                var plan = ProjectRecords.ActivePlan;
                if (plan == null || !Survey.HasFor(plan))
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
                var depth = Survey.Tier >= 2 ? "deep" : "basic";
                all.Add(new LaptopItem { App = TbmApps.Surveys, Data = ProjectRecords.ActivePlan, Text = "[ffc828]Survey[-]  the whole map, " + depth, Find = "survey map " + depth });
            }
        }

        /// <summary>The plans that have a survey (on file, or the one in memory).</summary>
        private static List<Plan> SurveyedPlans()
        {
            return ProjectRecords.Plans.FindAll(p => Survey.HasFor(p) || SurveyFlight.Flying && Survey.PlanId == p.Id);
        }

        /// <summary>The rows of the Surveys app: one per surveyed plan, with how deep it is, how many columns and how old.</summary>
        private static List<RowList.Row> SurveyRows()
        {
            return SurveyedPlans().ConvertAll(p =>
            {
                int tier, columns;
                ulong time;
                var info = Survey.Summary(p, out tier, out columns, out time)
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
                var none = MapShared.SurveyChecklistText(ProjectRecords.ActivePlan);
                return "No survey for this plan.\n\nPlan a route on the map and choose SURVEY." + (none.Length > 0 ? "\n\n" + none : "");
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

            var check = MapShared.SurveyChecklistText(SurveyFlight.Flying ? ProjectRecords.Plans.Find(p => p.Id == Survey.PlanId) : ProjectRecords.ActivePlan);
            return sb.ToString().TrimEnd('\n') + (check.Length > 0 ? "\n\n" + check : "");
        }
    }
}

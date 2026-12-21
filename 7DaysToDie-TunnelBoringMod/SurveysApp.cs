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
        private XUiC_SimpleButton btnSurveyAgain;

        /// <summary>The ore segments left to right: all, then the ores by their index in Survey.OreNames (other ore last).</summary>
        private static readonly int[] OreSegs = { -1, 1, 2, 3, 4, 5, 0 };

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
            if (at < 0)
            {
                // no drone to show: the box reads "from the ground", so the flight must be off too (it stayed on, and SURVEY kept asking for a drone)
                SurveyFlight.Enabled = false;
                return 0;
            }

            return at + 1;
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
            host.Setting("cbxSwarm", v => v == 0 ? "every free drone, up to " + Fleet.MaxDrones + " (the Drones allowed setting)" : v == 1 ? "1 drone (the whole route)" : "up to " + Mathf.Min(v, Fleet.MaxDrones) + " drones, each reading a piece" + (v > Fleet.MaxDrones ? " (capped by Drones allowed)" : ""), () => Survey.SwarmDrones, v => Survey.SwarmDrones = Mathf.Clamp(v, 0, Fleet.MaxDrones));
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

            surveyRows = new RowList(host.Controller, 3, 6, SurveyRows, () => SurveyedPlans().IndexOf(ProjectRecords.ActivePlan), n =>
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
            for (var k = 0; k < OreSegs.Length; k++)
            {
                var ore = OreSegs[k];
                host.Press("btnOreSg" + k, () =>
                {
                    if (ore < 0 || OreFound(ore))
                    {
                        Survey.OreFilter = ore;
                        Survey.Version++; // the map and the side view repaint
                        host.RefreshBindings();
                    }
                });
            }
            host.Press("btnSurveyReset", ResetSettings);
        }

        private void ResetSettings()
        {
            SurveyFlight.Enabled = true;
            SurveyFlight.Drone = true;
            SurveyFlight.Gyro = false;
            Survey.Charge = false;
            Survey.AvailableTier = 2;
            Survey.Pattern = 0;
            Survey.SideLanes = 2;
            Survey.SwarmDrones = 0;
            SurveyStations.Radius = 24;
            SurveyStations.Overlap = 0.25f;
            SurveyStations.CachePercent = 10;
            SurveyStations.CacheTolerance = 1f;
            var h = host as AppWindowHost;
            if (h != null)
            {
                h.ReloadSettings();
            }

            host.RefreshBindings();
        }

        public override void Captions()
        {
            var flownHere = PlanActions.FlyingFor(ProjectRecords.ActivePlan);
            if (btnSurveyAgain != null)
            {
                var plan = ProjectRecords.ActivePlan;
                btnSurveyAgain.Text = flownHere ? "CANCEL SURVEY" : plan != null && !Survey.HasFor(plan) ? "SURVEY" : "SURVEY AGAIN";
            }

        }

        public override void Refresh()
        {
            surveyRows.Refresh();
            for (var k = 0; k < OreSegs.Length; k++)
            {
                // an ore the survey did not find cannot be chosen
                var seg = host.Controller.GetChildById("btnOreSg" + k) as XUiC_SimpleButton;
                if (seg != null)
                {
                    seg.Enabled = OreSegs[k] < 0 || OreFound(OreSegs[k]);
                }
            }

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

            if (name.StartsWith("tbmsv", System.StringComparison.Ordinal))
            {
                return SpecBinding(name, ref value);
            }

            if (name.StartsWith("tbmog", System.StringComparison.Ordinal) && name.Length == 7 && name[6] >= '0' && name[6] < '0' + OreSegs.Length)
            {
                var ore = OreSegs[name[6] - '0'];
                value = name[5] == 'd' ? (ore >= 0 && !OreFound(ore) ? "true" : "false") : Survey.OreFilter == ore ? "true" : "false";
                return true;
            }

            if (name == "tbmore")
            {
                value = "ORE: " + Survey.OreFilterName();
                return true;
            }

            return false;
        }

        /// <summary>The survey of the plan chosen found this ore (the same counts as the card: its own corridor; with no plan chosen, the whole survey). OTHER (index 0) is everything that is not one of the five named ores: voids, structures, water and ore of no recorded kind.</summary>
        private static bool OreFound(int ore)
        {
            var plan = ReportPlan();
            int[] counts = Survey.Counts, ores = Survey.OreCounts;
            if (plan != null && !Survey.CorridorCounts(plan, out counts, out ores))
            {
                return false;
            }

            if (ore == 0)
            {
                return ores[0] > 0 || counts[(int)HazardKind.Void] > 0 || counts[(int)HazardKind.Structure] > 0 || counts[(int)HazardKind.Water] > 0;
            }

            return ores[ore] > 0;
        }

        /// <summary>The plan the report is about: the one being flown, else the one chosen.</summary>
        private static Plan ReportPlan()
        {
            var plan = SurveyFlight.Flying ? ProjectRecords.Plans.Find(p => p.Id == Survey.PlanId) : ProjectRecords.ActivePlan;
            return plan != null && plan.Surveyable ? plan : null;
        }

        private static List<SpecItem> SpecOf(Plan plan)
        {
            double basic, deep;
            Survey.Fractions(plan, out basic, out deep);
            return SurveySpec.For(plan.IsArea ? "area" : plan.IsSite ? "site" : plan.Kind, basic, deep, plan.Purpose);
        }

        private static string Rgb(Tone t, string off)
        {
            return Palette.Rgba(t, off);
        }

        /// <summary>The requirement report: a headline (the verdict) and a bar per requirement. tbmsvrep (shown), tbmsvhead, tbmsvl/f/p/c0..1 (label, fill, percent, colour), tbmsvprimary (SURVEY AGAIN is what to do next).</summary>
        private static bool SpecBinding(string name, ref string value)
        {
            var plan = ReportPlan();
            var items = plan != null ? SpecOf(plan) : null;
            if (name == "tbmsvrep")
            {
                value = items != null ? "true" : "false";
                return true;
            }

            if (name == "tbmsvprimary")
            {
                value = items != null && !SurveySpec.Ready(items) && !PlanActions.FlyingFor(plan) ? "true" : "false";
                return true;
            }

            if (name == "tbmsvhead")
            {
                value = items == null ? ""
                    : SurveySpec.Ready(items) ? "[" + Palette.Tag(Tone.Good, "50e050") + "]Ready to build[-]"
                    : "[" + Palette.Tag(Tone.Warn, "ffc828") + "]Survey more before building[-]";
                return true;
            }

            if (name.Length == 7 && (name[5] == 'l' || name[5] == 'f' || name[5] == 'p' || name[5] == 'c') && (name[6] == '0' || name[6] == '1'))
            {
                var i = name[6] - '0';
                var item = items != null && i < items.Count ? items[i] : null;
                switch (name[5])
                {
                    case 'l':
                        value = item == null ? "" : item.Label + (item.Required ? "" : " (optional)");
                        break;
                    case 'f':
                        value = item == null ? "0" : System.Math.Max(0, System.Math.Min(1, item.Have)).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case 'p':
                        value = item == null ? "" : System.Math.Floor(100 * item.Have + 1e-9) + "%";
                        break;
                    default:
                        value = item == null ? "0,0,0,0" : item.Met ? Rgb(Tone.Good, "60,230,140,255") : item.Required ? Rgb(Tone.Warn, "255,200,40,255") : "150,144,130,255";
                        break;
                }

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
            return ProjectRecords.Plans.FindAll(p => Survey.HasFor(p) || SurveyFlight.Flying && Survey.PlanId == p.Id || p == ProjectRecords.ActivePlan); // the plan chosen is listed even before its first survey
        }

        /// <summary>The rows of the Surveys app: one per surveyed plan, with how deep it is, how many columns and how old.</summary>
        private static List<RowList.Row> SurveyRows()
        {
            return SurveyedPlans().ConvertAll(p =>
            {
                int tier, columns;
                ulong time;
                var info = Survey.Summary(p, out tier, out columns, out time)
                    ? (tier >= 2 ? "deep" : "basic") + ", " + columns + " columns" + (time > 0 ? ", day " + GameUtils.WorldTimeToDays(time) : "")
                    : SurveyFlight.Flying && Survey.PlanId == p.Id ? "being read" : "not surveyed yet";
                return new RowList.Row { Text = "[ffc828]" + (string.IsNullOrEmpty(p.Name) ? p.Id : p.Name) + "[-]\n" + info, Progress = -1f };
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

using System.Collections.Generic;
using System.Text;
using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The Plans app of the laptop: the list of plans (or of projects), the name field, and the buttons that rename, delete, move the ends of, route and survey the chosen plan.</summary>
    internal sealed class PlansApp : LaptopAppUi
    {
        private RowList planRows;
        private XUiC_TextInput txtPlanName;
        private XUiC_SimpleButton btnPlanView, btnPlanSurvey;
        private object namedPlan;               // the plan or project whose name is in the name field
        private bool projView;                  // the Plans app shows projects instead of plans
        private string projSel = "";            // the project chosen in the project view (its code)

        public override LaptopApp App => TbmApps.Plans;

        private XUi xui => host.Xui;

        private static TerminalMap map => MapApp.TerminalNow;

        private XUiController GetChildById(string name)
        {
            return host.Controller.GetChildById(name);
        }

        private void Press(string name, System.Action action)
        {
            host.Press(name, action);
        }

        private void Say(string text)
        {
            host.Say(text);
        }

        private bool Confirmed(string key, string what)
        {
            return host.Confirmed(key, what);
        }

        private bool ShowMapAt(float x, float z, float extent)
        {
            return MapApp.ShowAt(x, z, extent);
        }

        private static PlansApp active;

        /// <summary>Reload the Plans app's rows, name field and captions (after something else changes a plan).</summary>
        public static void RereadActive()
        {
            if (active != null)
            {
                active.Reread();
            }
        }

        /// <summary>GO TO on an item that belongs to a plan (a plan, or its survey): that plan becomes the chosen one.</summary>
        public override void GoTo(LaptopItem it)
        {
            var plan = it.Data as Plan;
            if (plan != null && plan != ProjectRecords.ActivePlan)
            {
                ProjectRecords.SelectPlan(plan);
                RoutePreview.Clear(); // the proposals on show belonged to the plan before
                RouteMap.Invalidate();
            }
        }

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            active = this;
            btnPlanSurvey = (XUiC_SimpleButton)GetChildById("btnPlanSurvey");

            planRows = new RowList(host.Controller, 0, 5, () => projView ? ProjectRows() : PlanRows(), () => projView ? ProjectIndex() : ProjectRecords.ActivePlan != null ? ProjectRecords.Plans.IndexOf(ProjectRecords.ActivePlan) : -1, n =>
            {
                if (projView)
                {
                    var list = ProjectList();
                    projSel = n >= 0 && n < list.Count ? list[n].Code : "";
                    return;
                }

                ProjectRecords.SelectPlan(ProjectRecords.Plans[n]);
                RouteMap.Invalidate();
            });
            planRows.Wire(host.Controller, () => { planRows.Refresh(); host.Captions(); host.RefreshBindings(); });
            planRows.Refresh();
            txtPlanName = GetChildById("txtPlanName") as XUiC_TextInput;
            btnPlanView = GetChildById("btnPlanView") as XUiC_SimpleButton;
            Press("btnPlanRename", () =>
            {
                var text = txtPlanName != null ? txtPlanName.Text : "";
                if (projView)
                {
                    Say(SelProject() == null ? "Pick a project first." : ProjectRecords.Rename(SelProject(), text) ? "Project renamed." : "Type the new name first.");
                }
                else
                {
                    var plan = ProjectRecords.ActivePlan;
                    Say(plan == null ? "Pick a plan first." : ProjectRecords.RenamePlan(plan, text) ? "Plan renamed." : "Type the new name first.");
                }

                Reread();
            });
            Press("btnPlanDelete", () =>
            {
                if (projView)
                {
                    var p = SelProject();
                    if (p == null)
                    {
                        Say("Pick a project first.");
                    }
                    else if (ProjectRecords.AlignmentCount(p) > 0)
                    {
                        Say(p.Name + " still has " + ProjectRecords.AlignmentCount(p) + " routes. Move them to another project first.");
                    }
                    else if (Confirmed("delProj" + p.Code, "delete " + p.Name))
                    {
                        ProjectRecords.DeleteProject(p);
                        Say(p.Name + " deleted.");
                        Reread();
                    }

                    return;
                }

                var plan = ProjectRecords.ActivePlan;
                if (plan == null)
                {
                    Say("Pick a plan first.");
                }
                else if (Confirmed("delPlan" + plan.Id, "delete " + plan.Name))
                {
                    TerminalMap.Remove(plan);
                    Say(plan.Name + " deleted.");
                    Reread();
                }
            });
            Press("btnPlanView", () =>
            {
                projView = !projView;
                Reread();
            });
            Press("btnProjUse", () =>
            {
                var p = SelProject();
                if (p != null)
                {
                    ProjectRecords.Use(p);
                    Say("New programs are filed under " + p.Name + ".");
                }

                Reread();
            });
            Press("btnProjMap", () =>
            {
                float mx, mz, extent;
                if (MapShared.ProjectBounds(SelProject(), out mx, out mz, out extent) && ShowMapAt(mx, mz, extent))
                {
                    return;
                }

                Say("Nothing is recorded in that project yet.");
            });
            Press("btnProjNew", () =>
            {
                var world = GameManager.Instance != null ? GameManager.Instance.World : null;
                if (world == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                {
                    Say("The project records live on the host.");
                    return;
                }

                var created = ProjectRecords.NewProject(txtPlanName != null ? txtPlanName.Text : "", world.worldTime);
                ProjectRecords.Save();
                projSel = created.Code;
                Say("Started project " + created.Name + " (" + created.Code + "); new programs are filed under it.");
                Reread();
            });
            Press("btnProjMoveAll", () =>
            {
                var from = SelProject();
                var to = ProjectRecords.Current;
                if (from == null || to == null || from == to)
                {
                    Say(from == to && from != null ? "That is the project in use. Choose another project to move its routes." : "Pick a project first.");
                    return;
                }

                Say("Moved " + ProjectRecords.MoveAlignments(from, to) + " routes into " + to.Name + ".");
                Reread();
            });
            Press("btnPlanMoveStart", () => MovePlan(true));
            Press("btnPlanMoveEnd", () => MovePlan(false));
            Press("btnPlanRoute", () => { if (Selected() != null) { PlanActions.Propose(xui); } });
            Press("btnPlanAlt", NextRoute);
            Press("btnPlanSurvey", () => { if (Selected() != null || SurveyFlight.Flying) { PlanActions.RunSurvey(xui); } });
            Press("btnPlanUse", () => { if (Selected() != null) { PlanActions.UseRoute(xui); } });
        }

        public override void Captions()
        {
            var flownHere = PlanActions.FlyingFor(ProjectRecords.ActivePlan);
            btnPlanSurvey.Text = flownHere ? "CANCEL SURVEY" : "SURVEY";
            var thing = projView ? (object)SelProject() : ProjectRecords.ActivePlan;
            if (txtPlanName != null && thing != namedPlan)
            {
                namedPlan = thing;
                txtPlanName.Text = thing is Project ? ((Project)thing).Name : thing is Plan ? ((Plan)thing).Name : "";
            }

            if (btnPlanView != null)
            {
                btnPlanView.Text = projView ? "VIEW: PROJECTS" : "VIEW: PLANS";
            }
        }

        public override void Refresh()
        {
            planRows.Refresh();
        }

        public override string Text()
        {
            return PlansText();
        }

        public override bool Binding(string name, ref string value)
        {
            switch (name)
            {
                case "tbmplanview":
                    value = projView ? "false" : "true";
                    return true;
                case "tbmprojview":
                    value = projView ? "true" : "false";
                    return true;
            }

            return false;
        }

        public override void AddItems(List<LaptopItem> all)
        {
            foreach (var p in ProjectRecords.Plans)
            {
                var name = string.IsNullOrEmpty(p.Name) ? p.Id : p.Name;
                var len = p.HasEnd ? Mathf.RoundToInt(Vector3.Distance(new Vector3(p.Start.x, 0, p.Start.z), new Vector3(p.End.x, 0, p.End.z))) : 0;
                var info = p.Status + (p.HasEnd ? ", " + len + " m" : ", no end yet") + (p.Id == Survey.PlanId && Survey.Has ? ", surveyed" : "");
                all.Add(new LaptopItem { App = TbmApps.Plans, Data = p, Text = "[ffc828]Plan[-]  " + name + "  " + info, Find = "plan " + name + " " + info });
            }
        }

        private static Plan Selected()
        {
            var active = ProjectRecords.ActivePlan;
            return active != null && active.HasEnd ? active : ProjectRecords.Plans.FindLast(p => p.HasEnd);
        }

        private void NextRoute()
        {
            var count = RoutePreview.Alts.Count;
            if (count == 0)
            {
                Say("Work out the routes first: PLAN ROUTE.");
                return;
            }

            RoutePreview.Select((RoutePreview.Active + 1) % count);
            Say(RoutePreview.Alts[RoutePreview.Active].Summary);
            RouteMap.Invalidate();
        }

        /// <summary>After a change in the Plans app: reload the rows, the name field, the captions.</summary>
        public void Reread()
        {
            namedPlan = null;
            planRows.Refresh();
            host.Captions();
            host.RefreshBindings();
        }

        private static List<Project> ProjectList()
        {
            var list = new List<Project>();
            for (var i = ProjectRecords.Projects.Count - 1; i >= 0; i--)
            {
                list.Add(ProjectRecords.Projects[i]); // the one in use first
            }

            return list;
        }

        private Project SelProject()
        {
            var list = ProjectList();
            return list.Find(p => p.Code == projSel) ?? (list.Count > 0 ? list[0] : null);
        }

        private int ProjectIndex()
        {
            return ProjectList().IndexOf(SelProject());
        }

        private static List<RowList.Row> ProjectRows()
        {
            var rows = new List<RowList.Row>();
            foreach (var p in ProjectList())
            {
                var metres = 0;
                foreach (var a in ProjectRecords.Alignments)
                {
                    metres += a.Project == p.Code ? a.Length : 0;
                }

                var n = ProjectRecords.AlignmentCount(p);
                rows.Add(new RowList.Row { Text = "[ffc828]" + p.Code + "[-]   " + p.Name + "   " + n + (n == 1 ? " route, " : " routes, ") + metres + " m" + (p == ProjectRecords.Current ? "   [IN USE]" : ""), Progress = -1f });
            }

            return rows;
        }

        private string ProjectText()
        {
            var p = SelProject();
            if (p == null)
            {
                return "No projects yet. Type a name and press NEW PROJECT, or the first program a carrier runs starts one.";
            }

            var s = new StringBuilder();
            s.Append("[ffc828]" + p.Name + "[-]  (" + p.Code + ")" + (p == ProjectRecords.Current ? "  - new programs are filed here" : ""));
            var shown = 0;
            foreach (var a in ProjectRecords.Alignments)
            {
                if (a.Project != p.Code)
                {
                    continue;
                }

                if (shown++ < 2)
                {
                    s.Append("\n" + a.Id + "   0+000 to " + ProjectRecords.Chain(a.Length));
                }
            }

            var total = ProjectRecords.AlignmentCount(p);
            s.Append(total == 0 ? "\nNo routes yet. A project with none can be deleted." : total > shown ? "\n... and " + (total - shown) + " more routes" : "");
            return s.ToString();
        }

        /// <summary>Moves the START or END of the chosen plan: the terminal map comes up and the next click on it places the point.</summary>
        private void MovePlan(bool start)
        {
            var plan = ProjectRecords.ActivePlan;
            if (plan == null)
            {
                Say("Pick a plan first.");
                return;
            }

            map.MoveEnd(plan, start);
            LaptopWindows.Show(TbmApps.Map.Index);
        }

        private static string PlanLine(Plan p)
        {
            var len = p.HasEnd ? Mathf.RoundToInt(Vector3.Distance(new Vector3(p.Start.x, 0, p.Start.z), new Vector3(p.End.x, 0, p.End.z))) : 0;
            return "[ffc828]" + (string.IsNullOrEmpty(p.Name) ? p.Id : p.Name) + "[-]   " + p.Status + (p.HasEnd ? ", " + len + " m" : ", no end yet") + (p.Id == Survey.PlanId && Survey.Has ? ", surveyed" : "");
        }

        /// <summary>The rows of the Plans app: one per plan.</summary>
        private static List<RowList.Row> PlanRows()
        {
            return ProjectRecords.Plans.ConvertAll(p => new RowList.Row { Text = PlanLine(p), Progress = -1f });
        }

        /// <summary>The details of the plan chosen in the list: where it runs and what routes are worked out.</summary>
        private string PlansText()
        {
            if (projView)
            {
                return ProjectText();
            }

            if (ProjectRecords.Plans.Count == 0)
            {
                return "No plans yet.\n\nOpen the Map app, right click and choose NEW PLAN to set the start, then PLAN END.";
            }

            var chosen = ProjectRecords.ActivePlan;
            if (chosen == null)
            {
                return "Pick a plan from the list.";
            }

            var s = new StringBuilder();
            s.Append(PlanLine(chosen) + "\nfrom " + chosen.Start.x + ", " + chosen.Start.z + (chosen.HasEnd ? " to " + chosen.End.x + ", " + chosen.End.z : ""));
            if (chosen.HasEnd)
            {
                s.Append("\n" + (RoutePreview.Proposal && RoutePreview.Alts.Count > 0 ? "Routes: " + string.Join(", ", RoutePreview.Alts.ConvertAll(a => a.Name).ToArray()) + ". On show: " + RoutePreview.Alts[Mathf.Clamp(RoutePreview.Active, 0, RoutePreview.Alts.Count - 1)].Name + "." : "No routes worked out yet: PLAN ROUTE."));
            }

            return s.ToString();
        }
    }
}

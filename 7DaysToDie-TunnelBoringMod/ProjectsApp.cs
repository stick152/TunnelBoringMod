using System.Collections.Generic;
using System.Text;
using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The Projects app of the laptop: one tree of projects, their plans and the routes dug along them; the name field, and the buttons that rename, delete, move the ends of, route and survey the chosen row.</summary>
    internal sealed class ProjectsApp : LaptopAppUi
    {
        private RowList planRows;
        private XUiC_TextInput txtPlanName;
        private object namedPlan;               // the node whose name is in the name field

        /// <summary>One row of the tree: a project, a plan in it, or a dug route (of a plan, or loose in the project).</summary>
        private sealed class Node
        {
            public int Kind;                    // 0 project, 1 plan, 2 route, 3 a leg of a plan with more than one
            public int Leg;
            public Project Proj;
            public Plan Plan;
            public Alignment Route;
            public string Key;
            public int Depth;
        }

        private List<Node> nodes = new List<Node>();
        private readonly HashSet<string> open = new HashSet<string>(); // keys of the folded-open projects and plans
        private readonly HashSet<string> legsSeen = new HashSet<string>(); // plans whose legs were first shown: they open by themselves once
        private string selKey = "";             // key of the chosen row
        private Plan seenActive;                // the active plan when the tree was last built: a change from elsewhere (the map) moves the choice
        private bool seeded;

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

        private int drop;                           // extra window height beyond the normal 544 (a real maximize)
        private int colW;                           // width of the right column beside the tree when the window is wide enough (200 or more), else 0
        private int listN = 5;
        private int appliedCol = -1;
        private int appliedShown = -1;

        /// <summary>The window grew or shrank (a real maximize): the tree shows more rows; with enough width the details stand in a column on its right (the name field and buttons stay under the tree at every size).</summary>
        public static void Relayout(float w, float h)
        {
            if (active != null)
            {
                active.drop = Mathf.Max(0, Mathf.RoundToInt(h) - 544);
                var cw = Mathf.RoundToInt(w) - 708 - 12;
                active.colW = cw >= 200 ? cw : 0;
            }
        }

        public override void Update()
        {
            var want = FieldbookCore.RowFit.Rows(5, 16, 42, drop, 0, int.MaxValue);
            var shown = drop > 0 ? Mathf.Max(1, Mathf.Min(want, nodes.Count)) : 5;
            if (planRows == null || (want == listN && colW == appliedCol && shown == appliedShown))
            {
                return;
            }

            listN = want;
            appliedCol = colW;
            appliedShown = shown;
            planRows.SetRows(listN);
            var extra = (shown - 5) * 42;
            Place("btnRowUp0", 664, -24, 0);
            Place("btnRowDn0", 664, -(24 + shown * 42 - 2 - 103), 0);  // the buttons keep their size: up at the top, down at the bottom of the list
            Place("lblRange0", 24, -(236 + extra), 0);
            if (colW > 0)
            {
                // the details stand to the right of the tree, in a bigger type
                var textH = Mathf.Max(150, shown * 42 - 4);
                Place("lblText0", 708, -24, 0, colW, textH);
                SetFont("lblText0", colW >= 380 ? 26 : colW >= 300 ? 22 : 18);   // a narrow column takes a smaller type, so a figure does not wrap on its own
            }
            else
            {
                Place("lblText0", 24, -(262 + extra), 0, 672, 64);
                SetFont("lblText0", 18);
            }

            // the name field and buttons stay under the tree at every window size
            Place("grpPlanEdit", 24, -(332 + extra), 0);
            Place("txtPlanName", 0, 0, 0);
            Place("btnPlanRename", 408, 0, 0);
            Place("btnPlanDelete", 546, 0, 0);
            Place("btnProjUse", 0, -44, 0);
            Place("btnProjMap", 204, -44, 0);
            Place("btnPlanNew", 408, -44, 0);
            Place("grpPlans", 24, -(426 + extra), 0);

            planRows.Refresh();
            host.RefreshBindings();
        }

        private void SetFont(string id, int size)
        {
            var v = GetChildById(id);
            var lab = v != null ? v.ViewComponent as XUiV_Label : null;
            if (lab != null)
            {
                lab.FontSize = size;
                if (lab.label != null)
                {
                    lab.label.fontSize = size;
                }
            }
        }

        private void Place(string id, int x, int y, int height, int width, int h2)
        {
            Place(id, x, y, 0);
            var v = GetChildById(id);
            if (v != null && v.ViewComponent != null)
            {
                v.ViewComponent.Size = new Vector2i(width, h2);
            }
        }

        private void Place(string id, int x, int y, int height)
        {
            var v = GetChildById(id);
            if (v != null && v.ViewComponent != null)
            {
                v.ViewComponent.Position = new Vector2i(x, y);
                if (height > 0)
                {
                    v.ViewComponent.Size = new Vector2i(v.ViewComponent.Size.x, height);
                }
            }
        }

        private static ProjectsApp active;

        /// <summary>Reload the Projects app's rows, name field and captions (after something else changes a plan).</summary>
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
            }
        }

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            active = this;

            planRows = new RowList(host.Controller, 0, 5, BuildRows, SelIndex, ChooseRow);
            planRows.Wire(host.Controller, () => { planRows.Refresh(); host.Captions(); host.RefreshBindings(); });
            planRows.Refresh();
            txtPlanName = GetChildById("txtPlanName") as XUiC_TextInput;
            Press("btnPlanRename", () =>
            {
                var text = txtPlanName != null ? txtPlanName.Text : "";
                var n = SelNode();
                if (n == null)
                {
                    Say("Pick a row first.");
                }
                else if (n.Kind == 2)
                {
                    Say("Routes are named by the records (" + n.Route.Id + ").");
                }
                else if (n.Kind == 0)
                {
                    Say(ProjectRecords.Rename(n.Proj, text) ? "Project renamed." : "Type the new name first.");
                }
                else
                {
                    Say(ProjectRecords.RenamePlan(n.Plan, text) ? "Plan renamed." : "Type the new name first.");
                }

                Reread();
            });
            Press("btnPlanDelete", DeleteSelected);
            Press("btnProjUse", () =>
            {
                var n = SelNode();
                if (n != null && n.Kind == 0)
                {
                    ProjectRecords.Use(n.Proj);
                    Say("New programs and plans are filed under " + n.Proj.Name + ".");
                }

                Reread();
            });
            Press("btnProjMap", () =>
            {
                var n = SelNode();
                float mx, mz, extent;
                if (n != null && n.Kind == 0 && MapShared.ProjectBounds(n.Proj, out mx, out mz, out extent) && ShowMapAt(mx, mz, extent))
                {
                    return;
                }

                if (n != null && (n.Kind == 1 || n.Kind == 3))
                {
                    var pl = n.Plan;
                    var end = pl.HasEnd ? pl.End : pl.Start;
                    if (ShowMapAt((pl.Start.x + end.x) / 2f + 0.5f, (pl.Start.z + end.z) / 2f + 0.5f, Mathf.Max(Mathf.Abs(end.x - pl.Start.x), Mathf.Abs(end.z - pl.Start.z)) + 80f))
                    {
                        return;
                    }
                }

                Say("Nothing is recorded there yet.");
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
                selKey = "P:" + created.Code;
                open.Add(selKey);
                Say("Started project " + created.Name + " (" + created.Code + "); new programs and plans are filed under it.");
                Reread();
            });
            Press("btnPlanNew", () =>
            {
                var n = SelNode();
                var project = n == null ? null : n.Proj;
                if (project != null && project != ProjectRecords.Current)
                {
                    ProjectRecords.Use(project);
                }

                var map = MapApp.TerminalNow;
                if (map == null)
                {
                    Say("Open the Map app first.");
                    return;
                }

                map.BeginNewPlan();
                LaptopWindows.Show(TbmApps.Map.Index);
                Reread();
            });
        }

        public override void Captions()
        {
            var n = SelNode();
            var thing = n == null ? null : n.Kind == 0 ? (object)n.Proj : n.Kind == 1 || n.Kind == 3 ? n.Plan : (object)n.Route;
            if (txtPlanName != null && thing != namedPlan)
            {
                namedPlan = thing;
                txtPlanName.Text = n == null ? "" : n.Kind == 0 ? n.Proj.Name : n.Kind == 1 || n.Kind == 3 ? n.Plan.Name : n.Route.Id;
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
                case "tbmnproj":
                case "tbmnplan":
                case "tbmnroute":
                case "tbmnotroute":
                case "tbmnotplan":
                case "tbmnewproj":
                    var node = SelNode();
                    var kind = node == null ? -1 : node.Kind == 3 ? 1 : node.Kind; // a leg row has the plan's buttons
                    value = (name == "tbmnproj" ? kind == 0 : name == "tbmnplan" ? kind == 1 : name == "tbmnroute" ? kind == 2 : name == "tbmnotroute" ? kind != 2 : name == "tbmnewproj" ? kind <= 0 : kind != 1) ? "true" : "false";
                    return true;
            }

            return false;
        }

        public override void AddItems(List<LaptopItem> all)
        {
            foreach (var p in ProjectRecords.Plans)
            {
                var name = string.IsNullOrEmpty(p.Name) ? p.Id : p.Name;
                var len = p.HasEnd ? Mathf.RoundToInt((float)p.ChainLength) : 0;
                var info = p.PlanStatus + (p.LegCount > 1 ? ", " + p.LegCount + " legs" : "") + (p.IsArea ? ", survey area, " + p.Outline.Count + " corners" + (p.Purpose.Length > 0 ? ", " + p.Purpose : "") : p.IsSite ? ", site, radius " + p.SiteRadius + " m" + (p.Purpose.Length > 0 ? ", " + p.Purpose : "") : p.HasEnd ? ", " + len + " m" : ", no end yet") + (Survey.HasFor(p) ? ", surveyed" : "");
                if (RunwayLayouts.Open(p))
                {
                    info += ", " + Mathf.FloorToInt(RunwayLayouts.Info(p).Fraction * 100f) + " % read";
                }
                all.Add(new LaptopItem { App = TbmApps.Plans, Data = p, Text = "[ffc828]" + (p.IsRunway ? "Runway" : "Plan") + "[-]  " + name + "  " + info, Find = (p.IsRunway ? "runway airstrip plan " : "plan ") + name + " " + info });
            }
        }

        /// <summary>After a change in the Projects app: reload the rows, the name field, the captions.</summary>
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

        private static string PlanKey(Plan p) { return "L:" + p.Id; }

        /// <summary>The tree as it shows now: each project, under it (when open) its plans, under each plan (when open) the routes dug along it, then the routes of the project that belong to no plan.</summary>
        private List<Node> BuildNodes()
        {
            var list = new List<Node>();
            var active = ProjectRecords.ActivePlan; // loads the records
            if (!seeded)
            {
                seeded = true;
                if (ProjectRecords.Current != null)
                {
                    open.Add("P:" + ProjectRecords.Current.Code);
                }
            }

            if (active != seenActive)
            {
                seenActive = active; // chosen somewhere else (the map, a search): follow it
                if (active != null)
                {
                    selKey = PlanKey(active);
                    open.Add("P:" + active.Project);
                }
            }

            foreach (var p in ProjectList())
            {
                var pk = "P:" + p.Code;
                list.Add(new Node { Kind = 0, Proj = p, Key = pk, Depth = 0 });
                if (!open.Contains(pk))
                {
                    continue;
                }

                foreach (var plan in ProjectRecords.PlansOf(p))
                {
                    if (plan.LegCount > 1 && legsSeen.Add(plan.Id))
                    {
                        open.Add(PlanKey(plan)); // a plan that has just grown a second leg shows its legs
                    }

                    list.Add(new Node { Kind = 1, Proj = p, Plan = plan, Key = PlanKey(plan), Depth = 1 });
                    if (!open.Contains(PlanKey(plan)))
                    {
                        continue;
                    }

                    if (plan.LegCount > 1)
                    {
                        for (var li = 0; li < plan.LegCount; li++)
                        {
                            list.Add(new Node { Kind = 3, Proj = p, Plan = plan, Leg = li, Key = "G:" + plan.Id + ":" + li, Depth = 2 });
                        }
                    }

                    foreach (var a in ProjectRecords.RoutesOfPlan(plan))
                    {
                        list.Add(new Node { Kind = 2, Proj = p, Plan = plan, Route = a, Key = "R:" + a.Id, Depth = 2 });
                    }
                }

                foreach (var a in ProjectRecords.LooseRoutes(p))
                {
                    list.Add(new Node { Kind = 2, Proj = p, Route = a, Key = "R:" + a.Id, Depth = 1 });
                }
            }

            return list;
        }

        private List<RowList.Row> BuildRows()
        {
            nodes = BuildNodes();
            var rows = new List<RowList.Row>();
            foreach (var n in nodes)
            {
                var indent = new string(' ', n.Depth * 6);
                var fold = n.Kind >= 2 ? "   " : (open.Contains(n.Key) ? "-  " : "+  ");
                string text;
                if (n.Kind == 0)
                {
                    var count = ProjectRecords.PlansOf(n.Proj).Count;
                    text = "[ffc828]" + n.Proj.Code + "[-]   " + n.Proj.Name + "   " + count + (count == 1 ? " plan" : " plans") + (n.Proj == ProjectRecords.Current ? "   [IN USE]" : "");
                }
                else if (n.Kind == 1)
                {
                    text = PlanLine(n.Plan);
                }
                else if (n.Kind == 3)
                {
                    text = LegLine(n.Plan, n.Leg);
                }
                else
                {
                    var a = n.Route;
                    text = "[ffc828]" + a.Id + "[-]   0+000 to " + ProjectRecords.Chain(a.Length) + "   " + ProjectRecords.LiveMetres(a) + " m dug" + (n.Plan == null ? "   (no plan)" : "");
                }

                rows.Add(new RowList.Row { Text = indent + fold + text, Progress = -1f });
            }

            return rows;
        }

        private Node SelNode()
        {
            return nodes.Find(n => n.Key == selKey);
        }

        /// <summary>The chosen row: the remembered one, else the active plan's, else the first.</summary>
        private int SelIndex()
        {
            var at = nodes.FindIndex(n => n.Key == selKey);
            if (at < 0 && nodes.Count > 0)
            {
                at = seenActive != null ? nodes.FindIndex(n => n.Key == PlanKey(seenActive)) : -1;
                at = at < 0 ? 0 : at;
                selKey = nodes[at].Key;
            }

            return at;
        }

        /// <summary>A click on a row chooses it; a second click on a project or plan that is already chosen folds it open or shut.</summary>
        private void ChooseRow(int at)
        {
            if (at < 0 || at >= nodes.Count)
            {
                return;
            }

            var n = nodes[at];
            if (n.Key == selKey && n.Kind <= 1)
            {
                if (!open.Remove(n.Key))
                {
                    open.Add(n.Key);
                }

                return;
            }

            selKey = n.Key;
            var legChanged = n.Kind == 3 && n.Leg != n.Plan.CurrentLegIndex;
            if (n.Plan != null && (n.Plan != ProjectRecords.ActivePlan || legChanged))
            {
                ProjectRecords.SelectPlan(n.Plan);
                if (n.Kind == 3)
                {
                    ProjectRecords.SelectLeg(n.Plan, n.Leg);
                }

                seenActive = n.Plan;
                RoutePreview.Clear(); // the proposals on show belonged to the plan before
                PlanActions.ShowAssigned(n.Plan); // the route already chosen for this plan comes back on the map
            }
        }

        private void DeleteSelected()
        {
            var n = SelNode();
            if (n == null)
            {
                Say("Pick a row first.");
            }
            else if (n.Kind == 0)
            {
                var what = "delete " + n.Proj.Name + " with " + ProjectRecords.ContentsText(n.Proj) + " (the tunnels stay in the world)";
                if (Confirmed("delProj" + n.Proj.Code, what))
                {
                    foreach (var plan in ProjectRecords.PlansOf(n.Proj))
                    {
                        TerminalMap.Remove(plan);
                    }

                    ProjectRecords.DeleteProject(n.Proj);
                    Say(n.Proj.Name + " deleted.");
                    selKey = "";
                    Reread();
                }
            }
            else if (n.Kind == 3)
            {
                Say("Pick the plan's own row to delete the whole plan; delete a point of it from the map's menu.");
            }
            else if (n.Kind == 1)
            {
                var routes = ProjectRecords.RoutesOfPlan(n.Plan).Count;
                if (Confirmed("delPlan" + n.Plan.Id, "delete " + n.Plan.Name + (routes > 0 ? " (its " + routes + (routes == 1 ? " dug route stays" : " dug routes stay") + " in the project)" : "")))
                {
                    TerminalMap.Remove(n.Plan);
                    Say(n.Plan.Name + " deleted.");
                    selKey = "";
                    Reread();
                }
            }
            else if (Confirmed("delRoute" + n.Route.Id, "delete route " + n.Route.Id + " (" + ProjectRecords.LiveMetres(n.Route) + " m dug) from the records; the tunnel stays in the world"))
            {
                ProjectRecords.RemoveAlignment(n.Route);
                Say(n.Route.Id + " deleted.");
                selKey = "";
                Reread();
            }
        }

        private string RouteText(Node n)
        {
            var a = n.Route;
            int sections, voids;
            ProjectRecords.CountSections(a, out sections, out voids);
            var shafts = ProjectRecords.Shafts.FindAll(h => h.Alignment == a.Id && !h.Void).Count;
            return "[ffc828]" + a.Id + "[-]  in " + n.Proj.Name + (n.Plan != null ? ", dug along " + n.Plan.Name : ", belongs to no plan")
                + "\n0+000 to " + ProjectRecords.Chain(a.Length) + ", " + ProjectRecords.LiveMetres(a) + " m dug, " + (sections - voids) + " sections, " + shafts + (shafts == 1 ? " shaft" : " shafts")
                + "\nA record of what a carrier bored; deleting it removes the record only.";
        }

        private string ProjectText(Node n)
        {
            var p = n.Proj;
            return "[ffc828]" + p.Name + "[-]  (" + p.Code + ")" + (p == ProjectRecords.Current ? "  - new programs and plans are filed here" : "")
                + "\n" + ProjectRecords.ContentsText(p);
        }

        private static string PlanLine(Plan p)
        {
            var len = p.HasEnd ? Mathf.RoundToInt((float)p.ChainLength) : 0;
            return "[ffc828]" + (string.IsNullOrEmpty(p.Name) ? p.Id : p.Name) + "[-]   " + p.PlanStatus + (p.LegCount > 1 ? ", " + p.LegCount + " legs" : "") + (p.IsArea ? ", survey area, " + p.Outline.Count + " corners" + (p.Purpose.Length > 0 ? ", " + p.Purpose : "") : p.IsSite ? ", site, radius " + p.SiteRadius + " m" + (p.Purpose.Length > 0 ? ", " + p.Purpose : "") : p.HasEnd ? ", " + len + " m" : ", no end yet") + (Survey.HasFor(p) ? ", surveyed" : "");
        }

        /// <summary>One leg of a plan: its number, mode, status and flat length; the current leg (the one the map's buttons act on) is marked.</summary>
        private static string LegLine(Plan p, int leg)
        {
            var l = p.Chain.Legs[leg];
            var mark = p == ProjectRecords.ActivePlan && leg == p.CurrentLegIndex ? "[ffc828]>[-] " : "  ";
            return mark + "Leg " + (leg + 1) + "   " + l.Mode + ", " + l.Status + ", " + Mathf.RoundToInt((float)p.Chain.LegLength(leg)) + " m" + (l.Vias.Count > 0 ? ", " + l.Vias.Count + (l.Vias.Count == 1 ? " via" : " vias") : "");
        }

        /// <summary>The rows of the Projects app: one per plan.</summary>
        private static List<RowList.Row> PlanRows()
        {
            return ProjectRecords.Plans.ConvertAll(p => new RowList.Row { Text = PlanLine(p), Progress = -1f });
        }

        /// <summary>What the survey holds of a plan's corridor, as lines for the detail column: the columns read and what was found (hazards, ores).</summary>
        private static string SurveyLine(Plan plan)
        {
            if (!plan.Surveyable)
            {
                return "";
            }

            if (!Survey.HasFor(plan))
            {
                return "\nNot surveyed. Press SURVEY on the Map.";
            }

            int chunks, missing;
            Survey.Chunks(plan, out chunks, out missing);
            var s = new StringBuilder();
            s.Append("\nSurvey: " + (chunks - missing) * 256 + " of " + chunks * 256 + " columns read");
            int[] counts, ores;
            if (Survey.CorridorCounts(plan, out counts, out ores))
            {
                var found = new List<string>();
                foreach (var k in new[] { HazardKind.Void, HazardKind.Structure, HazardKind.Water })
                {
                    if (counts[(int)k] > 0)
                    {
                        found.Add(counts[(int)k] + " " + Survey.Name(k));
                    }
                }

                for (var i = 0; i < Survey.OreNames.Length && i < ores.Length; i++)
                {
                    if (ores[i] > 0)
                    {
                        found.Add(ores[i] + " " + Survey.OreNames[i]);
                    }
                }

                s.Append("\nFound: " + (found.Count > 0 ? string.Join(", ", found.ToArray()) : "nothing in the way"));
            }

            return s.ToString();
        }

        /// <summary>The details of the plan chosen in the list: where it runs and what routes are worked out.</summary>
        private string PlansText()
        {
            var node = SelNode();
            if (node == null)
            {
                return "No projects yet. Press NEW PLAN and click the Map to set the start (a project is started for it), or type a name and press NEW PROJECT.";
            }

            if (node.Kind == 0)
            {
                return ProjectText(node);
            }

            if (node.Kind == 2)
            {
                return RouteText(node);
            }

            var chosen = node.Plan;

            var s = new StringBuilder();
            s.Append(PlanLine(chosen));
            if (chosen.LegCount > 1)
            {
                s.Append("\nThe buttons and the map act on " + (node.Kind == 3 ? "this" : "the marked") + " leg:\n" + LegLine(chosen, node.Kind == 3 ? node.Leg : chosen.CurrentLegIndex).Replace("[ffc828]>[-] ", "").Trim());
            }

            s.Append("\nfrom " + chosen.Start.x + ", " + chosen.Start.z + (chosen.HasEnd ? " to " + chosen.End.x + ", " + chosen.End.z : ""));
            if (colW > 0)
            {
                // the column has the room: where the plan is filed, the straight line, and what the survey found
                s.Append("\nIn project " + node.Proj.Name + " (" + node.Proj.Code + ")");
                if (chosen.HasEnd)
                {
                    s.Append("\n" + MapShared.Describe("Straight line", chosen.Start, chosen.End));
                }

                s.Append(SurveyLine(chosen));
            }
            if (chosen.HasEnd)
            {
                s.Append("\n" + (RoutePreview.Proposal && RoutePreview.Alts.Count > 0 ? "Routes: " + string.Join(", ", RoutePreview.Alts.ConvertAll(a => a.Name).ToArray()) + ". On show: " + RoutePreview.Alts[Mathf.Clamp(RoutePreview.Active, 0, RoutePreview.Alts.Count - 1)].Name + "." : (!string.IsNullOrEmpty(chosen.Route) ? "Route chosen" + (PlanActions.Started(chosen) ? " (being dug)." : ", not dug yet.") : "No route chosen yet. Plan one on the Map.")));
            }

            return s.ToString();
        }
    }
}

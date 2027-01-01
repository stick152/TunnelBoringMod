using FieldbookCore;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE for a fully internal map: a full-screen terminal window (XML: window group "tbmMap") whose map is a texture painted here from the
    /// player's explored map data, with our own pan (drag), zoom (wheel, about the cursor) and a large cursor readout. It answers: does a XUi texture
    /// get hover, drag, wheel and press events, can the cursor be mapped to a world position exactly, and what does a full repaint cost. Opened with
    /// <c>tbm screen</c>. The readout panel shows the event counters and the paint time so they can be checked.
    /// </summary>
    internal sealed class TerminalMap
    {
        private static int W = 560, H = 400;     // the picture, in pixels (the element shows it at its own size); a maximized window makes it larger at the same zoom
        private const int DefaultW = 560, DefaultH = 400;
        private readonly XUiController root;
        private readonly XUi xui;
        private readonly Action closeLaptop;

        /// <summary>The pointer is over the map picture (the wheel zooms the map there, not the laptop).</summary>
        public bool Hovered { get { return hover || dragging; } }

        public string CursorText { get { return cursorText; } }
        public string ReadText { get { return readText; } }

        public bool SurveyToggleShown { get { return Survey.Has; } }

        public string LegendText { get { return side ? SurveyLegend().TrimStart('\n') : legendText; } } // the side view shows only the survey part: its hazards and ores
        public string StatusText { get { return statusText; } }
        public string PlanSelText { get { return planSelText; } }
        public string RouteSelText { get { return routeSelText; } }

        private XUiV_Texture view;
        private XUiController viewController;
        private Texture2D tex;
        private Color32[] pixels;
        private float cx, cz;                   // the world position at the middle of the picture
        private float scale = 2f;               // blocks per picture pixel
        private bool dirty = true, hover, dragging, placed;
        private Vector2 dragFrom;
        private bool dragFresh;
        private float repaintAt;
        private double paintMs;
        private int hoverEvents, scrollEvents, dragEvents, pressEvents;
        private Vector2 mouseFraction;          // the cursor in the picture: 0..1 from the left, 0..1 from the bottom
        private Vector2 lastDelta;
        private string cursorText = "", readText = "", statusText = "", legendText = "";
        private Color32[] basePixels;           // the ground and grid; the plans, routes and placing line are drawn over a copy each time
        private bool overlay;                   // the marks need redrawing (the ground has not changed)
        private int placing;                    // 0 not placing, 1 waiting for the START click, 2 waiting for the END click, 3 or 4 waiting for the new START or END of an existing plan, 5 the next point of a plan (it is extended), 6 the new place of a via
        private Plan placePlan;
        private int placeLeg, placeVia;         // placing 6: which via of which leg
        private Vector3i placeAt;
        private readonly List<Vector3i> areaPoints = new List<Vector3i>(); // placing 7: the corners of the survey area clicked so far
        private bool areaBox;                                              // placing 7: a box (two corner clicks) rather than a polygon
        private Vector2 downAt;
        private int downButton = -1;
        private string note = "";
        private Plan markPlan;                  // a section being marked by hand: the plan, its leg, where it starts and what it becomes
        private int markLeg = -1;
        private Vector3i markAt;
        private string markMode;
        private XUiC_SimpleButton newBtn, sideBtn, planPrevBtn, planNextBtn, deleteBtn, proposeBtn, routePrevBtn, routeNextBtn, useBtn, surveyBtn;
        private string planSelText = "", routeSelText = "";
        private XUiV_Sprite swatch;
        private XUiV_Sprite meArrow;            // the player: the game's own map arrow, laid over the picture and turned to their heading
        private float paintedOx, paintedOz, paintedScale = 2f; // the world place of the picture's bottom left as last composed

        public TerminalMap(XUiController root, XUi xui, Action closeLaptop)
        {
            this.root = root;
            this.xui = xui;
            this.closeLaptop = closeLaptop;
            viewController = root.GetChildById("mapView");
            view = viewController != null ? viewController.ViewComponent as XUiV_Texture : null;
            if (viewController == null || view == null)
            {
                Tbm.Log.Warning($"Map spike: the map view is missing from the window XML");
                return;
            }

            viewController.OnHover += (_, over) => { hover = over; hoverEvents++; };
            viewController.OnScroll += (_, delta) => { scrollEvents++; Zoom(delta); };
            viewController.OnPress += (_, button) =>
            {
                pressEvents++;
                if (PadActive)
                {
                    mouseFraction = FractionOf(Pointer());
                    Click(0); // A: the left click (the mouse is read by Clicks, which tells a click from a drag)
                }
            };
            viewController.OnRightPress += (_, button) =>
            {
                if (PadActive)
                {
                    mouseFraction = FractionOf(Pointer());
                    Click(1); // X: the right click, which cancels a plan being placed and otherwise opens the menu
                }
            };
            viewController.OnDrag += (_, type, delta) =>
            {
                dragEvents++;
                lastDelta = delta;
                dragging = type != EDragType.DragEnd;
                if (type == EDragType.DragStart)
                {
                    dragFresh = true; // Update takes the starting point from the cursor itself on its first frame of the drag
                }
            };

            WireMenu();
            var surveyTog = root.GetChildById("hitMapSurveyTog");
            if (surveyTog != null)
            {
                surveyTog.OnPress += (_, b) =>
                {
                    Survey.Hidden = !Survey.Hidden;
                    Survey.Version++; // the map and the side view repaint
                    dirty = true; // the base picture too: the brighter surveyed ground is part of it
                };
            }

            var meController = root.GetChildById("sprMapMe");
            meArrow = meController != null ? meController.ViewComponent as XUiV_Sprite : null;
            var swatchController = root.GetChildById("sprMapRouteSwatch");
            swatch = swatchController != null ? swatchController.ViewComponent as XUiV_Sprite : null;
            newBtn = Button("btnMapNew", NewPlanPressed);
            proposeBtn = Button("btnMapPropose", () => Run(() => PlanActions.Propose(xui)));
            routePrevBtn = Button("btnMapRoutePrev", () => RouteStep(-1));
            routeNextBtn = Button("btnMapNext", () => RouteStep(1));
            useBtn = Button("btnMapUse", () => Run(() => PlanActions.UseRoute(xui)));
            surveyBtn = Button("btnMapSurvey", Survey_);
            planPrevBtn = Button("btnMapPlanPrev", () => PickPlan(-1));
            planNextBtn = Button("btnMapPlanNext", () => PickPlan(1));
            deleteBtn = Button("btnMapDelete", DeletePlan);
            sideBtn = Button("btnMapSide", () =>
            {
                if (side)
                {
                    CloseSide();
                }
                else
                {
                    OpenSide(0);
                }
            });
        }

        private XUiC_SimpleButton Button(string id, Action press)
        {
            var b = root.GetChildById(id) as XUiC_SimpleButton;
            if (b != null)
            {
                b.OnPressed += (_, _2) => press();
            }

            return b;
        }

        /// <summary>A planning button: the map is redrawn afterwards (the plans, routes and survey are drawn on it).</summary>
        private void Run(Action what)
        {
            CancelPlacing();
            what();
            overlay = true;
            RefreshSide();
        }

        /// <summary>The next click on the map sets the START of a new plan (the Projects app uses it).</summary>
        public void BeginNewPlan()
        {
            NewPlanPressed();
        }

        private void NewPlanPressed()
        {
            CloseSide();
            if (placing != 0)
            {
                CancelPlacing();
                note = "Cancelled.";
                return;
            }

            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }

            placing = 1;
            note = "Click the map to set the START of the new plan.";
            overlay = true;
        }

        /// <summary>The route selector's arrows: the next (1) or previous (-1) of the proposals, on the map or in the side view.</summary>
        private void RouteStep(int step)
        {
            if (side)
            {
                OpenSide(step);
                return;
            }

            CancelPlacing();
            var roadPlan = ProjectRecords.ActivePlan;
            var roadCount = RoadAlts.CountFor(roadPlan);
            if (roadCount > 1)
            {
                note = RoadPlanner.Select(roadPlan, ((RoadAlts.Active + step) % roadCount + roadCount) % roadCount);
                overlay = true;
                dirty = true;
                return;
            }

            var count = RoutePreview.Alts.Count;
            if (count < 2)
            {
                return; // the arrows are greyed out then
            }

            RoutePreview.Select(((RoutePreview.Active + step) % count + count) % count);
            overlay = true;
        }

        private void Survey_()
        {
            Run(() =>
            {
                PlanActions.RunSurvey(xui);
                var me = xui.playerUI.entityPlayer as EntityPlayerLocal;
                if (SurveyFlight.Flying && me != null && !SurveyFlight.DroneAvailable(me))
                {
                    closeLaptop(); // flown by the player: the view must be free
                }
            });
            dirty = true;
        }

        private void PickPlan(int step)
        {
            CancelPlacing();
            var n = ProjectRecords.Plans.Count;
            if (n == 0)
            {
                note = "No plans yet.";
                return;
            }

            var current = ProjectRecords.ActivePlan;
            var at = current != null ? ProjectRecords.Plans.IndexOf(current) : n - 1;
            SelectPlan(ProjectRecords.Plans[((at + step) % n + n) % n]);
        }

        private void SelectPlan(Plan p)
        {
            if (p == ProjectRecords.ActivePlan)
            {
                return;
            }

            ProjectRecords.SelectPlan(p);
            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear(); // the routes shown were for the plan before
            }

            PlanActions.ShowAssigned(p); // a plan with a route chosen shows that route only
            overlay = true;
            RefreshSide();
        }

        /// <summary>Makes a leg of a plan the current one (the plan becomes the chosen one too): the START, END, routes and survey the buttons act on are that leg's.</summary>
        private void SelectLegOf(Plan p, int leg)
        {
            if (p == ProjectRecords.ActivePlan && leg == p.CurrentLegIndex)
            {
                return;
            }

            ProjectRecords.SelectLeg(p, leg);
            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }

            PlanActions.ShowAssigned(p);
            overlay = true;
            RefreshSide();
        }

        /// <summary>What to do after a plan's shape changed, by its mode.</summary>
        private static string Again(Plan p)
        {
            return p.IsRunway ? "Stand in its markers or fly the drone along it to read the new ground." : "PLAN ROUTE works out the routes again.";
        }

        /// <summary>The plan's shape changed: what was worked out for the old shape (the routes on show) goes. The survey stays: it is of the ground.</summary>
        private void ShapeChanged(Plan p, bool forgetSurvey)
        {
            RidgeScan.Clear();
            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }

            overlay = true;
            dirty = true;
        }

        /// <summary>The next click adds a point to the end of a plan: a new leg runs to it from the plan's END.</summary>
        private void BeginExtend(Plan plan)
        {
            CancelPlacing();
            ProjectRecords.SelectPlan(plan);
            placePlan = plan;
            placing = 5;
            note = "Click the map to add the next point of " + plan.Name + ". Right click or Backspace cancels.";
            overlay = true;
        }

        private void BeginMoveVia(Plan plan, int leg, int index)
        {
            CancelPlacing();
            ProjectRecords.SelectPlan(plan);
            placePlan = plan;
            placeLeg = leg;
            placeVia = index;
            placing = 6;
            note = "Click the map to place the via again. Right click or Backspace cancels.";
            overlay = true;
        }

        private void DeletePlan()
        {
            CancelPlacing();
            var plan = ProjectRecords.ActivePlan;
            if (plan == null)
            {
                note = "No plan to delete.";
                return;
            }

            Discard(plan);
            note = plan.Name + " deleted.";
        }

        private void Discard(Plan plan)
        {
            Remove(plan);
            dirty = true;
        }

        /// <summary>Takes a plan away with its survey and any routes shown for it.</summary>
        public static void Remove(Plan plan)
        {
            ProjectRecords.RemovePlan(plan);
            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }
        }

        /// <summary>The next click on the map sets a new START (or END) for a plan that is already there. Its routes and survey are for the old place, so they go.</summary>
        public void MoveEnd(Plan plan, bool start)
        {
            if (plan == null)
            {
                return;
            }

            CancelPlacing();
            if (!start && !plan.HasEnd)
            {
                note = "That plan has no END yet. Use NEW to place one.";
                return;
            }

            ProjectRecords.SelectPlan(plan);
            placePlan = plan;
            placing = start ? 3 : 4;
            note = "Click the map to place the new " + (start ? "START" : "END") + " of " + plan.Name + ". Right click or Backspace cancels.";
            overlay = true;
        }

        private void CancelPlacing()
        {
            if (placing == 2 && placePlan != null)
            {
                Discard(placePlan); // a plan without an END is not kept
            }

            placing = 0;
            placePlan = null;
            areaPoints.Clear();
            overlay = true;
        }

        /// <summary>Starts a survey area at this corner: a box (the next click is the opposite corner) or a polygon (click each corner, close on the first or right click).</summary>
        private void BeginArea(bool box, Vector3i first)
        {
            CancelPlacing();
            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }

            areaBox = box;
            areaPoints.Add(first);
            placing = 7;
            note = box ? "Click the opposite corner of the survey area. Backspace or right click cancels." : "Click each corner of the survey area; click the first corner or right click to finish (3 corners at least). Backspace takes the last corner back.";
            overlay = true;
        }

        /// <summary>The survey area made from the corners clicked, or the reason it is not one.</summary>
        private void FinishArea(IList<Vector3i> corners)
        {
            int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
            foreach (var c in corners)
            {
                minX = Mathf.Min(minX, c.x);
                maxX = Mathf.Max(maxX, c.x);
                minZ = Mathf.Min(minZ, c.z);
                maxZ = Mathf.Max(maxZ, c.z);
            }

            if (maxX - minX < 8 || maxZ - minZ < 8)
            {
                note = "That area is too small (8 m across at least). Click further apart.";
                overlay = true;
                return;
            }

            var area = ProjectRecords.NewArea(new List<Vector3i>(corners), "");
            areaPoints.Clear();
            placing = 0;
            note = area.Name + " made: " + corners.Count + " corners, " + (maxX - minX) + " x " + (maxZ - minZ) + " m across. SURVEY it with a drone or the gyrocopter, or from the ground with stations on its markers.";
            overlay = true;
            dirty = true;
        }

        /// <summary>The corners of the box between two clicked corners.</summary>
        private static List<Vector3i> BoxOf(Vector3i a, Vector3i b)
        {
            return new List<Vector3i> { a, new Vector3i(b.x, a.y, a.z), new Vector3i(b.x, a.y, b.z), new Vector3i(a.x, a.y, b.z) };
        }

        /// <summary>The survey area under this map point (inside its outline or within reach of an edge), and its corner when one is that near.</summary>
        private static Plan AreaAt(Vector2 at, float reach, out int corner)
        {
            corner = -1;
            Plan found = null;
            foreach (var p in ProjectRecords.Plans)
            {
                if (!p.IsArea)
                {
                    continue;
                }

                var pts = p.Outline;
                var xs = new List<double>();
                var zs = new List<double>();
                foreach (var c in pts)
                {
                    xs.Add(c.x + 0.5);
                    zs.Add(c.z + 0.5);
                }

                var near = -1;
                for (var i = 0; i < pts.Count; i++)
                {
                    if (Vector2.Distance(new Vector2(pts[i].x + 0.5f, pts[i].z + 0.5f), at) <= reach)
                    {
                        near = i;
                    }
                }

                if (near >= 0 || SurveyPolygon.Inside(xs, zs, at.x, at.y) || SurveyPolygon.DistanceToEdge(xs, zs, at.x, at.y) <= reach)
                {
                    found = p;
                    corner = near;
                    if (p == ProjectRecords.ActivePlan)
                    {
                        break;
                    }
                }
            }

            return found;
        }

        /// <summary>The map window was closed: a plan being placed is dropped.</summary>
        public void Closed()
        {
            CloseMenu();
            CancelPlacing();
        }

        /// <summary>Centres the map on a place and zooms so that <paramref name="extent"/> metres fit across the picture.</summary>
        /// <summary>A command from the laptop's map to a digger needs the radio link to it; says so (a tooltip) and returns false when there is none.</summary>
        private static bool Linked(Vector3i at, int diggerId)
        {
            if (FieldbookCore.LaptopDevices.Link(at.ToVector3()) > 0f)
            {
                return true;
            }

            var me = GameManager.Instance.World.GetPrimaryPlayer();
            GameManager.ShowTooltip(me, "No radio link to digger " + diggerId + ". Move closer, or use its own panel.");
            return false;
        }

        public void CenterOn(float x, float z, float extent)
        {
            cx = x;
            cz = z;
            scale = Mathf.Clamp(extent / (H * 0.9f), 0.25f, 24f);
            placed = true;
            dirty = true;
        }

        /// <summary>The map window has just been shown: centre on the player the first time, and paint.</summary>
        public void Opened()
        {
            var me = xui.playerUI.entityPlayer;
            if (!placed && me != null)
            {
                cx = me.position.x;
                cz = me.position.z;
                placed = true;
            }

            dirty = true;
        }

        /// <summary>The picture's rectangle on the screen, in screen pixels (min is the bottom left).</summary>
        private bool ScreenRect(out Vector2 min, out Vector2 size)
        {
            min = size = Vector2.zero;
            if (view == null || view.UiTransform == null)
            {
                return false;
            }

            var b = xui.GetXUiWindowScreenBounds(view.UiTransform);
            min = new Vector2(b.min.x, b.min.y);
            size = new Vector2(b.max.x - b.min.x, b.max.y - b.min.y);
            return size.x > 1f && size.y > 1f;
        }

        /// <summary>True while a controller was the last device used (A and X press the map, the left stick moves the cursor).</summary>
        private bool PadActive
        {
            get
            {
                var input = xui != null && xui.playerUI != null ? xui.playerUI.playerInput : null;
                return input != null && input.GUIActions.LastDeviceClass == InControl.InputDeviceClass.Controller;
            }
        }

        /// <summary>Where the pointer is on the screen: the controller's soft cursor with a controller, else the mouse.</summary>
        private Vector2 Pointer()
        {
            if (PadActive && xui.playerUI.CursorController != null)
            {
                return xui.playerUI.CursorController.GetScreenPosition();
            }

            return Input.mousePosition;
        }

        private Vector2 FractionOf(Vector2 screen)
        {
            Vector2 min, size;
            return ScreenRect(out min, out size) ? new Vector2((screen.x - min.x) / size.x, (screen.y - min.y) / size.y) : new Vector2(0.5f, 0.5f);
        }

        private Vector2 WorldAt(Vector2 fraction)
        {
            return new Vector2(cx + (fraction.x - 0.5f) * W * scale, cz + (fraction.y - 0.5f) * H * scale);
        }

        private void Zoom(float delta)
        {
            CloseMenu();
            if (side)
            {
                var from = FractionOf(Pointer());
                var was = SideAt(from);
                sideZoom = Mathf.Clamp(sideZoom * (delta > 0f ? 1.25f : 0.8f), sideFit * 0.5f, 12f);
                var now = SideAt(from);
                sideCx += was.x - now.x; // the picture pixel under the cursor stays under it
                sideCy += was.y - now.y;
                dirty = true;
                return;
            }

            var at = FractionOf(Pointer());
            var before = WorldAt(at);
            scale = Mathf.Clamp(scale * (delta > 0f ? 0.8f : 1.25f), 0.25f, 24f);
            var after = WorldAt(at);
            cx += before.x - after.x; // the block under the cursor stays under it
            cz += before.y - after.y;
            dirty = true;
        }

        /// <summary>
        /// The controller's triggers zoom the map the way the game's own map does (the GUI trigger axis: the right trigger zooms in, the left one out), smoothly while held,
        /// about the middle of the picture (the controller's pointer is not read here).
        /// </summary>
        private void TriggerZoom()
        {
            var input = xui != null && xui.playerUI != null ? xui.playerUI.playerInput : null;
            var axis = input != null ? input.GUIActions.TriggerAxis.Value : 0f;
            if (Mathf.Abs(axis) < 0.05f)
            {
                return;
            }

            CloseMenu();
            var k = Mathf.Pow(3f, axis * Time.unscaledDeltaTime); // the right trigger is the negative end: a smaller scale is closer
            if (side)
            {
                sideZoom = Mathf.Clamp(sideZoom / k, sideFit * 0.5f, 12f);
            }
            else
            {
                scale = Mathf.Clamp(scale * k, 0.25f, 24f);
            }

            dirty = true;
        }

        /// <summary>
        /// The right thumbstick pans the map the way it pans the game's map: while a controller was the last thing used and the pointer is over the map, pushing the stick
        /// moves the view that way (up is north). About 300 picture pixels a second at full push.
        /// </summary>
        private void StickPan()
        {
            var input = xui != null && xui.playerUI != null ? xui.playerUI.playerInput : null;
            if (input == null || !hover || input.GUIActions.LastDeviceClass != InControl.InputDeviceClass.Controller || MenuOpen)
            {
                return;
            }

            var stick = input.GUIActions.Camera.Vector;
            if (stick.sqrMagnitude < 0.01f)
            {
                return;
            }

            var move = stick * (300f * Time.unscaledDeltaTime); // picture pixels
            if (side)
            {
                sideCx += move.x / sideZoom;
                sideCy += move.y / sideZoom;
            }
            else
            {
                cx = Mathf.Clamp(cx + move.x * scale, -9000f, 9000f);
                cz = Mathf.Clamp(cz + move.y * scale, -9000f, 9000f);
            }

            dirty = true;
        }

        public void Update()
        {
            var from = Stopwatch.GetTimestamp();
            UpdateMap();
            SurveyPerf.Add(SurveyPerf.Part.Map, from);
        }

        private void UpdateMap()
        {
            if (view == null)
            {
                return;
            }

            TriggerZoom();
            StickPan();

            if (dragging)
            {
                if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
                {
                    dragging = false;
                }
                else
                {
                    Vector2 min, size;
                    var now = (Vector2)Input.mousePosition;
                    if (dragFresh)
                    {
                        dragFresh = false;
                        dragFrom = now;
                        mouseFraction = FractionOf(now);
                        CloseMenu();
                        if (side)
                        {
                            dragPlan = null;
                        }
                        else
                        {
                            BeginPointDrag();
                        }
                    }
                    else if (dragPlan != null)
                    {
                        mouseFraction = FractionOf(now);
                        var to = Aim(dragStart ? dragPlan.End : dragPlan.Start);
                        if (dragStart)
                        {
                            dragPlan.Start = to;
                        }
                        else
                        {
                            dragPlan.End = to;
                        }

                        overlay = true;
                    }
                    else if (ScreenRect(out min, out size))
                    {
                        var move = now - dragFrom;
                        dragFrom = now;
                        if (side)
                        {
                            sideCx -= move.x / size.x * W / sideZoom;
                            sideCy -= move.y / size.y * H / sideZoom;
                            dirty = true;
                            goto dragged;
                        }

                        cx = Mathf.Clamp(cx - move.x / size.x * W * scale, -9000f, 9000f);
                        cz = Mathf.Clamp(cz - move.y / size.y * H * scale, -9000f, 9000f);
                        dirty = true;
                    }

                dragged:;
                }
            }

            if (!dragging && dragPlan != null)
            {
                EndPointDrag();
            }

            if (SurveyFlight.Flying && Time.time - flightPaintAt > 0.3f)
            {
                flightPaintAt = Time.time;
                overlay = true; // the flight moves on
            }

            mouseFraction = FractionOf(Pointer());
            if (side && hover && mouseFraction != sideMouse)
            {
                sideMouse = mouseFraction;
                overlay = true;
            }

            Clicks();
            if (placing == 2 && placePlan != null)
            {
                placeAt = Aim(placePlan.Start);
                overlay = true; // the line follows the cursor
                if (placePlan.IsRunway)
                {
                    note = RunwayReadout(placePlan.Start, placeAt, placePlan.Width) + " Click to lay the runway out. Shift snaps, Backspace or right click cancels.";
                }
            }
            else if (placing == 7 || placing == 8)
            {
                placeAt = Aim(default(Vector3i));
                overlay = true; // the outline follows the cursor
                if (placing == 7 && areaBox && areaPoints.Count > 0)
                {
                    note = Mathf.Abs(placeAt.x - areaPoints[0].x) + " x " + Mathf.Abs(placeAt.z - areaPoints[0].z) + " m. Click the opposite corner. Backspace or right click cancels.";
                }
                else if (placing == 7)
                {
                    note = areaPoints.Count + " corners. Click the next; click the first corner or right click to finish. Backspace takes the last back.";
                }
            }
            else if ((placing == 5 || placing == 6) && placePlan != null)
            {
                placeAt = Aim(placePlan.End);
                overlay = true; // the line follows the cursor
            }
            else if ((placing == 3 || placing == 4) && placePlan != null && placePlan.IsRunway)
            {
                placeAt = Aim(placing == 3 ? placePlan.End : placePlan.Start);
                note = RunwayReadout(placing == 3 ? placeAt : placePlan.Start, placing == 3 ? placePlan.End : placeAt, placePlan.Width) + " Click to move it there.";
                overlay = true;
            }

            if (MenuOpen && (TbmKey.BackspacePressed() || Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Escape)))
            {
                CloseMenu();
            }

            if (placing != 0 && (TbmKey.BackspacePressed() || Input.GetKeyDown(KeyCode.Backspace)))
            {
                if (placing == 7 && !areaBox && areaPoints.Count > 1)
                {
                    areaPoints.RemoveAt(areaPoints.Count - 1);
                    note = "Last corner taken back: " + areaPoints.Count + " left.";
                    overlay = true;
                }
                else
                {
                    CancelPlacing();
                    note = "Cancelled.";
                }
            }

            if (dirty || Time.time - repaintAt > 1f)
            {
                Survey.Follow(ProjectRecords.ActivePlan ?? ProjectRecords.Plans.FindLast(p => p.HasEnd)); // the survey shown is the one of the plan in view
                RoutePreview.Refresh(); // the carrier moved or finished since the queue was last walked
                Paint();
            }
            else if (overlay)
            {
                Compose();
            }

            PlaceMe();
            Describe();
            UpdateButtons();
        }

        /// <summary>The buttons follow the state of the plan: what cannot be done now is greyed out (and says why when hovered), and the selectors say what is selected.</summary>
        private void UpdateButtons()
        {
            var plan = ProjectRecords.ActivePlan;
            if (PlanActions.SyncDug(plan))
            {
                note = plan.Name + ": the tunnel was dug right to its end. Leg " + (plan.CurrentLegIndex + 1) + " of " + plan.LegCount + " is selected next.";
                overlay = true;
            }

            var plans = ProjectRecords.Plans.Count;
            var ready = plan != null && plan.HasEnd;
            var runway = plan != null && plan.IsRunway;
            var started = PlanActions.Started(plan);
            var alts = RoutePreview.Proposal ? RoutePreview.Alts.Count : 0;
            var roadAlts = RoadAlts.CountFor(plan);
            var assigned = ready && !started && !string.IsNullOrEmpty(plan.Route);
            var hasRoute = alts > 0 || assigned;
            var flying = PlanActions.FlyingFor(plan ?? ProjectRecords.Plans.FindLast(p => p.HasEnd));
            var onlyOne = plans > 1 ? "" : plans == 1 ? "There is only one plan." : "There are no plans yet. Press NEW.";
            var noRoutes = started ? plan.Name + " is already being dug." : assigned ? "The route is chosen. PLAN AGAIN to choose another." : "Press PLAN ROUTE first.";

            Set(newBtn, true, placing != 0 ? "CANCEL" : "NEW", placing != 0 ? "Stop placing the point." : "Place the START and then the END of a new plan on the map.", "");
            Set(deleteBtn, plan != null, "DELETE", "Delete the selected plan with its survey and routes.", "There is no plan to delete.");
            Set(planPrevBtn, plans > 1, null, "Select the previous plan.", onlyOne);
            Set(planNextBtn, plans > 1, null, "Select the next plan.", onlyOne);
            var builtStrip = runway && plan.Status == "built";
            var airportSite = plan != null && (plan.IsSite || plan.IsArea) && SitePurposes.IsAirport(plan.Purpose);
            runway = runway || airportSite;
            Set(proposeBtn, (ready || airportSite) && !started && placing == 0 && !builtStrip, runway ? "FIND SITES" : alts > 0 || assigned || (plan != null && plan.Kind == ChainLeg.Road && plan.LegVias.Count > 0) ? "PLAN AGAIN" : "PLAN ROUTE",
                runway ? "Look through the surveyed ground for the best strips of the size asked for: gentle along it, a crest running down it, little earth to move. They are drawn on the map." : "Work out the fastest, safest, level and richest routes between the START and the END.",
                placing != 0 ? "Finish placing the point first." : plan == null ? "Make a plan first. Press NEW." : builtStrip ? "A built runway has no sites to find: undo it first." : started ? plan.Name + " is already being dug." : "The plan needs an END.");
            Set(routePrevBtn, alts > 1 || roadAlts > 1, null, "Show the previous route.", alts == 1 || roadAlts == 1 ? "There is only one route." : "Press PLAN ROUTE first.");
            Set(routeNextBtn, alts > 1 || roadAlts > 1, null, "Show the next route.", alts == 1 || roadAlts == 1 ? "There is only one route." : "Press PLAN ROUTE first.");
            var roadPlan = plan != null && plan.Kind == ChainLeg.Road && plan.HasEnd && !plan.IsSite;
            var roadBuilt = roadPlan && plan.Status == "built";
            var roadChoosing = roadAlts > 1 && !roadBuilt && placing == 0;
            if (roadChoosing)
            {
                Set(useBtn, true, "USE ROUTE", "Keep the road route on show and put the other ones away. Then BUILD ROAD builds it.", "");
            }
            else if (roadPlan)
            {
                // a road with one route: the button builds the road PLAN ROUTE laid (up to 300 m, every column loaded: stand near), or undoes it
                var partDone = roadBuilt ? null : RoadBuild.ProgressText(plan);
                var nextLeg = roadBuilt ? plan.Chain.NextOpenLeg() : -1;
                Set(useBtn, placing == 0 && (roadBuilt || plan.LegVias.Count > 0), roadBuilt ? (nextLeg >= 0 ? "NEXT LEG" : "UNDO ROAD") : partDone != null ? "BUILD NEXT PART" : "BUILD ROAD",
                    roadBuilt ? (nextLeg >= 0 ? "This leg of the road is built. Go on to leg " + (nextLeg + 1) + " of " + plan.LegCount + ". The right-click menu on the leg undoes it." : "Put the ground back where the road was built.") : partDone != null ? partDone + " of the road is built. Go on along it, stay where the ground is loaded, and press again. The right-click menu on the plan undoes what is built." : "Build the road PLAN ROUTE laid: paving, banks and cuts, from the ground that is loaded round you. About 250 m at a time: a longer road is built in parts, walking or flying along it.",
                    placing != 0 ? "Finish placing the point first." : "Press PLAN ROUTE to lay the road first.");
            }
            else
            {
                Set(useBtn, alts > 0 && placing == 0, assigned && alts == 0 ? "ROUTE CHOSEN" : "USE ROUTE", // once chosen, only a new PLAN ROUTE brings the choice back
                    "Choose the route on show: it goes to the carrier at the START.", placing != 0 ? "Finish placing the point first." : noRoutes);
            }
            Set(sideBtn, side || hasRoute, side ? "TOP VIEW" : "SIDE VIEW", side ? "Back to the map." : "The route seen from the side, with the ground above it.", "There is no route to show yet. " + noRoutes);
            Set(surveyBtn, ready || flying || plan != null && (plan.IsSite || plan.IsArea), flying ? "CANCEL SURVEY" : "SURVEY",
                flying ? "Call the survey flight off." : runway ? "Fly the drone along the runway to read its ground. Or stand in its markers on foot." : "Read the ground along the plan (voids, structures, water, ore).", "The plan needs an END first.");

            planSelText = plan == null ? "NO PLAN" : plan.Name.ToUpper() + "  " + (ProjectRecords.Plans.IndexOf(plan) + 1) + "/" + plans + (plan.LegCount > 1 ? "  LEG " + (plan.CurrentLegIndex + 1) + "/" + plan.LegCount : "");
            routeSelText = roadAlts > 0 ? RoadAlts.Alts[RoadAlts.Active].Name.ToUpper() + "  " + (RoadAlts.Active + 1) + "/" + roadAlts
                : alts > 0 ? RoutePreview.ActiveName.ToUpper() + "  " + (RoutePreview.Active + 1) + "/" + alts
                : started ? (plan.Chain.Legs[plan.CurrentLegIndex].IsBuilt ? "DUG" : "BEING DUG")
                : assigned ? "CHOSEN"
                : "NO ROUTES";

            // the swatch under the route selector is the colour of the route on show on the map
            if (swatch != null)
            {
                var c = roadAlts > 1 ? (Color)RoadAlts.ColorOf(RoadAlts.Alts[RoadAlts.Active].Name)
                    : alts > 0 ? (Color)RoutePreview.ColorOf(RoutePreview.ActiveName) : new Color(0.08f, 0.24f, 0.16f, 1f);
                if (swatch.Color != c)
                {
                    swatch.Color = c;
                }
            }

            RefreshPadOrder();
        }

        private static void Set(XUiC_SimpleButton b, bool enabled, string text, string tip, string whyNot)
        {
            if (b == null)
            {
                return;
            }

            b.Enabled = enabled;
            if (text != null && b.Text != text)
            {
                b.Text = text;
            }

            if (b.Button != null)
            {
                b.Tooltip = tip;
                b.DisabledToolTip = whyNot;
            }
        }

        // ---- the gamepad order: top to bottom, left to right, over the buttons that can be pressed now ----

        private int padMask = -1;

        /// <summary>The d-pad moves between the enabled buttons in reading order (rows top to bottom; within a row left to right). Up and down land on the nearest button across in the next row.
        /// Left of a row's first button is the map picture, and right of the picture is the first button. A greyed-out button is left out, so the pad never stops on it.</summary>
        private void RefreshPadOrder()
        {
            // rows as laid out in windows.xml, with the middle of each button across (in window pixels)
            var rows = new[]
            {
                new[] { planPrevBtn, planNextBtn },
                new[] { newBtn, deleteBtn },
                new[] { proposeBtn },
                new[] { routePrevBtn, routeNextBtn },
                new[] { useBtn },
                new[] { sideBtn },
                new[] { surveyBtn },
            };
            var across = new Dictionary<XUiC_SimpleButton, float>
            {
                { planPrevBtn, 610 }, { planNextBtn, 748 }, { newBtn, 635 }, { deleteBtn, 722 }, { proposeBtn, 679 },
                { routePrevBtn, 610 }, { routeNextBtn, 748 }, { useBtn, 679 }, { sideBtn, 679 }, { surveyBtn, 679 },
            };

            var mask = 0;
            var bit = 0;
            foreach (var row in rows)
            {
                foreach (var b in row)
                {
                    if (b != null && b.Button != null && b.Enabled)
                    {
                        mask |= 1 << bit;
                    }

                    bit++;
                }
            }

            if (mask == padMask)
            {
                return;
            }

            padMask = mask;
            var live = new List<List<XUiC_SimpleButton>>();
            foreach (var row in rows)
            {
                var ok = new List<XUiC_SimpleButton>();
                foreach (var b in row)
                {
                    if (b != null && b.Button != null && b.Enabled)
                    {
                        ok.Add(b);
                    }
                }

                if (ok.Count > 0)
                {
                    live.Add(ok);
                }
            }

            var map = viewController != null ? viewController.ViewComponent : null;
            for (var r = 0; r < live.Count; r++)
            {
                for (var i = 0; i < live[r].Count; i++)
                {
                    var b = live[r][i].Button;
                    b.NavLeftTarget = i > 0 ? live[r][i - 1].Button : map;
                    b.NavRightTarget = i < live[r].Count - 1 ? live[r][i + 1].Button : null;
                    b.NavUpTarget = r > 0 ? Nearest(live[r - 1], across[live[r][i]], across) : null;     // nothing above: the game's own wrap-around
                    b.NavDownTarget = r < live.Count - 1 ? Nearest(live[r + 1], across[live[r][i]], across) : null;
                }
            }

            if (map != null)
            {
                map.NavRightTarget = live.Count > 0 ? live[0][0].Button : null;
            }
        }

        private static XUiView Nearest(List<XUiC_SimpleButton> row, float x, Dictionary<XUiC_SimpleButton, float> across)
        {
            var best = row[0];
            foreach (var b in row)
            {
                if (Math.Abs(across[b] - x) < Math.Abs(across[best] - x))
                {
                    best = b;
                }
            }

            return best.Button;
        }

        // ---- the side view: the long section of the route on show, drawn by RouteProfile and shown here ----

        private bool side, sideRefit;
        private float sideCx, sideCy, sideZoom = 1f, sideFit = 1f; // the picture pixel at the middle of the view, and screen pixels per picture pixel
        private Vector2 sideMouse = new Vector2(-1f, -1f);

        private void FitSide()
        {
            int l, r, b, t;
            RouteProfile.PlotBox(out l, out r, out b, out t);
            sideCx = (l + r) / 2f;
            sideCy = (b + t) / 2f;
            sideFit = Mathf.Min(W / (float)Math.Max(1, r - l), H / (float)Math.Max(1, t - b));
            sideZoom = sideFit;
        }

        private Vector2 SideAt(Vector2 fraction)
        {
            return new Vector2(sideCx + (fraction.x * W - W * 0.5f) / sideZoom, sideCy + (fraction.y * H - H * 0.5f) / sideZoom);
        }

        /// <summary>Show the side view of a route of the plan on show (step 1 or -1: the next or the previous one).</summary>
        private void OpenSide(int step)
        {
            CancelPlacing();
            CloseMenu();
            PlanActions.ShowAssigned(ProjectRecords.ActivePlan); // the plan's chosen route, if it has one and nothing else is on show
            string message;
            var id = RouteProfile.TermOpen(step, out message);
            if (id == null)
            {
                note = message;
                overlay = true;
                return;
            }

            side = true;
            FitSide();
            note = "Side view of " + id + ".";
            dirty = true;
        }

        private void CloseSide()
        {
            if (!side)
            {
                return;
            }

            CloseMenu();
            side = false;
            note = "";
            dirty = true;
            overlay = true;
        }

        /// <summary>The records or the plan changed under the side view: draw the routes of the plan now on show, or go back to the map if it has none.</summary>
        private void RefreshSide()
        {
            if (!side)
            {
                return;
            }

            string message;
            if (RouteProfile.TermOpen(0, out message) == null)
            {
                CloseSide();
                note = message;
            }
            else
            {
                dirty = true;
            }
        }

        private void OpenSideMenu()
        {
            menuText.Clear();
            menuDo.Clear();
            AddItem("Back to the map", CloseSide);
            AddItem("Next route", () => OpenSide(1));
            AddItem("Previous route", () => OpenSide(-1));
            AddItem(RouteProfile.TermDepth ? "Length view" : "Depth view", () =>
            {
                RouteProfile.TermToggleDepth();
                sideRefit = true;
                dirty = true;
            });
            AddItem("Fit the picture", () => { FitSide(); dirty = true; });
            ShowMenu();
        }

        private void PaintSide()
        {
            var watch = Stopwatch.StartNew();
            repaintAt = Time.time;
            dirty = false;
            if (RouteProfile.TermRefresh() && sideRefit)
            {
                sideRefit = false;
                FitSide();
            }

            if (!RouteProfile.TermValid)
            {
                CloseSide();
                note = "That route is gone: back to the map.";
                return;
            }

            EnsureTexture();
            var src = RouteProfile.Pixels;
            var sw = RouteProfile.PixelsW;
            var sh = RouteProfile.PixelsH;
            var back = new Color32(8, 14, 10, 255);
            var k = Mathf.Clamp(Mathf.CeilToInt(1f / sideZoom), 1, 4); // zoomed out: average the picture pixels under each screen pixel, so thin lines stay
            for (var pz = 0; pz < H; pz++)
            {
                var v0 = Mathf.FloorToInt(sideCy + (pz - H * 0.5f) / sideZoom);
                for (var px = 0; px < W; px++)
                {
                    var u0 = Mathf.FloorToInt(sideCx + (px - W * 0.5f) / sideZoom);
                    int r = 0, g = 0, b = 0, n = 0;
                    for (var dv = 0; dv < k; dv++)
                    {
                        for (var du = 0; du < k; du++)
                        {
                            int u = u0 + du, v = v0 + dv;
                            if (u >= 0 && v >= 0 && u < sw && v < sh)
                            {
                                var c = src[v * sw + u];
                                r += c.r;
                                g += c.g;
                                b += c.b;
                                n++;
                            }
                        }
                    }

                    pixels[pz * W + px] = n == 0 ? back : new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
                }
            }

            if (basePixels == null)
            {
                basePixels = new Color32[pixels.Length];
            }

            Array.Copy(pixels, basePixels, pixels.Length);
            ComposeSide();
            paintMs = watch.Elapsed.TotalMilliseconds;
        }

        /// <summary>The side picture with the carrier's diamond and a line under the cursor.</summary>
        private void ComposeSide()
        {
            overlay = false;
            if (tex == null || basePixels == null)
            {
                return;
            }

            Array.Copy(basePixels, pixels, pixels.Length);
            int cu, cv;
            if (RouteProfile.CarrierAt(out cu, out cv))
            {
                var x = Mathf.RoundToInt((cu - sideCx) * sideZoom + W * 0.5f);
                var y = Mathf.RoundToInt((cv - sideCy) * sideZoom + H * 0.5f);
                for (var dy = -7; dy <= 7; dy++)
                {
                    for (var dx = -7; dx <= 7; dx++)
                    {
                        var d = Mathf.Abs(dx) + Mathf.Abs(dy);
                        int px = x + dx, pz = y + dy;
                        if (d <= 7 && px >= 0 && pz >= 0 && px < W && pz < H)
                        {
                            pixels[pz * W + px] = d >= 6 ? new Color32(255, 255, 255, 255) : BadColour;
                        }
                    }
                }
            }

            if (hover)
            {
                var cx = Mathf.Clamp(Mathf.RoundToInt(mouseFraction.x * W), 0, W - 1);
                for (var pz = 0; pz < H; pz += 2)
                {
                    var c = pixels[pz * W + cx];
                    pixels[pz * W + cx] = new Color32((byte)(c.r + (255 - c.r) / 2), (byte)(c.g + (255 - c.g) / 2), (byte)(c.b + (255 - c.b) / 2), 255);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
        }

        private void DescribeSide()
        {
            var at = SideAt(mouseFraction);
            cursorText = hover || dragging ? RouteProfile.ReadAt(at.x, at.y).ToUpper() : "CURSOR OFF THE PICTURE";
            var s = new StringBuilder();
            s.Append("SIDE VIEW  ").Append(RouteProfile.TermId).Append('\n');
            s.Append(RouteProfile.TermDepth ? "DEPTH VIEW (along the ground)\n" : "LENGTH VIEW (along the tunnel)\n");
            s.Append("VERTICAL  x").Append(RouteProfile.Exag).Append('\n');
            s.Append("ZOOM  ").Append((sideZoom / Mathf.Max(0.001f, sideFit)).ToString("0.0")).Append("x\n");
            s.Append("PAINT  ").Append(paintMs.ToString("0.0")).Append(" ms");
            readText = s.ToString();
            statusText = note.Length > 0 ? note : PadActive ? "SIDE VIEW    X: MENU    RIGHT STICK: PAN    TRIGGERS: ZOOM    TOP VIEW BUTTON: BACK TO THE MAP" : "SIDE VIEW    DRAG: PAN    WHEEL: ZOOM    RIGHT CLICK: MENU    < > ARROWS: STEP THROUGH THE ROUTES    TOP VIEW: BACK TO THE MAP";
        }

        // ---- the right-click menu: what is under the cursor decides the rows ----

        private const int MenuRows = 8;
        private const int MenuW = 210;
        private readonly List<string> menuText = new List<string>();
        private readonly List<Action> menuDo = new List<Action>();
        private readonly XUiV_Label[] menuLabel = new XUiV_Label[MenuRows];
        private readonly XUiView[] menuLabelView = new XUiView[MenuRows];
        private readonly XUiView[] menuHit = new XUiView[MenuRows];
        private XUiView menuRect, menuBg, menuEdge;

        /// <summary>The menu is open (the window XML shows its rows by this).</summary>
        public bool MenuOpen { get; private set; }

        private void WireMenu()
        {
            var rect = root.GetChildById("grpMapCtx");
            menuRect = rect != null ? rect.ViewComponent : null;
            var bg = root.GetChildById("mapCtxBg");
            menuBg = bg != null ? bg.ViewComponent : null;
            var edge = root.GetChildById("mapCtxEdge");
            menuEdge = edge != null ? edge.ViewComponent : null;
            for (var k = 0; k < MenuRows; k++)
            {
                var row = k;
                var lbl = root.GetChildById("lblMapCtx" + k);
                menuLabelView[k] = lbl != null ? lbl.ViewComponent : null;
                menuLabel[k] = menuLabelView[k] as XUiV_Label;
                var hit = root.GetChildById("hitMapCtx" + k);
                menuHit[k] = hit != null ? hit.ViewComponent : null;
                if (hit != null)
                {
                    var sprite = hit.ViewComponent as XUiV_Sprite;
                    hit.OnHover += (_, over) =>
                    {
                        if (sprite != null)
                        {
                            sprite.Color = over ? new Color32(40, 200, 120, 90) : new Color32(0, 0, 0, 2);
                        }
                    };
                    hit.OnPress += (_, b) => ChooseMenu(row);
                }
            }
        }

        private void AddItem(string text, Action act)
        {
            if (menuText.Count < MenuRows)
            {
                menuText.Add(text);
                menuDo.Add(act);
            }
        }

        private void ChooseMenu(int k)
        {
            if (k < 0 || k >= menuDo.Count)
            {
                return;
            }

            var act = menuDo[k];
            CloseMenu();
            act();
            overlay = true;
        }

        private void CloseMenu()
        {
            if (!MenuOpen)
            {
                return;
            }

            MenuOpen = false;
            root.RefreshBindingsSelfAndChildren();
        }

        /// <summary>Right click on the map with nothing being placed: open the menu for what is under the cursor, at the cursor.</summary>
        private void OpenMenu()
        {
            var at = WorldAt(mouseFraction);
            var reach = 10f * scale;
            var world = GameManager.Instance.World;
            menuText.Clear();
            menuDo.Clear();

            // what is under the cursor, nearest kind first: a plan's START or END, a carrier, the drone, a manhole shaft, a plan's line
            Plan plan = null;
            var isStart = false;
            var pointD = reach;
            foreach (var p in ProjectRecords.Plans)
            {
                for (var k = 0; k < 2; k++)
                {
                    if (k == 1 && !p.HasEnd)
                    {
                        continue;
                    }

                    var pt = k == 0 ? p.Start : p.End;
                    var d = Vector2.Distance(new Vector2(pt.x + 0.5f, pt.z + 0.5f), at);
                    if (d <= pointD)
                    {
                        pointD = d;
                        plan = p;
                        isStart = k == 0;
                    }
                }
            }

            EntityVehicle carrier = null;
            var carrierD = AssetPx * scale;
            foreach (var e in world.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v != null && CarrierInfo.IsCarrier(v))
                {
                    var vp = new Vector2(v.position.x, v.position.z);
                    var d = Vector2.Distance(vp, at);
                    // a carrier waiting at a plan point (placed within 6 m of it) counts as under the point even when zoomed in
                    if (plan != null && d > carrierD)
                    {
                        var pt = isStart ? plan.Start : plan.End;
                        if (Vector2.Distance(vp, new Vector2(pt.x + 0.5f, pt.z + 0.5f)) <= 7f)
                        {
                            d = carrierD;
                        }
                    }

                    if (d <= carrierD)
                    {
                        carrierD = d;
                        carrier = v;
                    }
                }
            }

            // carriers too far away to be loaded: no app or route can reach them, but they can be found
            EntityCreationData far = null;
            if (carrier == null)
            {
                var fm = VehicleManager.Instance;
                var farD = AssetPx * scale;
                if (fm != null)
                {
                    foreach (var u in fm.vehiclesUnloaded)
                    {
                        EntityClass fc;
                        if (EntityClass.list.TryGetValue(u.entityClass, out fc) && fc.entityClassName == CarrierInfo.EntityName)
                        {
                            var d = Vector2.Distance(new Vector2(u.pos.x, u.pos.z), at);
                            if (d <= farD)
                            {
                                farD = d;
                                far = u;
                            }
                        }
                    }
                }
            }

            Tbm.Log.Out($"terminal map menu: plan {(plan != null ? plan.Name : "-")}, carrier {(carrier != null ? carrier.entityId.ToString() : "-")}, reach {reach:0.0}");

            var me = world.GetPrimaryPlayer() as EntityPlayerLocal;
            // the drone under the cursor, whichever it is (not only the picked or nearest one): loaded ones first, else one not loaded (last known position)
            EntityDrone drone = null;
            EntityCreationData farDrone = null;
            var droneD = DronePx * scale;
            if (me != null)
            {
                foreach (var fl in Fleet.List(me))
                {
                    var de = fl.Entity as EntityDrone;
                    var dd0 = de != null ? Vector2.Distance(new Vector2(de.position.x, de.position.z), at) : float.MaxValue;
                    if (dd0 <= droneD)
                    {
                        droneD = dd0;
                        drone = de;
                    }
                }

                if (drone == null)
                {
                    foreach (var u in DroneLane.UnloadedAll(me))
                    {
                        var dd1 = Vector2.Distance(new Vector2(u.pos.x, u.pos.z), at);
                        if (dd1 <= droneD)
                        {
                            droneD = dd1;
                            farDrone = u;
                        }
                    }
                }
            }

            var shaftHit = false;
            foreach (var sh in ProjectRecords.Shafts)
            {
                if (!sh.Void && Vector2.Distance(new Vector2(sh.Centre.x + 0.5f, sh.Centre.z + 0.5f), at) <= reach)
                {
                    shaftHit = true;
                    break;
                }
            }

            Digger digger = null;
            var diggerD = AssetPx * scale;
            foreach (var dg in ShaftDiggers.List)
            {
                var dd = Vector2.Distance(new Vector2(dg.Pos.x + 0.5f, dg.Pos.z + 0.5f), at);
                if (dd <= diggerD)
                {
                    diggerD = dd;
                    digger = dg;
                }
            }

            Plan line = null;
            var lineLeg = -1;
            var viaIdx = -1;
            if (plan == null)
            {
                var lineD = reach;
                var viaD = reach;
                foreach (var p in ProjectRecords.Plans)
                {
                    for (var li = 0; li < p.Chain.Legs.Count; li++)
                    {
                        var pts = p.Chain.Anchors(li);
                        for (var k = 1; k < pts.Count; k++)
                        {
                            var a = new Vector2(pts[k - 1].X + 0.5f, pts[k - 1].Z + 0.5f);
                            var ab = new Vector2(pts[k].X + 0.5f, pts[k].Z + 0.5f) - a;
                            var t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(at - a, ab) / ab.sqrMagnitude) : 0f;
                            var d = Vector2.Distance(a + ab * t, at);
                            if (d <= lineD)
                            {
                                lineD = d;
                                line = p;
                                lineLeg = li;
                                viaIdx = -1;
                            }
                        }

                        for (var vi = 0; vi < p.Chain.Legs[li].Vias.Count; vi++)
                        {
                            var v = p.Chain.Legs[li].Vias[vi];
                            var dv = Vector2.Distance(new Vector2(v.X + 0.5f, v.Z + 0.5f), at);
                            if (dv <= viaD)
                            {
                                viaD = dv;
                                line = p;
                                lineLeg = li;
                                viaIdx = vi;
                                lineD = Mathf.Min(lineD, dv);
                            }
                        }
                    }
                }
            }

            Runway.RunwayInfo? strip = null;
            var stripD = AssetPx * scale;
            foreach (var rw in Runway.List())
            {
                var rd = RunwayDistance(rw, at);
                if (rd <= stripD)
                {
                    stripD = rd;
                    strip = rw;
                }
            }

            var block = Aim(default(Vector3i));
            var target = plan ?? line;
            // a carrier parked on a plan point: both sets of rows are offered (the plan's first), so neither hides the other
            var planRows = plan != null || line != null && carrier == null && !shaftHit && digger == null;
            var siteAt = SiteIndexAt(at);
            var areaCorner = -1;
            var areaHit = plan == null && line == null ? AreaAt(at, reach, out areaCorner) : null; // a survey area under the cursor (its own rows, when no plan point or line is)
            // the drone under the cursor comes first: zones (plans, survey areas) under it only add their rows below
            if (drone != null)
            {
                var d0 = drone;
                AddItem("Drone " + d0.entityId + ": open Drones", () => { Fleet.Selected = d0.entityId; LaptopWindows.Show(TbmApps.Drones.Index); });
                AddItem("Centre the map on it", () => CenterOn(d0.position.x, d0.position.z, scale * H * 0.9f));
            }
            else if (farDrone != null)
            {
                var f0 = farDrone;
                AddItem(FarLook.Pending(f0.id) ? "Drone " + f0.id + ": loading..." : "Drone " + f0.id + ": not loaded, load it", () => FarLook.Request(f0.id, f0.pos));
                AddItem("Centre the map on it", () => CenterOn(f0.pos.x, f0.pos.z, scale * H * 0.9f));
            }

            if (siteAt >= 0)
            {
                // a site of the selected plan's search is under the cursor: its rows stand alone (the plan's own menu is back once the sites are hidden)
                var site = siteAt;
                var sp = ProjectRecords.ActivePlan;
                var ss = RidgeScan.Sites[site];
                AddItem("Runway site " + (site + 1) + ": heading " + Mathf.RoundToInt((float)ss.Heading) + ", cut " + Mathf.RoundToInt((float)ss.Cut) + " fill " + Mathf.RoundToInt((float)ss.Fill) + " m3", () => { });
                AddItem(sp.IsSite || sp.IsArea ? "Make a runway plan here" : "Move " + sp.Name + " onto it", () => SnapToSite(sp, site));
                AddItem("Centre the map on it", () => CenterOn((float)ss.X, (float)ss.Z, scale * H * 0.9f));
                AddItem("Hide the sites", () => { RidgeScan.Clear(); note = "Runway sites hidden."; overlay = true; });
            }
            else if (planRows)
            {
                var name = string.IsNullOrEmpty(target.Name) ? target.Id : target.Name;
                if (plan != null)
                {
                    AddItem("Select " + name, () => { SelectPlan(target); note = name + " selected."; });
                    var start = isStart;
                    if (target.IsSite)
                    {
                        AddItem("Move this site", () => MoveEnd(target, true));
                        AddItem("Purpose: " + (target.Purpose.Length > 0 ? target.Purpose : "none") + " (next)", () =>
                        {
                            target.Purpose = SitePurposes.Next(target.Purpose);
                            ProjectRecords.Touch();
                            note = target.Name + (target.Purpose.Length > 0 ? " is for a " + target.Purpose + "." : " has no purpose set.");
                            overlay = true;
                            dirty = true;
                        });
                        if (SitePurposes.IsAirport(target.Purpose))
                        {
                            double wantL, wantW;
                            SitePurposes.Size(target.Purpose, out wantL, out wantW);
                            var sizes = StripSizes();
                            var cur = sizes.FindIndex(s => Math.Abs(s[0] - wantL) < 0.5 && Math.Abs(s[1] - wantW) < 0.5);
                            var nextAt = (cur + 1) % sizes.Count;
                            var prevAt = (cur - 1 + sizes.Count) % sizes.Count;
                            Func<double[], string> sizeText = s => Mathf.RoundToInt((float)s[0]) + " x " + Mathf.RoundToInt((float)s[1]) + " m";
                            Action<int> pickSize = at =>
                            {
                                target.Purpose = SitePurposes.WithSize(sizes[at][0], sizes[at][1]);
                                RidgeScan.Clear();
                                ProjectRecords.Touch();
                                note = target.Name + " looks for a " + sizeText(sizes[at]) + " strip.";
                                overlay = true;
                                dirty = true;
                            };
                            AddItem("Strip " + Mathf.RoundToInt((float)wantL) + " x " + Mathf.RoundToInt((float)wantW) + " m: bigger (" + sizeText(sizes[nextAt]) + ")", () => pickSize(nextAt));
                            AddItem("Strip: smaller (" + sizeText(sizes[prevAt]) + ")", () => pickSize(prevAt));
                        }

                        AddItem("Radius " + target.SiteRadius + " m (next: " + NextRadius(target.SiteRadius) + (NextRadius(target.SiteRadius) < target.SiteRadius ? ", the smallest" : "") + ")", () =>
                        {
                            var next = NextRadius(target.SiteRadius);
                            target.SiteRadius = next;
                            ProjectRecords.Touch();
                            note = target.Name + " now covers " + next + " m round it.";
                            overlay = true;
                            dirty = true;
                        });
                    }
                    else
                    {
                        AddItem("Move this " + (start ? "START" : "END"), () => MoveEnd(target, start));
                    }

                    if (!target.IsRunway && target.HasEnd)
                    {
                        if (!start && target.CurrentLegIndex == target.LegCount - 1)
                        {
                            AddItem("Extend " + name + " from here", () => BeginExtend(target));
                        }

                        if (target.LegCount > 1)
                        {
                            var nodeId = target.NodeIdOf(start);
                            AddItem("Delete this point", () =>
                            {
                                var gone = ProjectRecords.DeletePlanNode(target, nodeId);
                                note = gone ? "Point deleted." : "A built leg ends at that point.";
                                ShapeChanged(target, gone);
                            });
                        }
                    }
                }
                else
                {
                    var legAt = lineLeg;
                    var viaAt = viaIdx;
                    AddItem("Select " + name + (target.LegCount > 1 ? ", leg " + (legAt + 1) : ""), () => { SelectPlan(target); SelectLegOf(target, legAt); note = name + (target.LegCount > 1 ? ", leg " + (legAt + 1) : "") + " selected."; });
                    if (target.Chain.Legs[legAt].Mode == ChainLeg.Tunnel && !target.Chain.Legs[legAt].IsBuilt)
                    {
                        AddItem("Build: " + TieIns.Describe(TieIns.SpecOf(target.Chain.Legs[legAt])), () => BuildMenu(target, legAt));
                    }
                    if (!target.IsRunway && viaAt >= 0)
                    {
                        AddItem(target.Chain.Legs[legAt].Vias[viaAt].Pinned ? "Move this pin" : "Move this via (it becomes a pin)", () => BeginMoveVia(target, legAt, viaAt));
                        AddItem(target.Chain.Legs[legAt].Vias[viaAt].Pinned ? "Delete this pin" : "Delete this via", () =>
                        {
                            var gone = ProjectRecords.DeletePlanVia(target, legAt, viaAt);
                            note = gone ? "Via deleted." : "That leg is built.";
                            ShapeChanged(target, gone);
                        });
                    }
                    else if (!target.IsRunway)
                    {
                        var where = GroundPoint(at.x, at.y);
                        AddItem("Pin the road here (via)", () =>
                        {
                            var ok = ProjectRecords.InsertPlanVia(target, legAt, where);
                            note = ok ? "Pin added to leg " + (legAt + 1) + " (orange): PLAN AGAIN routes the road through it. Drag it or use its menu to move it." : "That leg is built.";
                            ShapeChanged(target, ok);
                        });
                    }

                    var legMode = target.Chain.Legs[legAt].Mode;
                    var legBuilt = target.Chain.Legs[legAt].IsBuilt || (legAt == target.CurrentLegIndex && (RoadBuild.Partial(target) || PlanActions.Started(target)));
                    if (!target.IsRunway && !legBuilt && target.HasEnd && (legMode == ChainLeg.Road || legMode == ChainLeg.Tunnel))
                    {
                        var otherMode = legMode == ChainLeg.Road ? ChainLeg.Tunnel : ChainLeg.Road;
                        var word = otherMode == ChainLeg.Tunnel ? "Tunnel" : "Road";
                        var here = GroundPoint(at.x, at.y);
                        if (markPlan == target && markLeg == legAt)
                        {
                            var from = markAt;
                            var toMode = markMode;
                            AddItem(char.ToUpper(toMode[0]) + toMode.Substring(1) + " section ends here", () =>
                            {
                                var why = ProjectRecords.MarkSection(target, legAt, from, here, toMode);
                                markPlan = null;
                                note = why ?? "Marked as " + toMode + ": it is now its own leg (" + (target.CurrentLegIndex + 1) + "); the rest of the plan keeps its mode. PLAN ROUTE works out a tunnel leg.";
                                ShapeChanged(target, why == null);
                            });
                        }

                        AddItem(word + " section starts here", () =>
                        {
                            markPlan = target;
                            markLeg = legAt;
                            markAt = here;
                            markMode = otherMode;
                            note = word + " section starts at " + here.x + ", " + here.z + ". Right-click the leg where it ends.";
                        });
                    }
                }

                if (target.Kind == ChainLeg.Road && !target.IsSite && (target.Status == "built" || RoadBuild.Partial(target)))
                {
                    AddItem("Repair the surface (grass showing through)", () => { note = RoadBuild.Repair(target) + " Stand near each part: only the loaded ground is repaired."; overlay = true; dirty = true; });
                }

                if (target.Kind == ChainLeg.Road && !target.IsSite && target.Status == "built" && target.Chain.NextOpenLeg() >= 0)
                {
                    AddItem("Undo the road of this leg", () => { note = RoadBuild.Undo(target); overlay = true; dirty = true; });
                }

                if (target.Kind == ChainLeg.Road && RoadBuild.Partial(target))
                {
                    AddItem("Undo the part of the road built", () => { note = RoadBuild.Undo(target); overlay = true; dirty = true; });
                }
                else if (target.HasEnd && target.Status != "built" && !PlanActions.Started(target))
                {
                    foreach (var asMode in new[] { ChainLeg.Tunnel, ChainLeg.Runway, ChainLeg.Road })
                    {
                        if (target.Kind == asMode)
                        {
                            continue;
                        }

                        var modeTo = asMode;
                        AddItem("Use as " + (modeTo == ChainLeg.Runway ? "a runway" : modeTo == ChainLeg.Road ? "a road" : "a tunnel"), () =>
                        {
                            var why = ProjectRecords.SetPlanMode(target, modeTo);
                            note = why ?? name + " is now " + (modeTo == ChainLeg.Runway ? "a runway: stand in its markers or fly the drone along it to read the ground." : modeTo == ChainLeg.Road ? "a road: PLAN ROUTE lays it over the ground that is surveyed." : "a tunnel: PLAN ROUTE works out the routes.");
                            ShapeChanged(target, why == null);
                            overlay = true;
                            dirty = true;
                        });
                    }
                }

                if (target.IsRunway)
                {
                    var lit = RunwaySite.HighlightPlan == target;
                    AddItem(lit ? "Stop highlighting obstructions" : "Highlight obstructions", () => { RunwaySite.HighlightPlan = lit ? null : target; note = lit ? "Obstruction markers off." : "Obstruction markers on for " + target.Name + ": trees and buildings in its approach lanes are marked in the world within 500 m. While it is being built, the nearest trees still to cut are marked."; overlay = true; dirty = true; });
                    if (target.Status == "built")
                    {
                        var stripId = RunwayLayouts.StripOf(target);
                        if (stripId >= 0)
                        {
                            AddItem("Repair the surface (grass showing through)", () => { note = Runway.RepairStrip(stripId); overlay = true; dirty = true; });
                            AddItem("Undo the strip (put the ground back)", () => { note = Runway.UndoStrip(stripId) + " " + target.Name + " is a draft again."; overlay = true; dirty = true; });
                        }
                        else
                        {
                            AddItem("Reopen it (its strip is gone)", () => { ProjectRecords.ReopenPlan(target); note = target.Name + " reopened: Build it builds it again."; overlay = true; dirty = true; });
                        }
                    }

                    if (target.HasEnd && target.Status != "built")
                    {
                        var info = RunwayLayouts.Info(target);
                        AddItem(Mathf.FloorToInt(info.Fraction * 100f) + " % read" + (info.Fraction >= 1f ? ", ready" : ""), () => { });
                        var flownRunway = PlanActions.FlyingFor(target);
                        if (flownRunway || !SurveyFlight.Flying)
                        {
                            AddItem(flownRunway ? "Cancel survey" : "Survey it with the drone", () => { SelectPlan(target); Survey_(); });
                        }

                        AddItem("Build it" + (info.Fraction >= 1f ? "" : " (not fully read yet)"), () => { SelectPlan(target); note = RunwayLayouts.Build(target); overlay = true; dirty = true; });
                    }
                }
                else if (target.HasEnd)
                {
                    AddItem("Plan route", () => { SelectPlan(target); Run(() => PlanActions.Propose(xui)); });
                    // the one flight belongs to one plan; with more drones this becomes a lookup by plan
                    var flownHere = PlanActions.FlyingFor(target);
                    if (flownHere || !SurveyFlight.Flying)
                    {
                        AddItem(flownHere ? "Cancel survey" : "Survey this plan", () => { SelectPlan(target); Survey_(); });
                    }
                }

                AddItem("Delete " + name, () => { SelectPlan(target); DeletePlan(); });
            }
            else if (areaHit != null)
            {
                var ar = areaHit;
                var arName = ar.Name;
                var cornerAt = areaCorner;
                AddItem("Select " + arName, () => { SelectPlan(ar); note = arName + " selected."; });
                AddItem("Purpose: " + (ar.Purpose.Length > 0 ? ar.Purpose : "none") + " (next)", () =>
                {
                    ar.Purpose = SitePurposes.Next(ar.Purpose);
                    ProjectRecords.Touch();
                    note = arName + (ar.Purpose.Length > 0 ? " is for a " + ar.Purpose + "." : " has no purpose set.");
                    overlay = true;
                    dirty = true;
                });
                var flownArea = PlanActions.FlyingFor(ar);
                if (flownArea || !SurveyFlight.Flying)
                {
                    AddItem(flownArea ? "Cancel survey" : "Survey this area", () => { SelectPlan(ar); Survey_(); });
                }

                if (cornerAt >= 0)
                {
                    AddItem("Move this corner", () =>
                    {
                        CancelPlacing();
                        ProjectRecords.SelectPlan(ar);
                        placePlan = ar;
                        placeVia = cornerAt;
                        placing = 8;
                        note = "Click the map to place the corner. Right click or Backspace cancels.";
                        overlay = true;
                    });
                    if (ar.Outline.Count > 3)
                    {
                        AddItem("Delete this corner", () =>
                        {
                            var rest = ar.Outline;
                            rest.RemoveAt(cornerAt);
                            ar.SetOutline(rest);
                            ProjectRecords.Touch();
                            note = arName + ": corner deleted, " + rest.Count + " left.";
                            ShapeChanged(ar, true);
                        });
                    }
                }

                AddItem("Delete " + arName, () => { SelectPlan(ar); DeletePlan(); });
            }

            if (carrier != null)
            {
                var id = carrier.entityId;
                var v = carrier;
                AddItem("Carrier " + id + ": open in Carriers", () => LaptopLink.ShowCarrier(id));
                var active = ProjectRecords.ActivePlan;
                if (active != null && (RoutePreview.Proposal && RoutePreview.Alts.Count > 0 || !string.IsNullOrEmpty(active.Route) && !PlanActions.Started(active)))
                {
                    AddItem("Use the route of " + active.Name + " here", () => Run(() => PlanActions.UseRoute(xui, v)));
                }

                AddItem("Centre the map on it", () => CenterOn(v.position.x, v.position.z, scale * H * 0.9f));
            }
            else if (far != null)
            {
                var f = far;
                AddItem(FarLook.Pending(f.id) ? "Carrier " + f.id + ": loading..." : "Carrier " + f.id + ": load it", () => FarLook.Request(f.id, f.pos));
                AddItem("Centre the map on it", () => CenterOn(f.pos.x, f.pos.z, scale * H * 0.9f));
            }
            else if (digger != null && plan == null)
            {
                var g = digger;
                var pos = g.Pos;
                float prog;
                var state = BoringJobs.DescribeShaft(pos, out prog);
                AddItem("Digger " + g.Id + ": " + state, () => { });
                AddItem("Open in Shafts", () => LaptopLink.ShowDigger(g.Id));
                if (BoringJobs.DescribeHalted(0, pos).Length > 0)
                {
                    AddItem("Resume the digger", () => { if (Linked(pos, g.Id)) { BoringService.RequestHalted(pos, me as EntityPlayerLocal, 0, 2); } });
                }
                else if (state.StartsWith("Digging") || state.StartsWith("Waiting"))
                {
                    AddItem("Stop the digger", () => { if (Linked(pos, g.Id)) { BoringService.RequestStop(pos); } });
                }

                AddItem("Centre the map on it", () => CenterOn(pos.x + 0.5f, pos.z + 0.5f, scale * H * 0.9f));
            }
            else if (planRows || areaHit != null)
            {
                // the plan's (or the survey area's) rows are all there is
            }
            else if (drone != null || farDrone != null)
            {
                // the drone's rows are already in, first
            }
            else if (strip.HasValue)
            {
                var rw = strip.Value;
                AddItem((rw.Home ? "Home airport: " : "Runway: ") + rw.Label, () => { });
                if (!rw.Home)
                {
                    AddItem("Make it the home airport", () => { note = Runway.Command(new List<string> { "runway", "home", rw.Id.ToString() }); overlay = true; });
                }

                AddItem("Centre the map on it", () => CenterOn(rw.X, rw.Z, Mathf.Max(scale * H * 0.9f, rw.Length * 3f)));
                AddItem("Undo it (puts the ground back)", () => { note = Runway.Command(new List<string> { "runway", "undo", rw.Id.ToString() }); overlay = true; });
            }
            else if (shaftHit)
            {
                AddItem("Manhole shaft", () => { });
                AddItem("Centre the map here", () => CenterOn(at.x, at.y, scale * H * 0.9f));
            }
            else
            {
                AddItem("New plan: START here", () =>
                {
                    CancelPlacing();
                    if (RoutePreview.Proposal)
                    {
                        RoutePreview.Clear();
                    }

                    placePlan = ProjectRecords.NewPlan(block);
                    placing = 2;
                    note = "Move the cursor and click to place the END of " + placePlan.Name + ". Shift snaps, Backspace or right click cancels.";
                });
                AddItem("Mark a site here", () =>
                {
                    CancelPlacing();
                    var site = ProjectRecords.NewSite(block, 32, "");
                    note = site.Name + " marked: 32 m round it. Right click it to change the radius, then SURVEY or set a survey station on it.";
                    overlay = true;
                    dirty = true;
                });
                AddItem("New survey area: box", () => BeginArea(true, block));
                AddItem("New survey area: polygon", () => BeginArea(false, block));
                AddItem("New runway: START here", () =>
                {
                    CancelPlacing();
                    if (RoutePreview.Proposal)
                    {
                        RoutePreview.Clear();
                    }

                    placePlan = ProjectRecords.NewPlan(block, "runway");
                    placing = 2;
                    note = "Move the cursor and click the far end of the runway (30 to 1000 m). Anywhere will do: the ground is read later. Shift snaps, Backspace or right click cancels.";
                });
                AddItem("Centre the map here", () => CenterOn(at.x, at.y, scale * H * 0.9f));
                if (me != null)
                {
                    AddItem("Centre the map on me", () => CenterOn(me.position.x, me.position.z, scale * H * 0.9f));
                }
            }

            // dev mode (the game's debug menu pref, F1 console: debugmenu) only: jump the player to the spot under the cursor
            if (me != null && GamePrefs.GetBool(EnumGamePrefs.DebugMenuEnabled) && siteAt < 0 && menuText.Count < MenuRows && OnTheMap(block))
            {
                var dest = block;
                AddItem("Teleport here (dev mode)", () =>
                {
                    // loaded ground: the top block there (roofs included). Not loaded: the terrain generator's height still answers, so land just above it (a POI there may stand taller, so a little spare)
                    var w = GameManager.Instance.World;
                    var loaded = w.GetChunkSync(World.toChunkXZ(dest.x), World.toChunkXZ(dest.z)) != null;
                    var top = loaded ? w.GetHeight(dest.x, dest.z) + 2f : w.GetHeightAt(dest.x + 0.5f, dest.z + 0.5f) + 8f;
                    me.TeleportToPosition(new Vector3(dest.x + 0.5f, top, dest.z + 0.5f), false);
                    note = loaded ? "Teleported." : "Teleported to just above the terrain: the ground there is not loaded yet, so you may drop a little.";
                });
            }

            if (Survey.Has && !Survey.Hidden && Survey.Tier >= 2 && Array.Exists(Survey.OreCounts, n => n > 0))
            {
                AddItem("Ore shown: " + Survey.OreFilterName().ToLowerInvariant() + " (next)", () => { Survey.NextOre(); overlay = true; });
            }

            ShowMenu();
        }

        private static readonly int[] FrameSteps = { 0, 4, 6, 8, 12 };
        private static readonly int[] TorchSteps = { 0, 8, 12, 16, 24 };
        private static readonly string[] FrameNames = { "wood", "cobblestone", "concrete", "steel" };

        private static int NextOf(int[] steps, int now)
        {
            var i = Array.FindIndex(steps, v => v > now);
            return i < 0 ? steps[0] : steps[i];
        }

        /// <summary>A tunnel leg's size and materials, one row each; a press steps a value on. The carrier takes them with the route, and roads are cut to fit them.</summary>
        private void BuildMenu(Plan plan, int leg)
        {
            var spec = TieIns.SpecOf(plan.Chain.Legs[leg]);
            menuText.Clear();
            menuDo.Clear();
            Action<TunnelSpec> set = changed =>
            {
                ProjectRecords.SetLegBuild(plan, leg, changed);
                note = plan.Name + ": " + TieIns.Describe(changed) + ". USE ROUTE puts it on the carrier; PLAN ROUTE again if the height grew.";
                BuildMenu(plan, leg);
            };
            AddItem("Size: " + BoreProfile.SizeName(spec.Size), () =>
            {
                var s = spec;
                s.Size = BoreProfile.SizeAt((BoreProfile.PositionOf(spec.Size) + 1) % (BoreProfile.LastSize + 1));
                set(s);
            });
            AddItem("Lining: " + (spec.Lining == 0 ? "none" : spec.Lining == 1 ? "cobblestone" : "concrete"), () =>
            {
                var s = spec;
                s.Lining = (spec.Lining + 1) % 3;
                set(s);
            });
            AddItem("Frames: " + FrameNames[Mathf.Clamp(spec.Frame, 0, 3)], () =>
            {
                var s = spec;
                s.Frame = (spec.Frame + 1) % FrameNames.Length;
                set(s);
            });
            AddItem(spec.Support == 0 ? "Frames: off" : "Frame every " + spec.Support + " m", () =>
            {
                var s = spec;
                s.Support = NextOf(FrameSteps, spec.Support);
                set(s);
            });
            AddItem(spec.Torch == 0 ? "Torches: off" : "Torch every " + spec.Torch + " m", () =>
            {
                var s = spec;
                s.Torch = NextOf(TorchSteps, spec.Torch);
                set(s);
            });
            AddItem("Done", () => { });
            ShowMenu();
        }

        private void ShowMenu()
        {
            var h = 8 + 30 * menuText.Count;
            // body coordinates: the picture is 560 x 400 at (20, -20); the fraction is from the left and from the bottom
            var x = Mathf.Clamp(20f + mouseFraction.x * W, 20f, 20f + W - MenuW);
            var y = Mathf.Clamp(-20f - (1f - mouseFraction.y) * H, -20f - H + h, -20f);
            if (menuRect != null)
            {
                menuRect.Position = new Vector2i(Mathf.RoundToInt(x), Mathf.RoundToInt(y));
            }

            if (menuBg != null)
            {
                menuBg.Size = new Vector2i(MenuW, h);
            }

            if (menuEdge != null)
            {
                menuEdge.Size = new Vector2i(MenuW, h);
            }

            for (var k = 0; k < MenuRows; k++)
            {
                var on = k < menuText.Count;
                if (menuLabel[k] != null)
                {
                    menuLabel[k].Text = on ? menuText[k] : "";
                }

                if (menuLabelView[k] != null) { menuLabelView[k].IsVisible = on; }
                if (menuHit[k] != null) { menuHit[k].IsVisible = on; }
            }

            MenuOpen = true;
            root.RefreshBindingsSelfAndChildren();
        }

        private Plan dragPlan;                  // the plan whose START or END is being dragged (the pan is off while it is)
        private bool dragStart;
        private Vector3i dragWas;
        private float flightPaintAt;

        /// <summary>A left-button drag that begins on a plan's START or END (within 10 px) takes that point instead of panning the map.</summary>
        private void BeginPointDrag()
        {
            dragPlan = null;
            if (placing != 0 || !Input.GetMouseButton(0) || !hover)
            {
                return;
            }

            var at = WorldAt(mouseFraction);
            var best = 10f * scale;
            foreach (var p in ProjectRecords.Plans)
            {
                for (var k = 0; k < 2; k++)
                {
                    if (k == 1 && !p.HasEnd)
                    {
                        continue;
                    }

                    var pt = k == 0 ? p.Start : p.End;
                    var d = Vector2.Distance(new Vector2(pt.x + 0.5f, pt.z + 0.5f), at);
                    if (d <= best)
                    {
                        best = d;
                        dragPlan = p;
                        dragStart = k == 0;
                        dragWas = pt;
                    }
                }
            }

            if (dragPlan != null)
            {
                ProjectRecords.SelectPlan(dragPlan);
                note = "Dragging the " + (dragStart ? "START" : "END") + " of " + dragPlan.Name + ".";
            }
        }

        /// <summary>The button came up: the point stays where it was dropped (saved), and what was worked out for the old place is dropped.</summary>
        private void EndPointDrag()
        {
            var plan = dragPlan;
            dragPlan = null;
            var now = dragStart ? plan.Start : plan.End;
            if (now.x == dragWas.x && now.z == dragWas.z)
            {
                return;
            }

            if (dragStart)
            {
                ProjectRecords.SetPlanStart(plan, now);
            }
            else
            {
                ProjectRecords.SetPlanEnd(plan, now);
            }

            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }

            note = plan.Name + " " + (dragStart ? "START" : "END") + " moved. " + Again(plan);
            overlay = true;
        }

        /// <summary>The world block under the cursor, snapped (Shift) to a 45 degree heading in steps of 10 m from the START.</summary>
        private Vector3i Aim(Vector3i from)
        {
            var at = WorldAt(mouseFraction);
            double x = at.x, z = at.y;
            if (placing == 2 && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
            {
                double dx = x - from.x, dz = z - from.z;
                var dist = Math.Sqrt(dx * dx + dz * dz);
                var heading = Math.Round(Math.Atan2(dx, dz) * 180.0 / Math.PI / 45.0) * 45.0 * Math.PI / 180.0;
                dist = Math.Max(10.0, Math.Round(dist / 10.0) * 10.0);
                x = from.x + Math.Sin(heading) * dist;
                z = from.z + Math.Cos(heading) * dist;
            }

            return GroundPoint(x, z);
        }

        /// <summary>The block column at a world place, with the ground's height (the loaded chunk's, else what a survey read, else the player's).</summary>
        private static Vector3i GroundPoint(double x, double z)
        {
            var world = GameManager.Instance.World;
            var ix = (int)Math.Floor(x);
            var iz = (int)Math.Floor(z);
            var chunk = world != null ? world.GetChunkSync(World.toChunkXZ(ix), World.toChunkXZ(iz)) as Chunk : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            int known;
            var y = chunk != null ? (int)world.GetHeightAt(ix + 0.5f, iz + 0.5f) : Survey.GroundAt(ix, iz, out known) ? known : me != null ? (int)me.position.y : 60;
            return new Vector3i(ix, y, iz);
        }

        /// <summary>A press and release on the map that did not move is a click: left places or picks, right cancels.</summary>
        private void Clicks()
        {
            for (var b = 0; b < 2; b++)
            {
                if (Input.GetMouseButtonDown(b) && hover)
                {
                    downButton = b;
                    downAt = Input.mousePosition;
                }

                if (Input.GetMouseButtonUp(b) && downButton == b)
                {
                    downButton = -1;
                    if (hover && Vector2.Distance(downAt, Input.mousePosition) < 5f)
                    {
                        Click(b);
                    }
                }
            }
        }

        private void Click(int button)
        {
            if (MenuOpen)
            {
                CloseMenu(); // a click on the map outside the menu closes it; a right click goes on to open the menu again
                if (button == 0)
                {
                    return;
                }
            }

            if (side)
            {
                if (button == 1)
                {
                    OpenSideMenu();
                }

                return;
            }

            if (button == 1)
            {
                if (placing == 7 && !areaBox && areaPoints.Count >= 3)
                {
                    FinishArea(areaPoints);
                    return;
                }

                if (placing != 0)
                {
                    CancelPlacing();
                    note = "Cancelled.";
                }
                else
                {
                    OpenMenu();
                }

                return;
            }

            var at = Aim(placePlan != null ? placePlan.Start : default(Vector3i));
            if (placing == 1)
            {
                placePlan = ProjectRecords.NewPlan(at);
                placing = 2;
                note = "Move the cursor and click to place the END of " + placePlan.Name + ". Shift snaps, Backspace or right click cancels.";
                overlay = true;
            }
            else if (placing == 7)
            {
                if (areaBox)
                {
                    FinishArea(BoxOf(areaPoints[0], at));
                }
                else if (areaPoints.Count >= 3 && Vector2.Distance(new Vector2(at.x + 0.5f, at.z + 0.5f), new Vector2(areaPoints[0].x + 0.5f, areaPoints[0].z + 0.5f)) <= 10f * scale)
                {
                    FinishArea(areaPoints);
                }
                else
                {
                    areaPoints.Add(at);
                    overlay = true;
                }
            }
            else if (placing == 8 && placePlan != null)
            {
                var corners = placePlan.Outline;
                if (placeVia >= 0 && placeVia < corners.Count)
                {
                    corners[placeVia] = at;
                    placePlan.SetOutline(corners);
                    ProjectRecords.Touch();
                    note = placePlan.Name + ": corner moved.";
                    ShapeChanged(placePlan, true);
                }

                placing = 0;
                placePlan = null;
            }
            else if (placing == 5 && placePlan != null)
            {
                var added = ProjectRecords.ExtendPlan(placePlan, at);
                note = added ? placePlan.Name + " now has " + placePlan.LegCount + " legs; the new one is selected. PLAN ROUTE works on the selected leg." : "That plan cannot be extended.";
                ShapeChanged(placePlan, false);
                placing = 0;
                placePlan = null;
            }
            else if (placing == 6 && placePlan != null)
            {
                var moved = ProjectRecords.MovePlanVia(placePlan, placeLeg, placeVia, at);
                note = moved ? "Via moved. " + Again(placePlan) : "That leg is built; its vias cannot move.";
                ShapeChanged(placePlan, moved);
                placing = 0;
                placePlan = null;
            }
            else if ((placing == 3 || placing == 4) && placePlan != null)
            {
                var moveProblem = placePlan.IsRunway ? RunwayLayouts.Problem(placing == 3 ? at : placePlan.Start, placing == 3 ? placePlan.End : at) : null;
                if (moveProblem != null)
                {
                    note = moveProblem;
                    overlay = true;
                    return;
                }

                if (placing == 3)
                {
                    ProjectRecords.SetPlanStart(placePlan, at);
                }
                else
                {
                    ProjectRecords.SetPlanEnd(placePlan, at);
                }

                if (RoutePreview.Proposal)
                {
                    RoutePreview.Clear();
                }

                note = placePlan.Name + " moved. " + Again(placePlan);
                placing = 0;
                placePlan = null;
                overlay = true;
            }
            else if (placing == 2 && placePlan != null)
            {
                var endProblem = placePlan.IsRunway ? RunwayLayouts.Problem(placePlan.Start, at) : null;
                if (endProblem != null)
                {
                    note = endProblem;
                    overlay = true;
                    return;
                }

                ProjectRecords.SetPlanEnd(placePlan, at);
                note = placePlan.IsRunway ? placePlan.Name + " laid out. Stand in each marker for a few seconds (or survey it with the drone) to read the ground, then right click it and choose Build it." : placePlan.Name + " placed. PLAN ROUTE works out the routes.";
                placing = 0;
                placePlan = null;
                overlay = true;
            }
            else
            {
                PickAt(WorldAt(mouseFraction));
            }
        }

        /// <summary>Inside the world's edge (a little in from it): a player sent beyond it falls, is put back, and falls again.</summary>
        private static bool OnTheMap(Vector3i at)
        {
            var w = GameManager.Instance.World;
            Vector3i lo, hi;
            if (w == null || !w.GetWorldExtent(out lo, out hi) || hi.x <= lo.x || hi.z <= lo.z)
            {
                return true; // a world that does not say
            }

            const int edge = 80;
            return at.x > lo.x + edge && at.x < hi.x - edge && at.z > lo.z + edge && at.z < hi.z - edge;
        }

        /// <summary>A click on the map with nothing being placed: the plan nearest the click (its START, END or line, within 10 px) becomes the active one.</summary>
        private void PickAt(Vector2 world)
        {
            Plan best = null;
            var bestLeg = -1;
            var bestD = 10f * scale;
            foreach (var p in ProjectRecords.Plans)
            {
                if (p.IsArea)
                {
                    int cornerHit;
                    if (AreaAt(world, bestD, out cornerHit) == p && bestD * 0.9f < bestD)
                    {
                        bestD *= 0.9f; // an area is picked inside its outline or at its edge, but a plan point or line nearby wins
                        best = p;
                        bestLeg = -1;
                    }

                    continue;
                }

                if (!p.HasEnd)
                {
                    var only = new Vector2(p.Start.x + 0.5f, p.Start.z + 0.5f);
                    if (Vector2.Distance(only, world) < bestD)
                    {
                        bestD = Vector2.Distance(only, world);
                        best = p;
                        bestLeg = -1;
                    }

                    continue;
                }

                for (var li = 0; li < p.Chain.Legs.Count; li++)
                {
                    var pts = p.Chain.Anchors(li);
                    for (var k = 1; k < pts.Count; k++)
                    {
                        var a = new Vector2(pts[k - 1].X + 0.5f, pts[k - 1].Z + 0.5f);
                        var ab = new Vector2(pts[k].X + 0.5f, pts[k].Z + 0.5f) - a;
                        var t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(world - a, ab) / ab.sqrMagnitude) : 0f;
                        var d = Vector2.Distance(a + ab * t, world);
                        if (d < bestD)
                        {
                            bestD = d;
                            best = p;
                            bestLeg = li;
                        }
                    }
                }
            }

            var altPlan = ProjectRecords.ActivePlan;
            if (altPlan != null && RoadAlts.CountFor(altPlan) > 1)
            {
                var altBest = bestD;
                var altIndex = -1;
                for (var ai = 0; ai < RoadAlts.Alts.Count; ai++)
                {
                    if (ai == RoadAlts.Active)
                    {
                        continue;
                    }

                    var shown = RoadAlts.Alts[ai].Shown;
                    for (var k = 1; k < shown.Count; k++)
                    {
                        var a = new Vector2((float)shown[k - 1].X + 0.5f, (float)shown[k - 1].Z + 0.5f);
                        var ab = new Vector2((float)shown[k].X + 0.5f, (float)shown[k].Z + 0.5f) - a;
                        var t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(world - a, ab) / ab.sqrMagnitude) : 0f;
                        var d = Vector2.Distance(a + ab * t, world);
                        if (d < altBest)
                        {
                            altBest = d;
                            altIndex = ai;
                        }
                    }
                }

                if (altIndex >= 0)
                {
                    note = RoadPlanner.Select(altPlan, altIndex);
                    overlay = true;
                    dirty = true;
                    return;
                }
            }

            if (RoutePreview.Proposal && RoutePreview.Alts.Count > 1)
            {
                // the straight plan line runs through the routes: it does not outrank them
                var altBest = best == null || best == ProjectRecords.ActivePlan ? 10f * scale : bestD;
                var altIndex = -1;
                for (var ai = 0; ai < RoutePreview.Alts.Count; ai++)
                {
                    var alt = RoutePreview.Alts[ai];
                    foreach (var c in alt.Cells)
                    {
                        var to = new Vector2(c.x + 0.5f, c.z + 0.5f);
                        var d = Vector2.Distance(to, world);
                        // where routes share a stretch the one on show keeps the click
                        if (d < altBest || d <= altBest && ai == RoutePreview.Active)
                        {
                            altBest = d;
                            altIndex = ai;
                        }
                    }
                }

                if (altIndex >= 0 && altIndex != RoutePreview.Active)
                {
                    RoutePreview.Select(altIndex);
                    note = RoutePreview.ActiveName + " route on show. USE ROUTE chooses it.";
                    overlay = true;
                    return;
                }
            }

            if (best != null)
            {
                SelectPlan(best);
                if (bestLeg >= 0)
                {
                    SelectLegOf(best, bestLeg);
                }

                note = best.Name + (best.LegCount > 1 ? ", leg " + (best.CurrentLegIndex + 1) + " of " + best.LegCount : "") + " selected.";
            }
        }

        private static readonly string[] RailNames =
        {
            "lblRead", "lblPlanHead", "btnMapPlanPrev", "tbmmapplansel", "btnMapPlanNext", "btnMapNew", "btnMapDelete", "lblRouteHead", "btnMapPropose",
            "btnMapRoutePrev", "tbmmaproutesel", "btnMapNext", "sprMapRouteSwatch", "btnMapUse", "btnMapSide", "lblGroundHead", "btnMapSurvey"
        };

        private readonly Dictionary<string, Vector2i> railHome = new Dictionary<string, Vector2i>();

        /// <summary>The window's native size changed (maximized or restored): the picture takes all the room the rail and the text lines leave, at the same zoom (blocks per pixel), so a bigger window shows more map, not a bigger map.</summary>
        public void Relayout(float winW, float winH)
        {
            var pw = Mathf.Max(DefaultW, Mathf.RoundToInt(winW) - 220);
            var ph = Mathf.Max(DefaultH, Mathf.RoundToInt(winH) - 160);
            if (pw != W || ph != H)
            {
                W = pw;
                H = ph;
                if (tex != null)
                {
                    UnityEngine.Object.Destroy(tex);
                    tex = null;
                    pixels = null;
                    basePixels = null;
                }

                dirty = true;
            }

            if (view != null)
            {
                view.Size = new Vector2i(W, H);
            }

            var dx = W - DefaultW;
            foreach (var n in RailNames)
            {
                var c = root.GetChildById(n);
                if (c == null || c.ViewComponent == null)
                {
                    continue;
                }

                if (!railHome.ContainsKey(n))
                {
                    railHome[n] = c.ViewComponent.Position;
                }

                c.ViewComponent.Position = new Vector2i(railHome[n].x + dx, railHome[n].y);
            }

            Place("grpMapSurveyTog", 480 + dx, -24);
            Place("lblMapCursor", 20, -(28 + H));
            Place("lblMapStatus", 20, -(60 + H));
            var cur = root.GetChildById("lblMapCursor");
            if (cur != null && cur.ViewComponent != null)
            {
                cur.ViewComponent.Size = new Vector2i(W, 30);
            }

            var stat = root.GetChildById("lblMapStatus");
            if (stat != null && stat.ViewComponent != null)
            {
                stat.ViewComponent.Size = new Vector2i(W, 40);
            }
        }

        private void Place(string name, int x, int y)
        {
            var c = root.GetChildById(name);
            if (c != null && c.ViewComponent != null)
            {
                c.ViewComponent.Position = new Vector2i(x, y);
            }
        }

        private void EnsureTexture()
        {
            if (tex == null)
            {
                tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.MapSpike" };
                pixels = new Color32[W * H];
                view.Texture = tex;
            }
        }

        private void Paint()
        {
            if (side)
            {
                PaintSide();
                return;
            }

            var watch = Stopwatch.StartNew();
            repaintAt = Time.time;
            dirty = false;
            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            var db = me != null && me.ChunkObserver != null ? me.ChunkObserver.mapDatabase : null;
            EnsureTexture();
            var dark = new Color32(8, 14, 10, 255);
            var ox = cx - W * scale / 2f;
            var oz = cz - H * scale / 2f;
            var key = long.MinValue;
            ushort[] colours = null;
            var surveyed = false;
            for (var pz = 0; pz < H; pz++)
            {
                for (var px = 0; px < W; px++)
                {
                    int wx = Mathf.FloorToInt(ox + px * scale), wz = Mathf.FloorToInt(oz + pz * scale);
                    var k = WorldChunkCache.MakeChunkKey(wx >> 4, wz >> 4);
                    if (k != key)
                    {
                        key = k;
                        colours = db != null && db.Contains(k) ? db.GetMapColors(k) : null;
                        surveyed = colours != null && Survey.Has && !Survey.Hidden && Survey.Covered.Contains(((long)(wx >> 4) << 32) ^ (uint)(wz >> 4));
                    }

                    if (colours == null)
                    {
                        pixels[pz * W + px] = dark;
                        continue;
                    }

                    var c = Utils.FromColor5To32(colours[(wz & 15) * 16 + (wx & 15)]);
                    // the screen look: the colours pulled toward green, surveyed ground brighter
                    var g = (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f);
                    pixels[pz * W + px] = surveyed ? new Color32((byte)(g * 0.4f), (byte)Mathf.Min(255f, g * 0.9f + 50f), (byte)(g * 0.5f), 255) : new Color32((byte)(g * 0.35f), (byte)(g * 0.8f), (byte)(g * 0.45f), 255);
                }
            }

            Grid(ox, oz);
            SurveyPerf.Add(SurveyPerf.Part.Ground, watch.ElapsedTicks, true);
            if (basePixels == null)
            {
                basePixels = new Color32[pixels.Length];
            }

            Array.Copy(pixels, basePixels, pixels.Length);
            Compose();
            paintMs = watch.Elapsed.TotalMilliseconds;
        }

        /// <summary>The ground picture with the plans, routes, carriers and the line being placed drawn over it.</summary>
        private void Compose()
        {
            if (side)
            {
                ComposeSide();
                return;
            }

            overlay = false;
            if (tex == null || basePixels == null)
            {
                return;
            }

            var from = Stopwatch.GetTimestamp();
            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            Array.Copy(basePixels, pixels, pixels.Length);
            paintedOx = cx - W * scale / 2f;
            paintedOz = cz - H * scale / 2f;
            paintedScale = scale;
            Marks(world, me, paintedOx, paintedOz);
            tex.SetPixels32(pixels);
            tex.Apply(false);
            SurveyPerf.Add(SurveyPerf.Part.Overlay, from);
        }

        /// <summary>A line between two world points, drawn a pixel (or r more) thick.</summary>
        private void Line(float ax, float az, float bx, float bz, float ox, float oz, Color32 c, int r, bool dashed = false)
        {
            float x0 = (ax - ox) / scale, y0 = (az - oz) / scale, x1 = (bx - ox) / scale, y1 = (bz - oz) / scale;
            var steps = Mathf.Min(4000, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0))));
            for (var i = 0; i <= steps; i++)
            {
                var t = steps == 0 ? 0f : i / (float)steps;
                if (!dashed || (i / 2) % 2 == 0)
                {
                    Spot(Mathf.RoundToInt(Mathf.Lerp(x0, x1, t)), Mathf.RoundToInt(Mathf.Lerp(y0, y1, t)), c, r);
                }
            }
        }

        private void Spot(int x, int z, Color32 c, int r)
        {
            for (var i = -r; i <= r; i++)
            {
                for (var j = -r; j <= r; j++)
                {
                    int px = x + i, pz = z + j;
                    if (px >= 0 && pz >= 0 && px < W && pz < H)
                    {
                        pixels[pz * W + px] = c;
                    }
                }
            }
        }

        /// <summary>Faint grid lines at a spacing that suits the zoom (100, 500 or 1000 blocks).</summary>
        private void Grid(float ox, float oz)
        {
            var step = scale < 1.5f ? 100 : scale < 6f ? 500 : 1000;
            var line = new Color32(30, 90, 55, 255);
            for (var gx = Mathf.CeilToInt(ox / step) * step; gx < ox + W * scale; gx += step)
            {
                var px = Mathf.RoundToInt((gx - ox) / scale);
                if (px < 0 || px >= W)
                {
                    continue; // rounding can land on the picture's edge
                }

                for (var pz = 0; pz < H; pz++)
                {
                    pixels[pz * W + px] = line;
                }
            }

            for (var gz = Mathf.CeilToInt(oz / step) * step; gz < oz + H * scale; gz += step)
            {
                var pz = Mathf.RoundToInt((gz - oz) / scale);
                if (pz < 0 || pz >= H)
                {
                    continue;
                }

                for (var px = 0; px < W; px++)
                {
                    pixels[pz * W + px] = line;
                }
            }
        }

        /// <summary>The tunnels already dug (as on the game map): each alignment in its own colour, voided sections dashed and pale, a tick every 10 m and a bigger one every 50 m, and a green square on the first cell of each route.</summary>
        private void Tunnels(float ox, float oz)
        {
            var index = new Dictionary<string, int>();
            var perProject = new Dictionary<string, int>();
            foreach (var a in ProjectRecords.Alignments)
            {
                int n;
                perProject.TryGetValue(a.Project, out n);
                index[a.Id] = n;
                perProject[a.Project] = n + 1;
            }

            var pen = scale < 1f ? 1 : 0;
            float minX = ox - 8f, maxX = ox + W * scale + 8f, minZ = oz - 8f, maxZ = oz + H * scale + 8f;
            Func<Vector3i, bool> inView = c => c.x >= minX && c.x <= maxX && c.z >= minZ && c.z <= maxZ;
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var s in ProjectRecords.Sections)
                {
                    if (s.Void != (pass == 0))
                    {
                        continue;
                    }

                    int ci;
                    index.TryGetValue(s.Alignment, out ci);
                    var color = s.Void ? MapShared.VoidColor : MapShared.RouteTone(ci, MapShared.Palette[ci % MapShared.Palette.Length]);
                    var from = s.Start;
                    if (s.Points.Count == 0)
                    {
                        Line(from.x + 0.5f, from.z + 0.5f, s.End.x + 0.5f, s.End.z + 0.5f, ox, oz, color, pen); // recorded before the map: a straight guess
                        continue;
                    }

                    for (var k = 0; k < s.Points.Count; k++)
                    {
                        var to = s.Points[k];
                        if ((inView(from) || inView(to)) && (!s.Void || (k / 2) % 2 == 0))
                        {
                            Line(from.x + 0.5f, from.z + 0.5f, to.x + 0.5f, to.z + 0.5f, ox, oz, color, pen);
                        }

                        from = to;
                    }
                }
            }

            foreach (var s in ProjectRecords.Sections)
            {
                if (s.Void)
                {
                    continue;
                }

                for (var k = 0; k < s.Points.Count; k++)
                {
                    var chain = s.From + k + 1;
                    var p = s.Points[k];
                    if (!inView(p))
                    {
                        continue;
                    }

                    if (chain % 50 == 0 && scale <= 6f)
                    {
                        Dot(p.x + 0.5f, p.z + 0.5f, ox, oz, MapShared.TickColor, 2);
                    }
                    else if (chain % 10 == 0 && scale <= 1.5f)
                    {
                        Dot(p.x + 0.5f, p.z + 0.5f, ox, oz, MapShared.TickColor, 1);
                    }
                }
            }

            var seen = new HashSet<string>();
            foreach (var s in ProjectRecords.Sections)
            {
                if (!s.Void && s.From == 0 && seen.Add(s.Alignment))
                {
                    Dot(s.Start.x + 0.5f, s.Start.z + 0.5f, ox, oz, MapShared.StartColor, 3);
                }
            }
        }

        // the survey's dots on their own layer (alpha 0: nothing), so that only the chunks read since the last time are drawn again
        private Color32[] dots;
        private string dotsView;
        private int dotsSerial;

        /// <summary>
        /// The survey's under-ground dots (as on the game map): each column that holds something, in the colour of its strongest hazard, and of the ore the filter leaves on. Read from
        /// the store for the chunks in view only; zoomed out, one column stands for each pixel's square (the first in it that holds something). The layer is kept while the view and the
        /// survey stay as they are, and takes only what a flight has read since.
        /// </summary>
        private void SurveyDots(float ox, float oz)
        {
            var view = ox + "|" + oz + "|" + scale + "|" + Survey.OreFilter + "|" + Survey.Version + "|" + FieldbookCore.Palette.Mode;
            if (dots == null || dots.Length != pixels.Length)
            {
                dots = new Color32[pixels.Length];
                dotsView = null;
            }

            if (view != dotsView)
            {
                dotsView = view;
                dotsSerial = 0;
                Array.Clear(dots, 0, dots.Length);
            }

            if (dotsSerial != Survey.Hazards.Serial)
            {
                var step = Mathf.Clamp(Mathf.FloorToInt(scale), 1, 16);
                float x1 = ox + W * scale + 2f, z1 = oz + H * scale + 2f;
                foreach (var block in Survey.Hazards.Blocks)
                {
                    int left = block.Cx * 16, top = block.Cz * 16;
                    if (block.Changed <= dotsSerial || left + 16 < ox - 2f || left > x1 || top + 16 < oz - 2f || top > z1)
                    {
                        continue;
                    }

                    for (var bx = 0; bx < 16; bx += step)
                    {
                        for (var bz = 0; bz < 16; bz += step)
                        {
                            Dots(block, bx, bz, step, ox, oz);
                        }
                    }
                }

                dotsSerial = Survey.Hazards.Serial;
            }

            for (var i = 0; i < dots.Length; i++)
            {
                if (dots[i].a != 0)
                {
                    pixels[i] = dots[i];
                }
            }
        }

        private void Dots(SurveyStore.Block block, int bx, int bz, int step, float ox, float oz)
        {
            for (var x = bx; x < Mathf.Min(16, bx + step); x++)
            {
                for (var z = bz; z < Mathf.Min(16, bz + step); z++)
                {
                    var runs = block.Column(x * 16 + z);
                    Color32 hc;
                    if (runs.Count == 0 || !Survey.ColumnColor(runs, out hc))
                    {
                        continue;
                    }

                    hc.a = 255;
                    // the exact block square it covers (at least one pixel), so neighbours tile with no gaps at any zoom
                    int wx = block.Cx * 16 + x, wz = block.Cz * 16 + z;
                    int ax = Mathf.FloorToInt((wx - ox) / scale), ex = Mathf.Max(ax + 1, Mathf.FloorToInt((wx + step - ox) / scale));
                    int az = Mathf.FloorToInt((wz - oz) / scale), ez = Mathf.Max(az + 1, Mathf.FloorToInt((wz + step - oz) / scale));
                    for (var pz = Mathf.Max(az, 0); pz < ez && pz < H; pz++)
                    {
                        for (var px = Mathf.Max(ax, 0); px < ex && px < W; px++)
                        {
                            dots[pz * W + px] = hc;
                        }
                    }

                    if (step > 1)
                    {
                        return;
                    }
                }
            }
        }

        /// <summary>The small legend over the map's top left corner: what the plan colours, the routes, the survey's hazards and the ores mean. Empty text when there is nothing to explain.</summary>
        private string BuildLegend()
        {
            var s = new StringBuilder("[" + FieldbookCore.Palette.Tag(FieldbookCore.Tone.Good, "5ae66e") + "]START[-]  [" + FieldbookCore.Palette.Tag(FieldbookCore.Tone.Bad, "f0463c") + "]END[-]  [ffbe28]plan line[-]");
            if (RoutePreview.Alts.Count > 0 || RoutePreview.Has)
            {
                s.Append("\n[" + Hex(RoutePreview.ColorOf("Fastest")) + "]fastest[-]  [" + Hex(RoutePreview.ColorOf("Safest")) + "]safest[-]  [" + Hex(RoutePreview.ColorOf("Level")) + "]level[-]");
                if (RoutePreview.Alts.Exists(a => a.Name == "Richest"))
                {
                    s.Append("  [" + Hex(RoutePreview.ColorOf("Richest")) + "]richest[-]");
                }
            }

            var choosing = ProjectRecords.ActivePlan;
            if (RoadAlts.CountFor(choosing) > 1)
            {
                s.Append('\n');
                foreach (var a in RoadAlts.Alts)
                {
                    s.Append('[').Append(Hex(RoadAlts.ColorOf(a.Name))).Append(']').Append(a.Name.ToLowerInvariant()).Append("[-]  ");
                }
            }

            return s.Append(SurveyLegend()).ToString();
        }

        /// <summary>The survey's hazard kinds and ores in their colours, starting with a line break; empty when there is no survey shown.</summary>
        private string SurveyLegend()
        {
            var s = new StringBuilder();
            if (Survey.Has && !Survey.Hidden)
            {
                s.Append('\n');
                foreach (var k in new[] { HazardKind.Void, HazardKind.Structure, HazardKind.Water })
                {
                    if (k == HazardKind.Water && Survey.Tier < 2)
                    {
                        continue;
                    }

                    var c = Survey.ColorOf(k);
                    s.Append('[').Append(Survey.KindShown(k) ? c.r.ToString("x2") + c.g.ToString("x2") + c.b.ToString("x2") : "606060").Append(']').Append(Survey.Name(k).ToLowerInvariant()).Append("[-]  ");
                }

                if (Survey.Tier >= 2)
                {
                    var first = true;
                    for (var i = 0; i < Survey.OreNames.Length; i++)
                    {
                        if (Survey.OreCounts[i] <= 0)
                        {
                            continue;
                        }

                        s.Append(first ? "\n" : "  ");
                        first = false;
                        var oc = Survey.OreColor(i);
                        var on = Survey.OreFilter < 0 || Survey.OreFilter == i;
                        s.Append('[').Append(on ? oc.r.ToString("x2") + oc.g.ToString("x2") + oc.b.ToString("x2") : "606060").Append(']').Append(Survey.OreFilter == i ? "> " : "").Append(Survey.OreNames[i]).Append("[-]");
                    }
                }
            }

            return s.ToString();
        }

        /// <summary>A survey flight on the map: its path (null: the survey's one path), covered parts green, and a dot where it is reading.</summary>
        private void FlightPath(ISurveyArea path, double at, bool passedIsDone, float ox, float oz)
        {
            var length = path != null ? path.PathLength : Survey.PathLength;
            var done = new Color32(120, 255, 160, 255);
            var todo = new Color32(70, 120, 160, 255);
            double px0 = 0, pz0 = 0;
            for (double a = 0; a < length + 16; a += 16)
            {
                double px1, pz1;
                if (path != null)
                {
                    path.PathPoint(a, out px1, out pz1);
                }
                else
                {
                    Survey.PathPoint(a, out px1, out pz1);
                }

                if (a > 0)
                {
                    var over = passedIsDone && a <= at || Survey.IsCovered((int)px1, (int)pz1);
                    Line((float)px0, (float)pz0, (float)px1, (float)pz1, ox, oz, over ? done : todo, 0);
                }

                px0 = px1;
                pz0 = pz1;
            }

            double fx, fz;
            if (path != null)
            {
                path.PathPoint(at, out fx, out fz);
            }
            else
            {
                Survey.PathPoint(at, out fx, out fz);
            }

            Dot((float)fx, (float)fz, ox, oz, new Color32(255, 255, 255, 255), 5);
            Dot((float)fx, (float)fz, ox, oz, new Color32(60, 160, 255, 255), 3);
        }

        private void Marks(World world, EntityPlayer me, float ox, float oz)
        {
            if (!Survey.Hidden)
            {
                SurveyDots(ox, oz);
            }

            Tunnels(ox, oz);
            // manhole shafts: a line from the tunnel to the shaft and a teal ring where it is
            foreach (var sh in ProjectRecords.Shafts)
            {
                if (sh.Void)
                {
                    continue;
                }

                var teal = new Color32(70, 210, 200, 255);
                Line(sh.Tunnel.x + 0.5f, sh.Tunnel.z + 0.5f, sh.Centre.x + 0.5f, sh.Centre.z + 0.5f, ox, oz, teal, 0);
                Dot(sh.Centre.x + 0.5f, sh.Centre.z + 0.5f, ox, oz, teal, 3);
                Dot(sh.Centre.x + 0.5f, sh.Centre.z + 0.5f, ox, oz, new Color32(18, 16, 14, 255), 1);
            }

            // a plan's guide: its legs as lines through their vias (dashed amber, solid once built; the current leg of the chosen plan brightest), the points START green, END red and
            // the ones between yellow, each with a dark centre (the active plan is the bigger one), vias small and pale
            var active = ProjectRecords.ActivePlan;
            foreach (var p in ProjectRecords.Plans)
            {
                for (var li = 0; li < p.Chain.Legs.Count; li++)
                {
                    var leg = p.Chain.Legs[li];
                    if (leg.Mode == ChainLeg.Runway && !leg.IsBuilt) // an open runway plan is drawn as its outline instead
                    {
                        continue;
                    }

                    var guide = p != active ? new Color32(150, 112, 30, 255) : li == p.CurrentLegIndex ? new Color32(255, 190, 40, 255) : new Color32(205, 150, 35, 255);
                    var road = leg.Mode == ChainLeg.Road;
                    if (road && leg.IsBuilt)
                    {
                        guide = new Color32(185, 175, 145, 255);
                    }
                    else if (road && p == active && RoadAlts.CountFor(p) > 1)
                    {
                        guide = RoadAlts.ColorOf(RoadAlts.Alts[RoadAlts.Active].Name); // while choosing: the colour of the route on show
                    }

                    var pts = p.Chain.Anchors(li);
                    for (var k = 1; k < pts.Count; k++)
                    {
                        Line(pts[k - 1].X + 0.5f, pts[k - 1].Z + 0.5f, pts[k].X + 0.5f, pts[k].Z + 0.5f, ox, oz, guide, 0, !leg.IsBuilt && !road); // a road's line bends every few blocks: dashes would break it up
                    }
                }
            }

            foreach (var p in ProjectRecords.Plans)
            {
                var r = p == active ? 5 : 4;
                if (p.IsArea)
                {
                    // a survey area: its outline, the way it is flown is drawn with the survey
                    var edge = p == active ? new Color32(200, 150, 240, 255) : new Color32(130, 100, 170, 255);
                    var corners = p.Outline;
                    for (var k = 0; k < corners.Count; k++)
                    {
                        var b = corners[(k + 1) % corners.Count];
                        Line(corners[k].x + 0.5f, corners[k].z + 0.5f, b.x + 0.5f, b.z + 0.5f, ox, oz, edge, 0);
                        Dot(corners[k].x + 0.5f, corners[k].z + 0.5f, ox, oz, edge, p == active ? 4 : 3);
                    }

                    continue;
                }

                var nodeList = p.Chain.Nodes;
                for (var ni = 0; ni < nodeList.Count; ni++)
                {
                    var n = nodeList[ni];
                    var rim = ni == 0 ? MapShared.Toned(FieldbookCore.Tone.Good, new Color32(90, 230, 110, 255)) : ni == nodeList.Count - 1 ? MapShared.Toned(FieldbookCore.Tone.Bad, new Color32(240, 70, 60, 255)) : new Color32(250, 215, 60, 255);
                    if (n.Radius > 0 && nodeList.Count == 1)
                    {
                        // a site: the disc its survey is about, round its point
                        var ring = new Color32(255, 170, 60, 255);
                        for (var k = 0; k < 48; k++)
                        {
                            var a0 = k * Mathf.PI * 2f / 48f;
                            var a1 = (k + 1) * Mathf.PI * 2f / 48f;
                            Line(n.At.X + 0.5f + n.Radius * Mathf.Cos(a0), n.At.Z + 0.5f + n.Radius * Mathf.Sin(a0), n.At.X + 0.5f + n.Radius * Mathf.Cos(a1), n.At.Z + 0.5f + n.Radius * Mathf.Sin(a1), ox, oz, ring, 0, true);
                        }

                        rim = ring;
                    }

                    Dot(n.At.X + 0.5f, n.At.Z + 0.5f, ox, oz, rim, r);
                    Dot(n.At.X + 0.5f, n.At.Z + 0.5f, ox, oz, new Color32(18, 16, 14, 255), r - 3);
                }

                foreach (var leg in p.Chain.Legs)
                {
                    foreach (var v in leg.Vias)
                    {
                        if (v.Pinned)
                        {
                            Dot(v.X + 0.5f, v.Z + 0.5f, ox, oz, new Color32(255, 150, 30, 255), 4);
                            Dot(v.X + 0.5f, v.Z + 0.5f, ox, oz, new Color32(18, 16, 14, 255), 2);
                        }
                        else if (leg.Mode != ChainLeg.Road) // a road has one at every bend: a string of beads over its own line
                        {
                            Dot(v.X + 0.5f, v.Z + 0.5f, ox, oz, new Color32(235, 225, 190, 255), 2);
                        }
                    }
                }
            }

            // the other routes worked out for a road, thin and dashed: the one on show is the plan's own line
            var altPlan = ProjectRecords.ActivePlan;
            if (altPlan != null && RoadAlts.CountFor(altPlan) > 1)
            {
                for (var ai = 0; ai < RoadAlts.Alts.Count; ai++)
                {
                    if (ai == RoadAlts.Active)
                    {
                        continue;
                    }

                    var other = RoadAlts.Alts[ai];
                    var faint = RoadAlts.ColorOf(other.Name);
                    var run = 0f; // pixels drawn along the line so far: the dashes are even however close its points are
                    for (var k = 1; k < other.Shown.Count; k++)
                    {
                        float ax = (float)other.Shown[k - 1].X + 0.5f, az = (float)other.Shown[k - 1].Z + 0.5f;
                        float bx = (float)other.Shown[k].X + 0.5f, bz = (float)other.Shown[k].Z + 0.5f;
                        var len = Mathf.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az)) / scale;
                        var steps = Mathf.Min(4000, Mathf.CeilToInt(len));
                        for (var i = 1; i <= steps; i++)
                        {
                            var t = i / (float)steps;
                            if ((run + len * t) % 10f < 5f)
                            {
                                Dot(Mathf.Lerp(ax, bx, t), Mathf.Lerp(az, bz, t), ox, oz, faint, 0);
                            }
                        }

                        run += len;
                    }
                }
            }

            // the survey region (as on the game map): its blue outline, and during a flight the lanes, read so far bright and to come dim, with where the survey is now
            var boxPlan = Survey.Has || SurveyFlight.Flying ? ProjectRecords.Plans.Find(p => p.Id == Survey.PlanId && p.Surveyable) : null;
            var stationPlan = !SurveyFlight.Enabled ? ProjectRecords.ActivePlan : null;
            if (boxPlan == null && stationPlan != null && stationPlan.Surveyable)
            {
                boxPlan = stationPlan; // from the ground the region is shown too, before anything is read
            }
            if (boxPlan != null)
            {
                var xs = new double[4];
                var zs = new double[4];
                Survey.AreaOf(boxPlan).Corners(xs, zs);
                var edge = new Color32(120, 200, 255, 255);
                for (var k = 0; k < 4; k++)
                {
                    Line((float)xs[k], (float)zs[k], (float)xs[(k + 1) % 4], (float)zs[(k + 1) % 4], ox, oz, edge, 0);
                }

                if (SurveySwarm.Active)
                {
                    foreach (var piece in SurveySwarm.Paths()) // each drone of a swarm has its own path and dot
                    {
                        FlightPath(piece.Key, piece.Value, false, ox, oz);
                    }
                }
                else if (SurveyFlight.Flying)
                {
                    FlightPath(null, SurveyFlight.Along, true, ox, oz);
                }
            }

            // reading from the ground: a dashed circle of the station radius at each station spot along the plan line, so the overlap of neighbouring discs can be seen
            if (stationPlan != null && stationPlan.HasEnd)
            {
                var spots = GateMath.StationSpots(stationPlan.Start.x + 0.5f, stationPlan.Start.z + 0.5f, stationPlan.End.x + 0.5f, stationPlan.End.z + 0.5f, SurveyStations.Spacing);
                var circle = new Color32(170, 90, 230, 255);
                var doneGreen = new Color32(120, 255, 160, 255); // as the flown survey's covered lanes
                var wipe = new Color32(255, 190, 40, 255);
                var rad = SurveyStations.Radius;
                var near = Mathf.Max(SurveyStations.Spacing * 0.5f, 4f);
                var csteps = Mathf.Max(48, Mathf.RoundToInt(2f * Mathf.PI * rad / scale));
                foreach (var sp in spots)
                {
                    // a spot is done when a disc was read near it; it is reading when a station near it is mid-read (the circle fills clockwise from the top)
                    var isDone = false;
                    foreach (var rd in Survey.Reads)
                    {
                        if ((rd.X - sp.X) * (rd.X - sp.X) + (rd.Z - sp.Z) * (rd.Z - sp.Z) <= near * near)
                        {
                            isDone = true;
                            break;
                        }
                    }

                    var progress = -1f;
                    foreach (var st in SurveyStations.List)
                    {
                        if (st.Reading && (st.Pos.x - sp.X) * (st.Pos.x - sp.X) + (st.Pos.z - sp.Z) * (st.Pos.z - sp.Z) <= near * near)
                        {
                            progress = Mathf.Clamp01(1f - (st.ReadyAt - Time.time) / st.Seconds);
                        }
                    }

                    for (var k = 0; k < csteps; k++)
                    {
                        var f = (float)k / csteps;
                        var swept = progress >= 0f && f < progress;
                        if (!isDone && !swept && (k * 24 / csteps) % 2 != 0)
                        {
                            continue; // 12 dashes round
                        }

                        var a = 2f * Mathf.PI * (0.25f - f); // from the top, clockwise on the map (north is up)
                        Dot(sp.X + Mathf.Cos(a) * rad, sp.Z + Mathf.Sin(a) * rad, ox, oz, isDone ? doneGreen : swept ? wipe : circle, isDone || swept ? 1 : 0);
                    }

                    Dot(sp.X, sp.Z, ox, oz, isDone ? doneGreen : progress >= 0f ? wipe : circle, 1);
                }
            }

            // the dry run (as on the game map): the other proposals fainter and dashed, each in its own colour, under the chosen one or the carrier's queue,
            // dashed four cells on and four off, with a white square with a dark centre where each task ends, a mark where it starts and a pink one where it would end
            if (RoutePreview.Has)
            {
                for (var ai = 0; ai < RoutePreview.Alts.Count; ai++)
                {
                    if (ai == RoutePreview.Active)
                    {
                        continue;
                    }

                    var other = RoutePreview.Alts[ai];
                    var faint = RoutePreview.ColorOf(other.Name);
                    faint.a = 150;
                    var from = other.Start;
                    var oat = 0;
                    foreach (var c in other.Cells)
                    {
                        if ((oat++ / 2) % 3 == 0)
                        {
                            Line(from.x + 0.5f, from.z + 0.5f, c.x + 0.5f, c.z + 0.5f, ox, oz, faint, 1);
                        }

                        from = c;
                    }

                    if (other.Cells.Count > 0)
                    {
                        Dot(from.x + 0.5f, from.z + 0.5f, ox, oz, faint, 2);
                    }
                }

                var ghost = RoutePreview.Proposal ? RoutePreview.ColorOf(RoutePreview.ActiveName) : new Color32(120, 230, 255, 255);
                var last = RoutePreview.Start;
                for (var pass = 0; pass < 2; pass++)
                {
                    // thick, with a dark edge under the colour so it reads on the green map: the edge pass first, then the colour over it
                    last = RoutePreview.Start;
                    var at = 0;
                    foreach (var c in RoutePreview.Cells)
                    {
                        if ((at++ / 4) % 2 == 0)
                        {
                            Line(last.x + 0.5f, last.z + 0.5f, c.x + 0.5f, c.z + 0.5f, ox, oz, pass == 0 ? new Color32(8, 14, 10, 255) : ghost, pass == 0 ? 2 : 1);
                        }

                        last = c;
                    }
                }

                foreach (var n in RoutePreview.Nodes)
                {
                    Dot(n.Cell.x + 0.5f, n.Cell.z + 0.5f, ox, oz, new Color32(255, 255, 255, 255), 4);
                    Dot(n.Cell.x + 0.5f, n.Cell.z + 0.5f, ox, oz, new Color32(18, 16, 14, 255), 2);
                }

                Dot(RoutePreview.Start.x + 0.5f, RoutePreview.Start.z + 0.5f, ox, oz, ghost, 4);
                Dot(last.x + 0.5f, last.z + 0.5f, ox, oz, new Color32(255, 120, 120, 255), 4);
            }

            if (placing == 2 && placePlan != null)
            {
                Line(placePlan.Start.x + 0.5f, placePlan.Start.z + 0.5f, placeAt.x + 0.5f, placeAt.z + 0.5f, ox, oz, new Color32(255, 255, 255, 255), 0);
                Dot(placeAt.x + 0.5f, placeAt.z + 0.5f, ox, oz, new Color32(255, 255, 255, 255), 3);
                Dot(placePlan.Start.x + 0.5f, placePlan.Start.z + 0.5f, ox, oz, new Color32(255, 240, 120, 255), 4);
            }

            if (placing == 7 || placing == 8)
            {
                var preview = new List<Vector3i>();
                if (placing == 8 && placePlan != null)
                {
                    preview = placePlan.Outline;
                    if (placeVia >= 0 && placeVia < preview.Count)
                    {
                        preview[placeVia] = placeAt;
                    }
                }
                else if (areaBox && areaPoints.Count > 0)
                {
                    preview = BoxOf(areaPoints[0], placeAt);
                }
                else
                {
                    preview.AddRange(areaPoints);
                    preview.Add(placeAt);
                }

                var white = new Color32(255, 255, 255, 255);
                for (var k = 0; k < preview.Count; k++)
                {
                    var b = preview[(k + 1) % preview.Count];
                    Line(preview[k].x + 0.5f, preview[k].z + 0.5f, b.x + 0.5f, b.z + 0.5f, ox, oz, white, 0, placing == 7 && !areaBox && k == preview.Count - 1);
                    Dot(preview[k].x + 0.5f, preview[k].z + 0.5f, ox, oz, k == 0 && placing == 7 ? new Color32(255, 240, 120, 255) : white, k == 0 && placing == 7 ? 4 : 3);
                }
            }

            if (placing == 5 && placePlan != null)
            {
                var white = new Color32(255, 255, 255, 255);
                Line(placePlan.Chain.Last.At.X + 0.5f, placePlan.Chain.Last.At.Z + 0.5f, placeAt.x + 0.5f, placeAt.z + 0.5f, ox, oz, white, 0);
                Dot(placeAt.x + 0.5f, placeAt.z + 0.5f, ox, oz, white, 3);
            }

            if (placing == 6 && placePlan != null && placeLeg < placePlan.Chain.Legs.Count)
            {
                var white = new Color32(255, 255, 255, 255);
                var anchors = placePlan.Chain.Anchors(placeLeg);
                var before = anchors[placeVia];     // the anchor before this via (the From node is anchor 0)
                var after = anchors[placeVia + 2];
                Line(before.X + 0.5f, before.Z + 0.5f, placeAt.x + 0.5f, placeAt.z + 0.5f, ox, oz, white, 0);
                Line(placeAt.x + 0.5f, placeAt.z + 0.5f, after.X + 0.5f, after.Z + 0.5f, ox, oz, white, 0);
                Dot(placeAt.x + 0.5f, placeAt.z + 0.5f, ox, oz, white, 3);
            }

            if (placing == 2 && placePlan != null && placePlan.IsRunway)
            {
                // the strip being placed: its outline from the first click to the cursor, at the real width
                float sx = placePlan.Start.x + 0.5f, sz = placePlan.Start.z + 0.5f, ex = placeAt.x + 0.5f, ez = placeAt.z + 0.5f;
                var len = Mathf.Sqrt((ex - sx) * (ex - sx) + (ez - sz) * (ez - sz));
                var ok = len >= 30f && len <= LayoutMath.MaxLength;
                var edge = ok ? new Color32(255, 255, 255, 255) : new Color32(255, 110, 110, 255);
                if (len > 0.1f)
                {
                    float ux = (ex - sx) / len, uz = (ez - sz) / len, hw = Runway.DefaultWidth / 2f;
                    float lx = uz * hw, lz = -ux * hw;
                    Line(sx + lx, sz + lz, ex + lx, ez + lz, ox, oz, edge, 0);
                    Line(sx - lx, sz - lz, ex - lx, ez - lz, ox, oz, edge, 0);
                    Line(sx + lx, sz + lz, sx - lx, sz - lz, ox, oz, edge, 0);
                    Line(ex + lx, ez + lz, ex - lx, ez - lz, ox, oz, edge, 0);
                    Line(sx, sz, ex, ez, ox, oz, edge, 0);

                    // the falloff: the outer outline, where the ground has blended back (dim)
                    float fo = RunwayMath.Margin + RunwayMath.FalloffWidth, fw = hw + fo;
                    float flx = uz * fw, flz = -ux * fw;
                    var outer = new Color32(120, 120, 130, 255);
                    Line(sx - ux * fo + flx, sz - uz * fo + flz, ex + ux * fo + flx, ez + uz * fo + flz, ox, oz, outer, 0);
                    Line(sx - ux * fo - flx, sz - uz * fo - flz, ex + ux * fo - flx, ez + uz * fo - flz, ox, oz, outer, 0);
                    Line(sx - ux * fo + flx, sz - uz * fo + flz, sx - ux * fo - flx, sz - uz * fo - flz, ox, oz, outer, 0);
                    Line(ex + ux * fo + flx, ez + uz * fo + flz, ex + ux * fo - flx, ez + uz * fo - flz, ox, oz, outer, 0);
                }

                Dot(sx, sz, ox, oz, new Color32(255, 240, 120, 255), 4);
                Dot(ex, ez, ox, oz, edge, 3);
            }

            if ((placing == 2 || placing == 3 || placing == 4) && placePlan != null && placePlan.IsRunway)
            {
                var from = placing == 3 ? placeAt : placePlan.Start;
                var to = placing == 3 ? placePlan.End : placing == 4 ? placeAt : placeAt;
                var pw = placePlan.Width > 0f ? placePlan.Width : Runway.DefaultWidth;
                DrawSite(RunwaySite.Placing(from.x + 0.5f, from.z + 0.5f, to.x + 0.5f, to.z + 0.5f, pw), ox, oz);
            }

            foreach (var e in world.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v != null && CarrierInfo.IsCarrier(v))
                {
                    Dot(v.position.x, v.position.z, ox, oz, new Color32(80, 220, 255, 255), 4);
                }
            }

            foreach (var dg in ShaftDiggers.List)
            {
                // a shaft digger: an orange square with a dark centre (the carrier is a cyan square)
                Dot(dg.Pos.x + 0.5f, dg.Pos.z + 0.5f, ox, oz, new Color32(255, 150, 30, 255), 4);
                Dot(dg.Pos.x + 0.5f, dg.Pos.z + 0.5f, ox, oz, new Color32(40, 25, 10, 255), 2);
            }

            // a ring for each disc read into the survey on show (kept in the survey file, so it is there after a reload and where no station stands now)
            foreach (var rd in Survey.Reads)
            {
                var steps = Mathf.Max(24, Mathf.RoundToInt(2f * Mathf.PI * rd.Radius / scale));
                for (var k = 0; k < steps; k++)
                {
                    var a = 2f * Mathf.PI * k / steps;
                    Dot(rd.X + 0.5f + Mathf.Cos(a) * rd.Radius, rd.Z + 0.5f + Mathf.Sin(a) * rd.Radius, ox, oz, new Color32(120, 255, 160, 255), 1);
                }
            }

            // a buried cache the placement bonus found: a gold square with a dark centre and a cross through it
            foreach (var c in Survey.Caches)
            {
                var gold = new Color32(255, 215, 60, 255);
                Dot(c.x + 0.5f, c.z + 0.5f, ox, oz, gold, 3);
                Dot(c.x + 0.5f, c.z + 0.5f, ox, oz, new Color32(40, 30, 5, 255), 1);
                Line(c.x + 0.5f - 7f * scale, c.z + 0.5f, c.x + 0.5f + 7f * scale, c.z + 0.5f, ox, oz, gold, 0);
                Line(c.x + 0.5f, c.z + 0.5f - 7f * scale, c.x + 0.5f, c.z + 0.5f + 7f * scale, ox, oz, gold, 0);
            }

            foreach (var st in SurveyStations.List)
            {
                // a survey station: a violet square with a dark centre (brighter while it reads)
                var violet = st.Reading ? new Color32(255, 120, 255, 255) : new Color32(170, 90, 230, 255);
                Dot(st.Pos.x + 0.5f, st.Pos.z + 0.5f, ox, oz, violet, 4);
                Dot(st.Pos.x + 0.5f, st.Pos.z + 0.5f, ox, oz, new Color32(30, 15, 40, 255), 2);
            }

            DrawLayouts(ox, oz);
            DrawRunwaySites(ox, oz);

            // a runway: the paved strip in grey (green for the home airport), a bright dot at its start end
            foreach (var rw in Runway.List())
            {
                DrawSite(RunwaySite.Check(rw), ox, oz);
            }

            foreach (var rw in Runway.List())
            {
                var rr = rw.Heading * Mathf.Deg2Rad;
                float ax = Mathf.Sin(rr), az = Mathf.Cos(rr);
                var paint = rw.Home ? new Color32(110, 220, 130, 255) : new Color32(190, 190, 200, 255);
                var step = Mathf.Max(scale, 1f);
                for (var off = -rw.Width / 2f; off <= rw.Width / 2f + 0.01f; off += step)
                {
                    float px = rw.X + az * off, pz = rw.Z - ax * off;
                    Line(px, pz, px + ax * rw.Length, pz + az * rw.Length, ox, oz, paint, 0);
                }

                Dot(rw.X, rw.Z, ox, oz, new Color32(255, 255, 255, 255), 2);
            }

            var vm = VehicleManager.Instance;
            if (vm != null)
            {
                foreach (var u in vm.vehiclesUnloaded)
                {
                    EntityClass ec;
                    if (EntityClass.list.TryGetValue(u.entityClass, out ec) && ec.entityClassName == CarrierInfo.EntityName)
                    {
                        Dot(u.pos.x, u.pos.z, ox, oz, new Color32(40, 120, 150, 255), 4);
                    }
                }
            }

            if (me != null)
            {
                var local = me as EntityPlayerLocal;
                var picked = local != null ? Fleet.Drone(local) : null;
                var yellow = new Color32(255, 220, 40, 255);
                var dim = new Color32(130, 115, 30, 255);
                if (local != null)
                {
                    // every drone of the player's: a yellow square with a dark centre and a cross through it (the player is the red arrow); the picked one is full size
                    foreach (var f in Fleet.List(local))
                    {
                        var d = f.Entity as EntityDrone;
                        if (d != null && !RemoteDrone.Flies(d.entityId))
                        {
                            DroneIcon(d.position.x, d.position.z, ox, oz, yellow, d == picked ? 6 : 4);
                        }
                    }

                    // on a server: the drones it is flying for us, loaded here or not
                    foreach (var flown in RemoteDrone.Flown())
                    {
                        DroneIcon(flown.Value.x, flown.Value.z, ox, oz, yellow, picked != null && picked.entityId == flown.Key ? 6 : 4);
                    }

                    // not loaded: the same icon, dim, at its last known position
                    foreach (var gone in DroneLane.UnloadedAll(local))
                    {
                        DroneIcon(gone.pos.x, gone.pos.z, ox, oz, dim, 6);
                    }
                }
            }
        }

        /// <summary>Every frame: the player's arrow follows them and turns with them, without repainting the picture. Hidden in the side view and off the picture.</summary>
        private void PlaceMe()
        {
            if (meArrow == null || meArrow.UiTransform == null)
            {
                return;
            }

            var me = GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
            float x = 0f, y = 0f;
            if (me != null)
            {
                x = (me.position.x - paintedOx) / paintedScale;
                y = (me.position.z - paintedOz) / paintedScale;
            }

            var shown = me != null && !side && view != null && x >= 0f && y >= 0f && x <= W && y <= H;
            meArrow.IsVisible = shown;
            if (!shown)
            {
                return;
            }

            // the picture's own top left is where the view sits; texture rows count up from the bottom
            var home = view.Position;
            meArrow.Position = new Vector2i(home.x + Mathf.RoundToInt(x), home.y - H + Mathf.RoundToInt(y));
            Color colour = MapShared.Toned(FieldbookCore.Tone.Bad, new Color32(255, 60, 60, 255));
            if (meArrow.Color != colour)
            {
                meArrow.Color = colour;
            }

            // as the game's map does: the heading of what they ride, else their own
            var heading = me.AttachedToEntity != null ? me.AttachedToEntity.rotation.y : me.rotation.y;
            meArrow.UiTransform.localEulerAngles = new Vector3(0f, 0f, -heading);
        }

        private void DroneIcon(float wx, float wz, float ox, float oz, Color32 c, int r)
        {
            Dot(wx, wz, ox, oz, c, r);
            Dot(wx, wz, ox, oz, new Color32(20, 20, 20, 255), r / 2);
            Line(wx - 9f * scale, wz, wx + 9f * scale, wz, ox, oz, c, 0);
            Line(wx, wz - 9f * scale, wx, wz + 9f * scale, ox, oz, c, 0);
        }

        private void Dot(float wx, float wz, float ox, float oz, Color32 c, int r)
        {
            int x = Mathf.RoundToInt((wx - ox) / scale), z = Mathf.RoundToInt((wz - oz) / scale);
            for (var i = -r; i <= r; i++)
            {
                for (var j = -r; j <= r; j++)
                {
                    int px = x + i, pz = z + j;
                    if (px >= 0 && pz >= 0 && px < W && pz < H)
                    {
                        pixels[pz * W + px] = c;
                    }
                }
            }
        }

        /// <summary>The live read-out while placing or moving a runway's end: length, heading and how far outside 30 to 1000 m it is.</summary>
        private static string RunwayReadout(Vector3i start, Vector3i end, float width = 0f)
        {
            float h, l;
            LayoutMath.Geometry(start.x + 0.5f, start.z + 0.5f, end.x + 0.5f, end.z + 0.5f, out h, out l);
            var lp = LayoutMath.LengthProblem(l);
            var site = RunwaySite.Placing(start.x + 0.5f, start.z + 0.5f, end.x + 0.5f, end.z + 0.5f, width > 0f ? width : Runway.DefaultWidth);
            return "Runway " + l.ToString("0") + " m, heading " + h.ToString("0") + (lp != null ? " (" + lp + ")" : "") + ". " + (site.Problem ?? "Nothing in the way.") + " " + site.CoverageText;
        }

        private static readonly Color32 LayoutColour = new Color32(255, 190, 60, 255);

        /// <summary>One edge of a layout's outline: solid where the ground under it has been read, dashed where not.</summary>
        private void LayoutEdge(Plan plan, float ax, float az, float bx, float bz, float ox, float oz)
        {
            var len = Mathf.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
            if (len < 0.1f)
            {
                return;
            }

            float ux = (bx - ax) / len, uz = (bz - az) / len;
            for (var d = 0f; d < len; d += 4f)
            {
                var end = Mathf.Min(d + 4f, len);
                var mid = (d + end) / 2f;
                int gx = LayoutMath.CellOf(ax + ux * mid), gz = LayoutMath.CellOf(az + uz * mid);
                // while the build waits for the ground, the outline fills in blue as the site loads; otherwise solid where the ground has been read
                var building = RunwayLayouts.Building(plan);
                var read = building ? RunwayLayouts.CellLoaded(gx, gz) : RunwayLayouts.CellRead(plan, gx, gz);
                var stop = read ? end : Mathf.Min(d + 2f, len);
                Line(ax + ux * d, az + uz * d, ax + ux * stop, az + uz * stop, ox, oz, building && read ? new Color32(80, 200, 255, 255) : LayoutColour, 0);
            }
        }

        private static string Hex(Color32 c)
        {
            return c.r.ToString("x2") + c.g.ToString("x2") + c.b.ToString("x2");
        }

        /// <summary>The "bad" red of the map pins and blocked zones; the colour blind palette swaps it.</summary>
        private static Color32 BadColour
        {
            get
            {
                if (!FieldbookCore.Palette.Active)
                {
                    return new Color32(235, 60, 50, 255);
                }

                var c = FieldbookCore.Palette.Rgb(FieldbookCore.Tone.Bad, FieldbookCore.Palette.Mode);
                return new Color32((byte)c[0], (byte)c[1], (byte)c[2], 255);
            }
        }

        private static Color32 SiteBlocked { get { return FieldbookCore.Palette.Active ? BadColour : new Color32(255, 70, 70, 255); } }
        private static readonly Color32 SiteYellow = new Color32(255, 225, 0, 255);

        private static Color32 ZoneColour(SiteMath.Zone z)
        {
            switch (z)
            {
                case SiteMath.Zone.Strip: return new Color32(255, 255, 255, 255);
                case SiteMath.Zone.Left:
                case SiteMath.Zone.Right: return new Color32(120, 170, 235, 255);
                default: return new Color32(90, 205, 200, 255);
            }
        }

        /// <summary>The five zones of a runway site (the runway box, a box each side, a fan past each end): each outline is its zone's colour, red when something that cannot be cleared stands in it, dashed where nothing has been seen of the ground yet. Then a yellow exclamation mark on each blocking thing.</summary>
        private void DrawSite(RunwaySite.Report rep, float ox, float oz)
        {
            foreach (var zone in SiteMath.All)
            {
                var pts = SiteMath.Outline(rep.Frame, zone);
                var colour = rep.IsBlocked(zone) ? SiteBlocked : ZoneColour(zone);
                var weight = rep.IsBlocked(zone) ? 1 : 0;
                for (var i = 0; i < pts.Count; i++)
                {
                    var a = pts[i];
                    var b = pts[(i + 1) % pts.Count];
                    float dx = b[0] - a[0], dz = b[1] - a[1];
                    var len = Mathf.Sqrt(dx * dx + dz * dz);
                    var step = Mathf.Max(6f, len / 40f);
                    for (var d = 0f; d < len; d += step)
                    {
                        var e = Mathf.Min(d + step, len);
                        var mid = (d + e) / 2f;
                        var open = rep.Unchecked.Contains(SiteMath.ChunkKey(a[0] + dx / len * mid, a[1] + dz / len * mid));
                        Line(a[0] + dx / len * d, a[1] + dz / len * d, a[0] + dx / len * e, a[1] + dz / len * e, ox, oz, colour, weight, open);
                    }
                }
            }

            foreach (var b in rep.Blockers)
            {
                Blocker(b.X, b.Z, ox, oz);
            }
        }

        /// <summary>A yellow square with a dark exclamation mark: something standing where the runway cannot be built.</summary>
        private void Blocker(float wx, float wz, float ox, float oz)
        {
            Dot(wx, wz, ox, oz, SiteYellow, 5);
            var dark = new Color32(30, 24, 0, 255);
            for (var k = 0; k < 4; k++)
            {
                Dot(wx, wz + (k - 0.5f) * scale, ox, oz, dark, 0);
            }

            Dot(wx, wz - 3f * scale, ox, oz, dark, 0);
        }

        private void DrawLayouts(float ox, float oz)
        {
            foreach (var lo in RunwayLayouts.List())
            {
                if (!(placing >= 3 && placePlan != null && placePlan.Id == lo.Plan.Id))
                {
                    DrawSite(RunwaySite.Check(lo.X0, lo.Z0, lo.X1, lo.Z1, lo.Width, 1.5f), ox, oz);
                }

                var r = lo.Heading * Mathf.Deg2Rad;
                float hw = lo.Width / 2f, rx = Mathf.Cos(r) * hw, rz = -Mathf.Sin(r) * hw;
                float ax = lo.X0 - rx, az = lo.Z0 - rz, bx = lo.X0 + rx, bz = lo.Z0 + rz, cx = lo.X1 + rx, cz = lo.Z1 + rz, dx = lo.X1 - rx, dz = lo.Z1 - rz;
                LayoutEdge(lo.Plan, ax, az, dx, dz, ox, oz);
                LayoutEdge(lo.Plan, bx, bz, cx, cz, ox, oz);
                LayoutEdge(lo.Plan, ax, az, bx, bz, ox, oz);
                LayoutEdge(lo.Plan, dx, dz, cx, cz, ox, oz);
                foreach (var spot in RunwayLayouts.SpotsOf(lo.Plan))
                {
                    // a survey spot on the centre line: a ring until it has been stood in, a green dot after
                    if (spot.Value)
                    {
                        Dot(spot.Key.x, spot.Key.y, ox, oz, new Color32(90, 230, 110, 255), 2);
                    }
                    else
                    {
                        Dot(spot.Key.x, spot.Key.y, ox, oz, LayoutColour, 3);
                        Dot(spot.Key.x, spot.Key.y, ox, oz, new Color32(18, 16, 14, 255), 1);
                    }
                }

                foreach (var corner in new[] { new Vector2(ax, az), new Vector2(bx, bz), new Vector2(cx, cz), new Vector2(dx, dz) })
                {
                    Dot(corner.x, corner.y, ox, oz, LayoutColour, 1); // a stake at each corner
                }
            }
        }

        /// <summary>How far a world point is from a runway's paved strip, in metres (0 on it).</summary>
        private static float RunwayDistance(Runway.RunwayInfo rw, Vector2 at)
        {
            var rr = rw.Heading * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Sin(rr), Mathf.Cos(rr));
            var rel = at - new Vector2(rw.X, rw.Z);
            var along = Mathf.Clamp(Vector2.Dot(rel, dir), 0f, rw.Length);
            return Mathf.Max(0f, (rel - dir * along).magnitude - rw.Width / 2f);
        }

        private const float AssetPx = 6f, DronePx = 8f; // how close the cursor has to be to an asset's icon, in map pixels (the icons are 9 and 13 wide, and can sit close together)

        /// <summary>The line for the asset (carrier, carrier not loaded, shaft digger, your drone) nearest the cursor within its icon, or null.</summary>
        /// <summary>The strips the last search found for the selected plan: an amber outline at the paving width, the best brightest, a dot at the middle.</summary>
        private void DrawRunwaySites(float ox, float oz)
        {
            var active = ProjectRecords.ActivePlan;
            if (active == null || active.Id != RidgeScan.SitesPlanId)
            {
                return;
            }

            for (var k = RidgeScan.Sites.Count - 1; k >= 0; k--)
            {
                var s = RidgeScan.Sites[k];
                var fade = Mathf.Lerp(255f, 120f, RidgeScan.Sites.Count > 1 ? (float)k / (RidgeScan.Sites.Count - 1) : 0f);
                var c = new Color32((byte)fade, (byte)(fade * 0.7f), (byte)(fade * 0.15f), 255);
                var hr = (float)s.Heading * Mathf.Deg2Rad;
                float ux = Mathf.Sin(hr), uz = Mathf.Cos(hr), hl = (float)s.Length / 2f, hw = (float)s.Width / 2f;
                float cx = (float)s.X, cz = (float)s.Z, lx = uz * hw, lz = -ux * hw;
                Line(cx - ux * hl + lx, cz - uz * hl + lz, cx + ux * hl + lx, cz + uz * hl + lz, ox, oz, c, 0);
                Line(cx - ux * hl - lx, cz - uz * hl - lz, cx + ux * hl - lx, cz + uz * hl - lz, ox, oz, c, 0);
                Line(cx - ux * hl + lx, cz - uz * hl + lz, cx - ux * hl - lx, cz - uz * hl - lz, ox, oz, c, 0);
                Line(cx + ux * hl + lx, cz + uz * hl + lz, cx + ux * hl - lx, cz + uz * hl - lz, ox, oz, c, 0);
                Dot(cx, cz, ox, oz, c, k == 0 ? 4 : 3);
            }
        }

        /// <summary>The site under the cursor (the best one when they overlap), or -1; only while the selected plan's sites are on show.</summary>
        private int SiteIndexAt(Vector2 at)
        {
            var active = ProjectRecords.ActivePlan;
            if (active == null || active.Id != RidgeScan.SitesPlanId)
            {
                return -1;
            }

            for (var k = 0; k < RidgeScan.Sites.Count; k++)
            {
                var s = RidgeScan.Sites[k];
                var hr = (float)s.Heading * Mathf.Deg2Rad;
                float ux = Mathf.Sin(hr), uz = Mathf.Cos(hr);
                float rx = at.x - (float)s.X, rz = at.y - (float)s.Z;
                var along = rx * ux + rz * uz;
                var across = rx * uz - rz * ux;
                if (Mathf.Abs(along) <= (float)s.Length / 2f && Mathf.Abs(across) <= (float)s.Width / 2f + 4f * scale)
                {
                    return k;
                }
            }

            return -1;
        }

        /// <summary>Put the selected plan's START and END on the ends of a site (heights from the ground the survey or the world knows).</summary>
        /// <summary>The strip sizes an airport site can ask for: each runway plan's own, then a few set sizes.</summary>
        private static readonly int[] RadiusSizes = { 16, 32, 48, 64, 96, 128, 160, 192 };

        /// <summary>The next site radius up from this one; after the largest, the smallest.</summary>
        private static int NextRadius(int now)
        {
            foreach (var sz in RadiusSizes)
            {
                if (sz > now)
                {
                    return sz;
                }
            }

            return RadiusSizes[0];
        }

        private static List<double[]> StripSizes()
        {
            var sizes = new List<double[]>();
            Action<double, double> add = (l, w) =>
            {
                l = Math.Round(l);
                w = Math.Round(w);
                if (l >= 20 && l <= 600 && !sizes.Exists(s => s[0] == l && s[1] == w))
                {
                    sizes.Add(new[] { l, w });
                }
            };
            foreach (var p in ProjectRecords.Plans)
            {
                if (p.IsRunway && p.HasEnd)
                {
                    double dx = p.End.x - p.Start.x, dz = p.End.z - p.Start.z;
                    add(Math.Sqrt(dx * dx + dz * dz), p.Width > 0f ? p.Width : Runway.DefaultWidth);
                }
            }

            add(80, 9);
            add(120, 9);
            add(200, 9);
            add(300, 12);
            return sizes;
        }

        private void SnapToSite(Plan plan, int k)
        {
            var s = RidgeScan.Sites[k];
            var hr = (float)s.Heading * Mathf.Deg2Rad;
            float ux = Mathf.Sin(hr), uz = Mathf.Cos(hr), hl = (float)s.Length / 2f;
            var world = GameManager.Instance.World;
            Func<float, float, Vector3i> at = (x, z) => new Vector3i(Mathf.FloorToInt(x), Survey.GroundHeight(world, x, z), Mathf.FloorToInt(z));
            var a = at((float)s.X - ux * hl, (float)s.Z - uz * hl);
            var b = at((float)s.X + ux * hl, (float)s.Z + uz * hl);
            var problem = RunwayLayouts.Problem(a, b);
            if (problem != null)
            {
                note = "Site " + (k + 1) + " cannot be used: " + problem;
                overlay = true;
                return;
            }

            if (plan.IsSite || plan.IsArea)
            {
                // an airport site or area: the runway plan is new, and the site stays selected with its sites on show
                var made = ProjectRecords.NewPlan(a, "runway");
                ProjectRecords.SetPlanEnd(made, b);
                made.Width = (float)s.Width;
                ProjectRecords.SelectPlan(plan);
                note = made.Name + " made on site " + (k + 1) + ": heading " + Mathf.RoundToInt((float)s.Heading) + ", " + Mathf.RoundToInt((float)s.Length) + " m. Stand in its markers or survey it to read the ground there.";
                overlay = true;
                dirty = true;
                return;
            }

            ProjectRecords.SetPlanStart(plan, a);
            ProjectRecords.SetPlanEnd(plan, b);
            if (RoutePreview.Proposal)
            {
                RoutePreview.Clear();
            }

            note = plan.Name + " moved onto site " + (k + 1) + ": heading " + Mathf.RoundToInt((float)s.Heading) + ", " + Mathf.RoundToInt((float)s.Length) + " m. Stand in its markers or survey it to read the ground there.";
            overlay = true;
            dirty = true;
        }

        private string SiteHover(Vector2 at)
        {
            var k = SiteIndexAt(at);
            var s = k >= 0 ? RidgeScan.Sites[k] : null;
            if (s != null)
            {
                return "RUNWAY SITE " + (k + 1) + "   HEADING " + Mathf.RoundToInt((float)s.Heading) + "   " + Mathf.RoundToInt((float)s.Length) + " M" + (s.Fraction < 1 ? " (" + Mathf.RoundToInt((float)s.Fraction * 100f) + " % OF THE LENGTH ASKED)" : "") + "   PAVED AT " + ((float)s.DesignY).ToString("0.0") + "   GRADE " + ((float)s.Grade * 100f).ToString("0.0") + " %   RIDGE " + ((float)s.Drop).ToString("0.0") + " M   CUT " + Mathf.RoundToInt((float)s.Cut) + "  FILL " + Mathf.RoundToInt((float)s.Fill) + " M3";
            }

            return null;
        }

        private string AssetHover(Vector2 at, EntityPlayer me)
        {
            string text = null;
            var best = float.MaxValue;
            Vector2 from = me != null ? new Vector2(me.position.x, me.position.z) : at;
            Func<float, float, string> metres = (x, z) => me != null ? "   " + Mathf.RoundToInt(Vector2.Distance(new Vector2(x, z), from)) + " m from you" : "";
            var world = GameManager.Instance.World;
            foreach (var e in world.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v != null && CarrierInfo.IsCarrier(v))
                {
                    var d = Vector2.Distance(new Vector2(v.position.x, v.position.z), at) / scale;
                    if (d <= AssetPx && d < best)
                    {
                        best = d;
                        text = "CARRIER " + v.entityId + "   " + MapShared.CarrierStatus(v, true).ToUpper() + metres(v.position.x, v.position.z) + "   (RIGHT CLICK: MENU)";
                    }
                }
            }

            var vm = VehicleManager.Instance;
            if (vm != null)
            {
                foreach (var u in vm.vehiclesUnloaded)
                {
                    EntityClass ec;
                    if (EntityClass.list.TryGetValue(u.entityClass, out ec) && ec.entityClassName == CarrierInfo.EntityName)
                    {
                        var d = Vector2.Distance(new Vector2(u.pos.x, u.pos.z), at) / scale;
                        if (d <= AssetPx && d < best)
                        {
                            best = d;
                            text = "CARRIER " + u.id + "   NOT LOADED" + metres(u.pos.x, u.pos.z) + "   (RIGHT CLICK: MENU)";
                        }
                    }
                }
            }

            foreach (var dg in ShaftDiggers.List)
            {
                var d = Vector2.Distance(new Vector2(dg.Pos.x + 0.5f, dg.Pos.z + 0.5f), at) / scale;
                if (d <= AssetPx && d < best)
                {
                    best = d;
                    float np;
                    text = "SHAFT DIGGER " + dg.Id + (dg.Spawned ? " (TUNNEL)" : "") + "   " + BoringJobs.DescribeShaft(dg.Pos, out np).ToUpper() + "   Y " + dg.Pos.y + metres(dg.Pos.x + 0.5f, dg.Pos.z + 0.5f) + "   (RIGHT CLICK: MENU)";
                }
            }

            foreach (var c in Survey.Caches)
            {
                var d = Vector2.Distance(new Vector2(c.x + 0.5f, c.z + 0.5f), at) / scale;
                if (d <= AssetPx && d < best)
                {
                    best = d;
                    text = "BURIED CACHE   FOUND BY A PERFECT PLACEMENT, DIG DOWN ABOUT " + PlacementBonus.Depth + " M   Y " + c.y + metres(c.x + 0.5f, c.z + 0.5f);
                }
            }

            foreach (var b in RunwaySite.MarkedBlockers())
            {
                var d = Vector2.Distance(new Vector2(b.X, b.Z), at) / scale;
                if (d <= AssetPx && d < best)
                {
                    best = d;
                    text = "BLOCKS THE RUNWAY   " + b.Name.ToUpper() + (b.Poi ? " (POI, FROM THE MAP)" : "") + "   " + Mathf.RoundToInt(b.Stand) + " M TALL   IN THE " + SiteMath.Name(b.Zone).ToUpper() + "   CANNOT BE CLEARED" + metres(b.X, b.Z);
                }
            }

            foreach (var lo in RunwayLayouts.List())
            {
                var lr = lo.Heading * Mathf.Deg2Rad;
                var ldir = new Vector2(Mathf.Sin(lr), Mathf.Cos(lr));
                var lrel = at - new Vector2(lo.X0, lo.Z0);
                var lalong = Mathf.Clamp(Vector2.Dot(lrel, ldir), 0f, lo.Length);
                var d = Mathf.Max(0f, (lrel - ldir * lalong).magnitude - lo.Width / 2f) / scale;
                if (d <= AssetPx && d < best)
                {
                    best = d;
                    text = "RUNWAY PLAN " + lo.Plan.Name.ToUpper() + "   " + Mathf.RoundToInt(lo.Length) + " X " + Mathf.RoundToInt(lo.Width) + " M   HEADING " + Mathf.RoundToInt(lo.Heading) + "   " + Mathf.FloorToInt(lo.Fraction * 100f) + " % READ" + (lo.Fraction >= 1f ? ", READY TO BUILD" : "") + metres(lo.X0, lo.Z0) + "   (RIGHT CLICK: MENU)";
                }
            }

            foreach (var rw in Runway.List())
            {
                var d = RunwayDistance(rw, at) / scale;
                if (d <= AssetPx && d < best)
                {
                    best = d;
                    text = (rw.Home ? "HOME AIRPORT   " : "RUNWAY   ") + rw.Label.ToUpper() + "   HEADING " + Mathf.RoundToInt(rw.Heading) + "   " + Mathf.RoundToInt(rw.Length) + " X " + Mathf.RoundToInt(rw.Width) + " M   PAVED AT Y " + rw.Level + metres(rw.X, rw.Z) + "   (RIGHT CLICK: MENU)";
                }
            }

            foreach (var st in SurveyStations.List)
            {
                var d = Vector2.Distance(new Vector2(st.Pos.x + 0.5f, st.Pos.z + 0.5f), at) / scale;
                if (d <= AssetPx && d < best)
                {
                    best = d;
                    var plan = ProjectRecords.Plans.Find(p => p.Id == st.PlanId);
                    text = "SURVEY STATION   " + (st.Reading ? "READING, " + Mathf.Max(0, Mathf.CeilToInt(st.ReadyAt - Time.time)) + " S LEFT" : st.Done || Survey.WasReadAt(st.Pos.x, st.Pos.z) ? "READ " + SurveyStations.Radius + " M ROUND" + (plan != null ? " FOR " + plan.Name.ToUpper() : "") : "NOT READ YET (USE IT)") + "   Y " + st.Pos.y + metres(st.Pos.x + 0.5f, st.Pos.z + 0.5f);
                }
            }

            var local = me as EntityPlayerLocal;
            if (local != null)
            {
                var picked = Fleet.Drone(local);
                foreach (var f in Fleet.List(local))
                {
                    var drone = f.Entity as EntityDrone;
                    if (drone == null || RemoteDrone.Flies(drone.entityId))
                    {
                        continue;
                    }

                    var d = Vector2.Distance(new Vector2(drone.position.x, drone.position.z), at) / scale;
                    if (d <= DronePx && d < best)
                    {
                        best = d;
                        text = "DRONE " + drone.entityId + (drone == picked ? " (IN USE)" : "") + "   " + drone.GetState().ToString().ToUpper() + (drone == picked && SurveyFlight.Flying ? ", SURVEYING" : "") + metres(drone.position.x, drone.position.z) + "   (RIGHT CLICK: MENU)";
                    }
                }

                foreach (var flown in RemoteDrone.Flown())
                {
                    var d = Vector2.Distance(new Vector2(flown.Value.x, flown.Value.z), at) / scale;
                    if (d <= DronePx && d < best)
                    {
                        best = d;
                        text = "DRONE " + flown.Key + "   SURVEYING" + metres(flown.Value.x, flown.Value.z);
                    }
                }

                foreach (var gone in DroneLane.UnloadedAll(local))
                {
                    var d = Vector2.Distance(new Vector2(gone.pos.x, gone.pos.z), at) / scale;
                    if (d <= DronePx && d < best)
                    {
                        best = d;
                        text = "DRONE " + gone.id + "   NOT LOADED, LAST KNOWN POSITION" + metres(gone.pos.x, gone.pos.z) + "   (RIGHT CLICK: MENU)";
                    }
                }
            }

            return text;
        }

        /// <summary>What the user most likely does next, from the state of the plan (shown under the plan in the read-out).</summary>
        private string NextStep(Plan plan)
        {
            if (placing == 1 || placing == 3)
            {
                return "CLICK THE MAP FOR THE START";
            }

            if (placing == 2 || placing == 4)
            {
                return "CLICK THE MAP FOR THE END";
            }

            if (placing == 5)
            {
                return "CLICK THE MAP FOR THE NEXT POINT";
            }

            if (placing == 6)
            {
                return "CLICK THE MAP FOR THE VIA";
            }

            if (plan == null)
            {
                return "PRESS NEW, THEN CLICK THE MAP";
            }

            if (plan.IsArea)
            {
                double ab, ad;
                Survey.Fractions(plan, out ab, out ad);
                return ad >= 0.999 ? "AREA SURVEYED DEEP" : "SURVEY IT: " + Mathf.FloorToInt((float)ad * 100f) + " % READ DEEP";
            }

            if (plan.IsSite)
            {
                double sb, sd;
                Survey.Fractions(plan, out sb, out sd);
                return sd >= 0.999 ? "SITE SURVEYED DEEP" : "SURVEY IT: " + Mathf.FloorToInt((float)sd * 100f) + " % READ DEEP";
            }

            if (!plan.HasEnd)
            {
                return "PRESS NEW TO SET THE END";
            }

            if (plan.IsRunway)
            {
                if (plan.Status == "built")
                {
                    return "BUILT";
                }

                var info = RunwayLayouts.Info(plan);
                return info.Fraction >= 1f ? "RIGHT CLICK IT, THEN BUILD IT" : "STAND IN THE MARKERS OR SURVEY IT (" + Mathf.FloorToInt(info.Fraction * 100f) + " % READ)";
            }

            if (plan.Kind == ChainLeg.Road && plan.Status == "built" && plan.Chain.NextOpenLeg() >= 0)
            {
                return "ROAD BUILT: PRESS NEXT LEG (LEG " + (plan.Chain.NextOpenLeg() + 1) + " OF " + plan.LegCount + ")";
            }

            if (PlanActions.Started(plan))
            {
                var dig = PlanActions.DigText(plan);
                var more = plan.Chain.NextOpenLeg();
                return (dig.Length > 0 ? dig : "BEING DUG") + (plan.Chain.Legs[plan.CurrentLegIndex].IsBuilt && more >= 0 ? ". NEXT: LEG " + (more + 1) : "");
            }

            if (RoadAlts.CountFor(plan) > 1)
            {
                return "PICK A ROUTE (ARROWS OR CLICK ITS LINE), THEN USE ROUTE";
            }

            if (plan.Kind == ChainLeg.Road)
            {
                return plan.LegVias.Count > 0 ? "ROAD LAID: PIN IT WHERE IT MUST GO (ADD OR DRAG A VIA), THEN PLAN AGAIN" : "PRESS PLAN ROUTE TO LAY THE ROAD";
            }

            if (RoutePreview.Proposal && RoutePreview.Alts.Count > 0)
            {
                return "PICK A ROUTE, THEN USE ROUTE";
            }

            return string.IsNullOrEmpty(plan.Route) ? "PRESS PLAN ROUTE" : "PLACE A CARRIER AT THE START";
        }

        private void Describe()
        {
            if (side)
            {
                DescribeSide();
                return;
            }

            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            var at = WorldAt(mouseFraction);
            var inside = hover || dragging;
            if (inside)
            {
                var chunk = world.GetChunkSync(World.toChunkXZ(Mathf.FloorToInt(at.x)), World.toChunkXZ(Mathf.FloorToInt(at.y))) as Chunk;
                var ground = chunk != null ? world.GetHeightAt(at.x, at.y).ToString("0") : "not loaded";
                var away = me != null ? Mathf.RoundToInt(Vector2.Distance(at, new Vector2(me.position.x, me.position.z))) + " m from you" : "";
                cursorText = "X " + Mathf.RoundToInt(at.x) + "   Z " + Mathf.RoundToInt(at.y) + "   GROUND " + ground + "   " + away;

                // an asset under the cursor (the nearest, measured in icon sizes): its state replaces the position line
                var hoverAsset = AssetHover(at, me) ?? SiteHover(at);
                if (hoverAsset != null)
                {
                    cursorText = hoverAsset;
                }
            }
            else
            {
                cursorText = "CURSOR OFF THE MAP";
            }

            var s = new StringBuilder();
            var plan = ProjectRecords.ActivePlan;
            if (plan != null)
            {
                s.Append(plan.Name.ToUpper()).Append("  ").Append(plan.Status.ToUpper()).Append('\n');
                if (plan.HasEnd)
                {
                    s.Append(MapShared.Describe("", plan.Start, plan.End)).Append('\n');
                    if (RunwayLayouts.Open(plan))
                    {
                        var info = RunwayLayouts.Info(plan);
                        s.Append("RUNWAY ").Append(Mathf.RoundToInt(info.Width)).Append(" M WIDE, ").Append(Mathf.FloorToInt(info.Fraction * 100f)).Append(" % READ\n");
                        if (RunwayLayouts.Building(plan))
                        {
                            s.Append("BUILDING: LOADING THE SITE, ").Append(Mathf.FloorToInt(RunwayLayouts.LoadedFraction * 100f)).Append(" % IN\n");
                        }

                        if (RunwayLayouts.StandingText.Length > 0)
                        {
                            s.Append(RunwayLayouts.StandingText).Append('\n');
                        }
                    }
                }

                if (RoutePreview.Proposal && RoutePreview.Active < RoutePreview.Alts.Count)
                {
                    var alt = RoutePreview.Alts[RoutePreview.Active];
                    s.Append(alt.Name.ToUpper()).Append("  ").Append(alt.Cells.Count).Append(" m\n");
                }
            }
            else
            {
                s.Append("NO PLAN YET\n");
            }

            s.Append('\n').Append("NEXT: ").Append(NextStep(plan)).Append("\n\n");
            s.Append("ZOOM  1 px = ").Append(scale.ToString("0.00")).Append(" blocks");

            readText = s.ToString();
            legendText = BuildLegend();
            statusText = note.Length > 0 ? note : PadActive ? "A: PICK A PLAN OR PLACE A POINT    X: MENU (OR CANCEL WHILE PLACING)    RIGHT STICK: PAN    TRIGGERS: ZOOM    " + ProjectRecords.Plans.Count + " PLAN(S)" : "CLICK: PICK A PLAN    DRAG A START OR END: MOVE IT    DRAG ELSEWHERE: PAN   WHEEL: ZOOM    " + ProjectRecords.Plans.Count + " PLAN(S)    SURVEY " + (Survey.Has ? "LOADED" : "NONE");
        }
    }
}

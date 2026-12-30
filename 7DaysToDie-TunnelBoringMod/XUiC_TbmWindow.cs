using System;
using System.Collections.Generic;
using System.Text;
using System.Reflection;
using UnityEngine;
using UnityEngine.Scripting;
using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>
    /// Boring console window (client only): a numbered segment queue with a stepper editor for the selected
    /// segment, kept in sync with a raw program text field. XML: the shared template tbmCarrierPanel (Config/XUi_InGame/templates.xml), hosted by the laptop or a machine's terminal.
    /// </summary>
    [Preserve]
    public class XUiC_TbmWindow : PanelBase
    {
        private static readonly string[] DirNames = { "Forward", "North", "NorthEast", "East", "SouthEast", "South", "SouthWest", "West", "NorthWest" };
        private static readonly GoDir[] DirValues =
        {
            GoDir.Forward, GoDir.North, GoDir.NorthEast, GoDir.East, GoDir.SouthEast, GoDir.South,
            GoDir.SouthWest, GoDir.West, GoDir.NorthWest,
        };

        // What this panel is working on. Instance state (not static), so a machine's own terminal and the laptop's Carriers app can each have a panel.
        private Vector3i consolePos;
        private int carrierId; // 0 = a console block; else the entity id of the TBM carrier
        private EntityPlayerLocal opener;
        private bool attached; // the panel is showing a machine (set by Attach)

        private readonly List<Segment> segs = new List<Segment>();
        private string lastText = "";

        /// <summary>The entity id of the carrier the panel works on (0 = a console block).</summary>
        public int CarrierId { get { return carrierId; } }

        /// <summary>A program was queued from outside (the map's USE ROUTE, a START marker): a panel showing that carrier loads it.</summary>
        private void OnQueued(int carrier, string text)
        {
            if (attached && carrierId == carrier)
            {
                ApplyMachine(); // a plan brings its tunnel build with it
                LoadText(text, true);
            }
        }

        public override void Cleanup()
        {
            CarrierQueue.Queued -= OnQueued;
            base.Cleanup();
        }

        /// <summary>A host (the laptop's Carriers app, a machine's terminal) points the panel it holds at a carrier. The panel is never opened or closed itself, so this is its OnOpen.</summary>
        public void Attach(EntityPlayerLocal player, EntityVehicle vehicle)
        {
            carrierId = vehicle.entityId;
            consolePos = new Vector3i(vehicle.position);
            opener = player;
            attached = true;
            LoadForCarrier();
        }

        private int sel = -1;
        private XUiC_SimpleButton btnStartMain;
        private string startBlock = "";      // why START cannot work right now (empty: it can); the START button is greyed and the line shows in the status
        private float startBlockAt;
        private XUiC_SimpleButton btnDelete, btnClearAll, btnToggleSeg, btnMoveUp, btnMoveDown;   // the route toolbar's Delete and Clear: greyed while there is nothing for them to act on
        private Segment draft = NewDraft();
        private XUiC_TbmShaftPanel levelsPanel;   // the levels page of a manhole segment (the shaft panel, working on the chosen segment)
        private int levelsSel = -2;
        private bool syncing;
        private bool needRefresh;
        private RowList routeRows, presetRows;  // the clickable rows of the Route tab (segments) and the Presets tab

        private XUiC_TextInput program, presetName, presetFind;
        private string presetFilter = ""; // narrows Previous and Next to presets whose name or program contains every word
        private bool presetSorted;
        private int presetSel = -1; // index over the built-in presets, then the saved ones; -1 = none chosen
        private XUiC_ComboBoxList<string> cbxManDir, cbxDir, cbxSide, cbxAscend, cbxGrade, cbxManSide, cbxManLining, cbxManDoor;
        private XUiC_ComboBoxInt cbxGoLen, cbxManLen, cbxManHall, cbxAngle, cbxRadius, cbxSlopeLen, cbxSupport, cbxTorch, cbxLining, cbxFrame, cbxSize, cbxTunnel, cbxUndo, cbxSpeed;
        private float tallyAt = -10f;
        private string liveText = "", previewText = "";
        private float liveProgress, refreshAt;
        private string haltedText = "";
        private string tallyText = "";
        private int tunnelMode; // tunnel lining: 0 none, 1 cobblestone, 2 concrete
        private int tabIndex; // 0 Route, 1 Machine, 2 Supplies, 3 Run
        private int sizeMode; // tunnel size index (BoreProfile.ForSize), not the drop-down position
        private int frameMode; // frame material: 0 wood, 1 cobblestone, 2 concrete, 3 steel
        private int liningMode = 1; // shaft lining: 0 none, 1 cobblestone, 2 concrete
        private int speedPct = 100; // throttle in percent of full speed
        private int supportEvery = 6, torchEvery = 12; // supplies: a timber frame / a torch every N metres (0 = off), remembered between openings

        private string check = "";

        private static readonly string[] UndoLabels = { "Program", "Last step", "Last 5 m", "Last 10 m", "Last 25 m", "Last 50 m", "Last 100 m" };
        private static readonly int[] UndoAmounts = { 0, -1, 5, 10, 25, 50, 100 };
        private int undoMode;
        private bool loadingPreset;

        private void SaveMachine()
        {
            if (loadingPreset)
            {
                return; // browsing presets must not overwrite the player's own sticky choices
            }

            MachineSettings.SetForCarrier(carrierId, new[] { sizeMode, tunnelMode, frameMode, liningMode, supportEvery, torchEvery, speedPct });
        }

        /// <summary>Show this carrier's own machine settings (or the defaults for one that has none yet).</summary>
        private void ApplyMachine()
        {
            GlobalSettings.EnsureLoaded();
            var v = MachineSettings.ForCarrier(carrierId);
            v[6] = Math.Min(v[6], GlobalSettings.SpeedCap); // the cap on the Settings page
            cbxSpeed.Max = GlobalSettings.SpeedCap;
            if (carrierId != 0 && !MachineSettings.HasCarrier(carrierId))
            {
                MachineSettings.SetForCarrier(carrierId, v); // a carrier seen for the first time gets its own copy of the defaults, so later changes to another carrier do not show up here
            }

            loadingPreset = true; // setting the boxes must not write the values back
            try
            {
                sizeMode = v[0]; cbxSize.Value = BoreProfile.PositionOf(v[0]);
                tunnelMode = v[1]; cbxTunnel.Value = v[1];
                frameMode = v[2]; cbxFrame.Value = v[2];
                liningMode = v[3]; cbxLining.Value = v[3];
                supportEvery = v[4]; cbxSupport.Value = v[4];
                torchEvery = v[5]; cbxTorch.Value = v[5];
                speedPct = v[6]; cbxSpeed.Value = v[6];
            }
            finally
            {
                loadingPreset = false;
            }
        }

        public override void Init()
        {
            base.Init();
            CarrierQueue.Queued += OnQueued;

            routeRows = new RowList(this, 7, 6, RouteRows, () => sel, n => Select(n));
            routeRows.Wire(this, () => { routeRows.Refresh(); RefreshBindings(); });
            routeRows.Refresh();
            presetRows = new RowList(this, 9, 4, PresetRows, () => PresetOrder().IndexOf(presetSel), n =>
            {
                var order = PresetOrder();
                if (n >= 0 && n < order.Count)
                {
                    ChoosePreset(order[n]);
                }
            });
            presetRows.Wire(this, () => { presetRows.Refresh(); RefreshBindings(); });
            presetRows.Refresh();
            program = (XUiC_TextInput)GetChildById("txtProgram");
            presetName = (XUiC_TextInput)GetChildById("txtPresetName");
            presetFind = (XUiC_TextInput)GetChildById("txtPresetFind");
            if (presetFind != null)
            {
                presetFind.Text = presetFilter;
                presetFind.OnChangeHandler += (_, text, fromCode) =>
                {
                    presetFilter = text ?? "";
                    PresetsChanged();
                };
            }

            Hook("btnSortPresets", () =>
            {
                presetSorted = !presetSorted;
                status = presetSorted ? "Presets are in alphabetical order." : "Presets are in the usual order.";
                PresetsChanged();
            });
            HookHold();
            program.OnChangeHandler += (_, text, fromCode) =>
            {
                if (!syncing && !fromCode && !Locked)
                {
                    LoadText(text, false);
                }
            };

            MachineSettings.EnsureLoaded();
            sizeMode = MachineSettings.Size; tunnelMode = MachineSettings.Tunnel; frameMode = MachineSettings.Frame;
            liningMode = MachineSettings.Lining; supportEvery = MachineSettings.Support; torchEvery = MachineSettings.Torch; speedPct = MachineSettings.Speed;

            cbxManDir = List("cbxManDir");
            cbxDir = List("cbxDir");
            cbxSide = List("cbxSide");
            cbxAscend = List("cbxAscend");
            cbxGoLen = Int("cbxGoLen");
            cbxManLen = Int("cbxManLen");
            cbxManHall = Int("cbxManHall");
            cbxManSide = List("cbxManSide");
            cbxManLining = List("cbxManLining");
            cbxManDoor = List("cbxManDoor");
            cbxAngle = Int("cbxAngle");
            cbxRadius = Int("cbxRadius");
            cbxGrade = List("cbxGrade");
            cbxSlopeLen = Int("cbxSlopeLen");
            cbxSupport = Int("cbxSupport");
            cbxTorch = Int("cbxTorch");
            cbxLining = Int("cbxLining");
            cbxSpeed = Int("cbxSpeed");
            cbxSpeed.Value = speedPct;
            cbxSpeed.CustomValueFormatter = v => (int)v + "%  (" + (2f * v / 100f).ToString("0.0") + " m/s)";
            cbxSpeed.OnValueChanged += (_, o, n) =>
            {
                speedPct = (int)cbxSpeed.Value;
                SaveMachine();
                if (carrierId != 0 && opener != null && !syncing)
                {
                    BoringService.RequestHalted(consolePos, opener, carrierId, 9, speedPct); // takes effect at once, also while the program runs
                }
            };
            cbxUndo = Int("cbxUndo");
            cbxUndo.Value = undoMode;
            cbxUndo.CustomValueFormatter = v => UndoLabels[(int)v];
            cbxUndo.OnValueChanged += (_, o, nv) => { undoMode = (int)cbxUndo.Value; };
            cbxTunnel = Int("cbxTunnel");
            cbxTunnel.Value = tunnelMode;
            cbxTunnel.CustomValueFormatter = v => v == 0 ? "none" : v == 1 ? "cobblestone" : "concrete";
            cbxTunnel.OnValueChanged += (_, o, n) => { tunnelMode = (int)cbxTunnel.Value; SaveMachine(); };
            cbxSize = Int("cbxSize");
            cbxSize.Value = BoreProfile.PositionOf(sizeMode);
            cbxSize.CustomValueFormatter = v => BoreProfile.SizeName(BoreProfile.SizeAt((int)v)) + (BoreProfile.ForSize(BoreProfile.SizeAt((int)v)).Round ? " - straight, level, N/E/S/W only" : " (width x height)");
            cbxSize.OnValueChanged += (_, o, n) => { sizeMode = BoreProfile.SizeAt((int)cbxSize.Value); SaveMachine(); };
            cbxFrame = Int("cbxFrame");
            cbxFrame.Value = frameMode;
            cbxFrame.CustomValueFormatter = v => v == 3 ? "steel" : v == 2 ? "concrete" : v == 1 ? "cobblestone" : "wood";
            cbxFrame.OnValueChanged += (_, o, n) => { frameMode = (int)cbxFrame.Value; SaveMachine(); };
            cbxLining.Value = liningMode;
            cbxLining.CustomValueFormatter = v => v == 0 ? "none" : v == 1 ? "cobblestone" : "concrete";
            cbxLining.OnValueChanged += (_, o, n) => { liningMode = (int)cbxLining.Value; SaveMachine(); };
            cbxSupport.Value = supportEvery;
            cbxTorch.Value = torchEvery;
            cbxSupport.CustomValueFormatter = v => v == 0 ? "off" : v + " m";
            cbxTorch.CustomValueFormatter = v => v == 0 ? "off" : v + " m";
            cbxSupport.OnValueChanged += (_, o, n) => { supportEvery = (int)cbxSupport.Value; SaveMachine(); };
            cbxTorch.OnValueChanged += (_, o, n) => { torchEvery = (int)cbxTorch.Value; SaveMachine(); };

            cbxGoLen.CustomValueFormatter = LenText;
            cbxManLen.CustomValueFormatter = v => v == 0 ? (draft.Dir == GoDir.ManholeDown ? "to bedrock" : "to the surface") : v + " m";
            cbxSlopeLen.CustomValueFormatter = LenText;

            cbxManDir.OnValueChanged += (_, o, n) => Edit(s => s.Dir = cbxManDir.SelectedIndex == 1 ? GoDir.ManholeDown : GoDir.Manhole);
            cbxDir.OnValueChanged += (_, o, n) => Edit(s => s.Dir = DirValues[Math.Max(0, cbxDir.SelectedIndex)]);
            cbxSide.OnValueChanged += (_, o, n) => Edit(s => s.Left = cbxSide.SelectedIndex == 0);
            cbxAscend.OnValueChanged += (_, o, n) => Edit(s => s.Ascend = cbxAscend.SelectedIndex == 1);
            cbxGoLen.OnValueChanged += (_, o, n) => Edit(s => s.Length = (int)cbxGoLen.Value);
            cbxManHall.CustomValueFormatter = v => v == 0 ? "minimum (" + BoreProgram.MinHallway + " m)" : v + " m";
            cbxManHall.OnValueChanged += (_, o, n) => Edit(s =>
            {
                var v = (int)cbxManHall.Value;
                s.ManHall = v <= 0 ? 0 : (v < BoreProgram.MinHallway ? (s.ManHall >= BoreProgram.MinHallway ? 0 : BoreProgram.MinHallway) : v);
            });
            cbxManSide.OnValueChanged += (_, o, n) => Edit(s => s.ManSide = Math.Max(0, cbxManSide.SelectedIndex));
            cbxManDoor.OnValueChanged += (_, o, n) => Edit(s => s.ManDoor = Math.Max(0, cbxManDoor.SelectedIndex));
            cbxManLining.OnValueChanged += (_, o, n) => Edit(s => s.ManLining = cbxManLining.SelectedIndex - 1);
            cbxManLen.OnValueChanged += (_, o, n) => Edit(s => s.Length = (int)cbxManLen.Value);
            cbxSlopeLen.OnValueChanged += (_, o, n) => Edit(s => s.Length = (int)cbxSlopeLen.Value);
            cbxAngle.OnValueChanged += (_, o, n) => Edit(s => s.Angle = (int)cbxAngle.Value);
            cbxRadius.OnValueChanged += (_, o, n) => Edit(s => s.Radius = (int)cbxRadius.Value);
            cbxGrade.OnValueChanged += (_, o, n) => Edit(s => { var was = s.Run; s.Rise = 1; s.Run = BoreProgram.GradeRuns[Math.Max(0, cbxGrade.SelectedIndex)]; if (s.Length == was) { s.Length = s.Run; } });

            levelsPanel = GetChildByType<XUiC_TbmShaftPanel>(); // null in a layout without the levels page
            if (levelsPanel != null)
            {
                levelsPanel.GroundSource = GroundInfo;
                levelsPanel.LiningSource = () => liningMode;
            }
            if (levelsPanel != null)
            {
                levelsPanel.AttachSource(LevelsText, SetLevelsText, LevelsHead, ManholeStep);
            }

            for (var tabNo = 0; tabNo < 5; tabNo++)
            {
                var chosen = tabNo;
                Hook("btnTab" + tabNo, () =>
                {
                    tabIndex = chosen;
                    if (chosen == 1 && levelsPanel != null)
                    {
                        levelsPanel.AttachSource(LevelsText, SetLevelsText, LevelsHead, ManholeStep);
                    }

                    RefreshBindings();
                });
            }

            Hook("btnPresets", () => { tabIndex = 3; RefreshBindings(); });
            Hook("btnPresetsBack", () => { tabIndex = 0; RefreshBindings(); });
            Hook("btnAddGo", () => AddNew(0));
            Hook("btnAddTurn", () => AddNew(1));
            Hook("btnAddSlope", () => AddNew(2));
            Hook("btnAddMan", () => AddNew(3));
            Hook("btnDel", DeleteSegment);
            Hook("btnClearRoute", ClearRoute);
            Hook("btnToggle", ToggleSegment);
            Hook("btnUp", () => Move(-1));
            Hook("btnDown", () => Move(1));
            Hook("btnRenamePreset", RenamePreset);
            Hook("btnCopyPreset", CopyPreset);
            Hook("btnSavePreset", SavePreset);
            Hook("btnDelPreset", DeletePreset);
            Hook("btnStart", () => { if (!LinkBlocked(MachineAt(), "this carrier")) { OnStart(); } });
            Hook("btnStop", () => { if (LinkBlocked(MachineAt(), "this carrier")) { return; } BoringService.RequestStop(consolePos, carrierId); status = ""; tallyAt = -10f; RefreshBindings(); });
            Hook("btnResume", () => { if (LinkBlocked(MachineAt(), "this carrier")) { return; } BoringService.RequestHalted(consolePos, opener, carrierId, 2, 0, ProgramText()); status = "Resume requested."; RefreshBindings(); });
            Hook("btnClear", () => { if (LinkBlocked(MachineAt(), "this carrier") || !Confirmed("clearJob", "discard the stopped program")) { return; } BoringService.RequestHalted(consolePos, opener, carrierId, 3); status = "Clear requested."; RefreshBindings(); });
            for (var row = 0; row < MaxHist; row++)
            {
                var slot = row;
                Hook("btnHUndo" + Slot(row), () => HistoryAct(slot, false));
                Hook("btnHRedo" + Slot(row), () => HistoryAct(slot, true));
                Hook("btnHSel" + Slot(row), () => { var picked = HistRow(slot); selectedRoot = picked != null ? picked.RootId : 0; RefreshBindings(); });
            }

            Hook("btnHBack", () => { selectedRoot = 0; RefreshBindings(); });
            Hook("btnHDUndo", () => HistoryAct(Selected(), false));
            Hook("btnHDRedo", () => HistoryAct(Selected(), true));

            Hook("btnHNewer", () => ScrollHistory(-histN));
            Hook("btnHOlder", () => ScrollHistory(histN));
            for (var row = 0; row < MaxHist; row++)
            {
                HookHistoryWheel("btnHSel" + Slot(row));
                HookHistoryWheel("btnHUndo" + Slot(row));
                HookHistoryWheel("btnHRedo" + Slot(row));
            }
            Hook("btnClose", () => Host.RequestClose());
        }

        private void LoadForCarrier()
        {
            status = "";
            selectedRoot = 0;
            histFirst = 0;
            ApplyMachine();
            // Each carrier keeps its own queue. A carrier picked up and placed again has a new entity id: it takes over the queue of a carrier that is gone.
            var text = lastText;
            if (carrierId != 0)
            {
                if (!CarrierQueue.TryGet(carrierId, out text))
                {
                    text = "";
                }
            }

            if (carrierId != 0)
            {
                // a carrier with a program on it (running, stopped or blocked) shows that program, whatever was queued before or lost with a reload
                var running = BoringJobs.ProgramOf(carrierId);
                if (running.Length > 0)
                {
                    text = running;
                }
            }

            LoadText(text, true); // reopen with the queue you left; never an auto-loaded preset
        }

        private int histN = 6, routeN = 6;
        private const int MaxHist = 20, MaxRoute = 30;
        private int wideDrop;
        private static char Slot(int i) { return (char)(i < 10 ? '0' + i : 'a' + i - 10); }
        private static int SlotOf(char c) { return c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'z' ? c - 'a' + 10 : -1; }
        private bool wide;

        private int histFirst; // the work order shown in the top row (0 = newest)

        private void ScrollHistory(int by)
        {
            histFirst = Math.Max(0, Math.Min(histFirst + by, HistRows().Count - histN));
            RefreshBindings();
        }

        /// <summary>The mouse wheel over a history row scrolls the list one work order per notch.</summary>
        private void HookHistoryWheel(string id)
        {
            var c = GetChildById(id);
            if (c != null)
            {
                FieldbookCore.RowList.HookScroll(c, by => ScrollHistory(by));
            }
        }

        /// <summary>The thin bar right of the history rows: how much of the list shows, and where.</summary>
        private void PlaceHistThumb()
        {
            var thumb = GetChildById("sprHistThumb");
            if (thumb == null || thumb.ViewComponent == null)
            {
                return;
            }

            var count = HistRows().Count;
            var show = count > histN && Selected() == null;
            thumb.ViewComponent.IsVisible = show;
            if (!show)
            {
                return;
            }

            var track = histN * 44 - 4;
            var h = Math.Max(20, track * histN / count);
            var first = Math.Max(0, Math.Min(histFirst, count - histN));
            thumb.ViewComponent.Size = new Vector2i(5, h);
            thumb.ViewComponent.Position = new Vector2i(621, -86 - (track - h) * first / (count - histN));
        }

        /// <summary>This player's work orders, newest first (a joined player's come from the server).</summary>
        private List<HistRecord> HistRows()
        {
            return opener == null ? new List<HistRecord>() : HistoryLink.Carrier(opener.entityId, carrierId, consolePos);
        }

        /// <summary>Metres of tunnel that stand (voided work orders do not count).</summary>
        private static int HistNetMetres(List<HistRecord> rows)
        {
            var sum = 0;
            foreach (var r in rows)
            {
                if (!r.Undone)
                {
                    sum += r.Metres;
                }
            }

            return sum;
        }

        private int selectedRoot;
        private int histSeen;

        /// <summary>The work order open in the detail view (null: the list shows).</summary>
        private HistRecord Selected()
        {
            if (selectedRoot == 0)
            {
                return null;
            }

            foreach (var r in HistRows())
            {
                if (r.RootId == selectedRoot)
                {
                    return r;
                }
            }

            return null;
        }

        private static void WrapInto(List<string> lines, string text, int width, string indent)
        {
            var cur = "";
            foreach (var word in (text ?? "").Replace('\n', ' ').Replace('\r', ' ').Split(' '))
            {
                if (word.Length == 0)
                {
                    continue;
                }

                if (cur.Length > 0 && cur.Length + 1 + word.Length > width)
                {
                    lines.Add(indent + cur);
                    cur = word;
                }
                else
                {
                    cur = cur.Length == 0 ? word : cur + " " + word;
                }
            }

            if (cur.Length > 0)
            {
                lines.Add(indent + cur);
            }
        }

        /// <summary>The whole work order as a job record: where, when, result, materials and the full program (ten lines at most).</summary>
        internal static string HistDetail(UndoHistory.Entry e)
        {
            var lines = new List<string>();
            lines.Add("WO-" + e.Number.ToString("000") + "   " + HistStatus(e) + "   " + e.Trail.Count + " m");
            if (!string.IsNullOrEmpty(e.Alignment))
            {
                var sections = 0;
                foreach (var s in ProjectRecords.Sections)
                {
                    sections += s.WorkOrder == e.Number && s.Alignment == e.Alignment && !s.Void ? 1 : 0;
                }

                lines.Add("Project " + ProjectRecords.ProjectName(e) + "   alignment " + e.Alignment + "   chainage " + ProjectRecords.Chain(e.StartChain) + " to " + ProjectRecords.Chain(e.StartChain + e.Trail.Count) + "   " + sections + " sections");
            }

            var when = "Started " + Clock(e.Started);
            if (e.Ended != 0UL && e.Ended >= e.Started)
            {
                var end = GameUtils.WorldTimeToElements(e.Ended);
                when += ", ended " + end.Hours.ToString("00") + ":" + end.Minutes.ToString("00");
            }

            lines.Add(when);
            var o = e.Outcome ?? "";
            var at = o.IndexOf(": ", StringComparison.Ordinal);
            if (at >= 0)
            {
                WrapInto(lines, "Result: " + o.Substring(0, at) + " - " + o.Substring(at + 2), 66, "");
            }

            var mats = new List<KeyValuePair<string, int>>(e.Totals());
            mats.Sort((a, b) => b.Value.CompareTo(a.Value));
            var used = "";
            foreach (var m in mats)
            {
                used += (used.Length > 0 ? ", " : "") + m.Value + " " + Localization.Get(m.Key);
            }

            WrapInto(lines, used.Length > 0 ? "Materials: " + used : "Materials: none recorded", 66, "");
            lines.Add("Program:");
            WrapInto(lines, e.Program ?? "", 64, "  ");
            if (lines.Count > 10)
            {
                lines.RemoveRange(10, lines.Count - 10);
                lines[9] = "  ...";
            }

            return string.Join("\n", lines.ToArray());
        }

        private HistRecord HistRow(int slot)
        {
            var rows = HistRows();
            histFirst = Math.Max(0, Math.Min(histFirst, rows.Count - histN));
            var at = histFirst + slot;
            return slot >= 0 && slot < histN && at < rows.Count ? rows[at] : null; // the XML has more row elements than a small window shows
        }

        /// <summary>The state of a work order in a construction firm's words.</summary>
        private static string HistStatus(UndoHistory.Entry e)
        {
            if (e.Undone)
            {
                return "VOID (undone)";
            }

            if (BoringJobs.IsRunning(e.RootId))
            {
                return "IN PROGRESS";
            }

            var o = e.Outcome ?? "";
            var why = o.IndexOf(": ", StringComparison.Ordinal) >= 0 ? o.Substring(o.IndexOf(": ", StringComparison.Ordinal) + 2) : "";
            if (why.Length > 26)
            {
                why = why.Substring(0, 25) + "...";
            }

            if (o.StartsWith("Done"))
            {
                return "COMPLETE";
            }

            if (o.StartsWith("Blocked"))
            {
                return "SUSPENDED: " + why;
            }

            if (o.StartsWith("Stopped"))
            {
                return "STOPPED";
            }

            return e.Ended == 0UL ? "IN PROGRESS" : "ENDED";
        }

        private static string Clock(ulong worldTime)
        {
            var t = GameUtils.WorldTimeToElements(worldTime);
            return "Day " + t.Days + " " + t.Hours.ToString("00") + ":" + t.Minutes.ToString("00");
        }

        /// <summary>Two lines like a line on a daily work report: work order, date and time, metres, status; then the work (program) and materials used.</summary>
        internal static string HistText(UndoHistory.Entry e)
        {
            var when = Clock(e.Started);
            if (e.Ended != 0UL && e.Ended >= e.Started)
            {
                var end = GameUtils.WorldTimeToElements(e.Ended);
                when += "-" + end.Hours.ToString("00") + ":" + end.Minutes.ToString("00");
            }

            var p = e.Program ?? "";
            var mats = new List<KeyValuePair<string, int>>(e.Totals());
            mats.Sort((a, b) => b.Value.CompareTo(a.Value));
            var used = "";
            for (var i = 0; i < mats.Count && i < 2; i++)
            {
                used += (i > 0 ? ", " : "") + mats[i].Value + " " + Localization.Get(mats[i].Key);
            }

            // With project records the first line names where the work is (alignment and chainage); the time moves to the second line.
            var where = ProjectRecords.Label(e);
            if (where.Length > 0)
            {
                return "WO-" + e.Number.ToString("000") + "  " + where + "  " + e.Trail.Count + " m  " + HistStatus(e)
                    + "\n[B0AA9C]" + when + "  " + (p.Length > 12 ? p.Substring(0, 11) + "..." : p) + (used.Length > 0 ? "  |  " + used : "") + "[-]";
            }

            return "WO-" + e.Number.ToString("000") + "  " + when + "  " + e.Trail.Count + " m  " + HistStatus(e)
                + "\n[B0AA9C]" + (p.Length > 30 ? p.Substring(0, 29) + "..." : p) + (used.Length > 0 ? "  |  " + used : "") + "[-]";
        }

        private void HistoryAct(int slot, bool redo)
        {
            HistoryAct(HistRow(slot), redo);
        }

        private void HistoryAct(HistRecord e, bool redo)
        {
            if (e == null)
            {
                return;
            }

            if (!redo && UndoAmounts[undoMode] == 0 && !Confirmed("undo" + e.RootId, "void work order WO-" + e.Number.ToString("000") + " (the whole program)"))
            {
                return;
            }

            BoringService.RequestJob(consolePos, opener, carrierId, redo ? 8 : 7, e.RootId, redo ? 0 : UndoAmounts[undoMode]);
            status = (redo ? "Redo" : "Undo") + " requested.";
            HistoryLink.Refresh();
            tallyAt = -10f;
            RefreshBindings();
        }

        private void HookHold()
        {
            // Polled in Update with the game's own cursor and click state (mouse left button or the controller's submit),
            // because the arrows do not report hold events on their own.
        }

        /// <summary>In the wide (maximized) Carriers window the route list and the history list grow with their content, up to ten rows; the controls under them move down.</summary>
        public void SetWide(bool on, int drop)
        {
            wide = on;
            wideDrop = drop;
        }

        /// <summary>The live column's mirror of the route shows this many rows.</summary>
        public void SetMirrorRows(int n)
        {
            if (routeRows != null)
            {
                routeRows.Cap = n;
            }
        }

        private void Place(string id, int x, int y)
        {
            var v = GetChildById(id);
            if (v != null && v.ViewComponent != null)
            {
                v.ViewComponent.Position = new Vector2i(x, y);
            }
        }

        private void Resize(string id, int w, int h)
        {
            var v = GetChildById(id);
            if (v != null && v.ViewComponent != null)
            {
                v.ViewComponent.Size = new Vector2i(w, h);
            }
        }

        private void GrowLists()
        {
            var wantRoute = wide ? FieldbookCore.RowFit.Rows(6, MaxRoute, 26, wideDrop, 18, segs.Count) : 6;
            if (wantRoute != routeN)
            {
                routeN = wantRoute;
                routeRows.SetRows(routeN);
                var extra = (routeN - 6) * 26;
                Resize("sprQueueBg", 604, 190 + extra);
                var arrow = 74 + extra / 2;
                Resize("btnRowUp7", 30, arrow);
                Resize("btnRowDn7", 30, arrow);
                Place("btnRowDn7", 586, -(36 + arrow + 4));
                var edit = GetChildById("grpEdit");
                if (edit != null && edit.ViewComponent != null)
                {
                    edit.ViewComponent.Position = new Vector2i(0, -extra);
                }

                RefreshBindings();
            }

            var wantHist = wide ? FieldbookCore.RowFit.Rows(6, MaxHist, 44, wideDrop, 18, HistRows().Count) : 6;
            if (wantHist != histN)
            {
                histN = wantHist;
                var extra = (histN - 6) * 44;
                Resize("sprHistBg", 616, 280 + extra);
                Place("btnHNewer", 12, -(364 + extra));
                Place("lblHistPage", 170, -(370 + extra));
                Place("btnHOlder", 478, -(364 + extra));
                RefreshBindings();
            }
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            if (!Host.IsShown(PanelKind.Carrier))
            {
                return; // the Carriers app is not on show
            }

            GrowLists();
            PlaceHistThumb();
            if (histSeen != HistoryLink.Version)
            {
                histSeen = HistoryLink.Version; // the server has sent a joined player's work orders
                RefreshBindings();
            }

            HoldRepeat(_dt);
            if (btnStartMain == null)
            {
                btnStartMain = GetChildById("btnStart") as XUiC_SimpleButton;
            }

            if (Time.time - startBlockAt > 0.25f)
            {
                startBlockAt = Time.time;
                var why = StartBlockReason();
                if (why != startBlock)
                {
                    startBlock = why;
                    RefreshBindings();
                }
            }

            if (btnStartMain != null)
            {
                btnStartMain.Enabled = startBlock.Length == 0;
            }

            if (btnDelete == null)
            {
                btnDelete = GetChildById("btnDel") as XUiC_SimpleButton;
                btnClearAll = GetChildById("btnClearRoute") as XUiC_SimpleButton;
                btnToggleSeg = GetChildById("btnToggle") as XUiC_SimpleButton;
                btnMoveUp = GetChildById("btnUp") as XUiC_SimpleButton;
                btnMoveDown = GetChildById("btnDown") as XUiC_SimpleButton;
            }

            // Delete needs a chosen segment, Clear needs a route to clear (a chosen segment means there is one)
            if (btnDelete != null)
            {
                btnDelete.Enabled = Picked;
                if (btnToggleSeg != null) { btnToggleSeg.Enabled = Picked; }
                if (btnMoveUp != null) { btnMoveUp.Enabled = Picked && sel > 0; }
                if (btnMoveDown != null) { btnMoveDown.Enabled = Picked && sel < segs.Count - 1; }
            }

            if (btnClearAll != null)
            {
                btnClearAll.Enabled = segs.Count > 0;
            }

            if (levelsPanel != null && sel != levelsSel)
            {
                levelsSel = sel; // another segment: its levels, from the first
                levelsPanel.AttachSource(LevelsText, SetLevelsText, LevelsHead, ManholeStep);
            }

            if (Time.time - refreshAt > 1f)
            {
                refreshAt = Time.time;
                routeRows.Refresh();
                presetRows.Refresh();
                RefreshBindings(); // the live strip and the supply lights follow the machine
            }

            if (needRefresh)
            {
                needRefresh = false;
                RefreshEditor();
            }
        }

        private static string LenText(long v)
        {
            return v == 0 ? "until stopped" : v + " m";
        }

        // ---- model ----

        private static int PresetCount => BorePresets.All.Length + UserPresets.All.Count;

        private static string PresetNameAt(int i)
        {
            var builtIn = BorePresets.All.Length;
            return i < builtIn ? BorePresets.All[i].Name : UserPresets.All[i - builtIn].Name;
        }

        private static string PresetTextAt(int i)
        {
            var builtIn = BorePresets.All.Length;
            return i < builtIn ? BorePresets.All[i].Text : UserPresets.All[i - builtIn].Text;
        }

        /// <summary>The presets Previous and Next walk through: those matching the search words (in the name or the program), in the chosen order.</summary>
        private List<int> PresetOrder()
        {
            var words = (presetFilter ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var order = new List<int>();
            for (var i = 0; i < PresetCount; i++)
            {
                var hay = PresetNameAt(i) + " " + PresetTextAt(i);
                var all = true;
                foreach (var w in words)
                {
                    all = all && hay.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
                }

                if (all)
                {
                    order.Add(i);
                }
            }

            if (presetSorted)
            {
                order.Sort((a, b) => string.Compare(PresetNameAt(a), PresetNameAt(b), StringComparison.OrdinalIgnoreCase));
            }

            return order;
        }

        private void PresetsChanged()
        {
            if (presetRows != null)
            {
                presetRows.Refresh();
            }

            RefreshBindings();
        }

        /// <summary>The rows of the Presets tab: the presets that match the search, in the chosen order.</summary>
        private List<RowList.Row> PresetRows()
        {
            var builtIn = BorePresets.All.Length;
            return PresetOrder().ConvertAll(i => new RowList.Row { Text = PresetNameAt(i) + (i < builtIn ? "  [8A8478](built-in)[-]" : "  [8A8478](saved)[-]"), Progress = -1f });
        }

        /// <summary>A click on a preset row: its program (and, for a saved one, its machine settings) is loaded.</summary>
        private void ChoosePreset(int index)
        {
            if (Locked)
            {
                status = "The route is read-only while the program runs. Press STOP to edit it.";
                RefreshBindings();
                return;
            }

            if (index < 0 || index >= PresetCount)
            {
                return;
            }

            presetSel = index;
            var builtIn = BorePresets.All.Length;
            if (presetSel < builtIn)
            {
                ApplyMachine(); // built-in programs use the carrier's own machine settings: a saved preset browsed past a moment ago must not leave its settings behind
                LoadText(BorePresets.All[presetSel].Text, true);
            }
            else
            {
                var p = UserPresets.All[presetSel - builtIn];
                loadingPreset = true;
                sizeMode = p.Size; cbxSize.Value = BoreProfile.PositionOf(p.Size);
                tunnelMode = p.Tunnel; cbxTunnel.Value = p.Tunnel;
                frameMode = p.Frame; cbxFrame.Value = p.Frame;
                liningMode = p.Lining; cbxLining.Value = p.Lining;
                supportEvery = p.Support; cbxSupport.Value = p.Support;
                torchEvery = p.Torch; cbxTorch.Value = p.Torch;
                loadingPreset = false;
                LoadText(p.Text, true);
            }

            if (presetName != null)
            {
                presetName.Text = PresetNameAt(presetSel); // ready to rename, or to save over it
            }

            status = "Loaded preset: " + PresetLabel() + (presetSel >= builtIn ? ". Its machine settings are in force: tunnel lining " + (tunnelMode == 0 ? "none" : tunnelMode == 1 ? "cobblestone" : "concrete") + ", frames every " + supportEvery + " m, torches every " + torchEvery + " m." : "");
            PresetsChanged();
        }

        private void RenamePreset()
        {
            var at = presetSel - BorePresets.All.Length;
            if (at < 0 || at >= UserPresets.All.Count)
            {
                status = presetSel >= 0 ? "Built-in presets cannot be renamed. Press Copy to make one of your own." : "Pick one of your saved presets first.";
            }
            else if (UserPresets.Rename(at, presetName != null ? presetName.Text : ""))
            {
                status = "Renamed preset: " + UserPresets.All[at].Name;
            }
            else
            {
                status = "Type a new name first (one that no other preset has).";
            }

            PresetsChanged();
        }

        /// <summary>Copies the chosen preset, a built-in one too, into the player's own presets so it can be edited.</summary>
        private void CopyPreset()
        {
            if (presetSel < 0 || presetSel >= PresetCount)
            {
                status = "Pick a preset to copy first.";
                PresetsChanged();
                return;
            }

            var builtIn = BorePresets.All.Length;
            var source = presetSel < builtIn ? null : UserPresets.All[presetSel - builtIn];
            var name = UserPresets.UnusedCopyName(PresetNameAt(presetSel));
            var copy = source != null
                ? new UserPreset { Name = name, Text = source.Text, Size = source.Size, Tunnel = source.Tunnel, Frame = source.Frame, Lining = source.Lining, Support = source.Support, Torch = source.Torch }
                : new UserPreset { Name = name, Text = PresetTextAt(presetSel), Size = sizeMode, Tunnel = tunnelMode, Frame = frameMode, Lining = liningMode, Support = supportEvery, Torch = torchEvery };
            presetSel = builtIn + UserPresets.Save(copy);
            if (presetName != null)
            {
                presetName.Text = name;
            }

            status = "Copied to your presets as: " + name;
            PresetsChanged();
        }

        private string PresetLabel()
        {
            var builtIn = BorePresets.All.Length;
            if (presetSel < 0 || presetSel >= PresetCount)
            {
                return "none chosen";
            }

            var label = presetSel < builtIn ? BorePresets.All[presetSel].Name + " (built-in)" : UserPresets.All[presetSel - builtIn].Name + " (saved)";
            if ((presetFilter ?? "").Trim().Length > 0)
            {
                var order = PresetOrder();
                label += "  [" + (order.IndexOf(presetSel) + 1) + " of " + order.Count + " matches]";
            }

            return label;
        }

        private void SavePreset()
        {
            if (segs.Count == 0)
            {
                status = "Nothing to save: the queue is empty.";
                RefreshBindings();
                return;
            }

            var name = UserPresets.CleanName(presetName != null ? presetName.Text : "");
            if (name.Length == 0)
            {
                name = PresetNames.Unused(ProgramText(), UserPresets.All); // named the way the game names counties, from the program itself
            }

            var existed = UserPresets.All.Exists(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            var at = UserPresets.Save(new UserPreset { Name = name, Text = ProgramText(), Size = sizeMode, Tunnel = tunnelMode, Frame = frameMode, Lining = liningMode, Support = supportEvery, Torch = torchEvery });
            presetSel = BorePresets.All.Length + at;
            status = (existed ? "Replaced preset: " : "Saved preset: ") + name;
            PresetsChanged();
        }

        private void DeletePreset()
        {
            var at = presetSel - BorePresets.All.Length;
            if (at >= 0 && at < UserPresets.All.Count && !Confirmed("delPreset" + at, "delete preset " + UserPresets.All[at].Name))
            {
                return;
            }

            if (at < 0 || at >= UserPresets.All.Count)
            {
                status = "Pick one of your saved presets first (built-in ones cannot be deleted).";
            }
            else
            {
                status = "Deleted preset: " + UserPresets.All[at].Name;
                UserPresets.Remove(at);
                presetSel = -1;
            }

            PresetsChanged();
        }

        private void LoadText(string text, bool writeText)
        {
            BoreProgram parsed;
            string error;
            if (string.IsNullOrWhiteSpace(text))
            {
                segs.Clear();
                sel = -1;
                check = "Queue is empty";
            }
            else if (BoreProgram.TryParse(text, out parsed, out error))
            {
                segs.Clear();
                segs.AddRange(parsed.Segments);
                sel = segs.Count == 0 ? -1 : Math.Min(sel, segs.Count - 1);
                check = CheckText(parsed);
            }
            else
            {
                check = "Invalid: " + error;
            }

            Sync(writeText);
        }

        private string ProgramText()
        {
            var p = new BoreProgram();
            p.Segments.AddRange(segs);
            return p.ToString();
        }

        /// <summary>The queue is the program the console's own Start uses, so the radial and the window never disagree.</summary>
        private void PublishQueue()
        {
            BoreProgram parsed;
            string error;
            if (segs.Count > 0 && BoreProgram.TryParse(lastText, out parsed, out error))
            {
                BoringService.SelectCustom(parsed.ToString());
            }
            else
            {
                BoringService.ClearProgram();
            }
        }

        private void Sync(bool writeText)
        {
            lastText = ProgramText();
            if (carrierId != 0)
            {
                CarrierQueue.Store(carrierId, lastText);
            }

            PublishQueue();
            if (carrierId != 0)
            {
                RoutePreview.Set(carrierId, segs.Count > 0 ? lastText : "");
            }

            if (writeText)
            {
                syncing = true;
                program.Text = lastText;
                syncing = false;
            }

            needRefresh = true;
            if (routeRows != null)
            {
                routeRows.Refresh();
            }

            RefreshBindings();
        }

        /// <summary>Edits change the draft, and the chosen row of the queue follows it at once (unless the program is running, which locks the route).</summary>
        private void Edit(Action<Segment> change)
        {
            if (syncing)
            {
                return;
            }

            change(draft);
            BoreProgram.ClampAscent(draft);
            if (!Locked && sel >= 0 && sel < segs.Count)
            {
                segs[sel] = Clone(draft);
                Revalidate();
                Sync(true);
                return;
            }

            needRefresh = true;
            RefreshBindings();
        }

        private static Segment Clone(Segment s)
        {
            return s.Copy();
        }

        private static Segment NewDraft()
        {
            return new Segment { Kind = SegmentKind.Go, Dir = GoDir.Forward, Length = 10 };
        }

        /// <summary>The program checks out against what is in storage: null if fine, else the reason it cannot start.</summary>
        private string StorageProblem(BoreProgram prog)
        {
            var world = GameManager.Instance.World;
            var bag = carrierId != 0 ? (world.GetEntity(carrierId) as EntityVehicle)?.bag : opener?.bag;
            return BoringJobs.SteelDoorProblem(bag, opener, prog);
        }

        private string CheckText(BoreProgram prog)
        {
            var problem = StorageProblem(prog);
            return problem != null ? "Invalid: " + problem : "OK";
        }

        private void Revalidate()
        {
            if (segs.Count == 0)
            {
                check = "Queue is empty";
                if (status.StartsWith("Invalid"))
                {
                    status = "";
                }

                return;
            }

            BoreProgram parsed;
            string error;
            check = BoreProgram.TryParse(ProgramText(), out parsed, out error) ? CheckText(parsed) : "Invalid: " + error;
            if (check.StartsWith("Invalid"))
            {
                status = check; // the status line is always visible; the check text is only on one tab
            }
            else if (status.StartsWith("Invalid"))
            {
                status = ""; // the problem was fixed by this edit
            }
        }

        private static int KindIndex(Segment s)
        {
            if (s.Kind == SegmentKind.Go && s.Dir == GoDir.Manhole)
            {
                return 3;
            }

            return s.Kind == SegmentKind.Go && s.Dir == GoDir.ManholeDown ? 4 : (int)s.Kind;
        }

        private static void ChangeKind(Segment s, int index)
        {
            if (KindIndex(s) == index)
            {
                return;
            }

            switch (index)
            {
                case 1:
                    s.Kind = SegmentKind.Turn;
                    s.Left = true;
                    s.Angle = 90;
                    s.Radius = 8;
                    s.Length = 0;
                    break;
                case 2:
                    s.Kind = SegmentKind.Slope;
                    s.Ascend = false;
                    s.Rise = 1;
                    s.Run = 4;
                    s.Length = 4; // one run, the shortest slope: it climbs or dives a metre
                    break;
                case 4:
                    s.Kind = SegmentKind.Go;
                    s.Dir = GoDir.ManholeDown;
                    s.Length = 0;
                    break;
                case 3:
                    s.Kind = SegmentKind.Go;
                    s.Dir = GoDir.Manhole;
                    s.Length = 0;
                    break;
                default:
                    s.Kind = SegmentKind.Go;
                    s.Dir = GoDir.Forward;
                    s.Length = 10;
                    break;
            }
        }

        /// <summary>The chosen segment as program text when it is a manhole (for the levels page), else empty.</summary>
        private string LevelsText()
        {
            if (sel < 0 || sel >= segs.Count || !segs[sel].IsManhole)
            {
                return "";
            }

            var p = new BoreProgram();
            p.Segments.Add(Clone(segs[sel]));
            return p.ToString();
        }

        /// <summary>For the shaft diagram: the tunnel floor under the chosen manhole and the ground over it. It is the carrier's own height, moved by the slopes before the manhole in the route (so a prediction, marked), and the ground at the carrier (the manhole itself may be elsewhere).</summary>
        private int[] GroundInfo()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var v = carrierId != 0 && world != null ? world.GetEntity(carrierId) as EntityVehicle : null;
            if (v == null)
            {
                return null;
            }

            var y = (double)Mathf.Floor(v.position.y);
            var predicted = false;
            for (var i = 0; i < sel && i < segs.Count; i++)
            {
                var s = segs[i];
                if (s.Disabled)
                {
                    continue;
                }

                predicted = true;
                if (s.Kind == SegmentKind.Slope && s.Length > 0 && s.Run > 0)
                {
                    var dy = s.Length * (double)s.Rise / s.Run;
                    y += s.Ascend ? dy : -dy;
                }
            }

            var x = Mathf.FloorToInt(v.position.x);
            var z = Mathf.FloorToInt(v.position.z);
            int ground = world.GetTerrainHeight(x, z);
            if (ground <= 0)
            {
                ground = (int)world.GetHeightAt(x, z);
            }

            return new[] { (int)Math.Round(y), ground, predicted ? 1 : 0 };
        }

        private System.Collections.Generic.List<int> ManholeIndices()
        {
            var list = new System.Collections.Generic.List<int>();
            for (var i = 0; i < segs.Count; i++)
            {
                if (segs[i].IsManhole)
                {
                    list.Add(i);
                }
            }

            return list;
        }

        /// <summary>Which manhole the levels page is on, for its heading.</summary>
        private string LevelsHead()
        {
            var all = ManholeIndices();
            if (all.Count == 0)
            {
                return "";
            }

            var at = all.IndexOf(sel);
            if (at < 0)
            {
                return "The chosen segment is not a manhole. PREV or NEXT goes to one of the " + all.Count + ".";
            }

            var p = new BoreProgram();
            p.Segments.Add(Clone(segs[sel]));
            return "Manhole " + (at + 1) + " of " + all.Count + "   (route step " + (sel + 1) + ": " + p + ")";
        }

        /// <summary>The previous (-1) or next (1) manhole of the route becomes the chosen segment (the Route tab follows), with its own levels.</summary>
        private void ManholeStep(int by)
        {
            var all = ManholeIndices();
            if (all.Count == 0)
            {
                return;
            }

            var at = all.IndexOf(sel);
            var target = at < 0 ? (by > 0 ? all.FindIndex(i => i > sel) : all.FindLastIndex(i => i < sel)) : (at + by + all.Count) % all.Count;
            if (target < 0)
            {
                target = by > 0 ? 0 : all.Count - 1;
            }

            Select(all[target]);
        }

        /// <summary>The levels page changed the manhole: its levels and the length they give go into the chosen segment.</summary>
        private void SetLevelsText(string text)
        {
            BoreProgram p;
            string error;
            if (!BoreProgram.TryParse(text, out p, out error) || p.Segments.Count == 0)
            {
                return;
            }

            var made = p.Segments[0];
            Edit(s =>
            {
                s.Levels.Clear();
                s.Levels.AddRange(made.Levels);
                s.Length = made.Length;
            });
        }

        private void Select(int index)
        {
            if (segs.Count == 0)
            {
                return;
            }

            sel = Math.Max(0, Math.Min(segs.Count - 1, index));
            draft = Clone(segs[sel]); // load it into the editor; Update writes the draft back
            Sync(false);
        }

        private void AddSegment()
        {
            if (Locked)
            {
                status = "The route is read-only while the program runs. Press STOP to edit it.";
                RefreshBindings();
                return;
            }

            if (segs.Count >= BoreProgram.MaxSegments)
            {
                status = "Queue is full (" + BoreProgram.MaxSegments + " segments).";
                RefreshBindings();
                return;
            }

            var at = sel < 0 ? segs.Count : sel + 1;
            var added = Clone(draft);
            added.Disabled = false;
            segs.Insert(at, added);
            sel = at;
            status = "";
            Revalidate();
            Sync(true);
        }

        /// <summary>One of the + buttons: a new segment of that kind (0 go, 1 turn, 2 slope, 3 manhole) after the chosen row, with the usual starting values.</summary>
        private void AddNew(int kind)
        {
            if (Locked)
            {
                AddSegment(); // says the route is read-only
                return;
            }

            draft = NewDraft();
            ChangeKind(draft, kind);
            AddSegment();
        }

        /// <summary>Switch the selected segment on or off. Allowed while a program is stopped (Resume takes the change over), not while it runs.</summary>
        private void ToggleSegment()
        {
            if (Locked)
            {
                status = "The route is read-only while the program runs. Press STOP to edit it.";
                RefreshBindings();
                return;
            }

            if (sel < 0 || sel >= segs.Count)
            {
                status = "Pick a queue entry (Seg buttons) to switch on or off.";
                RefreshBindings();
                return;
            }

            segs[sel].Disabled = !segs[sel].Disabled;
            draft.Disabled = segs[sel].Disabled;
            status = "Segment " + (sel + 1) + (segs[sel].Disabled ? " is off: the machine skips it." : " is on.");
            Revalidate();
            Sync(true);
        }

        private void ClearRoute()
        {
            if (Locked)
            {
                status = "The route is read-only while the program runs. Press STOP to edit it.";
                RefreshBindings();
                return;
            }

            if (segs.Count > 0 && !Confirmed("clearRoute", "clear the whole route"))
            {
                return;
            }

            segs.Clear();
            sel = -1;
            status = "Route cleared.";
            Revalidate();
            Sync(true);
        }

        private void DeleteSegment()
        {
            if (Locked)
            {
                status = "The route is read-only while the program runs. Press STOP to edit it.";
                RefreshBindings();
                return;
            }

            if (sel < 0 || sel >= segs.Count)
            {
                return;
            }

            segs.RemoveAt(sel);
            sel = segs.Count == 0 ? -1 : Math.Min(sel, segs.Count - 1);
            Revalidate();
            Sync(true);
        }

        private void Move(int delta)
        {
            if (Locked)
            {
                status = "The route is read-only while the program runs. Press STOP to edit it.";
                RefreshBindings();
                return;
            }

            var to = sel + delta;
            if (sel < 0 || to < 0 || to >= segs.Count)
            {
                return;
            }

            var s = segs[sel];
            segs.RemoveAt(sel);
            segs.Insert(to, s);
            sel = to;
            Revalidate();
            Sync(true);
        }
        private void ApplyStep()
        {
            const long step = 1;

            cbxGoLen.incrementSize = step;
            cbxManLen.incrementSize = step;
            cbxSlopeLen.incrementSize = draft.Kind == SegmentKind.Slope ? draft.Run : step; // slopes go in whole runs
        }

        // ---- view ----

        /// <summary>A node of the route is chosen, so its controls show (with none, only the + buttons).</summary>
        private bool Picked => sel >= 0 && sel < segs.Count;

        private Segment Current
        {
            get { return draft; }
        }

        private void RefreshEditor()
        {
            var s = Current;
            syncing = true;
            switch (s.Kind)
            {
                case SegmentKind.Go:
                    cbxDir.SelectedIndex = Math.Max(0, Array.IndexOf(DirValues, s.Dir));
                    if (s.Dir == GoDir.Manhole || s.Dir == GoDir.ManholeDown)
                    {
                        cbxManDir.SelectedIndex = s.Dir == GoDir.ManholeDown ? 1 : 0;
                        cbxManLen.Value = s.Length;
                        cbxManLen.UpdateLabel(); // the text depends on the direction, not just the value
                        cbxManSide.SelectedIndex = s.ManSide;
                        cbxManHall.Value = s.ManHall;
                        cbxManHall.UpdateLabel();
                        cbxManLining.SelectedIndex = s.ManLining + 1;
                        cbxManDoor.SelectedIndex = s.ManDoor;
                        break;
                    }

                    cbxGoLen.Value = s.Length;
                    break;
                case SegmentKind.Turn:
                    cbxSide.SelectedIndex = s.Left ? 0 : 1;
                    cbxAngle.Value = s.Angle;
                    cbxRadius.Value = s.Radius;
                    break;
                default:
                    cbxAscend.SelectedIndex = s.Ascend ? 1 : 0;
                    cbxGrade.SelectedIndex = Math.Max(0, Array.IndexOf(BoreProgram.GradeRuns, s.Run));
                    cbxSlopeLen.Value = s.Length;
                    ApplyStep(); // the length arrows move by one run
                    break;
            }

            syncing = false;
        }

        private static string Describe(Segment s)
        {
            switch (s.Kind)
            {
                case SegmentKind.Go:
                    if (s.Dir == GoDir.Manhole || s.Dir == GoDir.ManholeDown)
                    {
                        return (s.Dir == GoDir.ManholeDown ? "Manhole down " : "Manhole up ") + (s.Length == 0 ? (s.Dir == GoDir.ManholeDown ? "to bedrock" : "to the surface") : s.Length + " m")
                            + (s.ManSide == 1 ? ", left" : s.ManSide == 2 ? ", right" : "")
                            + (s.ManHall > 0 ? ", hall " + s.ManHall + " m" : "")
                            + (s.ManDoor == 1 ? ", wood door" : s.ManDoor == 2 ? ", iron door" : s.ManDoor == 3 ? ", steel door" : "")
                            + (s.ManLining == 0 ? ", unlined" : s.ManLining == 1 ? ", cobblestone" : s.ManLining == 2 ? ", concrete" : "");
                    }

                    return DirNames[Math.Max(0, Array.IndexOf(DirValues, s.Dir))] + " " + LenText(s.Length);
                case SegmentKind.Turn:
                    return (s.Left ? "Turn left " : "Turn right ") + s.Angle + " deg, radius " + s.Radius;
                default:
                    return (s.Ascend ? "Climb " : "Dive ") + s.Rise + ":" + s.Run + " over " + (s.Length == 0 ? "until stopped" : s.Length + " m");
            }
        }

        /// <summary>A program is running or paused on this machine (the Route tab is read-only then).</summary>
        private bool Locked => liveText.StartsWith("RUNNING") || liveText.StartsWith("PAUSED");

        private const string Green = "[5FD35F]", Amber = "[F0B429]", Red = "[E0533D]", Dim = "[8A8478]", Off = "[-]";

        /// <summary>The server's last status answer is about this machine. A carrier is known by its id (it moves), a standing machine by its cell.</summary>
        private bool StatusIsMine => NetPackageTbmStatus.CachedCarrier == carrierId && (carrierId != 0 || NetPackageTbmStatus.CachedPos == consolePos);

        /// <summary>
        /// The segment being worked on or stopped at (0-based, -1 if none) with its traffic-light colour, marker and header word, read from the
        /// live status line (running: green, paused or waiting: amber) or the halted text (blocked by air, water, bedrock, protection: red;
        /// stopped by the player: amber).
        /// </summary>
        private int LiveSegment(out string colour, out string mark, out string head)
        {
            colour = Green;
            mark = ">> ";
            head = "RUNNING: ";
            if (Locked)
            {
                var m = System.Text.RegularExpressions.Regex.Match(liveText, @"segment (\d+)/(\d+)");
                if (!m.Success)
                {
                    return -1;
                }

                if (liveText.StartsWith("PAUSED") || liveText.Contains("Waiting:") || liveText.Contains("Shaft drill"))
                {
                    colour = Amber;
                    mark = "|| ";
                    head = "WAITING: ";
                }

                return int.Parse(m.Groups[1].Value) - 1;
            }

            var h = System.Text.RegularExpressions.Regex.Match(haltedText, @"^(Blocked|Stopped) after \d+ m \(segment (\d+) of");
            if (!h.Success)
            {
                return -1;
            }

            var blocked = h.Groups[1].Value == "Blocked";
            colour = blocked ? Red : Amber;
            mark = blocked ? "!! " : "|| ";
            head = blocked ? "BLOCKED: " : "STOPPED: ";
            return int.Parse(h.Groups[2].Value) - 1;
        }

        /// <summary>The line over the queue rows: the live state (when a program has run) and how long the route is.</summary>
        private string QueueText()
        {
            if (segs.Count == 0)
            {
                return "Queue is empty. Add a segment below.";
            }

            string live, mark, head;
            var cur = LiveSegment(out live, out mark, out head);
            double metres = 0;
            foreach (var s in segs)
            {
                metres += s.Kind == SegmentKind.Turn ? Math.PI * s.Radius * s.Angle / 180.0 : s.Length;
            }

            return (cur >= 0 ? live + head + Off : "") + "QUEUE: " + segs.Count + " segment(s), about " + (int)metres + " m";
        }

        /// <summary>The rows of the Route tab: one per segment, the running one marked, finished ones dim, switched off ones dim.</summary>
        private List<RowList.Row> RouteRows()
        {
            var rows = new List<RowList.Row>();
            string live, mark, head;
            var cur = LiveSegment(out live, out mark, out head);
            for (var i = 0; i < segs.Count; i++)
            {
                var text = (i + 1) + ".  " + Describe(segs[i]);
                if (segs[i].Disabled)
                {
                    text = Dim + (i + 1) + ".  (off)  " + Describe(segs[i]) + Off;
                }
                else if (cur >= 0)
                {
                    var tint = i < cur ? Dim : i == cur ? live : "";
                    text = tint + (i == cur ? mark : "") + text + (tint.Length > 0 ? Off : "");
                }

                rows.Add(new RowList.Row { Text = text, Progress = -1f });
            }

            return rows;
        }

        /// <summary>Where the machine is now: the carrier entity (it moves), else the console block.</summary>
        private Vector3 MachineAt()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var e = world != null && carrierId != 0 ? world.GetEntity(carrierId) : null;
            return e != null ? e.position : consolePos.ToVector3();
        }

        /// <summary>Why START would be refused (the same checks OnStart makes), or "" when it would go ahead.</summary>
        private string StartBlockReason()
        {
            if (segs.Count == 0)
            {
                return "Add a segment to the route to start.";
            }

            BoreProgram parsed;
            string error;
            if (!BoreProgram.TryParse(ProgramText(), out parsed, out error))
            {
                return "Invalid: " + error;
            }

            if (!parsed.HasEnabled)
            {
                return "Every segment is switched off: switch at least one on.";
            }

            if (GameManager.Instance == null || GameManager.Instance.World == null)
            {
                return "";
            }

            var problem = StorageProblem(parsed);
            return problem != null ? "Invalid: " + problem : "";
        }

        private void OnStart()
        {
            BoreProgram parsed;
            string error;
            if (segs.Count == 0)
            {
                check = "Queue is empty: add at least one segment first.";
                RefreshBindings();
                return;
            }

            var text = ProgramText();
            if (!BoreProgram.TryParse(text, out parsed, out error))
            {
                check = "Invalid: " + error;
                RefreshBindings();
                return;
            }

            if (!parsed.HasEnabled)
            {
                check = "Every segment is switched off: switch at least one on.";
                RefreshBindings();
                return;
            }

            var problem = StorageProblem(parsed);
            if (problem != null)
            {
                check = "Invalid: " + problem;
                RefreshBindings();
                return;
            }

            BoringService.SelectCustom(parsed.ToString());
            if (carrierId != 0)
            {
                BoringService.RequestHalted(consolePos, opener, carrierId, 9, speedPct);
            }

            BoringService.RequestStart(consolePos, opener, parsed.ToString(), carrierId, carrierId != 0 ? supportEvery : 0, carrierId != 0 ? torchEvery : 0, liningMode, carrierId != 0 ? frameMode : 0, sizeMode, carrierId != 0 ? tunnelMode : 0);
            RoutePreview.Clear(); // the real route takes its place on the map as it is bored
            status = "Start requested: " + parsed;
            RefreshBindings();
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            if (RowList.Binding(this, ref value, bindingName))
            {
                return true;
            }

            var s = Current;
            switch (bindingName)
            {
                case "tbmcbtn0":
                case "tbmcbtn1":
                case "tbmcbtn2":
                {
                    // START when idle, STOP while it runs, RESUME and DISCARD when it is stopped part way; a client cannot see the host's jobs, so it shows the server's last answer (START until there is one)
                    var state = SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer ? BoringJobs.ControlState(carrierId, consolePos) : StatusIsMine ? NetPackageTbmStatus.CachedControl : 0;
                    value = state == bindingName[7] - '0' ? "true" : "false";
                    return true;
                }
                case "tbmtitle":
                    value = carrierId != 0 ? "TUNNEL BORING MACHINE   CARRIER " + carrierId : "TUNNEL BORING MACHINE";
                    return true;
                case "tbmcheck":
                    value = check;
                    return true;
                case "tbmtally":
                    if (Time.time - tallyAt > 1f)
                    {
                        tallyAt = Time.time;
                        var tworld = GameManager.Instance?.World;
                        if (tworld == null)
                        {
                            value = ""; // the window is being built (or the world is gone): carrierId and opener are left over from the last session
                            return true;
                        }

                        var tbag = carrierId != 0 ? (tworld.GetEntity(carrierId) as EntityVehicle)?.bag : opener?.bag;
                        BoreProgram tprog;
                        string terr;
                        BoreProgram.TryParse(ProgramText(), out tprog, out terr);
                        tallyText = BoringJobs.SupplyLights(tbag, tprog, sizeMode, carrierId != 0 ? tunnelMode : 0, frameMode, carrierId != 0 ? supportEvery : 0, carrierId != 0 ? torchEvery : 0);
                        if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                        {
                            haltedText = BoringJobs.DescribeHalted(carrierId, consolePos);
                            liveText = BoringJobs.DescribeLive(carrierId, consolePos, out liveProgress);
                        }
                        else if (carrierId != 0 || consolePos != Vector3i.zero) // no machine yet while the window is being built
                        {
                            // Not the host: ask the server, and show its last answer for this machine.
                            SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(
                                NetPackageManager.GetPackage<NetPackageTbmCommand>().Setup(consolePos, false, "", 0, carrierId, 0, 0, 0, 4));
                            var fresh = StatusIsMine;
                            haltedText = fresh ? NetPackageTbmStatus.CachedHalted : "";
                            liveText = fresh ? NetPackageTbmStatus.CachedLive : "";
                            liveProgress = fresh ? NetPackageTbmStatus.CachedProgress : 0f;
                        }

                        previewText = BoringJobs.ProgramSummary(tprog);
                    }

                    value = tallyText;
                    return true;
                case "tbmpreset":
                    value = "Preset: " + PresetLabel();
                    return true;
                case "tbmstatus":
                    var shown = liveText.Length > 0 ? liveText : haltedText;
                    value = status + (status.Length > 0 && shown.Length > 0 ? "\n" : "") + shown;
                    if (startBlock.Length > 0 && shown.Length == 0 && !status.StartsWith("Invalid"))
                    {
                        value = startBlock + (status.Length > 0 ? "\n" + status : ""); // why START is greyed, while the carrier is idle
                    }
                    return true;
                case "tbmprogress":
                    value = liveProgress.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                    return true;
                case "tbmpreview":
                    value = previewText;
                    return true;
                case "tbmqueue":
                    value = QueueText();
                    return true;
                case "tbmedit":
                    value = Locked ? "false" : "true";
                    return true;
                case "tbmlocked":
                    value = Locked ? "true" : "false";
                    return true;
                case "tbmtab0":
                case "tbmtab1":
                case "tbmtab2":
                case "tbmtab3":
                case "tbmtab4":
                    value = tabIndex == bindingName[bindingName.Length - 1] - '0' ? "true" : "false";
                    return true;
                case "tbmhdetail":
                    value = Selected() != null ? "true" : "false";
                    return true;
                case "tbmhlist":
                    value = Selected() == null ? "true" : "false";
                    return true;
                case "tbmhdetailtext":
                    var chosen = Selected();
                    value = chosen != null ? chosen.Detail : "";
                    return true;
                case "tbmhdundo":
                    var du = Selected();
                    value = du != null && !du.Undone ? "true" : "false";
                    return true;
                case "tbmhdredo":
                    var dr = Selected();
                    value = dr != null && dr.Undone ? "true" : "false";
                    return true;
                case "tbmhpage":
                    HistRow(0);
                    var allRows = HistRows();
                    value = !HistoryLink.Answered ? "Asking the server..." : allRows.Count == 0 ? "No work orders yet" : (histFirst + 1) + " to " + Math.Min(allRows.Count, histFirst + histN) + " of " + allRows.Count + " work orders, " + HistNetMetres(allRows) + " m net";
                    return true;
                case "tbmhik0":
                case "tbmhik1":
                case "tbmhik2":
                case "tbmhik3":
                    // outline on the + button of the chosen node's kind (both manhole directions share the fourth button)
                    value = Picked && Math.Min(KindIndex(s), 3) == bindingName[bindingName.Length - 1] - '0' ? "true" : "false";
                    return true;
                case "tbmgo":
                    value = (Picked && s.Kind == SegmentKind.Go && s.Dir != GoDir.Manhole && s.Dir != GoDir.ManholeDown) ? "true" : "false";
                    return true;
                case "tbmmanhole":
                    value = (Picked && s.Kind == SegmentKind.Go && (s.Dir == GoDir.Manhole || s.Dir == GoDir.ManholeDown)) ? "true" : "false";
                    return true;
                case "tbmturn":
                    value = (Picked && s.Kind == SegmentKind.Turn) ? "true" : "false";
                    return true;
                case "tbmslope":
                    value = (Picked && s.Kind == SegmentKind.Slope) ? "true" : "false";
                    return true;
            }

            if (bindingName.StartsWith("tbmh") && SlotOf(bindingName[bindingName.Length - 1]) >= 0 && bindingName != "tbmhdetail" && bindingName != "tbmhlist" && bindingName != "tbmhpage")
            {
                var row = HistRow(SlotOf(bindingName[bindingName.Length - 1]));
                switch (bindingName.Substring(0, bindingName.Length - 1))
                {
                    case "tbmhshow":
                        value = row != null && Selected() == null ? "true" : "false";
                        return true;
                    case "tbmhrow":
                        value = row != null ? row.Text : "";
                        return true;
                    case "tbmhundo":
                        value = row != null && !row.Undone ? "true" : "false";
                        return true;
                    case "tbmhredo":
                        value = row != null && row.Undone ? "true" : "false";
                        return true;
                }
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

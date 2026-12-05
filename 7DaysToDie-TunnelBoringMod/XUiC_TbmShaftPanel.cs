using System;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The shaft digger panel inside the laptop's SHAFT DIGGERS app: the settings of the chosen digger (direction, depth, lining), its live state, and
    /// START, STOP, RESUME and CLEAR. The laptop points it at a digger with <see cref="Attach"/>; it is never opened or closed on its own. A digger a tunnel
    /// job spawned is shown read-only: its options come from the manhole segment of the tunnel program.
    /// </summary>
    [Preserve]
    public class XUiC_TbmShaftPanel : TbmPanelBase
    {
        private Digger digger;
        private XUiC_ComboBoxInt cbxDir, cbxLining;
        private XUiC_ComboBoxInt cbxLvDepth, cbxLvSide, cbxLvExit, cbxLvHall, cbxLvDoor, cbxLvLining;
        private RowList levelRows, histRows;
        private int histSel;      // the chosen work order (index into the shaft's history, newest first)
        private string suppliesText = "";
        private float suppliesAt = -10f;
        private int tab = 1;   // 1 the levels (and the shaft's direction and lining), 2 supplies, 3 history
        private int levelSel;  // the chosen level (index into the segment's levels)
        private bool loading;
        private string check = "";
        private float refreshAt;

        /// <summary>The digger the panel shows (null: none known).</summary>
        public Digger Current { get { return digger; } }

        private EntityPlayerLocal Player { get { return xui.playerUI.entityPlayer as EntityPlayerLocal; } }

        private static bool Shown { get { return LaptopWindows.Open[7] && !LaptopWindows.Min[7]; } }

        public override void Init()
        {
            base.Init();
            cbxDir = Int("cbxShDir");
            cbxLining = Int("cbxShLining");
            cbxDir.CustomValueFormatter = v => v == 0 ? "down" : "up";
            cbxLining.CustomValueFormatter = v => v == 0 ? "none" : v == 1 ? "cobblestone" : "concrete";
            cbxDir.OnValueChanged += (_, o, n) => { cbxLvDepth.UpdateLabel(); Save(); };
            cbxLining.OnValueChanged += (_, o, n) => Save();
            InitLevels();
            InitHistory();
            Hook("btnShStart", OnStart);
            Hook("btnShStop", OnStop);
            Hook("btnShResume", OnResume);
            Hook("btnShClear", OnClear);
        }

        /// <summary>The laptop points the panel at a digger (the panel is never opened, so this is its OnOpen).</summary>
        public void Attach(Digger d)
        {
            digger = d;
            check = "";
            status = "";
            levelSel = 0;
            histSel = 0;
            suppliesAt = -10f;
            LoadFields();
            LoadLevel();
            RefreshBindings();
        }

        private BoreProgram CurrentProgram()
        {
            BoreProgram p;
            string error;
            if (digger != null && digger.Program.Length > 0 && BoreProgram.TryParse(digger.Program, out p, out error) && p.Segments.Count > 0 && p.Segments[0].IsManhole)
            {
                return p;
            }

            p = new BoreProgram();
            p.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.ManholeDown, Length = 0 });
            return p;
        }

        private void LoadFields()
        {
            if (digger == null || digger.Spawned)
            {
                return;
            }

            var seg = CurrentProgram().Segments[0];
            var v = MachineSettings.ForDigger(digger.Id);
            loading = true; // setting the boxes must not write the values back
            try
            {
                cbxDir.Value = seg.Dir == GoDir.ManholeDown ? 0 : 1;
                cbxLining.Value = Math.Max(0, Math.Min(v[3], 2));
            }
            finally
            {
                loading = false;
            }
        }

        /// <summary>
        /// The shaft goes as far as its levels say: down to its deepest level, or to bedrock (to the surface, up) when the last level is the bottom one.
        /// A shaft with no levels has no depth of its own and runs to bedrock or the surface.
        /// </summary>
        private static void Normalise(Segment seg)
        {
            var last = seg.Levels.Count > 0 ? seg.Levels[seg.Levels.Count - 1] : null;
            seg.Length = last == null || last.Bottom ? 0 : last.Depth;
        }

        /// <summary>The stored program with the direction box applied (it keeps the levels) and the length its levels give.</summary>
        private BoreProgram Build()
        {
            var p = CurrentProgram();
            var seg = p.Segments[0];
            seg.Dir = cbxDir.Value == 0 ? GoDir.ManholeDown : GoDir.Manhole;
            Normalise(seg);
            return p;
        }

        private string ProgramText()
        {
            return Build().ToString();
        }

        private void Save()
        {
            if (loading || digger == null || digger.Spawned)
            {
                return;
            }

            var built = Build();
            ShaftDiggers.SetProgram(digger, built.ToString());
            LoadLevel();
            var v = MachineSettings.ForDigger(digger.Id);
            v[3] = (int)cbxLining.Value;
            MachineSettings.SetForDigger(digger.Id, v);
            check = "";
            RefreshBindings();
        }

        // ---- levels tab ----

        private static readonly string[] Doors = { "none", "wood", "iron", "steel" };
        private static readonly string[] Linings = { "as shaft", "none", "cobblestone", "concrete" };

        private void InitLevels()
        {
            cbxLvDepth = Int("cbxLvDepth");
            cbxLvSide = Int("cbxLvSide");
            cbxLvExit = Int("cbxLvExit");
            cbxLvHall = Int("cbxLvHall");
            cbxLvDoor = Int("cbxLvDoor");
            cbxLvLining = Int("cbxLvLining");
            cbxLvDepth.CustomValueFormatter = v => v > BoreProgram.MaxLevelDepth ? (cbxDir.Value == 0 ? "bedrock" : "surface") : v + " m";
            cbxLvSide.CustomValueFormatter = v => v == 0 ? "north" : v == 1 ? "east" : v == 2 ? "south" : "west";
            cbxLvExit.CustomValueFormatter = v => v == 0 ? "none" : "hallway";
            cbxLvHall.CustomValueFormatter = v => v == 0 ? "min (" + BoreProgram.MinHallway + " m)" : v + " m";
            cbxLvDoor.CustomValueFormatter = v => Doors[Math.Max(0, Math.Min(v, 3))];
            cbxLvLining.CustomValueFormatter = v => Linings[Math.Max(0, Math.Min(v, 3))];

            cbxLvDepth.OnValueChanged += (_, o, n) => EditLevel(l =>
            {
                l.Bottom = n > BoreProgram.MaxLevelDepth;
                l.Depth = l.Bottom ? 0 : (int)n;
            });
            cbxLvSide.OnValueChanged += (_, o, n) => { if (!loading) { LoadExit(); } };
            cbxLvExit.OnValueChanged += (_, o, n) => EditLevel(l =>
            {
                var side = (int)cbxLvSide.Value;
                Log.Out("[" + TunnelBoringModApi.ModId + "] Shaft level " + (levelSel + 1) + ": exit on side " + side + " set to " + n);
                var on = l.ExitOn(side);
                if (n == 1 && on == null)
                {
                    l.Exits.Add(new ShaftExit { Side = side });
                    l.Exits.Sort((a, b) => a.Side - b.Side);
                }
                else if (n == 0 && on != null)
                {
                    l.Exits.Remove(on);
                }
            });
            cbxLvHall.OnValueChanged += (_, o, n) =>
            {
                if (!loading && (n == 1 || n == 2)) // a hallway is 3 to 24 m, or 0 for the minimum
                {
                    loading = true;
                    cbxLvHall.Value = n > o ? BoreProgram.MinHallway : 0;
                    cbxLvHall.UpdateLabel();
                    loading = false;
                    n = cbxLvHall.Value;
                }

                EditExit(x => x.Hall = (int)n);
            };
            cbxLvDoor.OnValueChanged += (_, o, n) => EditExit(x => x.Door = (int)n);
            cbxLvLining.OnValueChanged += (_, o, n) => EditExit(x => x.Lining = (int)n - 1);

            Hook("btnShTab1", () => SetTab(1));
            Hook("btnLvAdd", OnAddLevel);
            Hook("btnLvDel", OnRemoveLevel);

            levelRows = new RowList(4, 4, LevelRows, () => levelSel, n => { levelSel = n; LoadLevel(); });
            levelRows.Wire(this, () => { levelRows.Refresh(); RefreshBindings(); });
        }

        private void SetTab(int t)
        {
            tab = t;
            suppliesAt = -10f;
            if (t == 1)
            {
                LoadLevel();
            }

            RefreshBindings();
        }

        private ShaftLevel Sel(Segment seg)
        {
            return levelSel >= 0 && levelSel < seg.Levels.Count ? seg.Levels[levelSel] : null;
        }

        private static string ExitText(ShaftExit e)
        {
            return BoreProgram.SideLetters[e.Side] + (e.Hall > 0 ? e.Hall.ToString() : "") + (e.Door == 1 ? "w" : e.Door == 2 ? "i" : e.Door == 3 ? "s" : "");
        }

        private System.Collections.Generic.List<RowList.Row> LevelRows()
        {
            var rows = new System.Collections.Generic.List<RowList.Row>();
            if (digger == null || digger.Spawned)
            {
                return rows;
            }

            var seg = Build().Segments[0];
            for (var i = 0; i < seg.Levels.Count; i++)
            {
                var l = seg.Levels[i];
                var exits = l.Exits.Count == 0 ? "no exits" : string.Join(" ", l.Exits.ConvertAll(ExitText).ToArray());
                var where = l.Bottom ? (seg.Dir == GoDir.ManholeDown ? "bedrock" : "surface") : l.Depth + " m";
                rows.Add(new RowList.Row { Text = (i + 1) + ".  " + where + "   " + exits, Progress = -1f });
            }

            return rows;
        }

        /// <summary>Show the chosen level in the editor boxes (the boxes' limits keep the levels in order and 4 m apart).</summary>
        private void LoadLevel()
        {
            if (digger == null || digger.Spawned || cbxLvDepth == null)
            {
                return;
            }

            var seg = Build().Segments[0];
            levelSel = Math.Min(levelSel, seg.Levels.Count - 1);
            var l = Sel(seg);
            loading = true;
            try
            {
                if (l != null)
                {
                    var lo = (levelSel > 0 ? seg.Levels[levelSel - 1].Depth : 0) + BoreProgram.MinLevelGap;
                    var last = levelSel + 1 >= seg.Levels.Count;
                    var reach = BoreProgram.MaxLevelDepth; // above a bottom level
                    var hi = last ? BoreProgram.MaxLevelDepth + 1 : (seg.Levels[levelSel + 1].Bottom ? Math.Min(reach, BoreProgram.MaxLevelDepth) : seg.Levels[levelSel + 1].Depth - BoreProgram.MinLevelGap); // the last level may also go to the bottom (one step past 255)
                    hi = Math.Max(hi, lo);
                    cbxLvDepth.Min = 0;
                    cbxLvDepth.Max = hi;
                    cbxLvDepth.Min = lo;
                    cbxLvDepth.Value = l.Bottom ? BoreProgram.MaxLevelDepth + 1 : l.Depth;
                    cbxLvDepth.UpdateLabel();
                }

                LoadExit();
            }
            finally
            {
                loading = false;
            }

            levelRows.Refresh();
        }

        private void LoadExit()
        {
            var wasLoading = loading;
            loading = true;
            try
            {
                var seg = Build().Segments[0];
                var l = Sel(seg);
                var x = l != null ? l.ExitOn((int)cbxLvSide.Value) : null;
                cbxLvExit.Value = x != null ? 1 : 0;
                cbxLvHall.Value = x != null ? x.Hall : 0;
                cbxLvDoor.Value = x != null ? x.Door : 0;
                cbxLvLining.Value = x != null ? x.Lining + 1 : 0;
                cbxLvSide.UpdateLabel();
                cbxLvExit.UpdateLabel();
                cbxLvHall.UpdateLabel();
                cbxLvDoor.UpdateLabel();
                cbxLvLining.UpdateLabel();
            }
            finally
            {
                loading = wasLoading;
            }
        }

        /// <summary>Change the stored program through its segment, keeping it valid: a change the parser would refuse is dropped and the boxes show the stored values again.</summary>
        private bool Edit(Action<Segment> change)
        {
            if (loading || digger == null || digger.Spawned)
            {
                return false;
            }

            var p = Build();
            change(p.Segments[0]);
            Normalise(p.Segments[0]);
            var text = p.ToString();
            BoreProgram parsed;
            string error;
            if (!BoreProgram.TryParse(text, out parsed, out error))
            {
                check = "Not allowed: " + error;
                LoadLevel();
                RefreshBindings();
                return false;
            }

            ShaftDiggers.SetProgram(digger, text);
            check = "";
            LoadLevel();
            RefreshBindings();
            return true;
        }

        private void EditLevel(Action<ShaftLevel> change)
        {
            Edit(seg =>
            {
                var l = Sel(seg);
                if (l != null)
                {
                    change(l);
                }
            });
        }

        private void EditExit(Action<ShaftExit> change)
        {
            if (loading)
            {
                return;
            }

            var side = (int)cbxLvSide.Value;
            Edit(seg =>
            {
                var l = Sel(seg);
                if (l == null)
                {
                    return;
                }

                var x = l.ExitOn(side);
                if (x == null) // touching an exit's hallway, door or lining makes the exit
                {
                    x = new ShaftExit { Side = side };
                    l.Exits.Add(x);
                    l.Exits.Sort((a, b) => a.Side - b.Side);
                }

                change(x);
            });
        }

        // ---- history tab ----

        private void InitHistory()
        {
            Hook("btnShTab2", () => SetTab(2));
            Hook("btnShTab3", () => SetTab(3));
            Hook("btnShHUndo", () => HistoryAct(false));
            Hook("btnShHRedo", () => HistoryAct(true));
            histRows = new RowList(10, 4, HistoryRows, () => histSel, n => histSel = n);
            histRows.Wire(this, () => { histRows.Refresh(); RefreshBindings(); });
        }

        /// <summary>The work orders this digger has run, newest first (the history lives on the host).</summary>
        private System.Collections.Generic.List<UndoHistory.Entry> HistEntries()
        {
            var list = new System.Collections.Generic.List<UndoHistory.Entry>();
            var player = Player;
            if (digger == null || digger.Spawned || player == null || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return list;
            }

            for (var i = UndoHistory.All.Count - 1; i >= 0; i--)
            {
                var e = UndoHistory.All[i];
                if (e.OwnerId == player.entityId && e.CarrierId == 0 && e.Console == digger.Pos)
                {
                    list.Add(e);
                }
            }

            return list;
        }

        private System.Collections.Generic.List<RowList.Row> HistoryRows()
        {
            var rows = new System.Collections.Generic.List<RowList.Row>();
            foreach (var e in HistEntries())
            {
                rows.Add(new RowList.Row { Text = XUiC_TbmWindow.HistText(e), Progress = -1f });
            }

            return rows;
        }

        private void HistoryAct(bool redo)
        {
            var all = HistEntries();
            if (histSel < 0 || histSel >= all.Count)
            {
                status = "Choose a work order first.";
                RefreshBindings();
                return;
            }

            var e = all[histSel];
            if (!redo && !Confirmed("shundo" + e.RootId, "void work order WO-" + e.Number.ToString("000") + " (the whole shaft job)"))
            {
                return;
            }

            BoringService.RequestJob(digger.Pos, Player, 0, redo ? 8 : 7, e.RootId, 0);
            status = (redo ? "Redo" : "Undo") + " requested.";
            suppliesAt = -10f;
            RefreshBindings();
        }

        private string Supplies()
        {
            if (Time.time - suppliesAt > 1f)
            {
                suppliesAt = Time.time;
                var world = GameManager.Instance != null ? GameManager.Instance.World : null;
                var player = Player;
                suppliesText = world == null || player == null || digger == null || digger.Spawned
                    ? ""
                    : BoringJobs.ShaftSupplies(player.bag, Build(), (int)cbxLining.Value);
            }

            return suppliesText;
        }

        private bool HasLevels()
        {
            return digger != null && !digger.Spawned && Build().Segments[0].Levels.Count > 0;
        }

        private void OnAddLevel()
        {
            string problem = null;
            if (Edit(seg =>
            {
                var hasBottom = seg.Levels.Count > 0 && seg.Levels[seg.Levels.Count - 1].Bottom;
                var cap = BoreProgram.MaxLevelDepth - (hasBottom ? BoreProgram.MinLevelGap : 0);
                var above = seg.Levels.Count - (hasBottom ? 1 : 0); // levels with a depth of their own
                var last = above > 0 ? seg.Levels[above - 1].Depth : 0;
                var depth = last + 8 <= cap ? last + 8 : last + BoreProgram.MinLevelGap;
                if (seg.Levels.Count >= BoreProgram.MaxLevels)
                {
                    problem = "A shaft has at most " + BoreProgram.MaxLevels + " levels.";
                }
                else if (depth > cap)
                {
                    problem = "No room for another level: make the shaft deeper first.";
                }
                else
                {
                    seg.Levels.Insert(above, new ShaftLevel { Depth = depth }); // a bottom level stays last
                    levelSel = above;
                }
            }) && problem != null)
            {
                check = problem;
            }
            else if (problem == null)
            {
                loading = true; // a new level starts with the editor at its defaults: north, no exit
                cbxLvSide.Value = 0;
                cbxLvSide.UpdateLabel();
                loading = false;
            }

            LoadLevel();
            RefreshBindings();
        }

        private void OnRemoveLevel()
        {
            Edit(seg =>
            {
                var l = Sel(seg);
                if (l != null)
                {
                    seg.Levels.Remove(l);
                }
            });
        }

        private void OnStart()
        {
            if (digger == null || digger.Spawned)
            {
                return;
            }

            BoreProgram parsed;
            string error;
            var text = ProgramText();
            if (!BoreProgram.TryParse(text, out parsed, out error))
            {
                check = "Invalid: " + error;
                RefreshBindings();
                return;
            }

            ShaftDiggers.SetProgram(digger, text);
            BoringService.RequestStart(digger.Pos, Player, parsed.ToString(), 0, 0, 0, (int)cbxLining.Value);
            check = "";
            status = "Start requested: " + parsed;
            RefreshBindings();
        }

        private void OnStop()
        {
            if (digger == null)
            {
                return;
            }

            BoringService.RequestStop(digger.Pos);
            status = "Stop requested.";
            RefreshBindings();
        }

        private void OnResume()
        {
            if (digger == null)
            {
                return;
            }

            BoringService.RequestHalted(digger.Pos, Player, 0, 2);
            status = "Resume requested.";
            RefreshBindings();
        }

        private void OnClear()
        {
            if (digger == null || !Confirmed("shclear", "clear the stopped program"))
            {
                return;
            }

            BoringService.RequestHalted(digger.Pos, Player, 0, 3);
            status = "Clear requested.";
            RefreshBindings();
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            if (!Shown)
            {
                return;
            }

            HoldRepeat(_dt);
            if (Time.time - refreshAt > 0.5f)
            {
                refreshAt = Time.time;
                levelRows.Refresh();
                histRows.Refresh();
                RefreshBindings(); // the live line follows the job
            }
        }

        private string Live(out float progress)
        {
            progress = 0f;
            return digger == null ? "" : BoringJobs.DescribeShaft(digger.Pos, out progress);
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            float progress;
            if (RowList.Binding(ref value, bindingName))
            {
                return true;
            }

            switch (bindingName)
            {
                case "tbmshlvl":
                    value = HasLevels() ? "true" : "false";
                    return true;
                case "tbmshnolvl":
                    value = HasLevels() ? "false" : "true";
                    return true;
                case "tbmshpage0":
                    value = digger != null && !digger.Spawned && tab == 0 ? "true" : "false";
                    return true;
                case "tbmshpage1":
                    value = digger != null && !digger.Spawned && tab == 1 ? "true" : "false";
                    return true;
                case "tbmshpage2":
                    value = digger != null && !digger.Spawned && tab == 2 ? "true" : "false";
                    return true;
                case "tbmshpage3":
                    value = digger != null && !digger.Spawned && tab == 3 ? "true" : "false";
                    return true;
                case "tbmshsupplies":
                    value = tab == 2 ? Supplies() : "";
                    return true;
                case "tbmshhistnote":
                    value = !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer ? "History is shown on the host."
                        : histRows != null && histRows.Count == 0 ? "No work orders yet. Each START is one work order; UNDO takes the shaft back out." : "";
                    return true;
                case "tbmshhas":
                    value = digger != null ? "true" : "false";
                    return true;
                case "tbmshnone":
                    value = digger == null ? "true" : "false";
                    return true;
                case "tbmshedit":
                    value = digger != null && !digger.Spawned ? "true" : "false";
                    return true;
                case "tbmshspawned":
                    value = digger != null && digger.Spawned ? "true" : "false";
                    return true;
                case "tbmshhead":
                    value = digger == null ? "" : "Shaft digger " + digger.Id + (digger.Spawned ? ", spawned by a tunnel job" : ", placed by hand") + "   at " + digger.Pos.x + " " + digger.Pos.y + " " + digger.Pos.z;
                    return true;
                case "tbmshnote":
                {
                    var job = digger != null ? BoringJobs.JobAtConsole(digger.Pos) : null;
                    value = digger == null ? "" : "Driven by tunnel job " + digger.ParentJob + ". Its depth, side, hallway, door and lining are set on the manhole segment in the carrier's route."
                        + (job != null ? "\nProgram: " + job.Program : "");
                    return true;
                }

                case "tbmshprog":
                    value = digger == null || digger.Spawned ? "" : "Program: " + ProgramText();
                    return true;
                case "tbmshlive":
                    value = Live(out progress);
                    return true;
                case "tbmshprogress":
                    Live(out progress);
                    value = progress > 0f ? Math.Min(1f, progress).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "0";
                    return true;
                case "tbmshcheck":
                    value = check.Length > 0 ? check : status;
                    return true;
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

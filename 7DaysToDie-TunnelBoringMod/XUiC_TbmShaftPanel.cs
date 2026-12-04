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
        private XUiC_ComboBoxInt cbxDir, cbxLen, cbxLining;
        private XUiC_ComboBoxInt cbxLvDepth, cbxLvSide, cbxLvExit, cbxLvHall, cbxLvDoor, cbxLvLining;
        private RowList levelRows;
        private int tab;       // 0 the shaft, 1 its levels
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
            cbxLen = Int("cbxShLen");
            cbxLining = Int("cbxShLining");
            cbxDir.CustomValueFormatter = v => v == 0 ? "down" : "up";
            cbxLen.CustomValueFormatter = v => v == 0 ? (cbxDir.Value == 0 ? "to bedrock" : "to the surface") : v + " m";
            cbxLining.CustomValueFormatter = v => v == 0 ? "none" : v == 1 ? "cobblestone" : "concrete";
            cbxDir.OnValueChanged += (_, o, n) => { cbxLen.UpdateLabel(); Save(); };
            cbxLen.OnValueChanged += (_, o, n) => Save();
            cbxLining.OnValueChanged += (_, o, n) => Save();
            InitLevels();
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
                cbxLen.Value = seg.Length;
                cbxLining.Value = Math.Max(0, Math.Min(v[3], 2));
                cbxLen.UpdateLabel();
            }
            finally
            {
                loading = false;
            }
        }

        /// <summary>The stored program with the direction and depth boxes applied (it keeps the levels). A bounded shaft is never shorter than its deepest level.</summary>
        private BoreProgram Build()
        {
            var p = CurrentProgram();
            var seg = p.Segments[0];
            seg.Dir = cbxDir.Value == 0 ? GoDir.ManholeDown : GoDir.Manhole;
            seg.Length = (int)cbxLen.Value;
            var deepest = 0; // the deepest level with a depth of its own (a bottom level follows the end of the shaft)
            foreach (var l in seg.Levels)
            {
                deepest = Math.Max(deepest, l.Depth);
            }

            if (seg.Length > 0 && seg.Length < deepest + (seg.Levels.Count > 0 && seg.Levels[seg.Levels.Count - 1].Bottom ? BoreProgram.MinLevelGap : 0))
            {
                seg.Length = deepest + (seg.Levels.Count > 0 && seg.Levels[seg.Levels.Count - 1].Bottom ? BoreProgram.MinLevelGap : 0);
            }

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
            if (built.Segments[0].Length != (int)cbxLen.Value) // the depth box was taken below a level: it follows the level
            {
                loading = true;
                cbxLen.Value = built.Segments[0].Length;
                cbxLen.UpdateLabel();
                loading = false;
            }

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
            cbxLvDepth.CustomValueFormatter = v => v > BoreProgram.MaxLevelDepth ? (cbxLen.Value > 0 ? "end of shaft" : cbxDir.Value == 0 ? "bedrock" : "surface") : v + " m";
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

            Hook("btnShTab0", () => SetTab(0));
            Hook("btnShTab1", () => SetTab(1));
            Hook("btnLvAdd", OnAddLevel);
            Hook("btnLvDel", OnRemoveLevel);

            levelRows = new RowList(4, 5, LevelRows, () => levelSel, n => { levelSel = n; LoadLevel(); });
            levelRows.Wire(this, () => { levelRows.Refresh(); RefreshBindings(); });
        }

        private void SetTab(int t)
        {
            tab = t;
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
                var where = l.Bottom ? (seg.Length > 0 ? "end" : seg.Dir == GoDir.ManholeDown ? "bedrock" : "surface") : l.Depth + " m";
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
                    var reach = (seg.Length > 0 ? seg.Length : BoreProgram.MaxLevelDepth + BoreProgram.MinLevelGap) - BoreProgram.MinLevelGap; // above a bottom level
                    var hi = last ? BoreProgram.MaxLevelDepth + 1 : (seg.Levels[levelSel + 1].Bottom ? Math.Min(reach, BoreProgram.MaxLevelDepth) : seg.Levels[levelSel + 1].Depth - BoreProgram.MinLevelGap); // the last level may also go to the end (one step past 255)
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
                var cap = (seg.Length > 0 ? seg.Length : BoreProgram.MaxLevelDepth) - (hasBottom ? BoreProgram.MinLevelGap : 0);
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

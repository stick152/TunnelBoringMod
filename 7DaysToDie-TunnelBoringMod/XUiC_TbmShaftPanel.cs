using System;
using UnityEngine;
using UnityEngine.Scripting;
using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>
    /// The shaft digger panel inside the laptop's SHAFT DIGGERS app: the settings of the chosen digger (direction, depth, lining), its live state, and
    /// START, STOP, RESUME and CLEAR. The laptop points it at a digger with <see cref="Attach"/>; it is never opened or closed on its own. A digger a tunnel
    /// job spawned is shown read-only: its options come from the manhole segment of the tunnel program.
    /// </summary>
    [Preserve]
    public class XUiC_TbmShaftPanel : PanelBase
    {
        private Digger digger;
        private bool carrierMode;                 // inside the carrier panel: edits the selected manhole segment of a carrier's route, not a digger
        private Func<string> srcGet;              // carrier mode: the manhole segment as program text ("" when the chosen segment is not a manhole)
        private Action<string> srcSet;            // carrier mode: hand the edited segment back
        /// <summary>Carrier mode: the tunnel floor the chosen manhole leaves from and the ground over it, as {start Y, surface Y, 1 if predicted}; null = not known.</summary>
        public Func<int[]> GroundSource;

        /// <summary>In a carrier panel: the carrier's shaft lining, for segments that do not set their own.</summary>
        public Func<int> LiningSource;
        private int[] diggerGround;               // digger mode: the same, read from the world around the digger (kept for a second, the chunks are walked to find it)
        private float diggerGroundAt = -10f;
        private XUiV_Texture diagView;
        private Texture2D diagTex;
        private readonly string[] diagText = new string[ShaftDiagram.MaxMarks];
        private float diagAt;
        private Func<string> srcHead;             // carrier mode: which manhole this is
        private Action<int> srcStep;              // carrier mode: choose the previous (-1) or next (1) manhole of the route
        private XUiC_ComboBoxInt cbxDir, cbxLining, cbxShape;
        private XUiC_ComboBoxInt cbxLvDepth, cbxLvSide, cbxLvExit, cbxLvHall, cbxLvDoor, cbxLvLining;
        private RowList levelRows, histRows;
        private XUiC_SimpleButton btnStartShaft, btnRemoveLevel;
        private string removeBlock = "";   // why REMOVE is greyed for the chosen level (empty: it can be removed)
        private string startBlock = "";   // why START is greyed (empty: it can start)
        private int histSel;      // the chosen work order (index into the shaft's history, newest first)
        private string suppliesText = "";
        private float suppliesAt = -10f;
        private int tab = 1;   // 1 the levels (and the shaft's direction and lining), 2 supplies, 3 history
        private int levelSel;  // the chosen level (index into the segment's levels)
        private bool tunnelSel; // carrier mode: the tunnel chamber is the chosen station
        private int sideSel = -1; // carrier mode: the compass side chosen on this station (-1 none)
        private bool loading;
        private string check = "";
        private float refreshAt;

        // Wide layout (a real maximize of the Shafts app): extra window height lets the level and work order lists grow, and drops the live line and buttons to the bottom.
        private bool wide;
        private int wideDrop, levelN = 5, histN = 4;

        public void SetWide(bool on, int drop)
        {
            wide = on;
            wideDrop = drop;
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

        private int shownDrop = -1;

        private void GrowLists()
        {
            if (carrierMode || histRows == null)
            {
                return;
            }

            var drop = wide ? wideDrop : 0;
            if (drop != shownDrop)
            {
                shownDrop = drop;
                Resize("pnlShaft", 616, 596 + drop);
                Place("grpShButtons", 0, -drop);
                Place("lblShLive", 10, -466 - drop);
                Place("sprShProgBg", 10, -504 - drop);
                Place("sprShProg", 10, -504 - drop);
                Place("lblShCheck", 10, -512 - drop);
                Resize("lblShSup", 596, 250 + drop);
                Resize("grpShSupplies", 616, 270 + drop);
            }

            var wantLv = wide ? FieldbookCore.RowFit.Rows(5, 16, 38, wideDrop, 0, levelRows.Count) : 5;
            if (wantLv != levelN)
            {
                levelN = wantLv;
                levelRows.SetRows(levelN);
                var extra = (levelN - 5) * 38;
                Place("btnRowUpb", 10, -(256 + extra));
                Place("btnRowDnb", 58, -(256 + extra));
                Place("lblRangeB", 108, -(261 + extra));
                Place("btnLvAdd", 10, -(300 + extra));
                Place("btnLvDel", 104, -(300 + extra));
                Place("btnLvEnd", 10, -(346 + extra));
                RefreshBindings();
            }

            var wantHist = wide ? FieldbookCore.RowFit.Rows(4, 14, 48, wideDrop, 100, histRows.Count) : 4;
            if (wantHist != histN)
            {
                histN = wantHist;
                histRows.SetRows(histN);
                var extra = (histN - 4) * 48;
                Place("btnRowUpa", 10, -(204 + extra));
                Place("btnRowDna", 157, -(204 + extra));
                Place("btnShHUndo", 312, -(204 + extra));
                Place("btnShHRedo", 463, -(204 + extra));
                Place("lblRangeA", 10, -(240 + extra));
                RefreshBindings();
            }
        }

        /// <summary>The digger the panel shows (null: none known).</summary>
        public Digger Current { get { return digger; } }

        private EntityPlayerLocal Player { get { return xui.playerUI.entityPlayer as EntityPlayerLocal; } }

        private bool Shown { get { return Host.IsShown(carrierMode ? PanelKind.Carrier : PanelKind.Digger); } }

        /// <summary>There is a shaft program to edit: a digger placed by hand, or (in a carrier panel) a manhole segment chosen in its route.</summary>
        private bool Editable { get { return carrierMode ? srcGet != null && srcGet().Length > 0 : digger != null && !digger.Spawned; } }

        /// <summary>The deepest a level may be: the engine's limit, and (when the ground is known) the room between the tunnel and bedrock or the surface, less the 4 m the end chamber needs.</summary>
        private int DepthCap()
        {
            var cap = BoreProgram.MaxLevelDepth;
            var g = GroundSource != null ? GroundSource() : null;
            if (g != null && g.Length >= 3)
            {
                var room = IsDown() ? g[0] - 3 : g[1] - g[0];
                cap = Math.Min(cap, Math.Max(room - BoreProgram.MinLevelGap, 0));
            }

            return cap;
        }

        private bool IsDown()
        {
            return carrierMode ? CurrentProgram().Segments[0].Dir == GoDir.ManholeDown : cbxDir.Value == 0;
        }

        /// <summary>The carrier panel points this panel at the segment it has chosen (the panel runs inside the carrier's, and is never opened on its own).</summary>
        public void AttachSource(Func<string> get, Action<string> set, Func<string> head, Action<int> step)
        {
            srcGet = get;
            srcSet = set;
            srcHead = head;
            srcStep = step;
            levelSel = 0;
            tunnelSel = false;
            ChooseSide();
            check = "";
            LoadLevel();
            RefreshBindings();
        }

        /// <summary>XML attribute mode="segment": the panel edits a manhole segment of a carrier's route (inside the carrier panel); the default edits a digger.</summary>
        public override bool ParseAttribute(string _name, string _value)
        {
            if (_name == "mode")
            {
                carrierMode = _value == "segment";
                return true;
            }

            return base.ParseAttribute(_name, _value);
        }

        public override void Init()
        {
            base.Init();
            if (!carrierMode)
            {
                GroundSource = DiggerGround;
            }

            Tbm.Log.Out($"Shaft panel: mode {(carrierMode ? "segment" : "digger")}, host {Host.GetType().Name}");
            if (!carrierMode)
            {
                cbxDir = Int("cbxShDir");
                cbxLining = Int("cbxShLining");
                cbxDir.CustomValueFormatter = v => v == 0 ? "down" : "up";
                cbxLining.CustomValueFormatter = v => v == 0 ? "none" : v == 1 ? "cobblestone" : "concrete";
                cbxDir.OnValueChanged += (_, o, n) => { cbxLvDepth.UpdateLabel(); Save(); };
                cbxLining.OnValueChanged += (_, o, n) => Save();
                cbxShape = Int("cbxShShape");
                cbxShape.CustomValueFormatter = v => v == 0 ? "square" : "round";
                cbxShape.OnValueChanged += (_, o, n) => SetShape((int)n);
            }

            InitLevels();
            var dc = GetChildById("shaftDiagram");
            diagView = dc != null ? dc.ViewComponent as XUiV_Texture : null;
            if (!carrierMode)
            {
                InitHistory();
                Hook("btnShStart", () => { if (!Blocked()) { OnStart(); } });
                Hook("btnShStop", () => { if (!Blocked()) { OnStop(); } });
                Hook("btnShResume", () => { if (!Blocked()) { OnResume(); } });
                Hook("btnShClear", () => { if (!Blocked()) { OnClear(); } });
            }
        }

        /// <summary>The laptop points the panel at a digger (the panel is never opened, so this is its OnOpen).</summary>
        public void Attach(Digger d)
        {
            digger = d;
            diggerGroundAt = -10f;
            check = "";
            status = "";
            levelSel = 0;
            histSel = 0;
            suppliesAt = -10f;
            LoadFields();
            ChooseSide();
            LoadLevel();
            RefreshBindings();
        }

        private int[] DiggerGround()
        {
            if (digger == null)
            {
                return null;
            }

            if (Time.time - diggerGroundAt > 1f)
            {
                diggerGroundAt = Time.time;
                diggerGround = BoringJobs.ShaftGround(digger.Pos);
            }

            return diggerGround;
        }

        private BoreProgram CurrentProgram()
        {
            BoreProgram p;
            string error;
            var stored = carrierMode ? (srcGet != null ? srcGet() : "") : (digger != null ? digger.Program : "");
            if (stored.Length > 0 && BoreProgram.TryParse(stored, out p, out error) && p.Segments.Count > 0 && p.Segments[0].IsManhole)
            {
                return p;
            }

            p = new BoreProgram();
            p.Segments.Add(new Segment { Kind = SegmentKind.Go, Dir = GoDir.ManholeDown, Length = 0 });
            return p;
        }

        private void LoadFields()
        {
            if (carrierMode || digger == null || digger.Spawned)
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
        private void Normalise(Segment seg)
        {
            if (carrierMode && seg.Levels.Count == 0)
            {
                return; // a carrier's manhole keeps the length set in its route
            }

            var last = seg.Levels.Count > 0 ? seg.Levels[seg.Levels.Count - 1] : null;
            seg.Length = last == null || last.Bottom ? 0 : last.Depth;
        }

        /// <summary>The stored program with the direction box applied (it keeps the levels) and the length its levels give.</summary>
        private BoreProgram Build()
        {
            var p = CurrentProgram();
            var seg = p.Segments[0];
            if (!carrierMode)
            {
                seg.Dir = cbxDir.Value == 0 ? GoDir.ManholeDown : GoDir.Manhole;
            }

            Normalise(seg);
            return p;
        }

        private string ProgramText()
        {
            return Build().ToString();
        }

        private void Save()
        {
            if (loading || carrierMode || digger == null || digger.Spawned)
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
            lowLiningOk = false;
            RefreshBindings();
        }

        /// <summary>The Shape box is the round shafts setting, for every new shaft. While this plan cannot be round it is greyed and reads square; the setting is kept.</summary>
        private void ShowShape()
        {
            if (cbxShape == null || !Editable)
            {
                return;
            }

            GlobalSettings.EnsureLoaded();
            var possible = RoundShaft.Possible(Build().Segments[0], (int)cbxLining.Value);
            var value = possible && RoundShaft.Enabled ? 1 : 0;
            cbxShape.Enabled = possible;
            if (cbxShape.Value != value)
            {
                var wasLoading = loading;
                loading = true;
                cbxShape.Value = value;
                loading = wasLoading;
            }

            cbxShape.UpdateLabel();
        }

        private void SetShape(int n)
        {
            if (loading)
            {
                return;
            }

            GlobalSettings.EnsureLoaded();
            RoundShaft.Enabled = n == 1;
            GlobalSettings.Save();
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
            cbxLvDepth.CustomValueFormatter = v => v > DepthCap() ? (IsDown() ? "bedrock" : "surface") : v + " m";
            cbxLvSide.CustomValueFormatter = v => v == 0 ? "north" : v == 1 ? "east" : v == 2 ? "south" : "west";
            cbxLvExit.CustomValueFormatter = v => v == 0 ? "none" : "hallway";
            cbxLvHall.CustomValueFormatter = v => v == 0 ? "min (" + BoreProgram.MinHallway + " m)" : v + " m";
            cbxLvDoor.CustomValueFormatter = v => Doors[Math.Max(0, Math.Min(v, 3))];
            cbxLvLining.CustomValueFormatter = v => Linings[Math.Max(0, Math.Min(v, 3))];

            cbxLvDepth.OnValueChanged += (_, o, n) => EditLevel(l => l.Depth = l.Bottom ? 0 : (int)n);
            cbxLvSide.OnValueChanged += (_, o, n) => { if (!loading) { LoadExit(); } };
            cbxLvExit.OnValueChanged += (_, o, n) => EditLevel(l =>
            {
                var side = (int)cbxLvSide.Value;
                Tbm.Log.Out("Shaft level " + (levelSel + 1) + ": exit on side " + side + " set to " + n);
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
            Hook("btnLvPrev", () => { if (srcStep != null) { srcStep(-1); } });
            Hook("btnLvNext", () => { if (srcStep != null) { srcStep(1); } });
            Hook("btnLvAdd", OnAddLevel);
            Hook("btnLvEnd", OnAddEnd);
            Hook("btnExPrev", () => OnExitStep(-1));
            Hook("btnExNext", () => OnExitStep(1));
            for (var side = 0; side < 4; side++)
            {
                var s = side;
                Hook("btnCmp" + side, () => OnCompass(s));
            }

            Hook("btnLvDel", OnRemoveLevel);

            levelRows = new RowList(this, 11, 5, LevelRows, () => RowIndex(StationSel), n => SetStation(RowIndex(n)));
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
            return !tunnelSel && levelSel >= 0 && levelSel < seg.Levels.Count ? seg.Levels[levelSel] : null;
        }

        /// <summary>The chosen level; a down shaft with no level yet gets its end chamber made when an edit needs one (an up shaft ends at the surface, too shallow for exits).</summary>
        private ShaftLevel Target(Segment seg)
        {
            var l = Sel(seg);
            if (l == null && !tunnelSel && seg.Levels.Count == 0 && seg.Dir == GoDir.ManholeDown)
            {
                l = new ShaftLevel { Bottom = true };
                seg.Levels.Add(l);
            }

            return l;
        }

        /// <summary>Rows before the first level: the tunnel chamber of a carrier manhole (a digger shaft starts at the digger).</summary>
        private int TopRows { get { return carrierMode ? 1 : 0; } }

        /// <summary>The list shows a shaft as it stands: for one going up the surface chamber is at the top and the tunnel chamber at the bottom, so the rows run in reverse (the mapping is its own inverse).</summary>
        private int RowIndex(int station)
        {
            if (!Editable)
            {
                return station;
            }

            var seg = Build().Segments[0];
            if (seg.Dir == GoDir.ManholeDown)
            {
                return station;
            }

            return TopRows + seg.Levels.Count + (seg.Levels.Count == 0 ? 1 : 0) - 1 - station;
        }

        private int StationSel { get { return tunnelSel ? 0 : Math.Max(levelSel, 0) + TopRows; } }

        private void SetStation(int n)
        {
            tunnelSel = carrierMode && n <= 0;
            if (!tunnelSel)
            {
                levelSel = Math.Max(0, n - TopRows);
            }

            check = "";
            ChooseSide();
            LoadLevel();
            RefreshBindings();
        }

        /// <summary>The compass starts on the first side that has an exit, or on none.</summary>
        private void ChooseSide()
        {
            sideSel = -1;
            if (!Editable || cbxLvSide == null)
            {
                return;
            }

            var l = Sel(Build().Segments[0]);
            if (l != null && l.Exits.Count > 0)
            {
                sideSel = l.Exits[0].Side;
                cbxLvSide.Value = sideSel;
                cbxLvSide.UpdateLabel();
            }
        }

        /// <summary>What the chosen station is, for the bindings: 0 depth box, 1 exits (compass), 2 too shallow for exits, 3 the tunnel chamber, 4 an exit is chosen, 5 the end chamber can be put back.</summary>
        private bool StationFlag(int which)
        {
            if (!Editable)
            {
                return false;
            }

            var seg = Build().Segments[0];
            var l = Sel(seg);
            var down = seg.Dir == GoDir.ManholeDown;
            var atEnd = !tunnelSel && (l == null ? seg.Levels.Count == 0 : l.Bottom);
            var canExit = !tunnelSel && (atEnd ? down : l != null);
            switch (which)
            {
                case 0: return !tunnelSel && l != null && !l.Bottom;
                case 1: return canExit;
                case 2: return atEnd && !down;
                case 3: return tunnelSel;
                case 4: return canExit && l != null && sideSel >= 0 && l.ExitOn(sideSel) != null;
                case 5: return seg.Levels.Count > 0 && !seg.Levels[seg.Levels.Count - 1].Bottom;
            }

            return false;
        }

        private bool Compass(bool on, int side)
        {
            if (!Editable || !StationFlag(1))
            {
                return false;
            }

            if (!on)
            {
                return sideSel == side;
            }

            var l = Sel(Build().Segments[0]);
            return l != null && l.ExitOn(side) != null;
        }

        /// <summary>A compass button is a switch: lit means an exit on that side. Clicking an unlit one adds the exit and chooses it (its hallway, door and lining show); clicking a lit one that is not chosen only chooses it; clicking the chosen one switches it off. The arrows beside the exit's name move between the exits there are.</summary>
        private void OnCompass(int side)
        {
            if (!StationFlag(1))
            {
                return;
            }

            var l = Sel(Build().Segments[0]);
            if (l == null || l.ExitOn(side) == null)
            {
                sideSel = side;
                cbxLvSide.Value = side;
                cbxLvSide.UpdateLabel();
                SetExit(side, true);
            }
            else if (sideSel != side)
            {
                // an exit that is on but not the chosen one: the first click only chooses it (its hallway, door and lining show); a second click switches it off
                sideSel = side;
                cbxLvSide.Value = side;
                cbxLvSide.UpdateLabel();
            }
            else
            {
                SetExit(side, false);
                var after = Sel(Build().Segments[0]);
                sideSel = -1;
                if (after != null && after.Exits.Count > 0)
                {
                    sideSel = after.Exits[0].Side;
                    cbxLvSide.Value = sideSel;
                    cbxLvSide.UpdateLabel();
                }
            }

            LoadExit();
            RefreshBindings();
        }

        private static readonly string[] SideNames = { "North", "East", "South", "West" };

        private void OnExitStep(int by)
        {
            if (!StationFlag(1))
            {
                return;
            }

            var l = Sel(Build().Segments[0]);
            if (l == null || l.Exits.Count == 0)
            {
                return;
            }

            var at = Math.Max(0, l.Exits.FindIndex(x => x.Side == sideSel));
            sideSel = l.Exits[(at + by + l.Exits.Count) % l.Exits.Count].Side;
            cbxLvSide.Value = sideSel;
            cbxLvSide.UpdateLabel();
            LoadExit();
            RefreshBindings();
        }

        /// <summary>The heading over the exits compass: which level the exits belong to.</summary>
        private string ExitsHead()
        {
            if (!Editable)
            {
                return "EXITS";
            }

            var seg = Build().Segments[0];
            var l = Sel(seg);
            if (l == null)
            {
                return "EXITS";
            }

            var at = seg.Levels.IndexOf(l);
            return "EXITS: " + (l.Bottom ? (seg.Dir == GoDir.ManholeDown ? "BEDROCK CHAMBER" : "SURFACE CHAMBER") : "L" + (at + 1) + " (" + l.Depth + " m)");
        }

        private string ExitName()
        {
            if (!StationFlag(4))
            {
                return "";
            }

            var l = Sel(Build().Segments[0]);
            var at = l.Exits.FindIndex(x => x.Side == sideSel);
            return SideNames[sideSel] + (l.Exits.Count > 1 ? "  " + (at + 1) + "/" + l.Exits.Count : "");
        }

        private void SetExit(int side, bool on)
        {
            EditLevel(l =>
            {
                var x = l.ExitOn(side);
                if (on && x == null)
                {
                    l.Exits.Add(new ShaftExit { Side = side });
                    l.Exits.Sort((a, b) => a.Side - b.Side);
                }
                else if (!on && x != null)
                {
                    l.Exits.Remove(x);
                }
            });
        }

        private void OnAddEnd()
        {
            var seg = Build().Segments[0];
            if (seg.Levels.Count > 0 && seg.Levels[seg.Levels.Count - 1].Depth > DepthCap())
            {
                check = "No room for the end chamber under the deepest level.";
                RefreshBindings();
                return;
            }

            Edit(s =>
            {
                if (s.Levels.Count > 0 && !s.Levels[s.Levels.Count - 1].Bottom)
                {
                    s.Levels.Add(new ShaftLevel { Bottom = true });
                }
            });
            levelSel = Math.Max(0, Build().Segments[0].Levels.Count - 1);
            ChooseSide();
            LoadLevel();
            RefreshBindings();
        }

        private static string ExitText(ShaftExit e)
        {
            return BoreProgram.SideLetters[e.Side] + (e.Hall > 0 ? e.Hall.ToString() : "") + (e.Door == 1 ? "w" : e.Door == 2 ? "i" : e.Door == 3 ? "s" : "");
        }

        private System.Collections.Generic.List<RowList.Row> LevelRows()
        {
            var rows = new System.Collections.Generic.List<RowList.Row>();
            if (!Editable)
            {
                return rows;
            }

            var seg = Build().Segments[0];
            var down = seg.Dir == GoDir.ManholeDown;
            if (carrierMode)
            {
                rows.Add(new RowList.Row { Text = "TUNNEL CHAMBER", Progress = -1f });
            }

            for (var i = 0; i < seg.Levels.Count; i++)
            {
                var l = seg.Levels[i];
                var exits = l.Exits.Count == 0 ? "no exits" : string.Join(" ", l.Exits.ConvertAll(ExitText).ToArray());
                rows.Add(new RowList.Row { Text = l.Bottom ? (down ? "BEDROCK CHAMBER   " + exits : "SURFACE CHAMBER") : "L" + (i + 1) + "   " + l.Depth + " m   " + exits, Progress = -1f });
            }

            if (seg.Levels.Count == 0)
            {
                rows.Add(new RowList.Row { Text = down ? "BEDROCK CHAMBER   no exits" : "SURFACE CHAMBER", Progress = -1f });
            }

            if (!down)
            {
                rows.Reverse();
            }

            return rows;
        }

        /// <summary>Show the chosen level in the editor boxes (the boxes' limits keep the levels in order and 4 m apart).</summary>
        private void LoadLevel()
        {
            if (!Editable || cbxLvDepth == null)
            {
                return;
            }

            var seg = Build().Segments[0];
            levelSel = Math.Max(0, Math.Min(levelSel, seg.Levels.Count - 1));
            var l = Sel(seg);
            loading = true;
            try
            {
                if (l != null)
                {
                    var lo = (levelSel > 0 ? seg.Levels[levelSel - 1].Depth : 0) + BoreProgram.MinLevelGap;
                    var last = levelSel + 1 >= seg.Levels.Count;
                    var reach = DepthCap(); // above a bottom level
                    var hi = last ? DepthCap() : (seg.Levels[levelSel + 1].Bottom ? Math.Min(reach, BoreProgram.MaxLevelDepth) : seg.Levels[levelSel + 1].Depth - BoreProgram.MinLevelGap); // the last level may also go to the bottom (one step past 255)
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
            if (loading || !Editable)
            {
                return false;
            }

            var p = Build();
            change(p.Segments[0]);
            if (carrierMode && p.Segments[0].Levels.Count == 0)
            {
                p.Segments[0].Length = 0; // no level left: to the surface going up, to bedrock going down
            }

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

            if (carrierMode)
            {
                srcSet(text);
            }
            else
            {
                ShaftDiggers.SetProgram(digger, text);
            }

            check = "";
            LoadLevel();
            RefreshBindings();
            return true;
        }

        private void EditLevel(Action<ShaftLevel> change)
        {
            Edit(seg =>
            {
                var l = Target(seg);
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
                var l = Target(seg);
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
            histRows = new RowList(this, 10, 4, HistoryRows, () => histSel, n => histSel = n);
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
                if (e.OwnerId == player.entityId && e.CarrierId == 0 && SameDigger(e.Console, digger))
                {
                    list.Add(e);
                }
            }

            return list;
        }

        /// <summary>
        /// Whether a work order's recorded position is this digger's. A console block matches exactly; a deployable rig is registered where it was placed, but its jobs
        /// record the cell it stands in (floor of its position, a block lower or off by one), so a rig matches within a block sideways and two up and down.
        /// </summary>
        private static bool SameDigger(Vector3i recorded, Digger d)
        {
            if (recorded == d.Pos)
            {
                return true;
            }

            return d.EntityId != 0 && Math.Abs(recorded.x - d.Pos.x) <= 1 && Math.Abs(recorded.z - d.Pos.z) <= 1 && Math.Abs(recorded.y - d.Pos.y) <= 2;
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
                var rigBag = world != null && digger != null && digger.EntityId != 0 ? world.GetEntity(digger.EntityId)?.bag : null; // a deployable digger counts its own storage
                suppliesText = world == null || player == null || digger == null || digger.Spawned
                    ? ""
                    : BoringJobs.ShaftSupplies(rigBag ?? player.bag, Build(), (int)cbxLining.Value, rigBag != null ? "the digger's storage" : "your backpack", rigBag != null);
            }

            return suppliesText;
        }

        private bool HasLevels()
        {
            return Editable && Build().Segments[0].Levels.Count > 0;
        }

        private void OnAddLevel()
        {
            string problem = null;
            if (Edit(seg =>
            {
                var hasBottom = seg.Levels.Count > 0 && seg.Levels[seg.Levels.Count - 1].Bottom;
                var cap = DepthCap();
                var above = seg.Levels.Count - (hasBottom ? 1 : 0); // levels with a depth of their own
                // the first gap that fits a level, from the bottom of the list up: after the last level, else between two levels, else above the first
                var at = -1;
                var depth = 0;
                for (var i = above; i >= 0 && at < 0; i--)
                {
                    var lower = i > 0 ? seg.Levels[i - 1].Depth : 0;
                    var upper = i < above ? seg.Levels[i].Depth : cap + BoreProgram.MinLevelGap;
                    if (lower + BoreProgram.MinLevelGap <= upper - BoreProgram.MinLevelGap)
                    {
                        at = i;
                        depth = Math.Min(lower + 8, upper - BoreProgram.MinLevelGap);
                    }
                }

                if (seg.Levels.Count >= BoreProgram.MaxLevels)
                {
                    problem = "A shaft has at most " + BoreProgram.MaxLevels + " levels.";
                }
                else if (at < 0)
                {
                    problem = "No room for another level: the shaft ends at " + (IsDown() ? "bedrock" : "the surface") + " (a level needs " + BoreProgram.MinLevelGap + " m of room under it).";
                }
                else
                {
                    var fresh = seg.Levels.Count == 0;
                    seg.Levels.Insert(at, new ShaftLevel { Depth = depth }); // in depth order; a bottom level stays last
                    if (fresh)
                    {
                        seg.Levels.Add(new ShaftLevel { Bottom = true }); // the end chamber stays when levels are added
                    }

                    levelSel = at;
                    tunnelSel = false;
                }
            }) && problem != null)
            {
                check = problem;
            }
            else if (problem == null)
            {
                sideSel = -1;
                loading = true; // a new level starts with the editor at its defaults: north, no exit
                cbxLvSide.Value = 0;
                cbxLvSide.UpdateLabel();
                loading = false;
            }

            LoadLevel();
            RefreshBindings();
        }

        /// <summary>Why the chosen level cannot be removed, or "" when it can (the REMOVE button is greyed and this shows in red).</summary>
        private string RemoveBlockReason()
        {
            if (!Editable)
            {
                return "";
            }

            if (tunnelSel)
            {
                return "The tunnel chamber stays.";
            }

            var seg = Build().Segments[0];
            var l = Sel(seg);
            if (l == null)
            {
                // No level is stored yet: the end chamber shown in the list is implied, and there is nothing to remove.
                return seg.Levels.Count == 0 ? "The end chamber stays until there is a level above it." : "";
            }

            return l.Bottom && seg.Levels.Count == 1 ? "The end chamber stays until there is a level above it." : "";
        }

        private void OnRemoveLevel()
        {
            var why = RemoveBlockReason();
            if (why.Length > 0)
            {
                check = why;
                RefreshBindings();
                return;
            }

            Edit(seg =>
            {
                var l = Sel(seg);
                if (l != null)
                {
                    seg.Levels.Remove(l);
                }
            });
        }

        /// <summary>Why START would be refused (the plan does not parse, or the storage lacks ladders or pipe), or "" when it would go ahead.</summary>
        private string StartBlockReason()
        {
            if (digger == null || digger.Spawned)
            {
                return "";
            }

            BoreProgram parsed;
            string error;
            if (!BoreProgram.TryParse(ProgramText(), out parsed, out error))
            {
                return "Invalid: " + error;
            }

            // Only an idle rig can start; a running one is past this check (and its own ladders are already taken out of storage).
            var world = GameManager.Instance?.World;
            if (world == null || digger.EntityId == 0 || BoringJobs.RigButton(digger.Pos, digger.EntityId) != 0)
            {
                return "";
            }

            return BoringJobs.SupplyProblem(world, world.GetEntity(digger.EntityId) as EntityShaftDigger, parsed, null) ?? "";
        }

        /// <summary>True when the laptop has no radio link to this digger (the digger's own terminal never needs one).</summary>
        private bool Blocked()
        {
            return digger != null && LinkBlocked(digger.Pos.ToVector3(), "this digger");
        }

        private bool lowLiningOk;
        private float lowLiningUntil;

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

            var world = GameManager.Instance?.World;
            var rig = world != null && digger.EntityId != 0 ? world.GetEntity(digger.EntityId) : null;
            var warns = new[] { BoringJobs.RemovalCheck(world, rig, parsed), BoringJobs.DepthCheck(world, rig, parsed, (int)cbxLining.Value), BoringJobs.LiningCheck(world, rig, parsed, (int)cbxLining.Value) };
            var short1 = string.Join(" ", System.Array.FindAll(warns, w => w != null));
            if (short1.Length > 0 && !(lowLiningOk && Time.time < lowLiningUntil))
            {
                lowLiningOk = true;
                lowLiningUntil = Time.time + 8f; // always asked, whatever the confirm setting says: these are not things to find out afterwards
                check = short1 + " Press Start again within 8 s to go on.";
                RefreshBindings();
                return;
            }

            lowLiningOk = false;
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
            if (digger == null || !Confirmed("shclear", "discard the stopped job (the pipe is drawn up, the hole stays as it is)"))
            {
                return;
            }

            BoringService.RequestHalted(digger.Pos, Player, 0, 3);
            status = "Discard requested.";
            RefreshBindings();
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            if (!Shown)
            {
                return;
            }

            GrowLists();
            HoldRepeat(_dt);
            if (btnStartShaft == null)
            {
                btnStartShaft = GetChildById("btnShStart") as XUiC_SimpleButton;
            }

            if (btnStartShaft != null)
            {
                btnStartShaft.Enabled = startBlock.Length == 0;
            }

            if (btnRemoveLevel == null)
            {
                btnRemoveLevel = GetChildById("btnLvDel") as XUiC_SimpleButton;
            }

            if (btnRemoveLevel != null)
            {
                btnRemoveLevel.Enabled = removeBlock.Length == 0;
            }

            if (Time.time - diagAt > 0.15f)
            {
                diagAt = Time.time;
                ShowShape();
                var why = RemoveBlockReason();
                if (why != removeBlock)
                {
                    removeBlock = why;
                    check = "";   // an old click message gives way to the standing reason
                    RefreshBindings();
                }

                RedrawDiagram();
            }

            if (Time.time - refreshAt > 0.5f)
            {
                refreshAt = Time.time;
                levelRows.Refresh();
                if (histRows != null)
                {
                    histRows.Refresh();
                }

                TryAdopt();
                startBlock = StartBlockReason();
                RefreshBindings(); // the live line follows the job
            }
        }

        /// <summary>
        /// An idle rig whose aim snaps to a shaft that is already in the ground takes that shaft's levels and hallways as its plan, once per shaft
        /// (remembered on the digger, so opening the panel again or moving the rig off and back keeps the player's edits; a different shaft is taken afresh). A shaft with no levels leaves the plan alone.
        /// </summary>
        private void TryAdopt()
        {
            var world = GameManager.Instance?.World;
            if (carrierMode || digger == null || digger.Spawned || digger.EntityId == 0 || world == null || BoringJobs.RigButton(digger.Pos, digger.EntityId) != 0)
            {
                return;
            }

            var rig = world.GetEntity(digger.EntityId);
            var found = rig != null ? ShaftScan.Find(world, BoringJobs.ShaftAim(rig.position, rig.rotation.y)) : null;
            if (found == null || found.Off > ShaftScan.SnapReach)
            {
                return;
            }

            var key = found.Cx + "," + found.Cz;
            if (key == digger.Adopted)
            {
                return;
            }

            ShaftDiggers.SetAdopted(digger, key);
            if (found.Levels.Count == 0)
            {
                return;
            }

            var p = new BoreProgram();
            var seg = new Segment { Kind = SegmentKind.Go, Dir = GoDir.ManholeDown, Length = 0 };
            foreach (var l in found.Levels)
            {
                seg.Levels.Add(l.Copy());
            }

            p.Segments.Add(seg);
            Normalise(seg);
            BoreProgram parsed;
            string error;
            var text = p.ToString();
            if (!BoreProgram.TryParse(text, out parsed, out error))
            {
                Tbm.Log.Out("Shaft panel: the levels found in the shaft could not be taken as a plan (" + error + "): " + text);
                status = "Levels found in the shaft, but they do not fit a plan (" + error + ").";
                return;
            }

            ShaftDiggers.SetProgram(digger, text);
            levelSel = 0;
            LoadLevel();
            status = "Plan taken from the shaft: " + found.Levels.Count + " level(s).";
            Tbm.Log.Out("Shaft panel: plan taken from the shaft at " + key + ": " + text);
        }

        /// <summary>The side view of the chosen manhole: the column, its levels, the ground when known; the text marks go onto labels at the rows they belong to.</summary>
        private void RedrawDiagram()
        {
            if (diagView == null)
            {
                return;
            }

            if (diagTex == null)
            {
                diagTex = new Texture2D(ShaftDiagram.W, ShaftDiagram.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.ShaftDiagram" };
                diagView.Texture = diagTex;
            }

            for (var i = 0; i < diagText.Length; i++)
            {
                diagText[i] = "";
            }

            if (!Editable)
            {
                return;
            }

            var seg = Build().Segments[0];
            var m = new ShaftModel { Down = seg.Dir == GoDir.ManholeDown, Length = seg.Length, Sel = tunnelSel ? -1 : levelSel, TunnelSel = carrierMode && tunnelSel, EndSel = !tunnelSel && seg.Levels.Count == 0, TopName = carrierMode ? "TUNNEL CHAMBER" : "DIGGER" };
            m.Levels.AddRange(seg.Levels);
            var doors = new[] { "no door", "wood door", "iron door", "steel door" };
            m.TunnelNote = "hall " + (seg.ManHall > 0 ? seg.ManHall : BoreProgram.MinHallway) + " m, " + doors[Math.Max(0, Math.Min(3, seg.ManDoor))];
            var ground = GroundSource != null ? GroundSource() : null;
            if (ground != null && ground.Length >= 3)
            {
                m.HasGround = true;
                m.StartY = ground[0];
                m.SurfaceY = ground[1];
                m.Approx = ground[2] != 0;
            }

            var marks = new System.Collections.Generic.List<ShaftDiagram.Mark>();
            ShaftDiagram.Render(diagTex, m, marks);
            var kept = ShaftDiagram.Declutter(marks, 17);
            for (var i = 0; i < kept.Count; i++)
            {
                diagText[i] = kept[i].Text;
                var lc = GetChildById("lblDg" + i);
                if (lc != null && lc.ViewComponent != null)
                {
                    lc.ViewComponent.Position = new Vector2i(274, -(52 + kept[i].Py) + (kept[i].Lines > 1 ? 17 : 9));
                }
            }

            RefreshBindings();
        }

        private string Live(out float progress)
        {
            progress = 0f;
            if (digger == null)
            {
                return "";
            }

            var text = BoringJobs.DescribeShaft(digger.Pos, out progress, digger.EntityId);
            var world = GameManager.Instance?.World;
            var rig = world != null && digger.EntityId != 0 && BoringJobs.RigButton(digger.Pos, digger.EntityId) == 0 ? world.GetEntity(digger.EntityId) : null;
            return rig != null ? text + ". " + ShaftScan.Text(ShaftScan.Find(world, BoringJobs.ShaftAim(rig.position, rig.rotation.y))) : text;
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            float progress;
            if (RowList.Binding(this, ref value, bindingName))
            {
                return true;
            }

            if (bindingName.StartsWith("tbmcmp") || bindingName.StartsWith("tbmcms"))
            {
                value = Compass(bindingName[5] == 'p', bindingName[6] - '0') ? "true" : "false";
                return true;
            }

            if (bindingName == "tbmexhead")
            {
                value = ExitsHead();
                return true;
            }

            if (bindingName == "tbmexname")
            {
                value = ExitName();
                return true;
            }

            if (bindingName.StartsWith("tbmshst") && bindingName.Length == 8)
            {
                value = StationFlag(bindingName[7] - '0') ? "true" : "false";
                return true;
            }

            if (bindingName.StartsWith("tbmdg"))
            {
                int di;
                value = int.TryParse(bindingName.Substring(5), out di) && di >= 0 && di < diagText.Length ? diagText[di] ?? "" : "";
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
                    value = Editable && tab == 1 ? "true" : "false";
                    return true;
                case "tbmshcarhead":
                    value = srcHead != null ? srcHead() : "";
                    return true;
                case "tbmshnoseg":
                    value = carrierMode && !Editable ? "true" : "false";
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
                case "tbmshlivesup":
                    value = Supplies();
                    return true;
                case "tbmshhistnote":
                    value = !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer ? "History is shown on the host."
                        : histRows != null && histRows.Count == 0 ? "No work orders yet. Each START is one work order; UNDO takes the shaft back out." : "";
                    return true;
                case "tbmshbtn0":
                case "tbmshbtn1":
                case "tbmshbtn2":
                    value = digger != null && BoringJobs.RigButton(digger.Pos, digger.EntityId) == bindingName[8] - '0' ? "true" : "false";
                    return true;
                case "tbmshhas":
                    value = digger != null ? "true" : "false";
                    return true;
                case "tbmshnone":
                    value = digger == null && Shown ? "true" : "false"; // not while a host shows some other panel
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
                    value = check.Length > 0 ? check : removeBlock.Length > 0 && tab == 1 ? removeBlock : startBlock.Length > 0 ? startBlock : status;
                    if (value.Length == 0 && Editable)
                    {
                        var lining = carrierMode ? (LiningSource != null ? LiningSource() : 1) : (int)cbxLining.Value; // the carrier panel has no lining box of its own
                        value = RoundShaft.ShapeText(Build().Segments[0], lining, carrierMode);
                    }

                    return true;
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

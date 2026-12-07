using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Scripting;
using TbmKernel;

namespace TunnelBoringMod
{
    /// <summary>
    /// The handheld laptop's window: the home of everything the player has planned or deployed, in tabs (Plans, Carriers, Drones, Surveys, Settings).
    /// Opened by the laptop item; its OPEN MAP button opens the game's map in TBM mode, as the item did before. First slice: lists as text, the drone
    /// and survey actions as buttons, and the settings that were only in the console. XML: Config/XUi_InGame (window group "tbmLaptop").
    /// Layout and the plan for the rest: Design.md, "UI arrangement".
    /// </summary>
    [Preserve]
    public class XUiC_TbmLaptop : XUiController, IPanelHost, ILaptopHost
    {
        public const string Group = "tbmLaptop";
        private const int Tabs = 6;
        private static readonly string[] TabNames = { "PLANS", "CARRIERS", "DRONES", "SURVEYS", "SYSTEM SETTINGS", "EVERYTHING DEPLOYED" };
        private static readonly int[] Pics = { 256, 384, 512, 768, 1024 };
        private static readonly int[] Zooms = { 64, 128, 256, 512, 1024 };
        private LaptopDesktopUi desk;           // the desktop: icons, start menu, context menus
        private XUiV_Texture droneWinView, droneWinMap, droneFullView, droneFullMap;
        private TerminalMap map;                // the terminal map app (window 6)
        private static XUiC_TbmLaptop current;  // the laptop window, for the carrier panel's MAP button

        // The laptop as a host of the machine panels (the carrier panel in its Carriers app, the shaft panel in its Shafts app).


        bool IPanelHost.IsShown(PanelKind kind)
        {
            var app = kind == PanelKind.Carrier ? LaptopApps.Carriers.Index : LaptopApps.Shafts.Index;
            return LaptopWindows.Open[app] && !LaptopWindows.Min[app] && (kind != PanelKind.Carrier || !LaptopWindows.Settings[app]);
        }

        void IPanelHost.RequestClose()
        {
            xui.playerUI.windowManager.Close(Group);
        }

        // The laptop as the host of its apps (see LaptopAppUi).
        XUiController ILaptopHost.Controller => this;

        XUi ILaptopHost.Xui => xui;

        TerminalMap ILaptopHost.Map => map;

        void ILaptopHost.Press(string name, Action action)
        {
            Press(name, action);
        }

        void ILaptopHost.Say(string text)
        {
            Say(text);
        }

        bool ILaptopHost.Confirmed(string key, string what)
        {
            return Confirmed(key, what);
        }

        void ILaptopHost.Captions()
        {
            Captions();
        }

        void ILaptopHost.RefreshBindings()
        {
            RefreshBindings();
        }

        bool ILaptopHost.ShowMapAt(float x, float z, float extent)
        {
            return ShowMapAt(x, z, extent);
        }

        bool IPanelHost.ShowMap(float x, float z, float extent)
        {
            return ShowMapAt(x, z, extent);
        }

        /// <summary>Shows the terminal map app centred on a place, <paramref name="extent"/> metres across.</summary>
        public static bool ShowMapAt(float x, float z, float extent)
        {
            if (current == null || current.map == null)
            {
                return false;
            }

            current.map.CenterOn(x, z, extent);
            LaptopWindows.Show(LaptopApps.Map.Index);
            return true;
        }
        /// <summary>The Carriers app with this carrier chosen (the terminal map's menu on a carrier).</summary>
        public static void ShowCarrier(int entityId)
        {
            var at = Carriers().FindIndex(v => v.entityId == entityId);
            if (at >= 0)
            {
                carrierSel = at;
            }

            LaptopWindows.Show(LaptopApps.Carriers.Index);
            if (current != null)
            {
                current.RefreshBindings();
            }
        }

        /// <summary>The Shafts app with this digger chosen. From the laptop itself (the terminal map) it just fronts the app; from the game map it opens the laptop first.</summary>
        public static void ShowDigger(int diggerId, EntityPlayerLocal player = null)
        {
            var at = Diggers().FindIndex(d => d.Id == diggerId);
            if (at >= 0)
            {
                shaftSel = at;
            }

            LaptopWindows.Show(LaptopApps.Shafts.Index);
            if (current != null)
            {
                current.RefreshBindings();
            }

            if (player != null && !player.PlayerUI.windowManager.IsWindowOpen(Group))
            {
                player.PlayerUI.windowManager.Open(Group, true);
            }
        }

        /// <summary>The Carriers app with this carrier chosen, opening the laptop first when it is not open (the carrier's radial menu).</summary>
        public static void OpenCarrier(EntityPlayerLocal player, int entityId)
        {
            ShowCarrier(entityId);
            if (player != null && !player.PlayerUI.windowManager.IsWindowOpen(Group))
            {
                player.PlayerUI.windowManager.Open(Group, true);
            }
        }

        /// <summary>True when the player is holding the laptop item.</summary>
        public static bool HoldsLaptop(EntityPlayerLocal player)
        {
            var item = player != null && player.inventory != null ? player.inventory.holdingItem : null;
            return item != null && item.GetItemName() == TbmMode.LaptopName;
        }

        /// <summary>A carrier's own panel (or the laptop at Carriers when the player holds one).</summary>
        public static void OpenCarrierPanel(EntityPlayerLocal player, int entityId)
        {
            if (HoldsLaptop(player))
            {
                OpenCarrier(player, entityId);
            }
            else
            {
                XUiC_TbmUnit.OpenCarrier(player, entityId); // the machine's own terminal (its own window); digger panels still use the laptop's unit mode
            }
        }

        /// <summary>A shaft digger's own panel (or the laptop at Shafts when the player holds one).</summary>
        public static void OpenDiggerPanel(EntityPlayerLocal player, int diggerId)
        {
            if (HoldsLaptop(player))
            {
                ShowDigger(diggerId, player);
            }
            else
            {
                XUiC_TbmUnit.OpenDigger(player, diggerId); // the machine's own terminal; the laptop's unit mode is no longer used
            }
        }


        private bool mapWasShown;
        private bool carPanelWasShown;
        private LaptopWindowsUi wins;           // the app windows: placing, dragging, front

        private static int carrierSel, allSel, shaftSel;
        private XUiC_TbmShaftPanel shaftPanel;      // the shaft digger panel inside the Shafts app
        private bool shaftPanelWasShown;
        private XUiC_TbmWindow carPanel;          // the carrier panel inside the Carriers app
        private RowList carRows, allRows, surveyRows, shaftRows;   // the clickable rows of the Carriers, Everything and other apps (the Plans app keeps its own)
        private readonly PlansApp plans = new PlansApp();

        private readonly List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>> settingBoxes = new List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>>();
        private bool loadingSettings;
        private float refreshAt;
        private XUiC_TextInput txtSearch;
        private XUiC_SimpleButton btnSurveyAgain;
        private string armedKey = "";
        private float armedUntil;
        private XUiC_SimpleButton btnDroneView, btnDroneMap, btnDronePerson, btnOre;

        /// <summary>The drone app is open and filling the whole screen (no title bar, no tabs).</summary>
        private static bool FullOn { get { return LaptopWindows.Open[LaptopApps.Drones.Index] && !LaptopWindows.Min[LaptopApps.Drones.Index] && !LaptopWindows.Settings[LaptopApps.Drones.Index] && LaptopWindows.DroneFull; } }

        private EntityPlayerLocal Player { get { return xui.playerUI.entityPlayer as EntityPlayerLocal; } }

        private void Setting(string name, Func<long, string> text, Func<int> get, Action<int> set)
        {
            var box = (XUiC_ComboBoxInt)GetChildById(name);
            box.CustomValueFormatter = v => text(v);
            box.Value = get();
            box.OnValueChanged += (_, o, n) =>
            {
                if (!loadingSettings)
                {
                    set((int)box.Value);
                }
            };
            settingBoxes.Add(new KeyValuePair<XUiC_ComboBoxInt, Func<int>>(box, get));
        }

        private static string OnOff(long v)
        {
            return v == 0 ? "off" : "on";
        }

        /// <summary>Right-click on a control or anything inside it (a button's click target may be a child).</summary>
        private static void RightPressAll(XUiController c, Action action)
        {
            if (c == null)
            {
                return;
            }

            c.OnRightPress += (_, b) => action();
            foreach (var child in c.Children)
            {
                RightPressAll(child, action);
            }
        }

        private void Press(string name, Action action)
        {
            ((XUiC_SimpleButton)GetChildById(name)).OnPressed += (_, _2) =>
            {
                action();
                Captions();
                RefreshBindings();
            };
        }

        /// <summary>The plan the buttons work on: the one picked here, which is also the one the map works on.</summary>
        /// <summary>A small cog (eight teeth and a hole), drawn into a texture, for the SETTINGS buttons.</summary>
        private static bool GameTime(out int day, out int hour, out int minute)
        {
            day = hour = minute = 0;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return false;
            }

            day = GameUtils.WorldTimeToDays(world.worldTime);
            hour = GameUtils.WorldTimeToHours(world.worldTime);
            minute = GameUtils.WorldTimeToMinutes(world.worldTime);
            return true;
        }

        /// <summary>The app bar's clock: the game day and the time of day.</summary>
        private static string ClockText()
        {
            int d, h, m;
            return GameTime(out d, out h, out m) ? "DAY " + d + "   " + h.ToString("00") + ":" + m.ToString("00") : "";
        }

        private const int CalCells = 35;   // five weeks of seven days

        /// <summary>The first day on the calendar: the first day of the week (days 1 to 7, 8 to 14, ...) the current day is in.</summary>
        private static int CalFirst(int today)
        {
            return (Mathf.Max(today, 1) - 1) / 7 * 7 + 1;
        }

        /// <summary>
        /// Blood moons are a sandbox option: a frequency of 0 turns them off. The game keeps only the next day (BloodMoonDay); the ones after it are the
        /// frequency apart, and with a range above 0 each is up to that many days later, so they are only estimates then.
        /// </summary>
        private static bool BloodMoonsOn()
        {
            return AIDirectorBloodMoonComponent.BloodMoonFrequency > 0;
        }

        private static bool HordeDay(int day, out bool exact)
        {
            exact = false;
            var freq = AIDirectorBloodMoonComponent.BloodMoonFrequency;
            var next = GameStats.GetInt(EnumGameStats.BloodMoonDay);
            if (freq <= 0 || next <= 0 || day < next)
            {
                return false;
            }

            if (day == next)
            {
                exact = true;
                return true;
            }

            if ((day - next) % freq != 0)
            {
                return false;
            }

            exact = AIDirectorBloodMoonComponent.BloodMoonRange <= 0;
            return true;
        }

        /// <summary>One cell of the calendar grid: kind t is the day number, n today, h a horde night, e an estimated one.</summary>
        private static string CalendarCell(char kind, int cell)
        {
            int d, h, m;
            if (!LaptopWindows.CalendarOpen || cell < 0 || cell >= CalCells || !GameTime(out d, out h, out m))
            {
                return kind == 't' ? "" : "false";
            }

            var day = CalFirst(d) + cell;
            bool exact;
            var horde = HordeDay(day, out exact);
            switch (kind)
            {
                case 't': return day.ToString();
                case 'n': return day == d ? "true" : "false";
                case 'h': return horde && exact ? "true" : "false";
                default: return horde && !exact ? "true" : "false";
            }
        }

        /// <summary>The line under the calendar: when the next horde night is, or that blood moons are off.</summary>
        private static string CalendarText()
        {
            int d, h, m;
            if (!LaptopWindows.CalendarOpen || !GameTime(out d, out h, out m))
            {
                return "";
            }

            if (!BloodMoonsOn())
            {
                return "Blood moons are turned off in this game's settings.";
            }

            var horde = GameStats.GetInt(EnumGameStats.BloodMoonDay);
            var range = AIDirectorBloodMoonComponent.BloodMoonRange;
            if (horde <= 0 || horde < d)
            {
                return "Next horde night: not scheduled yet.";
            }

            var days = horde - d;
            var line = horde == d ? "HORDE NIGHT IS TODAY (day " + horde + ")." : "Next horde night: day " + horde + ", in " + days + (days == 1 ? " day." : " days.");
            return line + (range > 0 ? "\nLater ones come every " + AIDirectorBloodMoonComponent.BloodMoonFrequency + " to " + (AIDirectorBloodMoonComponent.BloodMoonFrequency + range) + " days (shown faint)." : "");
        }

        private static List<EntityVehicle> Carriers()
        {
            var list = new List<EntityVehicle>();
            var world = GameManager.Instance.World;
            if (world != null)
            {
                foreach (var e in world.Entities.list)
                {
                    var v = e as EntityVehicle;
                    if (v != null && CarrierInfo.IsCarrier(v))
                    {
                        list.Add(v);
                    }
                }
            }

            return list;
        }

        private static EntityVehicle SelectedCarrier()
        {
            var list = Carriers();
            return list.Count == 0 ? null : list[Mathf.Clamp(carrierSel, 0, list.Count - 1)];
        }

        private const int PerPage = 7;

        /// <summary>Every plan, carrier (loaded or not), shaft digger, drone and survey, narrowed by the words in the search box (each word has to be somewhere in the line).</summary>
        private List<LaptopItem> Items()
        {
            var all = new List<LaptopItem>();
            var me = Player;
            plans.AddItems(all);

            foreach (var v in Carriers())
            {
                float progress;
                var live = BoringJobs.DescribeLive(v.entityId, new Vector3i(v.position), out progress);
                var halted = BoringJobs.DescribeHalted(v.entityId, new Vector3i(v.position));
                var state = live.Length > 0 ? live.Replace("\n", " ") : halted.Length > 0 ? halted : "idle";
                var away = me != null ? Mathf.RoundToInt(Vector3.Distance(v.position, me.position)) + " m away, " : "";
                all.Add(new LaptopItem { Tab = LaptopApps.Carriers.Index, CarrierId = v.entityId, Text = "[ffc828]Carrier " + v.entityId + "[-]  " + away + state, Find = "carrier " + v.entityId + " " + state });
            }

            var vm = VehicleManager.Instance;
            if (vm != null)
            {
                foreach (var e in vm.vehiclesUnloaded)
                {
                    EntityClass ec;
                    if (EntityClass.list.TryGetValue(e.entityClass, out ec) && ec.entityClassName == CarrierInfo.EntityName)
                    {
                        all.Add(new LaptopItem { Tab = LaptopApps.Carriers.Index, CarrierId = e.id, Text = "[ffc828]Carrier " + e.id + "[-]  not loaded, at " + Pos(e.pos), Find = "carrier " + e.id + " not loaded" });
                    }
                }
            }

            foreach (var g in Diggers())
            {
                float gp;
                var gstate = BoringJobs.DescribeShaft(g.Pos, out gp);
                var gaway = me != null ? Mathf.RoundToInt(Vector3.Distance(new Vector3(g.Pos.x, g.Pos.y, g.Pos.z), me.position)) + " m away, " : "";
                all.Add(new LaptopItem { Tab = LaptopApps.Shafts.Index, DiggerId = g.Id, Text = "[ffc828]Shaft digger " + g.Id + "[-]" + (g.Spawned ? " (tunnel)" : "") + "  " + gaway + gstate, Find = "shaft digger " + g.Id + " " + gstate });
            }

            var d = me != null ? DroneLane.Nearest(me) : null;
            if (d != null)
            {
                var state = d.GetState().ToString() + (SurveyFlight.Flying ? ", surveying" : "") + (DroneCam.Active ? ", view open" : "");
                all.Add(new LaptopItem { Tab = LaptopApps.Drones.Index, Text = "[ffc828]Drone " + d.entityId + "[-]  " + Mathf.RoundToInt(Vector3.Distance(d.position, me.position)) + " m away, " + state, Find = "drone " + d.entityId + " " + state });
            }

            if (Survey.Has)
            {
                var plan = ProjectRecords.Plans.Find(p => p.Id == Survey.PlanId);
                var name = plan != null ? plan.Name : "a plan";
                var depth = Survey.Tier >= 2 ? "deep" : "basic";
                all.Add(new LaptopItem { Tab = LaptopApps.Surveys.Index, Plan = plan, Text = "[ffc828]Survey[-]  " + name + ", " + depth, Find = "survey " + name + " " + depth });
            }

            var words = (txtSearch != null ? txtSearch.Text : "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return words.Length == 0 ? all : all.FindAll(it =>
            {
                var hay = it.Find.ToLowerInvariant();
                foreach (var w in words)
                {
                    if (!hay.Contains(w))
                    {
                        return false;
                    }
                }

                return true;
            });
        }

        /// <summary>GO TO: jump to the tab the chosen item belongs to, with it selected there.</summary>
        private void GoToItem()
        {
            var list = Items();
            if (list.Count == 0)
            {
                return;
            }

            var it = list[Mathf.Clamp(allSel, 0, list.Count - 1)];
            if (it.Plan != null && it.Plan != ProjectRecords.ActivePlan)
            {
                ProjectRecords.SelectPlan(it.Plan);
                RoutePreview.Clear(); // the proposals on show belonged to the plan before
                RouteMap.Invalidate();
            }

            if (it.Tab == LaptopApps.Carriers.Index)
            {
                var at = Carriers().FindIndex(v => v.entityId == it.CarrierId);
                if (at >= 0)
                {
                    carrierSel = at;
                }
            }

            if (it.Tab == LaptopApps.Shafts.Index)
            {
                var at = Diggers().FindIndex(g => g.Id == it.DiggerId);
                if (at >= 0)
                {
                    shaftSel = at;
                }
            }

            LaptopWindows.Show(it.Tab);
            LaptopWindows.Settings[it.Tab] = false;
        }

        /// <summary>The rows of the Everything app: every plan, carrier, shaft digger, drone and survey that matches the search.</summary>
        private List<RowList.Row> AllRows()
        {
            var list = Items();
            if (list.Count > 0)
            {
                allSel = Mathf.Clamp(allSel, 0, list.Count - 1);
            }

            return list.ConvertAll(it => new RowList.Row { Text = it.Text, Progress = -1f });
        }

        /// <summary>The line under the Everything list when nothing is in it.</summary>
        private string AllText()
        {
            return Items().Count > 0 ? "" : txtSearch != null && txtSearch.Text.Length > 0 ? "Nothing matches that." : "Nothing planned or deployed yet.";
        }

        private void Captions()
        {
            var flownHere = MapMenu.FlyingFor(ProjectRecords.ActivePlan);
            plans.Captions();

            if (btnSurveyAgain != null)
            {
                btnSurveyAgain.Text = flownHere ? "CANCEL SURVEY" : "SURVEY AGAIN";
            }

            for (var i = 0; i < LaptopWindows.Count; i++)
            {
            }

            var viewText = DroneCam.Active ? "CLOSE VIEW" : "OPEN VIEW";
            var mapText = DroneCam.ShowMap ? "MINIMAP OFF" : "MINIMAP ON";
            var personText = DroneCam.ThirdPerson ? "FIRST PERSON" : "THIRD PERSON";
            btnDroneView.Text = viewText;
            btnDroneMap.Text = mapText;
            btnDronePerson.Text = personText;
            SetText("btnFView", viewText);
            SetText("btnFMap", mapText);
            SetText("btnFPerson", personText);
            btnOre.Text = "ORE: " + Survey.OreFilterName();
        }

        private void SetText(string name, string text)
        {
            var b = GetChildById(name) as XUiC_SimpleButton;
            if (b != null)
            {
                b.Text = text;
            }
        }

        private static XUiV_Texture TextureView(XUiController c)
        {
            return c != null ? c.ViewComponent as XUiV_Texture : null;
        }

        private static void Show(XUiV_Texture view, Texture tex)
        {
            if (view != null && view.Texture != tex)
            {
                view.Texture = tex;
            }
        }

        private void Say(string text)
        {
            if (!string.IsNullOrEmpty(text) && Player != null)
            {
                GameManager.ShowTooltip(Player, text);
            }
        }

        /// <summary>Press twice within 5 seconds to confirm (unless the player turned confirmations off).</summary>
        private bool Confirmed(string key, string what)
        {
            GlobalSettings.EnsureLoaded();
            if (!GlobalSettings.Confirm)
            {
                return true;
            }

            if (armedKey == key && Time.time < armedUntil)
            {
                armedKey = "";
                return true;
            }

            armedKey = key;
            armedUntil = Time.time + 5f;
            Say("Press again within 5 s to confirm: " + what + ".");
            return false;
        }

        public override void Init()
        {
            base.Init();
            txtSearch = (XUiC_TextInput)GetChildById("searchInput");
            if (txtSearch != null)
            {
                txtSearch.OnChangeHandler += (_, text, fromCode) =>
                {
                    allSel = 0;
                    RefreshBindings();
                };
            }

            allRows = new RowList(this, 5, 7, AllRows, () => allSel, n => allSel = n);
            allRows.Wire(this, () => { allRows.Refresh(); Captions(); RefreshBindings(); });
            allRows.Refresh();
            Press("btnAllGo", GoToItem);

            btnDroneView = (XUiC_SimpleButton)GetChildById("btnDroneView");
            btnDroneMap = (XUiC_SimpleButton)GetChildById("btnDroneMap");
            btnDronePerson = (XUiC_SimpleButton)GetChildById("btnDronePerson");
            btnOre = (XUiC_SimpleButton)GetChildById("btnOre");

            plans.Init(this);
            surveyRows = new RowList(this, 3, 4, SurveyRows, () => SurveyedPlans().IndexOf(ProjectRecords.ActivePlan), n =>
            {
                var list = SurveyedPlans();
                if (n >= 0 && n < list.Count)
                {
                    ProjectRecords.SelectPlan(list[n]);
                    RouteMap.Invalidate();
                }
            });
            surveyRows.Wire(this, () => { surveyRows.Refresh(); Captions(); RefreshBindings(); });
            surveyRows.Refresh();
            btnSurveyAgain = GetChildById("btnSurveyAgain") as XUiC_SimpleButton;
            Press("btnSurveyAgain", () => { if (ProjectRecords.ActivePlan != null || SurveyFlight.Flying) { MapMenu.RunSurvey(xui); } });
            Press("btnSurveyDelete", () =>
            {
                var plan = ProjectRecords.ActivePlan;
                if (plan == null || !Survey.HasFile(plan) && !(Survey.Has && Survey.PlanId == plan.Id))
                {
                    Say("Pick a survey first.");
                }
                else if (Confirmed("delSurvey" + plan.Id, "delete the survey of " + plan.Name))
                {
                    Survey.Forget(plan);
                    Survey.DropEarlier(plan.Id);
                    RouteMap.Invalidate();
                    Say("Survey of " + plan.Name + " deleted.");
                    plans.Reread();
                    surveyRows.Refresh();
                    RefreshBindings();
                }
            });
            carRows = new RowList(this, 1, 8, CarrierRows, () => carrierSel, n => carrierSel = n);
            carRows.Wire(this, () => { carRows.Refresh(); Captions(); RefreshBindings(); });
            carRows.Refresh();
            shaftRows = new RowList(this, 2, 8, ShaftRows, () => shaftSel, n => shaftSel = n);
            shaftRows.Wire(this, () => { shaftRows.Refresh(); Captions(); RefreshBindings(); });
            shaftRows.Refresh();
            carPanel = GetChildById("pnlCarrier") as XUiC_TbmWindow;
            shaftPanel = GetChildById("pnlShaft") as XUiC_TbmShaftPanel;

            droneWinView = TextureView(GetChildById("droneWinView"));
            droneWinMap = TextureView(GetChildById("droneWinMap"));
            droneFullView = TextureView(GetChildById("droneFullView"));
            droneFullMap = TextureView(GetChildById("droneFullMap"));
            Press("btnDroneView", () => Say(DroneCam.Toggle(Player)));
            Press("btnFView", () => Say(DroneCam.Toggle(Player)));
            Press("btnFMap", () => DroneCam.ShowMap = !DroneCam.ShowMap);
            Press("btnFPerson", () => DroneCam.ThirdPerson = !DroneCam.ThirdPerson);
            Press("btnFHome", () => Say(DroneLane.Home(Player)));
            Press("btnDroneFull", () => LaptopWindows.DroneFull = true);
            Press("btnFWin", () => LaptopWindows.DroneFull = false);
            Press("btnFDesk", () => LaptopWindows.Close(LaptopApps.Drones.Index));
            Press("btnFolMinus", () => DroneCam.Follow(-1));
            Press("btnFolPlus", () => DroneCam.Follow(1));
            Press("btnZoomIn", () => DroneCam.Zoom(1));
            Press("btnZoomOut", () => DroneCam.Zoom(-1));
            Press("btnFFolMinus", () => DroneCam.Follow(-1));
            Press("btnFFolPlus", () => DroneCam.Follow(1));
            Press("btnFZoomIn", () => DroneCam.Zoom(1));
            Press("btnFZoomOut", () => DroneCam.Zoom(-1));
            Press("btnDroneMap", () => DroneCam.ShowMap = !DroneCam.ShowMap);
            Press("btnDronePerson", () => DroneCam.ThirdPerson = !DroneCam.ThirdPerson);
            Press("btnDroneHome", () => Say(DroneLane.Home(Player)));
            Press("btnCancelSurvey", () =>
            {
                if (SurveyFlight.Flying)
                {
                    SurveyFlight.Cancel();
                }
            });
            Press("btnOre", Survey.NextOre);

            Action openGameMap = () =>
            {
                TbmMode.ReturnToLaptop = true;
                TbmMode.LaptopMap = true;
                xui.playerUI.windowManager.Close(WindowGroup);
                XUiC_WindowSelector.OpenSelectorAndWindow(xui.playerUI.entityPlayer, "map");
            };
            for (var i = 0; i < LaptopWindows.Count; i++)
            {
                var a = i;
                Press("btnAppClose" + i, () => LaptopWindows.Close(a));
                Press("btnAppMin" + i, () => LaptopWindows.Min[a] = true);
                Press("btnBar" + i, () => LaptopWindows.Taskbar(a));
                RightPressAll(GetChildById("btnBar" + i), () => { if (desk != null) { desk.ShowBarCtx(a); RefreshBindings(); } });
                Press("btnAppMax" + i, () =>
                {
                    LaptopWindows.Max[a] = !LaptopWindows.Max[a];
                    LaptopWindows.Front(a);
                });
                if (i >= 1 && i <= 3)
                {
                    Press("btnAppSet" + i, () => LaptopWindows.Settings[a] = !LaptopWindows.Settings[a]);
                }
            }

            var clockHit = GetChildById("btnClockHit"); // a sprite, not a button
            if (clockHit != null)
            {
                clockHit.OnPress += (_, b) =>
                {
                    LaptopWindows.CalendarOpen = !LaptopWindows.CalendarOpen;
                    RefreshBindings();
                };
            }

            Press("btnOs", () =>
            {
                var wasOpen = LaptopDesktop.StartOpen;
                desk.CloseMenus();
                LaptopDesktop.StartOpen = !wasOpen;
            });
            desk = new LaptopDesktopUi(this, xui, app =>
            {
                if (app < LaptopWindows.Count)
                {
                    LaptopWindows.Show(app);
                }
                else
                {
                    openGameMap();
                }
            }, () => xui.playerUI.windowManager.Close(WindowGroup), () =>
            {
                Captions();
                RefreshBindings();
            });
            wins = new LaptopWindowsUi(this, xui, desk);
            map = new TerminalMap(this, xui, () => xui.playerUI.windowManager.Close(WindowGroup));
            current = this;
            var cog = PanelIcons.Cog();
            for (var n = 1; n <= 3; n++)
            {
                var ico = GetChildById("icoSet" + n);
                var tv = ico != null ? ico.ViewComponent as XUiV_Texture : null;
                if (tv != null)
                {
                    tv.Texture = cog;
                }
            }

            Setting("cbxFlight", v => v == 0 ? "read from the ground" : v == 1 ? "flown by you" : "flown by your drone", () => !SurveyFlight.Enabled ? 0 : SurveyFlight.Drone ? 2 : 1, v =>
            {
                SurveyFlight.Enabled = v != 0;
                SurveyFlight.Drone = v == 2;
            });
            Setting("cbxCost", v => v == 0 ? "free" : "paper and gunpowder", () => Survey.Charge ? 1 : 0, v => Survey.Charge = v != 0);
            Setting("cbxTier", v => v == 1 ? "basic (voids, structures)" : "deep (adds water and ore)", () => Survey.AvailableTier, v => Survey.AvailableTier = v);
            Setting("cbxPerson", v => v == 0 ? "first person (the eye)" : "third person (behind)", () => DroneCam.ThirdPerson ? 1 : 0, v => DroneCam.ThirdPerson = v != 0);
            Setting("cbxMiniOn", OnOff, () => DroneCam.ShowMap ? 1 : 0, v => DroneCam.ShowMap = v != 0);
            Setting("cbxAlt", v => v + " m above the ground", () => Mathf.RoundToInt(DroneLane.Clearance), v => DroneLane.Clearance = v);
            Setting("cbxView", v => v + " chunks (" + v * 16 + " m) each way", () => DroneCam.ViewChunks, v => DroneCam.ViewChunks = v);
            Setting("cbxPic", v => Pics[Mathf.Clamp((int)v, 0, Pics.Length - 1)] + " x " + Pics[Mathf.Clamp((int)v, 0, Pics.Length - 1)] * 9 / 16, () => Mathf.Max(0, Array.IndexOf(Pics, DroneCam.PictureWidth)), v => DroneCam.PictureWidth = Pics[Mathf.Clamp(v, 0, Pics.Length - 1)]);
            Setting("cbxSnap", OnOff, () => LaptopDesktop.Snap ? 1 : 0, v =>
            {
                LaptopDesktop.Snap = v != 0;
                if (LaptopDesktop.Snap)
                {
                    LaptopDesktop.SnapAll();
                }
            });
            Setting("cbxTrans", v => v >= 10 ? "solid" : (v * 10) + "% solid (" + (100 - v * 10) + "% see-through)", () => LaptopDesktop.WinAlpha, v => LaptopDesktop.WinAlpha = v);
            Setting("cbxAway", OnOff, () => BoringJobs.KeepRunningAway ? 1 : 0, v => BoringJobs.KeepRunningAway = v != 0);
            Setting("cbxFollow", v => (v / 10f).ToString("0.0") + " m", () => Mathf.RoundToInt(DroneCam.FollowDistance * 10f), v => DroneCam.FollowDistance = v / 10f);
            Setting("cbxZoom", v => Zooms[Mathf.Clamp((int)v, 0, Zooms.Length - 1)] + " blocks across", () => Mathf.Max(0, Array.IndexOf(Zooms, DroneCam.MapBlocks)), v => DroneCam.MapBlocks = Zooms[Mathf.Clamp(v, 0, Zooms.Length - 1)]);
        }

        public override void OnOpen()
        {
            base.OnOpen();
            LaptopDesktop.StartOpen = false;
            LaptopDesktop.CtxKind = 0;
            loadingSettings = true;
            foreach (var kv in settingBoxes)
            {
                kv.Key.Value = kv.Value();
            }

            loadingSettings = false;
            Captions();
            RefreshBindings();
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            if (desk != null)
            {
                desk.Update();
            }

            if (wins != null)
            {
                wins.Update();
            }

            HoldRepeater.Tick(xui, _dt); // click-and-hold on the number steppers of every app
            if (map != null)
            {
                var shown = LaptopWindows.Open[LaptopApps.Map.Index] && !LaptopWindows.Min[LaptopApps.Map.Index];
                if (shown && !mapWasShown)
                {
                    map.Opened();
                }
                else if (!LaptopWindows.Open[LaptopApps.Map.Index] && mapWasShown)
                {
                    map.Closed(); // a plan being placed is dropped
                }

                mapWasShown = shown || (LaptopWindows.Open[LaptopApps.Map.Index] && mapWasShown);
                if (shown)
                {
                    map.Update();
                }
            }

            LaptopZoom.Tick(xui, map != null && LaptopWindows.Open[LaptopApps.Map.Index] && !LaptopWindows.Min[LaptopApps.Map.Index] && map.Hovered);

            DroneCam.LaptopShows(); // the laptop is open: the floating drone window keeps out of the way on every page

            var carShown = carPanel != null && LaptopWindows.Open[LaptopApps.Carriers.Index] && !LaptopWindows.Min[LaptopApps.Carriers.Index];
            if (carShown)
            {
                var chosen = SelectedCarrier();
                // also when the app has just been shown (the carrier chosen then was not loaded into the panel yet), and after the carrier's own window was used on another one
                if (chosen != null && (!carPanelWasShown || carPanel.CarrierId != chosen.entityId))
                {
                    carPanel.Attach(Player, chosen);
                }
            }

            carPanelWasShown = carShown;

            var shaftShown = shaftPanel != null && LaptopWindows.Open[LaptopApps.Shafts.Index] && !LaptopWindows.Min[LaptopApps.Shafts.Index];
            if (shaftShown)
            {
                var chosen = SelectedDigger();
                if (!shaftPanelWasShown || shaftPanel.Current != chosen)
                {
                    shaftPanel.Attach(chosen);
                }
            }

            shaftPanelWasShown = shaftShown;

            if (LaptopWindows.Open[LaptopApps.Drones.Index] && !LaptopWindows.Settings[LaptopApps.Drones.Index])
            {
                // the drone app shows the picture and the minimap here
                var pic = DroneCam.PictureTexture;
                var map = DroneCam.MapTexture;
                var full = FullOn;
                Show(droneWinView, full ? null : pic);
                Show(droneWinMap, full ? null : map);
                Show(droneFullView, full ? pic : null);
                Show(droneFullMap, full ? map : null);
            }

            if (Time.time - refreshAt > 0.5f)
            {
                refreshAt = Time.time;
                Captions();
                if (carRows != null)
                {
                    carRows.Refresh();
                    plans.Refresh();
                    allRows.Refresh();
                    surveyRows.Refresh();
                    shaftRows.Refresh();
                }

                RefreshBindings(); // distances and states follow the world
            }
        }

        private static string Pos(Vector3 p)
        {
            return Mathf.RoundToInt(p.x) + ", " + Mathf.RoundToInt(p.z);
        }

        /// <summary>The rows of the Carriers app: one per carrier in the world, with its distance and a short state, and a bar for the program's progress.</summary>
        private List<RowList.Row> CarrierRows()
        {
            var rows = new List<RowList.Row>();
            var me = Player;
            foreach (var v in Carriers())
            {
                float progress;
                var live = BoringJobs.DescribeLive(v.entityId, new Vector3i(v.position), out progress);
                var halted = BoringJobs.DescribeHalted(v.entityId, new Vector3i(v.position));
                var state = live.Length > 0 ? live.Split(' ')[0] + (progress > 0f ? "  " + Mathf.RoundToInt(progress * 100f) + "%" : "") : halted.Length > 0 ? halted.Split(' ')[0].ToUpperInvariant() : "idle";
                var away = me != null ? Mathf.RoundToInt(Vector3.Distance(v.position, me.position)) + " m" : "";
                rows.Add(new RowList.Row { Text = "[ffc828]Carrier " + v.entityId + "[-]   " + away + "\n" + state, Progress = live.Length > 0 ? progress : -1f });
            }

            return rows;
        }

        /// <summary>The note under the carrier list: none in the world, or how many are not loaded.</summary>
        private string CarriersText()
        {
            var s = new StringBuilder();
            if (Carriers().Count == 0)
            {
                s.Append("No carrier is loaded near you.");
            }

            var unloaded = 0;
            var vm = VehicleManager.Instance;
            if (vm != null)
            {
                foreach (var e in vm.vehiclesUnloaded)
                {
                    EntityClass ec;
                    if (EntityClass.list.TryGetValue(e.entityClass, out ec) && ec.entityClassName == CarrierInfo.EntityName)
                    {
                        unloaded++;
                    }
                }
            }

            if (unloaded > 0)
            {
                s.Append((s.Length > 0 ? " " : "") + unloaded + (unloaded == 1 ? " more is" : " more are") + " too far away to be loaded (the dim dots on the map: right-click one and choose Load it).");
            }

            return s.ToString();
        }

        /// <summary>The shaft diggers, in the order of their ids.</summary>
        private static List<Digger> Diggers()
        {
            var list = new List<Digger>(ShaftDiggers.List);
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }

        private static Digger SelectedDigger()
        {
            var list = Diggers();
            return list.Count == 0 ? null : list[Mathf.Clamp(shaftSel, 0, list.Count - 1)];
        }

        private List<RowList.Row> ShaftRows()
        {
            var rows = new List<RowList.Row>();
            var me = Player;
            foreach (var d in Diggers())
            {
                float progress;
                var state = BoringJobs.DescribeShaft(d.Pos, out progress);
                var away = me != null ? Mathf.RoundToInt(Vector3.Distance(new Vector3(d.Pos.x, d.Pos.y, d.Pos.z), me.position)) + " m" : "";
                rows.Add(new RowList.Row { Text = "[ffc828]Shaft digger " + d.Id + "[-]" + (d.Spawned ? " (tunnel)" : "") + "   " + away + "\n" + state, Progress = progress > 0f ? progress : -1f });
            }

            return rows;
        }

        private string DroneStatus()
        {
            var me = Player;
            var d = me != null ? DroneLane.Nearest(me) : null;
            if (d == null)
            {
                return "No drone of yours in the loaded world.";
            }

            return "Drone " + d.entityId + ", " + Mathf.RoundToInt(Vector3.Distance(d.position, me.position)) + " m away, height " + Mathf.RoundToInt(d.position.y) + "\n" + d.GetState() + ", " + (DroneCam.ThirdPerson ? "third" : "first") + " person" + (SurveyFlight.Flying ? "\nsurvey flight on" : "");
        }

        private string DronesText()
        {
            var me = Player;
            var d = me != null ? DroneLane.Nearest(me) : null;
            var s = new StringBuilder();
            if (d == null)
            {
                s.Append("No drone of yours in the loaded world.\n\nPlace your junk drone near you. A drone left far away can be recovered beside you at a trader.\n");
            }
            else
            {
                s.Append("[ffc828]Drone " + d.entityId + "[-]  " + Mathf.RoundToInt(Vector3.Distance(d.position, me.position)) + " m away, state " + d.GetState() + ", height " + Mathf.RoundToInt(d.position.y) + "\n");
            }

            s.Append("\nDrone view: " + (DroneCam.Active ? "open" : "closed") + ", " + (DroneCam.ThirdPerson ? "third" : "first") + " person, minimap " + (DroneCam.ShowMap ? "on, " + DroneCam.MapBlocks + " blocks across" : "off") + "\n");
            s.Append("\nSurvey flight: " + (SurveyFlight.Flying ? "[ffc828]flying[-]" : "none") + "\n");
            return s.ToString();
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

        private static string SurveysText()
        {
            if (!SurveyFlight.Flying)
            {
                Survey.Follow(ProjectRecords.ActivePlan); // the survey shown is the one of the plan chosen, not the last one read
            }

            var card = Corners.SurveyCardText();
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

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            switch (bindingName)
            {
                case "tbmmapctx":
                    value = map != null && map.MenuOpen ? "true" : "false";
                    return true;
                case "tbmmapcursor":
                    value = map != null ? map.CursorText : "";
                    return true;
                case "tbmmapread":
                    value = map != null ? map.ReadText : "";
                    return true;
                case "tbmmapstatus":
                    value = map != null ? map.StatusText : "";
                    return true;
                case "tbmcarhas":
                    value = SelectedCarrier() != null ? "true" : "false";
                    return true;
                case "tbmclock":
                    value = ClockText();
                    return true;
                case "tbmcal":
                    value = LaptopWindows.CalendarOpen ? "true" : "false";
                    return true;
                case "tbmcaltext":
                    value = CalendarText();
                    return true;
                case "tbmmenu":
                    value = LaptopDesktop.StartOpen ? "true" : "false";
                    return true;
                case "tbmctx":
                    value = LaptopDesktop.CtxKind != 0 ? "true" : "false";
                    return true;
                case "tbmdronefull":
                    value = FullOn ? "true" : "false";
                    return true;
                case "tbmhaspic":
                    value = DroneCam.PictureTexture != null ? "true" : "false";
                    return true;
                case "tbmnopic":
                    value = DroneCam.PictureTexture == null ? "true" : "false";
                    return true;
                case "tbmhasmap":
                    value = DroneCam.MapTexture != null ? "true" : "false";
                    return true;
                case "tbmnomap":
                    value = DroneCam.MapTexture == null ? "true" : "false";
                    return true;
                case "tbmfollow":
                    value = "Follow distance " + DroneCam.FollowDistance.ToString("0.0") + " m";
                    return true;
                case "tbmzoom":
                    value = "Minimap " + DroneCam.MapBlocks + " blocks across" + (DroneCam.ShowMap ? "" : " (off)");
                    return true;
                case "tbmdronestat":
                    value = DroneStatus();
                    return true;
                case "tbmset4":
                    value = "true";
                    return true;
                case "tbmdroneview":
                    value = DroneCam.Active ? "CLOSE DRONE VIEW" : "DRONE VIEW";
                    return true;
                case "tbmdronemap":
                    value = DroneCam.ShowMap ? "MINIMAP OFF" : "MINIMAP ON";
                    return true;
                case "tbmdroneperson":
                    value = DroneCam.ThirdPerson ? "FIRST PERSON" : "THIRD PERSON";
                    return true;
                case "tbmore":
                    value = "ORE: " + Survey.OreFilterName();
                    return true;
            }

            int cell;
            if (bindingName.Length > 6 && bindingName.StartsWith("tbmcd") && int.TryParse(bindingName.Substring(6), out cell))
            {
                value = CalendarCell(bindingName[5], cell);
                return true;
            }

            if (RowList.Binding(this, ref value, bindingName))
            {
                return true;
            }

            if (bindingName.Length > 4 && bindingName[bindingName.Length - 1] >= '0' && bindingName[bindingName.Length - 1] <= '7')
            {
                var n = bindingName[bindingName.Length - 1] - '0';
                var kind = bindingName.Substring(0, bindingName.Length - 1);
                switch (kind)
                {
                    case "tbmwin":
                        value = LaptopWindows.Open[n] && !LaptopWindows.Min[n] ? "true" : "false";
                        return true;
                    case "tbmbar":
                        value = LaptopWindows.Open[n] || LaptopDesktop.Pinned[n] ? "true" : "false";
                        return true;
                    case "tbmdim":
                        value = !LaptopWindows.Open[n] && LaptopDesktop.Pinned[n] ? "true" : "false";
                        return true;
                    case "tbmlit":
                        value = LaptopWindows.Open[n] && LaptopWindows.TopVisible() == n ? "true" : "false";
                        return true;
                    case "tbmpage":
                        value = LaptopWindows.Open[n] && !LaptopWindows.Settings[n] && !(n == 2 && LaptopWindows.DroneFull) ? "true" : "false";
                        return true;
                    case "tbmset":
                        value = LaptopWindows.Open[n] && LaptopWindows.Settings[n] ? "true" : "false";
                        return true;
                    case "tbmtitle":
                        value = LaptopWindows.Titles[n] + (LaptopWindows.Settings[n] ? " SETTINGS" : "");
                        return true;
                    case "tbmtext":
                        value = !LaptopWindows.Open[n] ? "" : n == LaptopApps.Plans.Index ? plans.Text() : n == 1 ? CarriersText() : n == 3 ? SurveysText() : n == 5 ? AllText() : "";
                        return true;
                }
            }

            if (plans.Binding(bindingName, ref value))
            {
                return true;
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

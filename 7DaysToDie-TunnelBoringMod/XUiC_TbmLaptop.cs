using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The handheld laptop's window: the home of everything the player has planned or deployed, in tabs (Plans, Carriers, Drones, Surveys, Settings).
    /// Opened by the laptop item; its OPEN MAP button opens the game's map in TBM mode, as the item did before. First slice: lists as text, the drone
    /// and survey actions as buttons, and the settings that were only in the console. XML: Config/XUi_InGame (window group "tbmLaptop").
    /// Layout and the plan for the rest: Design.md, "UI arrangement".
    /// </summary>
    [Preserve]
    public class XUiC_TbmLaptop : XUiController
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

        /// <summary>Shows the terminal map app centred on a place, <paramref name="extent"/> metres across.</summary>
        public static bool ShowMapAt(float x, float z, float extent)
        {
            if (current == null || current.map == null)
            {
                return false;
            }

            current.map.CenterOn(x, z, extent);
            LaptopWindows.Show(6);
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

            LaptopWindows.Show(1);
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

            LaptopWindows.Show(7);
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
                OpenUnit(player, 1, entityId, "CARRIER " + entityId + "   ON-UNIT PANEL");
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
                OpenUnit(player, 2, diggerId, "SHAFT DIGGER " + diggerId + "   ON-UNIT PANEL");
            }
        }

        private static void OpenUnit(EntityPlayerLocal player, int kind, int id, string name)
        {
            if (player == null)
            {
                return;
            }

            for (var i = 0; i < LaptopWindows.Count; i++)
            {
                LaptopWindows.Open[i] = LaptopWindows.Min[i] = LaptopWindows.Max[i] = LaptopWindows.Settings[i] = false;
            }

            LaptopWindows.Order.Clear();
            LaptopWindows.DroneFull = false;
            LaptopWindows.Unit = kind;
            LaptopWindows.UnitId = id;
            LaptopWindows.UnitName = name;
            carrierSel = 0;
            shaftSel = 0;
            LaptopWindows.Show(LaptopWindows.UnitApp);
            LaptopWindows.Max[LaptopWindows.UnitApp] = true;
            if (current != null)
            {
                current.RefreshBindings();
            }

            if (!player.PlayerUI.windowManager.IsWindowOpen(Group))
            {
                player.PlayerUI.windowManager.Open(Group, true);
            }
        }

        /// <summary>Every frame in panel mode: the one app stays maximized and showing, and the panel closes when the player walks away from the unit.</summary>
        private void UnitTick()
        {
            var app = LaptopWindows.UnitApp;
            var player = Player;
            if (!LaptopWindows.Open[app])
            {
                LaptopWindows.Unit = 0;
                xui.playerUI.windowManager.Close(Group); // the app's X closes the panel
                return;
            }

            LaptopWindows.Min[app] = false;
            LaptopWindows.Max[app] = true; // the cog's settings page may stay open
            var uw = xui.GetWindow("windowTbmLaptop");
            if (uw != null && uw.UiTransform != null && Mathf.Abs(uw.UiTransform.localScale.x - UnitScale) > 0.001f)
            {
                FitUnitWindow(true); // something reset the scale: put it back
            }
            Vector3 at;
            if (LaptopWindows.Unit == 1)
            {
                var v = SelectedCarrier();
                at = v != null ? v.position : player.position;
            }
            else
            {
                var d = SelectedDigger();
                at = d != null ? new Vector3(d.Pos.x + 0.5f, d.Pos.y, d.Pos.z + 0.5f) : player.position;
            }

            if (Vector3.Distance(player.position, at) > UnitReach)
            {
                GameManager.ShowTooltip(player, "You are too far from the unit's panel.");
                LaptopWindows.Unit = 0;
                xui.playerUI.windowManager.Close(Group);
            }
        }

        private const float UnitReach = 12f;
        private const float UnitScale = 0.95f;

        /// <summary>The panel with its bezel is drawn smaller than the laptop and a little above the middle, so it clears the toolbelt.</summary>
        private void FitUnitWindow(bool on)
        {
            var win = xui.GetWindow("windowTbmLaptop");
            if (win == null || win.UiTransform == null)
            {
                return;
            }

            var k = on ? UnitScale : 1f;
            win.UiTransform.localScale = new Vector3(k, k, 1f);
            if (on)
            {
                var sc = xui.GetXUiWindowScreenBounds(win.UiTransform);
                Log.Out($"[{TunnelBoringModApi.ModId}] Panel window: scale {win.UiTransform.localScale}, position {win.Position}, screen bounds {sc.min} to {sc.max}, screen {Screen.width}x{Screen.height}");
            }
            // the bezel spans x -62..784 and y 56..-675 of the window; its middle goes to a point 8 below the screen's middle (the toolbelt is under it)
            var at = on ? new Vector2i(Mathf.RoundToInt(-361f * k), Mathf.RoundToInt(-8f + 309.5f * k)) : new Vector2i(-360, 300);
            win.Position = at;
            win.UiTransform.localPosition = new Vector3(at.x, at.y, 0f);
            LaptopZoom.Factor = 1f;
        }
        private bool unitSkinned;

        private bool mapWasShown;
        private bool carPanelWasShown;
        private LaptopWindowsUi wins;           // the app windows: placing, dragging, front

        private static int carrierSel, allSel, shaftSel;
        private XUiC_TbmShaftPanel shaftPanel;      // the shaft digger panel inside the Shafts app
        private bool shaftPanelWasShown;
        private XUiC_TbmWindow carPanel;          // the carrier panel inside the Carriers app
        private RowList carRows, planRows, allRows, surveyRows, shaftRows;   // the clickable rows of the Carriers, Plans and Everything apps

        private readonly List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>> settingBoxes = new List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>>();
        private bool loadingSettings;
        private float refreshAt;
        private XUiC_TextInput txtSearch, txtPlanName;
        private XUiC_SimpleButton btnPlanView, btnSurveyAgain;
        private object namedPlan;               // the plan or project whose name is in the name field
        private bool projView;                  // the Plans app shows projects instead of plans
        private string projSel = "";            // the project chosen in the project view (its code)
        private string armedKey = "";
        private float armedUntil;
        private XUiC_SimpleButton btnDroneView, btnDroneMap, btnDronePerson, btnOre, btnPlanSurvey;

        /// <summary>Set when the carrier panel was opened from here: closing it opens the laptop again (on the Carriers tab, with that carrier chosen).</summary>
        public static bool ReturnHere;
        private static int reopenAt = -1;

        /// <summary>Called by the carrier panel as it closes. The laptop opens a frame later: a window is not opened from inside another one's close.</summary>
        public static void PanelClosed()
        {
            if (ReturnHere)
            {
                ReturnHere = false;
                reopenAt = Time.frameCount + 1;
            }
        }

        public static void Tick()
        {
            if (reopenAt < 0 || Time.frameCount < reopenAt)
            {
                return;
            }

            reopenAt = -1;
            var player = GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
            if (player != null && !player.IsDead())
            {
                LaptopWindows.Show(1);
                player.PlayerUI.windowManager.Open(Group, true);
            }
        }

        /// <summary>The drone app is open and filling the whole screen (no title bar, no tabs).</summary>
        private static bool FullOn { get { return LaptopWindows.Open[2] && !LaptopWindows.Min[2] && !LaptopWindows.Settings[2] && LaptopWindows.DroneFull; } }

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
        private static Texture2D Cog()
        {
            const int n = 48;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.Cog" };
            var px = new Color32[n * n];
            var light = new Color32(232, 226, 212, 255);
            var none = new Color32(0, 0, 0, 0);
            for (var y = 0; y < n; y++)
            {
                for (var x = 0; x < n; x++)
                {
                    float dx = x - (n - 1) / 2f, dy = y - (n - 1) / 2f;
                    var r = Mathf.Sqrt(dx * dx + dy * dy);
                    var a = Mathf.Atan2(dy, dx);
                    var tooth = Mathf.Abs(Mathf.Sin(a * 4f)) > 0.6f ? 1f : 0f; // eight teeth
                    var edge = 15f + 6f * tooth;
                    px[y * n + x] = r <= edge && r >= 6.5f ? light : none;
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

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

        private static List<EntityVehicle> Carriers()
        {
            var list = new List<EntityVehicle>();
            var world = GameManager.Instance.World;
            if (world != null)
            {
                foreach (var e in world.Entities.list)
                {
                    var v = e as EntityVehicle;
                    if (v != null && CarrierInfo.IsCarrier(v) && (LaptopWindows.Unit != 1 || v.entityId == LaptopWindows.UnitId))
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

        /// <summary>One thing the player has deployed or planned, for the Everything tab: where it lives (the tab) and what to select there.</summary>
        private sealed class Item
        {
            public int Tab;
            public string Text, Find;
            public Plan Plan;
            public int CarrierId, DiggerId;
        }

        private const int PerPage = 7;

        /// <summary>Every plan, carrier (loaded or not), shaft digger, drone and survey, narrowed by the words in the search box (each word has to be somewhere in the line).</summary>
        private List<Item> Items()
        {
            var all = new List<Item>();
            var me = Player;
            foreach (var p in ProjectRecords.Plans)
            {
                var name = string.IsNullOrEmpty(p.Name) ? p.Id : p.Name;
                var len = p.HasEnd ? Mathf.RoundToInt(Vector3.Distance(new Vector3(p.Start.x, 0, p.Start.z), new Vector3(p.End.x, 0, p.End.z))) : 0;
                var info = p.Status + (p.HasEnd ? ", " + len + " m" : ", no end yet") + (p.Id == Survey.PlanId && Survey.Has ? ", surveyed" : "");
                all.Add(new Item { Tab = 0, Plan = p, Text = "[ffc828]Plan[-]  " + name + "  " + info, Find = "plan " + name + " " + info });
            }

            foreach (var v in Carriers())
            {
                float progress;
                var live = BoringJobs.DescribeLive(v.entityId, new Vector3i(v.position), out progress);
                var halted = BoringJobs.DescribeHalted(v.entityId, new Vector3i(v.position));
                var state = live.Length > 0 ? live.Replace("\n", " ") : halted.Length > 0 ? halted : "idle";
                var away = me != null ? Mathf.RoundToInt(Vector3.Distance(v.position, me.position)) + " m away, " : "";
                all.Add(new Item { Tab = 1, CarrierId = v.entityId, Text = "[ffc828]Carrier " + v.entityId + "[-]  " + away + state, Find = "carrier " + v.entityId + " " + state });
            }

            var vm = VehicleManager.Instance;
            if (vm != null)
            {
                foreach (var e in vm.vehiclesUnloaded)
                {
                    EntityClass ec;
                    if (EntityClass.list.TryGetValue(e.entityClass, out ec) && ec.entityClassName == CarrierInfo.EntityName)
                    {
                        all.Add(new Item { Tab = 1, CarrierId = e.id, Text = "[ffc828]Carrier " + e.id + "[-]  not loaded, at " + Pos(e.pos), Find = "carrier " + e.id + " not loaded" });
                    }
                }
            }

            foreach (var g in Diggers())
            {
                float gp;
                var gstate = BoringJobs.DescribeShaft(g.Pos, out gp);
                var gaway = me != null ? Mathf.RoundToInt(Vector3.Distance(new Vector3(g.Pos.x, g.Pos.y, g.Pos.z), me.position)) + " m away, " : "";
                all.Add(new Item { Tab = 7, DiggerId = g.Id, Text = "[ffc828]Shaft digger " + g.Id + "[-]" + (g.Spawned ? " (tunnel)" : "") + "  " + gaway + gstate, Find = "shaft digger " + g.Id + " " + gstate });
            }

            var d = me != null ? DroneLane.Nearest(me) : null;
            if (d != null)
            {
                var state = d.GetState().ToString() + (SurveyFlight.Flying ? ", surveying" : "") + (DroneCam.Active ? ", view open" : "");
                all.Add(new Item { Tab = 2, Text = "[ffc828]Drone " + d.entityId + "[-]  " + Mathf.RoundToInt(Vector3.Distance(d.position, me.position)) + " m away, " + state, Find = "drone " + d.entityId + " " + state });
            }

            if (Survey.Has)
            {
                var plan = ProjectRecords.Plans.Find(p => p.Id == Survey.PlanId);
                var name = plan != null ? plan.Name : "a plan";
                var depth = Survey.Tier >= 2 ? "deep" : "basic";
                all.Add(new Item { Tab = 3, Plan = plan, Text = "[ffc828]Survey[-]  " + name + ", " + depth, Find = "survey " + name + " " + depth });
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

            if (it.Tab == 1)
            {
                var at = Carriers().FindIndex(v => v.entityId == it.CarrierId);
                if (at >= 0)
                {
                    carrierSel = at;
                }
            }

            if (it.Tab == 7)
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
            btnPlanSurvey.Text = flownHere ? "CANCEL SURVEY" : "SURVEY";
            var thing = projView ? (object)SelProject() : ProjectRecords.ActivePlan;
            if (txtPlanName != null && thing != namedPlan)
            {
                namedPlan = thing;
                txtPlanName.Text = thing is Project ? ((Project)thing).Name : thing is Plan ? ((Plan)thing).Name : "";
            }

            if (btnSurveyAgain != null)
            {
                btnSurveyAgain.Text = flownHere ? "CANCEL SURVEY" : "SURVEY AGAIN";
            }

            if (btnPlanView != null)
            {
                btnPlanView.Text = projView ? "VIEW: PROJECTS" : "VIEW: PLANS";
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

        /// <summary>After a change in the Plans app: reload the rows, the name field, the captions.</summary>
        private void Reread()
        {
            namedPlan = null;
            planRows.Refresh();
            Captions();
            RefreshBindings();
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
            LaptopWindows.Show(6);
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

            allRows = new RowList(5, 7, AllRows, () => allSel, n => allSel = n);
            allRows.Wire(this, () => { allRows.Refresh(); Captions(); RefreshBindings(); });
            allRows.Refresh();
            Press("btnAllGo", GoToItem);

            btnDroneView = (XUiC_SimpleButton)GetChildById("btnDroneView");
            btnDroneMap = (XUiC_SimpleButton)GetChildById("btnDroneMap");
            btnDronePerson = (XUiC_SimpleButton)GetChildById("btnDronePerson");
            btnOre = (XUiC_SimpleButton)GetChildById("btnOre");
            btnPlanSurvey = (XUiC_SimpleButton)GetChildById("btnPlanSurvey");

            planRows = new RowList(0, 5, () => projView ? ProjectRows() : PlanRows(), () => projView ? ProjectIndex() : ProjectRecords.ActivePlan != null ? ProjectRecords.Plans.IndexOf(ProjectRecords.ActivePlan) : -1, n =>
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
            planRows.Wire(this, () => { planRows.Refresh(); Captions(); RefreshBindings(); });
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
                if (RouteMap.ProjectBounds(SelProject(), out mx, out mz, out extent) && ShowMapAt(mx, mz, extent))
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
            Press("btnPlanRoute", () => { if (Selected() != null) { MapMenu.Propose(xui); } });
            Press("btnPlanAlt", NextRoute);
            Press("btnPlanSurvey", () => { if (Selected() != null || SurveyFlight.Flying) { MapMenu.RunSurvey(xui); } });
            Press("btnPlanUse", () => { if (Selected() != null) { MapMenu.UseRoute(xui); } });
            surveyRows = new RowList(3, 4, SurveyRows, () => SurveyedPlans().IndexOf(ProjectRecords.ActivePlan), n =>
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
                    Reread();
                    surveyRows.Refresh();
                    RefreshBindings();
                }
            });
            carRows = new RowList(1, 8, CarrierRows, () => carrierSel, n => carrierSel = n);
            carRows.Wire(this, () => { carRows.Refresh(); Captions(); RefreshBindings(); });
            carRows.Refresh();
            shaftRows = new RowList(2, 8, ShaftRows, () => shaftSel, n => shaftSel = n);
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
            Press("btnFDesk", () => LaptopWindows.Close(2));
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
            var cog = Cog();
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

        public override void OnClose()
        {
            base.OnClose();
            if (unitSkinned)
            {
                unitSkinned = false;
                UnitSkin.Apply(this, false);
                FitUnitWindow(false);
            }

            if (LaptopWindows.Unit != 0)
            {
                // leaving the panel: the laptop opens fresh next time, not with the unit's app left on show
                LaptopWindows.Unit = 0;
                for (var i = 0; i < LaptopWindows.Count; i++)
                {
                    LaptopWindows.Open[i] = LaptopWindows.Min[i] = LaptopWindows.Max[i] = LaptopWindows.Settings[i] = false;
                }

                LaptopWindows.Order.Clear();
            }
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
            if ((LaptopWindows.Unit != 0) != unitSkinned)
            {
                unitSkinned = LaptopWindows.Unit != 0;
                UnitSkin.Apply(this, unitSkinned);
                FitUnitWindow(unitSkinned);
            }

            if (LaptopWindows.Unit != 0)
            {
                UnitTick();
            }

            if (map != null)
            {
                var shown = LaptopWindows.Open[6] && !LaptopWindows.Min[6];
                if (shown && !mapWasShown)
                {
                    map.Opened();
                }
                else if (!LaptopWindows.Open[6] && mapWasShown)
                {
                    map.Closed(); // a plan being placed is dropped
                }

                mapWasShown = shown || (LaptopWindows.Open[6] && mapWasShown);
                if (shown)
                {
                    map.Update();
                }
            }

            LaptopZoom.Tick(xui, map != null && LaptopWindows.Open[6] && !LaptopWindows.Min[6] && map.Hovered);

            DroneCam.LaptopShows(); // the laptop is open: the floating drone window keeps out of the way on every page

            var carShown = carPanel != null && LaptopWindows.Open[1] && !LaptopWindows.Min[1];
            if (carShown)
            {
                var chosen = SelectedCarrier();
                // also when the app has just been shown (the carrier chosen then was not loaded into the panel yet), and after the carrier's own window was used on another one
                if (chosen != null && (!carPanelWasShown || XUiC_TbmWindow.CarrierId != chosen.entityId))
                {
                    carPanel.Attach(Player, chosen);
                }
            }

            carPanelWasShown = carShown;

            var shaftShown = shaftPanel != null && LaptopWindows.Open[7] && !LaptopWindows.Min[7];
            if (shaftShown)
            {
                var chosen = SelectedDigger();
                if (!shaftPanelWasShown || shaftPanel.Current != chosen)
                {
                    shaftPanel.Attach(chosen);
                }
            }

            shaftPanelWasShown = shaftShown;

            if (LaptopWindows.Open[2] && !LaptopWindows.Settings[2])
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
                    planRows.Refresh();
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
            if (LaptopWindows.Unit == 2)
            {
                list.RemoveAll(d => d.Id != LaptopWindows.UnitId);
            }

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
                case "tbmplanview":
                    value = projView ? "false" : "true";
                    return true;
                case "tbmprojview":
                    value = projView ? "true" : "false";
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
                case "tbmunit":
                    value = LaptopWindows.Unit != 0 ? "true" : "false";
                    return true;
                case "tbmnotunit":
                    value = LaptopWindows.Unit == 0 ? "true" : "false";
                    return true;
                case "tbmunitname":
                    value = LaptopWindows.UnitName;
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

            if (RowList.Binding(ref value, bindingName))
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
                        value = !LaptopWindows.Open[n] ? "" : n == 0 ? PlansText() : n == 1 ? CarriersText() : n == 3 ? SurveysText() : n == 5 ? AllText() : "";
                        return true;
                }
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

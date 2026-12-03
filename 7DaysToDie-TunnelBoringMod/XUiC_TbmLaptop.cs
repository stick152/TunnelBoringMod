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
        private bool mapWasShown;
        private LaptopWindowsUi wins;           // the app windows: placing, dragging, front

        private static int carrierSel, allSel;

        private readonly List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>> settingBoxes = new List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>>();
        private bool loadingSettings;
        private float refreshAt;
        private XUiC_TextInput txtSearch;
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

        private static void PickPlan(int step)
        {
            var n = ProjectRecords.Plans.Count;
            if (n == 0)
            {
                return;
            }

            var current = ProjectRecords.ActivePlan;
            var at = current != null ? ProjectRecords.Plans.IndexOf(current) : n - 1;
            ProjectRecords.SelectPlan(ProjectRecords.Plans[((at + step) % n + n) % n]);
            RouteMap.Invalidate();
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

        private static void PickCarrier(int step)
        {
            var n = Carriers().Count;
            if (n > 0)
            {
                carrierSel = ((Mathf.Clamp(carrierSel, 0, n - 1) + step) % n + n) % n;
            }
        }

        /// <summary>One thing the player has deployed or planned, for the Everything tab: where it lives (the tab) and what to select there.</summary>
        private sealed class Item
        {
            public int Tab;
            public string Text, Find;
            public Plan Plan;
            public int CarrierId;
        }

        private const int PerPage = 7;

        /// <summary>Every plan, carrier (loaded or not), drone and survey, narrowed by the words in the search box (each word has to be somewhere in the line).</summary>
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

        private void PickItem(int step)
        {
            var n = Items().Count;
            if (n > 0)
            {
                allSel = ((Mathf.Clamp(allSel, 0, n - 1) + step) % n + n) % n;
            }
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

            LaptopWindows.Show(it.Tab);
            LaptopWindows.Settings[it.Tab] = false;
        }

        private string AllText()
        {
            var list = Items();
            if (list.Count == 0)
            {
                return (txtSearch != null && txtSearch.Text.Length > 0 ? "Nothing matches that." : "Nothing planned or deployed yet.") + "\n";
            }

            allSel = Mathf.Clamp(allSel, 0, list.Count - 1);
            var first = allSel / PerPage * PerPage;
            var s = new StringBuilder();
            for (var i = first; i < Mathf.Min(list.Count, first + PerPage); i++)
            {
                s.Append((i == allSel ? "[ffffff]> [-]" : "   ") + list[i].Text + "\n");
            }

            s.Append("\n" + (allSel + 1) + " of " + list.Count + (list.Count > PerPage ? "   (page " + (first / PerPage + 1) + " of " + ((list.Count + PerPage - 1) / PerPage) + ")" : ""));
            return s.ToString();
        }

        private void Captions()
        {
            btnPlanSurvey.Text = SurveyFlight.Flying ? "CANCEL SURVEY" : "SURVEY";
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

            Press("btnAllPrev", () => PickItem(-1));
            Press("btnAllNext", () => PickItem(1));
            Press("btnAllGo", GoToItem);

            btnDroneView = (XUiC_SimpleButton)GetChildById("btnDroneView");
            btnDroneMap = (XUiC_SimpleButton)GetChildById("btnDroneMap");
            btnDronePerson = (XUiC_SimpleButton)GetChildById("btnDronePerson");
            btnOre = (XUiC_SimpleButton)GetChildById("btnOre");
            btnPlanSurvey = (XUiC_SimpleButton)GetChildById("btnPlanSurvey");

            Press("btnPlanPrev", () => PickPlan(-1));
            Press("btnPlanNext", () => PickPlan(1));
            Press("btnPlanRoute", () => { if (Selected() != null) { MapMenu.Propose(xui); } });
            Press("btnPlanAlt", NextRoute);
            Press("btnPlanSurvey", () => { if (Selected() != null || SurveyFlight.Flying) { MapMenu.RunSurvey(xui); } });
            Press("btnPlanUse", () => { if (Selected() != null) { MapMenu.UseRoute(xui); } });
            Press("btnCarPrev", () => PickCarrier(-1));
            Press("btnCarNext", () => PickCarrier(1));
            Press("btnCarStop", () =>
            {
                var c = SelectedCarrier();
                if (c != null)
                {
                    BoringService.RequestStop(new Vector3i(c.position), c.entityId);
                    Say("Stop sent to carrier " + c.entityId + ".");
                }
            });
            Press("btnCarResume", () =>
            {
                var c = SelectedCarrier();
                if (c != null)
                {
                    BoringService.RequestHalted(new Vector3i(c.position), Player, c.entityId, 2);
                    Say("Resume sent to carrier " + c.entityId + ".");
                }
            });
            Press("btnCarOpen", () =>
            {
                var c = SelectedCarrier();
                if (c != null)
                {
                    xui.playerUI.windowManager.Close(WindowGroup);
                    XUiC_TbmWindow.OpenCarrier(Player, c);
                    ReturnHere = true; // closing the carrier's panel brings the laptop back
                }
            });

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

            DroneCam.LaptopShows(); // the laptop is open: the floating drone window keeps out of the way on every page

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
                RefreshBindings(); // distances and states follow the world
            }
        }

        private static string Pos(Vector3 p)
        {
            return Mathf.RoundToInt(p.x) + ", " + Mathf.RoundToInt(p.z);
        }

        private string PlansText()
        {
            if (ProjectRecords.Plans.Count == 0)
            {
                return "No plans yet.\n\nOpen the map, right click and choose NEW PLAN to set the start, then PLAN END.";
            }

            var s = new StringBuilder();
            var chosen = ProjectRecords.ActivePlan;
            foreach (var p in ProjectRecords.Plans)
            {
                var len = p.HasEnd ? Mathf.RoundToInt(Vector3.Distance(new Vector3(p.Start.x, 0, p.Start.z), new Vector3(p.End.x, 0, p.End.z))) : 0;
                s.Append((p == chosen ? "[ffffff]> [-]" : "   ") + "[ffc828]" + (string.IsNullOrEmpty(p.Name) ? p.Id : p.Name) + "[-]  " + p.Status + (p.HasEnd ? ", " + len + " m" : ", no end yet") + "\n");
                s.Append("   from " + p.Start.x + ", " + p.Start.z + (p.HasEnd ? " to " + p.End.x + ", " + p.End.z : "") + (p.Id == Survey.PlanId && Survey.Has ? "   (surveyed)" : "") + "\n");
            }

            if (chosen != null && chosen.HasEnd)
            {
                s.Append("\n" + (RoutePreview.Proposal && RoutePreview.Alts.Count > 0 ? "Routes for " + chosen.Name + ": " + string.Join(", ", RoutePreview.Alts.ConvertAll(a => a.Name).ToArray()) + ". On show: " + RoutePreview.Alts[Mathf.Clamp(RoutePreview.Active, 0, RoutePreview.Alts.Count - 1)].Name + "." : "No routes worked out for " + chosen.Name + " yet: PLAN ROUTE."));
            }

            return s.ToString();
        }

        private string CarriersText()
        {
            var world = GameManager.Instance.World;
            var me = Player;
            if (world == null || me == null)
            {
                return "";
            }

            var s = new StringBuilder();
            var sel = SelectedCarrier();
            foreach (var v in Carriers())
            {
                float progress;
                var live = BoringJobs.DescribeLive(v.entityId, new Vector3i(v.position), out progress);
                var halted = BoringJobs.DescribeHalted(v.entityId, new Vector3i(v.position));
                s.Append((v == sel ? "[ffffff]> [-]" : "   ") + "[ffc828]Carrier " + v.entityId + "[-]  " + Mathf.RoundToInt(Vector3.Distance(v.position, me.position)) + " m away, at " + Pos(v.position) + ", height " + Mathf.RoundToInt(v.position.y) + "\n");
                s.Append("      " + (live.Length > 0 ? live.Replace("\n", " ") : halted.Length > 0 ? halted : "idle") + "\n");
            }

            var vm = VehicleManager.Instance;
            if (vm != null)
            {
                foreach (var e in vm.vehiclesUnloaded)
                {
                    EntityClass ec;
                    if (EntityClass.list.TryGetValue(e.entityClass, out ec) && ec.entityClassName == CarrierInfo.EntityName)
                    {
                        s.Append("   [ffc828]Carrier " + e.id + "[-]  not loaded, at " + Pos(e.pos) + " (comes back when the ground round it is loaded)\n");
                    }
                }
            }

            return s.Length == 0 ? "No carrier in the world." : s.ToString() + "\nOpen a carrier's own panel (P or X on it) to run a program.";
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

        private static string SurveysText()
        {
            var card = Corners.SurveyCardText();
            return card.Length == 0 ? "No survey yet.\n\nPlan a route on the map and choose SURVEY." : card + "\n\nOre shown on the map: " + Survey.OreFilterName().ToLowerInvariant();
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            switch (bindingName)
            {
                case "tbmmapcursor":
                    value = map != null ? map.CursorText : "";
                    return true;
                case "tbmmapread":
                    value = map != null ? map.ReadText : "";
                    return true;
                case "tbmmapstatus":
                    value = map != null ? map.StatusText : "";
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

            if (bindingName.Length > 4 && bindingName[bindingName.Length - 1] >= '0' && bindingName[bindingName.Length - 1] <= '6')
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

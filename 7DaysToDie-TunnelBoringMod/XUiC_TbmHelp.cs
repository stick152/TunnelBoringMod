using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine.Scripting;
using FieldbookCore;

namespace TunnelBoringMod
{
    /// <summary>
    /// The mod's help window, opened from the "TBM Help" button this mod adds to the game's Esc menu. Topics on the left, the text on the right.
    /// XML: Config/XUi_InGame (window group "tbmHelp"; the Esc menu button is added to the "ingameMenu" window in the same file).
    /// </summary>
    [Preserve]
    public class XUiC_TbmHelp : XUiController
    {
        public const string Group = "tbmHelp";
        public const int TopicCount = 9; // the eight help topics, then the Settings page
        private static int topic;

        /// <summary>Topic titles and texts. Plain text with line breaks: about 40 characters a line and 16 lines fit the page.</summary>
        private static readonly string[][] Topics =
        {
            new[] { "Overview", "The tunnel boring machine is a crawler\ncarrier you give a route to.\n\n1. Place the carrier, load its storage with\n   supplies (see Supplies).\n2. Interact with it: TBM Program.\n3. Build a route on the Route tab, or pick\n   a preset on the Presets tab.\n4. Press START.\n\nThe carrier follows the cutter, lines the\ntunnel, hangs frames and torches, and\nbuilds the floor on slopes. STOP pauses it,\nRESUME carries on, CLEAR discards a\nstopped job. History keeps what was done." },
            new[] { "Writing a route", "A route is a list of steps, one per word:\n\nN E S W NE SE SW NW + metres\n   dig that way, e.g. N100 or SE40\nF + metres     keep the heading\nL / R angle/radius   turn, e.g. L90/8\nU / D rise:run x length   slope\nM / MD         manhole up / down\n* instead of a length: until stopped\n~ in front of a step switches it off\n\nUp to 32 steps. The Route tab builds the\nsame text with buttons; the Presets tab shows\nand edits it as plain text." },
            new[] { "Slopes and turns", "Slope: D1:4x12 goes down 1 m for every\n4 m forward, for 12 m. Grades: 1:8 1:6\n1:4 1:3 1:2 1:1. The length is whole runs\n(a multiple of the run, 12 for 1:4).\n\nThe machine climbs at most 1:3. Diving\nmay go to 1:1.\n\nA slope with no length (D1:4x*) goes on\nuntil bedrock or the surface, then the\nroute carries on.\n\nTurn: L90/8 turns left 90 degrees on a\n8 m radius (radius 3 to 64). A slope\ncannot bend: spirals are a slope leg and\na flat turn, over and over." },
            new[] { "Manholes", "M20 digs a shaft up 20 m, MD20 down.\nM* goes to the surface, MD* to bedrock.\n\nOptions follow the length, joined with\ncolons, in any order:\n :L :R :A   side of the tunnel (A = auto)\n :3 to :24  hallway length in metres\n :s :c :-   lining: stone, concrete, none\n :dw :di :ds   a wood, iron or steel\n            door at the tunnel end\n\nExample: MD*:L:10:s\n\nThe shaft has a ladder, a lined floor and\na lid; it is dug by its own job while the\ntunnel carries on." },
            new[] { "Supplies", "The carrier pays for everything from its\nown storage. The Supplies tab shows what\nthe program needs and what is there.\n\nMachine tab settings:\n Size, tunnel lining (none, cobblestone,\n concrete), frame material and spacing,\n torch spacing, shaft lining, speed.\n\nEach carrier remembers its own settings.\nA carrier you have not set up yet starts\nfrom the defaults on the Settings page.\n\nWhen a material runs short the machine\nstops or leaves cells unlined and says so." },
            new[] { "History and records", "The History tab lists work orders: number,\ntime, metres, status and materials. Click one\nto open it: the whole program, materials,\nresult and chainage. They are kept with the\nsave game.\n\nUNDO voids the scope set above the list:\nthe whole program, the last step or the\nlast 5 to 100 m. Ground is restored, supplies\nrefunded, carrier and you put back. REDO\ndigs it again. A new program ends redo.\n\nHistory rows read OKT-A 0+120-0+168: project,\nroute letter, metres along it. Projects are\nmanaged in the laptop's Projects app;\nF1: tbm records lists everything." },
            new[] { "Presets", "The Presets tab holds the presets.\n\nBuilt-in: straights, curves, bedrock dives,\nand showpieces: descending and ascending\nspirals and a four-leaf cloverleaf.\nThey use the carrier's own settings.\n\nYour presets save the route together with\nthe machine settings. Type a name, or\nleave it blank for a made-up place name.\n\nFind narrows Previous and Next to presets\nwith your words in the name or program.\nSort A-Z switches to alphabetical order." },
            new[] { "Tips", "Throttle: the Speed box on the Machine\ntab sets the pace, also while it runs.\n\nPick-up: Take works on a carrier that\nstill holds supplies if your backpack has\nroom for it and all of them. Stop any\nprogram on it first.\n\nTurning: the carrier turns on the spot to\nface the way a route starts.\n\nSlopes end by themselves at bedrock or the\nsurface. The floor is built behind the\nmachine: stand clear of rising ground." },
        };

        private static bool OnSettings => topic == TopicCount - 1;

        private readonly List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>> settingBoxes = new List<KeyValuePair<XUiC_ComboBoxInt, Func<int>>>();
        private bool loadingSettings;

        /// <summary>One box on the Settings page: how its value reads, where it comes from and where it goes (the file is saved on every change).</summary>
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
                    GlobalSettings.Save();
                }
            };
            settingBoxes.Add(new KeyValuePair<XUiC_ComboBoxInt, Func<int>>(box, get));
        }

        private static string OnOff(long v)
        {
            return v == 0 ? "off" : "on";
        }

        private void InitSettings()
        {
            GlobalSettings.EnsureLoaded();
            Setting("cbxSetMsg", v => v == 0 ? "all messages" : "problems only", () => GlobalSettings.ProblemsOnly ? 1 : 0, v => GlobalSettings.ProblemsOnly = v != 0);
            Setting("cbxSetLog", OnOff, () => GlobalSettings.DetailedLog ? 1 : 0, v => GlobalSettings.DetailedLog = v != 0);
            Setting("cbxSetConfirm", OnOff, () => GlobalSettings.Confirm ? 1 : 0, v => GlobalSettings.Confirm = v != 0);
            Setting("cbxSetCap", v => v + "%  (" + (2f * v / 100f).ToString("0.0") + " m/s)", () => GlobalSettings.SpeedCap, v => GlobalSettings.SpeedCap = v);
            Setting("cbxSetVehEye", v => v == 0 ? "off (the game's third person)" : "on (zoom fully in to sit at the eyes)", () => VehicleView.Enabled ? 1 : 0, v => VehicleView.Enabled = v != 0);
            Setting("cbxDefSize", v => BoreProfile.SizeName(BoreProfile.SizeAt((int)v)) + " (width x height)", () => BoreProfile.PositionOf(GlobalSettings.Defaults[0]), v => GlobalSettings.Defaults[0] = BoreProfile.SizeAt((int)v));
            Setting("cbxDefTunnel", v => v == 0 ? "none" : v == 1 ? "cobblestone" : "concrete", () => GlobalSettings.Defaults[1], v => GlobalSettings.Defaults[1] = v);
            Setting("cbxDefFrame", v => v == 3 ? "steel" : v == 2 ? "concrete" : v == 1 ? "cobblestone" : "wood", () => GlobalSettings.Defaults[2], v => GlobalSettings.Defaults[2] = v);
            Setting("cbxDefLining", v => v == 0 ? "none" : v == 1 ? "cobblestone" : "concrete", () => GlobalSettings.Defaults[3], v => GlobalSettings.Defaults[3] = v);
            Setting("cbxDefSupport", v => v == 0 ? "off" : v + " m", () => GlobalSettings.Defaults[4], v => GlobalSettings.Defaults[4] = v);
            Setting("cbxDefTorch", v => v == 0 ? "off" : v + " m", () => GlobalSettings.Defaults[5], v => GlobalSettings.Defaults[5] = v);
            Setting("cbxDefSpeed", v => v + "%", () => GlobalSettings.Defaults[6], v => GlobalSettings.Defaults[6] = v);
            Setting("cbxSetFire", v => v == 0 ? "light (better frame rate)" : v == 1 ? "standard" : "realistic (long burns)", () => (int)FireRealism.Current, v => FireRealism.Current = (FireRealism.Level)v);
            Setting("cbxSetNatural", OnOff, () => TreeFire.Natural ? 1 : 0, v => TreeFire.Natural = v != 0);
        }

        public override void Init()
        {
            base.Init();
            InitSettings();
            for (var i = 0; i < TopicCount; i++)
            {
                var chosen = i;
                ((XUiC_SimpleButton)GetChildById("btnTopic" + i)).OnPressed += (_, _2) =>
                {
                    topic = chosen;
                    RefreshBindings();
                };
            }

            ((XUiC_SimpleButton)GetChildById("btnClose")).OnPressed += (_, _2) => xui.playerUI.windowManager.Close(WindowGroup);
        }

        public override void OnOpen()
        {
            base.OnOpen();
            loadingSettings = true;
            foreach (var kv in settingBoxes)
            {
                kv.Key.Value = kv.Value();
            }

            loadingSettings = false;
            RefreshBindings();
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            HoldRepeater.Tick(xui, _dt); // click-and-hold on the settings steppers
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            switch (bindingName)
            {
                case "tbmhelptitle":
                    value = OnSettings ? "SETTINGS" : Topics[topic][0].ToUpperInvariant();
                    return true;
                case "tbmhelptext":
                    value = OnSettings ? "" : Topics[topic][1];
                    return true;
                case "tbmhelptxt":
                    value = OnSettings ? "false" : "true";
                    return true;
                case "tbmhelpset":
                    value = OnSettings ? "true" : "false";
                    return true;
            }

            if (bindingName.StartsWith("tbmhelpon") && bindingName.Length == "tbmhelpon".Length + 1)
            {
                value = topic == bindingName[bindingName.Length - 1] - '0' ? "true" : "false";
                return true;
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }

    /// <summary>Adds the press handler of the "TBM Help" button that the XML puts into the game's Esc menu.</summary>
    [HarmonyPatch(typeof(XUiC_InGameMenuWindow), "Init")]
    public static class EscMenuPatch
    {
        public static void Postfix(XUiC_InGameMenuWindow __instance)
        {
            var holder = __instance.GetChildById("btnTbm");
            var button = holder != null ? holder.GetChildByType<XUiC_SimpleButton>() : null;
            if (button == null)
            {
                Tbm.Log.Warning($"The Esc menu has no TBM Help button (the menu layout changed?).");
                return;
            }

            button.OnPressed += (_, _2) =>
            {
                var windows = __instance.xui.playerUI.windowManager;
                windows.Close(__instance.WindowGroup);
                windows.Open(XUiC_TbmHelp.Group, true);
            };
        }
    }
}

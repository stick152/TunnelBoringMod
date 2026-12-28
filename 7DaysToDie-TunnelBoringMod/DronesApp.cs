using System;
using FieldbookCore;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The Drones app of the laptop: the drone's camera picture and minimap (in the window or filling the screen), the view, minimap and person buttons, and the status text.</summary>
    internal sealed class DronesApp : LaptopAppUi
    {
        private static readonly int[] Pics = { 256, 384, 512, 768, 1024 };
        private static readonly int[] Zooms = { 64, 128, 256, 512, 1024 };

        private XUiV_Texture droneWinView, droneWinMap;
        private XUiC_SimpleButton btnDroneView, btnEye, btnChase, btnMapOn, btnMapOff, btnAuto, btnZoomInB, btnZoomOutB, btnFolMinusB, btnFolPlusB;
        private int styleSig = -1;

        public override LaptopApp App => TbmApps.Drones;

        public override void Init(ILaptopHost laptop)
        {
            base.Init(laptop);
            host.Setting("cbxPerson", v => v == 0 ? "first person (the eye)" : "third person (behind)", () => DroneCam.ThirdPerson ? 1 : 0, v => DroneCam.ThirdPerson = v != 0);
            host.Setting("cbxMiniOn", OnOff, () => DroneCam.ShowMap ? 1 : 0, v => DroneCam.ShowMap = v != 0);
            host.Setting("cbxAlt", v => v + " m above the ground", () => Mathf.RoundToInt(DroneLane.Clearance), v => DroneLane.Clearance = v);
            host.Setting("cbxView", v => v + " chunks (" + v * 16 + " m) each way", () => DroneCam.ViewChunks, v => DroneCam.ViewChunks = v);
            host.Setting("cbxPic", v => Pics[Mathf.Clamp((int)v, 0, Pics.Length - 1)] + " x " + Pics[Mathf.Clamp((int)v, 0, Pics.Length - 1)] * 9 / 16, () => Mathf.Max(0, Array.IndexOf(Pics, DroneCam.PictureWidth)), v => DroneCam.PictureWidth = Pics[Mathf.Clamp(v, 0, Pics.Length - 1)]);
            host.Setting("cbxFollow", v => (v / 10f).ToString("0.0") + " m", () => Mathf.RoundToInt(DroneCam.FollowDistance * 10f), v => DroneCam.FollowDistance = v / 10f);
            host.Setting("cbxTenderFull", v => "when the carrier's storage is " + v + "% full", () => Tender.FullPercent, v => Tender.FullPercent = v);
            host.Setting("cbxTenderKeep", v => "keeps " + v + " of each lining stone in the carrier", () => Tender.Reserve, v => Tender.Reserve = v);
            host.Setting("cbxLumRadius", v => v + " m round where you stand", () => Lumber.Radius, v => Lumber.Radius = v);
            host.Setting("cbxLumReplant", OnOff, () => Lumber.Replant ? 1 : 0, v => Lumber.Replant = v != 0);
            host.Setting("cbxWsSection", v => v == 0 ? "all, one after another" : "section " + v, () => Worksites.PickSection, v => Worksites.PickSection = v);
            host.Setting("cbxWsDrones", v => v + (v == 1 ? " drone" : " drones") + (v > Fleet.MaxDrones ? " (capped by Drones allowed: " + Fleet.MaxDrones + ")" : ""), () => Worksites.PickDrones, v => Worksites.PickDrones = v);
            host.Setting("cbxLumDrones", v => v + (v == 1 ? " drone" : " drones") + (v > Fleet.MaxDrones ? " (capped by Drones allowed: " + Fleet.MaxDrones + ")" : ""), () => Lumber.Drones, v => Lumber.Drones = v);
            host.Setting("cbxMaxDrones", v => v + (v == 1 ? " drone (as the game)" : " drones") + " at most", () => Fleet.MaxDrones, v => Fleet.MaxDrones = v);
            host.Setting("cbxZoom", v => Zooms[Mathf.Clamp((int)v, 0, Zooms.Length - 1)] + " blocks across", () => Mathf.Max(0, Array.IndexOf(Zooms, DroneCam.MapBlocks)), v => DroneCam.MapBlocks = Zooms[Mathf.Clamp(v, 0, Zooms.Length - 1)]);
            btnDroneView = (XUiC_SimpleButton)host.Controller.GetChildById("btnDroneView");
            btnEye = (XUiC_SimpleButton)host.Controller.GetChildById("btnCamEye");
            btnChase = (XUiC_SimpleButton)host.Controller.GetChildById("btnCamChase");
            btnMapOn = (XUiC_SimpleButton)host.Controller.GetChildById("btnMapOn");
            btnMapOff = (XUiC_SimpleButton)host.Controller.GetChildById("btnMapOff");
            btnAuto = (XUiC_SimpleButton)host.Controller.GetChildById("btnPickAuto");
            btnZoomInB = (XUiC_SimpleButton)host.Controller.GetChildById("btnZoomIn");
            btnZoomOutB = (XUiC_SimpleButton)host.Controller.GetChildById("btnZoomOut");
            btnFolMinusB = (XUiC_SimpleButton)host.Controller.GetChildById("btnFolMinus");
            btnFolPlusB = (XUiC_SimpleButton)host.Controller.GetChildById("btnFolPlus");
            droneWinView = TextureView(host.Controller.GetChildById("droneWinView"));
            droneWinMap = TextureView(host.Controller.GetChildById("droneWinMap"));
            host.Press("btnDroneView", () => host.Say(DroneCam.Toggle(host.Player)));
            host.Press("btnFolMinus", () => DroneCam.Follow(-1));
            host.Press("btnFolPlus", () => DroneCam.Follow(1));
            host.Press("btnZoomIn", () => DroneCam.Zoom(1));
            host.Press("btnZoomOut", () => DroneCam.Zoom(-1));
            host.Press("btnMapOn", () => DroneCam.ShowMap = true);
            host.Press("btnMapOff", () => DroneCam.ShowMap = false);
            host.Press("btnCamEye", () => DroneCam.ThirdPerson = false);
            host.Press("btnCamChase", () => DroneCam.ThirdPerson = true);
            host.Press("btnDrTab0", () => tab = 0);
            host.Press("btnDrTab1", () => tab = 1);
            host.Press("btnDrTab2", () => tab = 2);
            host.Press("btnWsStake", () => { host.Say(Worksites.StakePicked()); host.RefreshBindings(); });
            host.Press("btnWsPrev", () => { Worksites.StepPick(-1); host.RefreshBindings(); });
            host.Press("btnWsNext", () => { Worksites.StepPick(1); host.RefreshBindings(); });
            host.Press("btnWsHide", () => { Worksites.Hide(); host.Say("Worksite boxes removed."); });
            host.Press("btnWsStart", () => host.Say(Worksites.StartClear(host.Player, Worksites.PickSection, Mathf.Min(Worksites.PickDrones, Fleet.MaxDrones)) ?? "Clearing drones are out."));
            host.Press("btnWsBase", () => { host.Say(Lumber.SetBaseNear(host.Player)); host.RefreshBindings(); });
            host.Press("btnWsStop", () => host.Say("Stopped " + Worksites.StopClear(0) + " worksite drone job(s)."));
            host.Press("btnLumBase", () => host.Say(Lumber.SetBaseNear(host.Player)));
            host.Press("btnLumStart", () => host.Say(Lumber.Start(host.Player, Lumber.Radius, Mathf.Min(Lumber.Drones, Fleet.MaxDrones)) ?? "Lumberjack drones are out."));
            host.Press("btnLumStop", () => { Fleet.StopAll<LumberJob>("stopped"); host.Say("Lumberjacks stopped."); });
            host.Press("btnPickPrev", () => Step(-1));
            host.Press("btnPickNext", () => Step(1));
            host.Press("btnPickAuto", () => { Fleet.Selected = 0; Refeed(); });
            host.Press("btnDroneReset", ResetSettings);
            host.Press("btnCancelSurvey", () =>
            {
                if (SurveyFlight.Flying)
                {
                    SurveyFlight.Cancel();
                }
            });
            host.Press("btnDroneHome", () =>
            {
                var r = Rows();
                var at = rowSel >= 0 ? r.FindIndex(x => x.Id == rowSel) : -1;
                host.Say(DroneLane.Home(host.Player, at >= 0 ? r[at].Id : 0));
                RefreshRows();
            });
            host.Press("btnDroneHomeAll", () =>
            {
                host.Say(DroneLane.HomeAll(host.Player));
                RefreshRows();
            });
            fleetRows = new RowList(host.Controller, 3, 3, () => Rows().ConvertAll(x => x.Row), RowSel, n =>
            {
                var r = Rows();
                if (n >= 0 && n < r.Count)
                {
                    rowSel = r[n].Id;
                    if (r[n].Loaded && Fleet.Selected != r[n].Id)
                    {
                        Fleet.Selected = r[n].Id;
                        Refeed();
                    }
                }
            });
            fleetRows.Wire(host.Controller, RefreshRows);
            fleetRows.Refresh();
        }

        private int tab;                 // 0 = drones, 1 = lumberjack, 2 = worksites
        private string lumSig = "";
        private float lumAt;
        private RowList fleetRows;
        private int rowSel = -1;
        private float rowsAt;
        private string rowsSig = "";

        private struct FleetRow
        {
            public int Id;
            public bool Loaded;
            public RowList.Row Row;
        }

        /// <summary>Every drone of the player's, loaded or not: the loaded ones first (as Fleet lists them), then the unloaded ones with their last known place.</summary>
        private List<FleetRow> Rows()
        {
            var rows = new List<FleetRow>();
            var me = host != null ? host.Player : null;
            if (me == null)
            {
                return rows;
            }

            foreach (var f in Drones())
            {
                var d = f.Entity as EntityDrone;
                var job = Fleet.JobOf(f.Id);
                var state = job != null ? job.Status : d != null ? d.GetState().ToString().ToLowerInvariant() : "?";
                var away = d != null ? Mathf.RoundToInt(Vector3.Distance(d.position, me.position)) : 0;
                var led = job != null ? Led.Warn : state == "idle" ? Led.Good : Led.Idle;
                rows.Add(new FleetRow { Id = f.Id, Loaded = true, Row = new RowList.Row { Text = "[ffc828]Drone " + f.Id + "[-]  " + state + ", " + away + " m away", Progress = -1f, Led = led } });
            }

            // on a server: drones flying a survey too far off for this game to hold; the server says where they are
            foreach (var flown in FlownOff(me))
            {
                rows.Add(new FleetRow { Id = flown.Key, Loaded = false, Row = new RowList.Row { Text = "[ffc828]Drone " + flown.Key + "[-]  " + FlownText(me, flown.Key, flown.Value), Progress = -1f, Led = Led.Warn } });
            }

            foreach (var u in DroneLane.UnloadedAll(me))
            {
                rows.Add(new FleetRow { Id = u.id, Loaded = false, Row = new RowList.Row { Text = "[ffc828]Drone " + u.id + "[-]  not loaded, " + Mathf.RoundToInt(Vector3.Distance(u.pos, me.position)) + " m away at " + Mathf.RoundToInt(u.pos.x) + ", " + Mathf.RoundToInt(u.pos.z), Progress = -1f, Led = Led.Bad } });
            }

            return rows;
        }

        private List<KeyValuePair<int, Vector3>> FlownOff(EntityPlayer me)
        {
            var list = new List<KeyValuePair<int, Vector3>>();
            var loaded = Drones();
            foreach (var flown in RemoteDrone.Flown())
            {
                if (me != null && !loaded.Exists(f => f.Id == flown.Key))
                {
                    list.Add(flown);
                }
            }

            return list;
        }

        private static string FlownText(EntityPlayer me, int id, Vector3 pos)
        {
            var job = Fleet.JobOf(id);
            return (job != null ? job.Status : "surveying") + ", " + Mathf.RoundToInt(Vector3.Distance(pos, me.position)) + " m away at " + Mathf.RoundToInt(pos.x) + ", " + Mathf.RoundToInt(pos.z);
        }

        /// <summary>The chosen row: the one clicked last, else the drone the camera and survey use.</summary>
        private int RowSel()
        {
            var r = Rows();
            var at = rowSel >= 0 ? r.FindIndex(x => x.Id == rowSel) : -1;
            if (at < 0)
            {
                var me = host != null ? host.Player : null;
                var cur = me != null ? Fleet.Drone(me) : null;
                at = cur != null ? r.FindIndex(x => x.Id == cur.entityId) : -1;
            }

            return at;
        }

        private void RefreshRows()
        {
            fleetRows.Refresh();
            host.RefreshBindings();
        }

        /// <summary>The drones of the player's that are loaded, in the order Fleet lists them.</summary>
        private List<Flier> Drones()
        {
            return Fleet.List(host != null ? host.Player : null).FindAll(f => !f.IsGyro);
        }

        /// <summary>Picks the previous or next drone of the player's (wrapping), which turns off the automatic nearest choice.</summary>
        private void Step(int dir)
        {
            var list = Drones();
            if (list.Count == 0)
            {
                return;
            }

            var cur = Fleet.Drone(host.Player);
            var i = cur != null ? list.FindIndex(f => f.Id == cur.entityId) : -1;
            i = i < 0 ? (dir > 0 ? 0 : list.Count - 1) : (i + dir + list.Count) % list.Count;
            Fleet.Selected = list[i].Id;
            Refeed();
        }

        /// <summary>With the camera on, switches its feed to the drone now picked.</summary>
        private void Refeed()
        {
            if (DroneCam.Active)
            {
                DroneCam.Hide();
                host.Say(DroneCam.Show(host.Player));
            }
        }

        private void ResetSettings()
        {
            DroneCam.ThirdPerson = false;
            DroneCam.ShowMap = true;
            DroneCam.MapBlocks = 256;
            DroneCam.FollowDistance = 1.8f;
            DroneCam.PictureWidth = 512;
            DroneCam.ViewChunks = 5;
            DroneLane.Clearance = 50f;
            Fleet.MaxDrones = 3;
            Lumber.Radius = 100;
            Lumber.Drones = 2;
            Lumber.Replant = false;
            Tender.FullPercent = 50;
            Tender.Reserve = 1500;
            var h = host as AppWindowHost;
            if (h != null)
            {
                h.ReloadSettings();
            }
        }

        /// <summary>The picker line: a status light, the drone, its state and distance.</summary>
        private string PickerText()
        {
            var me = host != null ? host.Player : null;
            var d = me != null ? Fleet.Drone(me) : null;
            if (d == null)
            {
                foreach (var flown in FlownOff(me))
                {
                    return Led.Text(Led.Warn) + " Drone " + flown.Key + ", " + FlownText(me, flown.Key, flown.Value);
                }

                var gone = DroneLane.Unloaded(me);
                var bad = Led.Text(Led.Bad) + " ";
                return gone != null ? bad + "Drone " + gone.id + "  not loaded" : bad + "No drone";
            }

            var state = d.GetState().ToString();
            var led = Led.Text(SurveyFlight.Flying || state != "Idle" ? Led.Warn : Led.Good);
            var list = Drones();
            var n = list.FindIndex(f => f.Id == d.entityId) + 1;
            return led + " Drone " + d.entityId + (list.Count > 1 && n > 0 ? "  (" + n + " of " + list.Count + ")" : "") + ", " + state.ToLowerInvariant() + ", " + Mathf.RoundToInt(Vector3.Distance(d.position, me.position)) + " m away, height " + Mathf.RoundToInt(d.position.y);
        }

        /// <summary>What the empty picture area says, by cause.</summary>
        private string PictureMessage()
        {
            var me = host != null ? host.Player : null;
            if (me != null && Fleet.Drone(me) == null)
            {
                foreach (var flown in FlownOff(me))
                {
                    return "Drone " + flown.Key + " is too far off for a view.\nIt is " + FlownText(me, flown.Key, flown.Value) + ".";
                }

                var gone = DroneLane.Unloaded(me);
                return gone != null ? "Drone " + gone.id + " is not loaded.\nLast seen at " + Mathf.RoundToInt(gone.pos.x) + ", " + Mathf.RoundToInt(gone.pos.z) + "." : "No drone of yours in the loaded world.\nPlace your junk drone near you.";
            }

            return "No drone view. Press OPEN VIEW.";
        }

        /// <summary>The lit half of each two-way choice is a frame (bindings tbmdl0 to tbmdl4, the shared look); what is greyed out is set here. Only touched when something changed.</summary>
        private void ApplyStyles()
        {
            var sig = (DroneCam.ThirdPerson ? 1 : 0) | (DroneCam.ShowMap ? 2 : 0) | (Fleet.Selected == 0 ? 4 : 0) | (DroneCam.Active ? 8 : 0);
            if (sig == styleSig)
            {
                return;
            }

            styleSig = sig;
            host.RefreshBindings();
            foreach (var b in new[] { btnZoomInB, btnZoomOutB })
            {
                if (b != null)
                {
                    b.Enabled = DroneCam.ShowMap;
                }
            }

            foreach (var b in new[] { btnFolMinusB, btnFolPlusB })
            {
                if (b != null)
                {
                    b.Enabled = DroneCam.ThirdPerson;
                }
            }
        }

        public override void Captions()
        {
            if (btnDroneView != null)
            {
                btnDroneView.Text = DroneCam.Active ? "CLOSE VIEW" : "OPEN VIEW";
            }

            ApplyStyles();
        }

        private void SetText(string name, string text)
        {
            var b = host.Controller.GetChildById(name) as XUiC_SimpleButton;
            if (b != null)
            {
                b.Text = text;
            }
        }

        public override void Update()
        {
            ApplyStyles();
            if (btnDroneView != null)
            {
                var vt = DroneCam.Active ? "CLOSE VIEW" : "OPEN VIEW";
                if (btnDroneView.Text != vt)
                {
                    btnDroneView.Text = vt;
                }
            }

            if (fleetRows != null && Time.unscaledTime >= rowsAt)
            {
                rowsAt = Time.unscaledTime + 0.5f;
                var sig = string.Join("|", Rows().ConvertAll(x => x.Row.Text).ToArray());
                if (sig != rowsSig)
                {
                    rowsSig = sig;
                    RefreshRows();
                }
            }

            if (tab >= 1 && Time.unscaledTime >= lumAt)
            {
                lumAt = Time.unscaledTime + 1f;
                var ls = tab == 1 ? LumberText() : Worksites.PickText() + CrateText() + WorksiteText();
                if (ls != lumSig)
                {
                    lumSig = ls;
                    host.RefreshBindings();
                }
            }

            DroneCam.LaptopShows(); // the laptop is open: the floating drone window keeps out of the way on every page

            if (LaptopWindows.Open[TbmApps.Drones.Index] && !LaptopWindows.Settings[TbmApps.Drones.Index])
            {
                // the drone app shows the picture and the minimap here
                var pic = DroneCam.PictureTexture;
                var map = DroneCam.MapTexture;
                Show(droneWinView, pic);
                Show(droneWinMap, map);
            }
        }

        public override bool Binding(string name, ref string value)
        {
            switch (name)
            {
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
                case "tbmjob":
                    value = JobLine();
                    return true;
                case "tbmdl0": case "tbmdl1": case "tbmdl2": case "tbmdl3": case "tbmdl4":
                    var lit = new[] { !DroneCam.ThirdPerson, DroneCam.ThirdPerson, DroneCam.ShowMap, !DroneCam.ShowMap, Fleet.Selected == 0 }[name[5] - '0'];
                    value = lit ? "true" : "false";
                    return true;
                case "tbmzoom":
                    value = DroneCam.ShowMap ? DroneCam.MapBlocks + " m" : "off";
                    return true;
                case "tbmdronestat":
                    value = DroneStatus();
                    return true;
                case "tbmpicker":
                    value = PickerText();
                    return true;
                case "tbmpicmsg":
                    value = PictureMessage();
                    return true;
                case "tbmmapmsg":
                    value = DroneCam.ShowMap ? "Minimap shows\nwhen the view is open" : "Minimap off";
                    return true;
                case "tbmchase":
                    value = DroneCam.ThirdPerson ? "true" : "false";
                    return true;
                case "tbmdrpage":
                    value = PageIs(0) ? "true" : "false";
                    return true;
                case "tbmlumpage":
                    value = PageIs(1) ? "true" : "false";
                    return true;
                case "tbmlt0":
                    value = tab == 0 ? "true" : "false";
                    return true;
                case "tbmlt1":
                    value = tab == 1 ? "true" : "false";
                    return true;
                case "tbmlt2":
                    value = tab == 2 ? "true" : "false";
                    return true;
                case "tbmsitepage":
                    value = PageIs(2) ? "true" : "false";
                    return true;
                case "tbmwsleg":
                    value = Worksites.PickText();
                    return true;
                case "tbmwscrate":
                    value = CrateText();
                    return true;
                case "tbmwsstat":
                    value = WorksiteText();
                    return true;
                case "tbmlumstat":
                    value = LumberText();
                    return true;
                case "tbmsurveying":
                    value = SurveyFlight.Flying ? "true" : "false";
                    return true;
            }

            return false;
        }

        public override void AddItems(List<LaptopItem> all)
        {
            var me = host.Player;
            var d = me != null ? Fleet.Drone(me) : null;
            var gone = d == null ? DroneLane.Unloaded(me) : null;
            if (gone != null)
            {
                all.Add(new LaptopItem { App = TbmApps.Drones, Text = "[ffc828]Drone " + gone.id + "[-]  not loaded, at " + Mathf.RoundToInt(gone.pos.x) + ", " + Mathf.RoundToInt(gone.pos.z), Find = "drone " + gone.id + " not loaded" });
            }

            if (d != null)
            {
                var state = d.GetState().ToString() + (SurveyFlight.Flying ? ", surveying" : "") + (DroneCam.Active ? ", view open" : "");
                all.Add(new LaptopItem { App = TbmApps.Drones, Text = "[ffc828]Drone " + d.entityId + "[-]  " + Mathf.RoundToInt(Vector3.Distance(d.position, me.position)) + " m away, " + state, Find = "drone " + d.entityId + " " + state });
            }
        }

        private string DroneStatus()
        {
            return "View " + (DroneCam.Active ? "open" : "closed") + ", " + (DroneCam.ThirdPerson ? "chase camera " + DroneCam.FollowDistance.ToString("0.0") + " m back" : "eye camera") + ", minimap " + (DroneCam.ShowMap ? "on" : "off");
        }

        /// <summary>What the drone is doing for the player: a survey flight, a tender run, or nothing.</summary>
        private static string JobLine()
        {
            if (SurveyFlight.Flying)
            {
                return "JOB  [ffc828]surveying[-]";
            }

            return Tender.Active ? "JOB  [ffc828]tender run[-]" : "JOB  idle";
        }

        private bool PageIs(int which)
        {
            var i = TbmApps.Drones.Index;
            return tab == which && LaptopWindows.Open[i] && !LaptopWindows.Settings[i];
        }

        /// <summary>The base crate on the Worksites tab: where it is and what the drones can take from it.</summary>
        private static string CrateText()
        {
            if (!Lumber.HasBase)
            {
                return "No base crate. Stand by a storage crate and press SET BASE. Builders take shovels, augers and concrete mix from it.";
            }

            var at = Lumber.BaseCrate;
            return "Base crate at " + at.x + ", " + at.y + ", " + at.z + ": " + Lumber.InBase("resourceConcreteMix") + " concrete mix, " + Lumber.InBase("ammoGasCan") + " gas cans, " + Lumber.InBase("resourceWood") + " wood\n" + Lumber.BaseTools();
        }

        /// <summary>The Worksites tab: each section's stage, then the drones clearing them.</summary>
        private string WorksiteText()
        {
            var s = new StringBuilder(Worksites.Status(true));
            foreach (var j in Fleet.Jobs())
            {
                var sec = Worksites.SectionOf(j);
                if (sec != null && !j.Finished && j.Drone != null)
                {
                    s.Append("\nDrone " + j.Drone.entityId + " T" + DroneTools.Tier(j.Drone) + " on section " + (sec.Index + 1) + ": " + j.Status);
                }
            }

            return s.ToString();
        }

        /// <summary>The Lumberjack tab: the base crate, then what each lumberjack drone is doing.</summary>
        private string LumberText()
        {
            var s = new StringBuilder();
            if (Lumber.HasBase)
            {
                s.Append("Base crate at " + Lumber.BaseCrate.x + ", " + Lumber.BaseCrate.y + ", " + Lumber.BaseCrate.z + ": " + Lumber.InBase("ammoGasCan") + " gas cans, " + Lumber.InBase("resourceWood") + " wood, " + Lumber.BaseTools() + ".\n");
            }
            else
            {
                s.Append("No base crate yet. Stand next to a storage crate and press SET BASE. Drones unload wood there and take gas cans from it.\n");
            }

            var me = host != null ? host.Player : null;
            var any = false;
            foreach (var j in Fleet.Jobs())
            {
                if (j is LumberJob && !j.Finished && j.Drone != null)
                {
                    any = true;
                    s.Append("Drone " + j.Drone.entityId + " T" + DroneTools.Tier(j.Drone) + ": " + j.Status + "\n");
                }
            }

            var free = me != null ? SurveySwarm.FreeDrones(me) : new System.Collections.Generic.List<EntityDrone>();
            if (!any)
            {
                s.Append("No lumberjack is out. Free drones: " + free.Count + ".\n");
            }

            foreach (var d in free)
            {
                s.Append("Free, drone " + d.entityId + " T" + DroneTools.Tier(d) + ": " + DroneTools.ToolText(d) + ", " + DroneTools.KitText(d) + "\n");
            }

            foreach (var kv in Lumber.Ended)
            {
                var running = Fleet.JobOf(kv.Key) as LumberJob;
                if (running == null || running.Finished)
                {
                    s.Append("Last, drone " + kv.Key + ": " + kv.Value.Key + " (" + Mathf.RoundToInt(Time.time - kv.Value.Value) + " s ago)\n");
                }
            }

            s.Append("Trees marked as obstructions (runway or road markers on) are cut first.");
            return s.ToString();
        }

        private string DronesText()
        {
            var me = host != null ? host.Player : null;
            var d = me != null ? Fleet.Drone(me) : null;
            var s = new StringBuilder();
            var gone = d == null ? DroneLane.Unloaded(me) : null;
            var flownOff = d == null ? FlownOff(me) : null;
            if (flownOff != null && flownOff.Count > 0)
            {
                foreach (var flown in flownOff)
                {
                    s.Append("[ffc828]Drone " + flown.Key + "[-]  " + FlownText(me, flown.Key, flown.Value) + "\n");
                }
            }
            else if (gone != null)
            {
                s.Append("[ffc828]Drone " + gone.id + "[-]  not loaded, last known at " + Mathf.RoundToInt(gone.pos.x) + ", " + Mathf.RoundToInt(gone.pos.z) + ", " + Mathf.RoundToInt(Vector3.Distance(gone.pos, me.position)) + " m away.\n\nIt unloaded because it was left too far away. On the map, right-click its dim icon and choose \"load it\", or walk back towards it.\n");
            }
            else if (d == null)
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
    }
}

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
        private XUiC_SimpleButton btnDroneView, btnEye, btnChase, btnMapOn, btnMapOff, btnAuto, btnZoomInB, btnZoomOutB;
        private int styleSig = -1;

        private static readonly Color32 Grey = new Color32(84, 80, 74, 255), GreyHover = new Color32(120, 114, 104, 255);
        private static readonly Color32 Lit = new Color32(150, 104, 18, 255), LitHover = new Color32(176, 128, 30, 255);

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
            host.Press("btnPickPrev", () => Step(-1));
            host.Press("btnPickNext", () => Step(1));
            host.Press("btnPickAuto", () => Fleet.Selected = 0);
            host.Press("btnDroneReset", ResetSettings);
            host.Press("btnCancelSurvey", () =>
            {
                if (SurveyFlight.Flying)
                {
                    SurveyFlight.Cancel();
                }
            });
            host.Press("btnDroneHome", () => host.Say(DroneLane.Home(host.Player)));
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
                var gone = DroneLane.Unloaded(me);
                var bad = "[" + Palette.Tag(Tone.Bad, "ff5040") + "]" + Palette.Mark(Tone.Bad, "\u25cf") + "[-] ";
                return gone != null ? bad + "Drone " + gone.id + "  not loaded" : bad + "No drone";
            }

            var state = d.GetState().ToString();
            var led = SurveyFlight.Flying || state != "Idle" ? "ffc828" : "50d070";
            var list = Drones();
            var n = list.FindIndex(f => f.Id == d.entityId) + 1;
            return "[" + led + "]\u25cf[-] Drone " + d.entityId + (list.Count > 1 && n > 0 ? "  (" + n + " of " + list.Count + ")" : "") + ", " + state.ToLowerInvariant() + ", " + Mathf.RoundToInt(Vector3.Distance(d.position, me.position)) + " m away, height " + Mathf.RoundToInt(d.position.y);
        }

        /// <summary>What the empty picture area says, by cause.</summary>
        private string PictureMessage()
        {
            var me = host != null ? host.Player : null;
            if (me != null && Fleet.Drone(me) == null)
            {
                var gone = DroneLane.Unloaded(me);
                return gone != null ? "Drone " + gone.id + " is not loaded.\nLast seen at " + Mathf.RoundToInt(gone.pos.x) + ", " + Mathf.RoundToInt(gone.pos.z) + "." : "No drone of yours in the loaded world.\nPlace your junk drone near you.";
            }

            return "No drone view. Press OPEN VIEW.";
        }

        private static void Style(XUiC_SimpleButton b, bool lit)
        {
            if (b == null || b.Button == null)
            {
                return;
            }

            b.Button.DefaultSpriteColor = lit ? Lit : Grey;
            b.Button.HoverSpriteColor = lit ? LitHover : GreyHover;
            b.Button.CurrentColor = lit ? Lit : Grey;
        }

        /// <summary>The highlighted half of each two-way choice, and what is greyed out; only touched when something changed.</summary>
        private void ApplyStyles()
        {
            var sig = (DroneCam.ThirdPerson ? 1 : 0) | (DroneCam.ShowMap ? 2 : 0) | (Fleet.Selected == 0 ? 4 : 0) | (DroneCam.Active ? 8 : 0);
            if (sig == styleSig)
            {
                return;
            }

            styleSig = sig;
            Style(btnEye, !DroneCam.ThirdPerson);
            Style(btnChase, DroneCam.ThirdPerson);
            Style(btnMapOn, DroneCam.ShowMap);
            Style(btnMapOff, !DroneCam.ShowMap);
            Style(btnAuto, Fleet.Selected == 0);
            if (btnZoomInB != null)
            {
                btnZoomInB.Enabled = DroneCam.ShowMap;
            }

            if (btnZoomOutB != null)
            {
                btnZoomOutB.Enabled = DroneCam.ShowMap;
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
                case "tbmfollow":
                    value = "Chase distance " + DroneCam.FollowDistance.ToString("0.0") + " m";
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
            return "View " + (DroneCam.Active ? "open" : "closed") + ", " + (DroneCam.ThirdPerson ? "chase" : "eye") + " camera, minimap " + (DroneCam.ShowMap ? "on" : "off") + (SurveyFlight.Flying ? "\n[ffc828]Survey flight on[-]" : "");
        }

        private string DronesText()
        {
            var me = host != null ? host.Player : null;
            var d = me != null ? Fleet.Drone(me) : null;
            var s = new StringBuilder();
            var gone = d == null ? DroneLane.Unloaded(me) : null;
            if (gone != null)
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

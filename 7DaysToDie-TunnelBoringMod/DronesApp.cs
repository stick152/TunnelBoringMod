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
        private XUiC_SimpleButton btnDroneView, btnDroneMap, btnDronePerson;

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
            host.Setting("cbxTenderKeep", v => v + " of each lining stone in the carrier", () => Tender.Reserve, v => Tender.Reserve = v);
            host.Setting("cbxMaxDrones", v => v + (v == 1 ? " drone (as the game)" : " drones") + " at most", () => Fleet.MaxDrones, v => Fleet.MaxDrones = v);
            host.Setting("cbxDronePick", PickText, PickIndex, PickSet);
            host.Setting("cbxZoom", v => Zooms[Mathf.Clamp((int)v, 0, Zooms.Length - 1)] + " blocks across", () => Mathf.Max(0, Array.IndexOf(Zooms, DroneCam.MapBlocks)), v => DroneCam.MapBlocks = Zooms[Mathf.Clamp(v, 0, Zooms.Length - 1)]);
            btnDroneView = (XUiC_SimpleButton)host.Controller.GetChildById("btnDroneView");
            btnDroneMap = (XUiC_SimpleButton)host.Controller.GetChildById("btnDroneMap");
            btnDronePerson = (XUiC_SimpleButton)host.Controller.GetChildById("btnDronePerson");
            droneWinView = TextureView(host.Controller.GetChildById("droneWinView"));
            droneWinMap = TextureView(host.Controller.GetChildById("droneWinMap"));
            host.Press("btnDroneView", () => host.Say(DroneCam.Toggle(host.Player)));
            host.Press("btnFolMinus", () => DroneCam.Follow(-1));
            host.Press("btnFolPlus", () => DroneCam.Follow(1));
            host.Press("btnZoomIn", () => DroneCam.Zoom(1));
            host.Press("btnZoomOut", () => DroneCam.Zoom(-1));
            host.Press("btnDroneMap", () => DroneCam.ShowMap = !DroneCam.ShowMap);
            host.Press("btnDronePerson", () => DroneCam.ThirdPerson = !DroneCam.ThirdPerson);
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

        private string PickText(long v)
        {
            var list = Drones();
            if (v == 0 || v > list.Count)
            {
                return "the nearest drone";
            }

            var d = list[(int)v - 1].Entity as EntityDrone;
            return "drone " + list[(int)v - 1].Id + (d != null && host.Player != null ? ", " + Mathf.RoundToInt(Vector3.Distance(d.position, host.Player.position)) + " m away" : "");
        }

        private int PickIndex()
        {
            var list = Drones();
            var box = host.Controller.GetChildById("cbxDronePick") as XUiC_ComboBoxInt;
            if (box != null)
            {
                box.Max = list.Count;
            }

            return Fleet.Selected == 0 ? 0 : Mathf.Max(0, list.FindIndex(f => f.Id == Fleet.Selected) + 1);
        }

        private void PickSet(int v)
        {
            var list = Drones();
            Fleet.Selected = v > 0 && v <= list.Count ? list[v - 1].Id : 0;
        }

        public override void Captions()
        {
            var viewText = DroneCam.Active ? "CLOSE VIEW" : "OPEN VIEW";
            var mapText = DroneCam.ShowMap ? "MINIMAP OFF" : "MINIMAP ON";
            var personText = DroneCam.ThirdPerson ? "FIRST PERSON" : "THIRD PERSON";
            btnDroneView.Text = viewText;
            btnDroneMap.Text = mapText;
            btnDronePerson.Text = personText;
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
                    value = "Follow distance " + DroneCam.FollowDistance.ToString("0.0") + " m";
                    return true;
                case "tbmzoom":
                    value = "Minimap " + DroneCam.MapBlocks + " blocks across" + (DroneCam.ShowMap ? "" : " (off)");
                    return true;
                case "tbmdronestat":
                    value = DroneStatus();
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
            var me = host != null ? host.Player : null; // read while the window XML is parsed, before Init gives us the host
            var d = me != null ? Fleet.Drone(me) : null;
            if (d == null)
            {
                var gone = DroneLane.Unloaded(me);
                return gone != null ? "Drone " + gone.id + " not loaded\nlast at " + Mathf.RoundToInt(gone.pos.x) + ", " + Mathf.RoundToInt(gone.pos.z) : "No drone of yours in the loaded world.";
            }

            return "Drone " + d.entityId + ", " + Mathf.RoundToInt(Vector3.Distance(d.position, me.position)) + " m away, height " + Mathf.RoundToInt(d.position.y) + "\n" + d.GetState() + ", " + (DroneCam.ThirdPerson ? "third" : "first") + " person" + (SurveyFlight.Flying ? "\nsurvey flight on" : "");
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

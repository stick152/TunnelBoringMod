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
        private static readonly string[] HoldBoxes = { "cbxShLen", "cbxShLining" };

        protected override string[] HoldBoxIds { get { return HoldBoxes; } }

        private Digger digger;
        private XUiC_ComboBoxInt cbxDir, cbxLen, cbxLining;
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
            LoadFields();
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

        private string ProgramText()
        {
            var p = CurrentProgram(); // keeps whatever else the program holds (levels, once there is an editor for them)
            var seg = p.Segments[0];
            seg.Dir = cbxDir.Value == 0 ? GoDir.ManholeDown : GoDir.Manhole;
            seg.Length = (int)cbxLen.Value;
            return p.ToString();
        }

        private void Save()
        {
            if (loading || digger == null || digger.Spawned)
            {
                return;
            }

            ShaftDiggers.SetProgram(digger, ProgramText());
            var v = MachineSettings.ForDigger(digger.Id);
            v[3] = (int)cbxLining.Value;
            MachineSettings.SetForDigger(digger.Id, v);
            check = "";
            RefreshBindings();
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
            switch (bindingName)
            {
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

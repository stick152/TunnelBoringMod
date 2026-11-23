using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// Boring console window (client only). Edit or pick a program, start / stop the job. Phase 2c first slice;
    /// the queue list, steppers and path preview come next. XML: Config/XUi_InGame (window group "tbmWindow").
    /// </summary>
    [Preserve]
    public class XUiC_TbmWindow : XUiController
    {
        private static Vector3i consolePos;
        private static EntityPlayerLocal opener;

        private XUiC_TextInput program;
        private string check = "";
        private string status = "";

        public static void Open(EntityPlayerLocal player, Vector3i pos)
        {
            consolePos = pos;
            opener = player;
            var ui = LocalPlayerUI.GetUIForPlayer(player);
            if (ui != null)
            {
                ui.windowManager.Open("tbmWindow", true);
            }
        }

        public override void Init()
        {
            base.Init();
            program = (XUiC_TextInput)GetChildById("txtProgram");
            program.OnChangeHandler += (_, text, _2) => { Validate(text); };
            Hook("btnPrev", () => { BoringService.SelectNextPreset(); BoringService.SelectNextPreset(); ShowSelected(); });
            Hook("btnNext", () => { BoringService.SelectNextPreset(); ShowSelected(); });
            Hook("btnStart", OnStart);
            Hook("btnStop", () => { BoringService.RequestStop(consolePos); status = "Stop requested."; RefreshBindings(); });
            Hook("btnClose", () => xui.playerUI.windowManager.Close(WindowGroup));
        }

        public override void OnOpen()
        {
            base.OnOpen();
            ShowSelected();
        }

        private void Hook(string name, System.Action action)
        {
            ((XUiC_SimpleButton)GetChildById(name)).OnPressed += (_, _2) => action();
        }

        private void ShowSelected()
        {
            program.Text = BoringService.SelectedProgram;
            Validate(program.Text);
        }

        private void Validate(string text)
        {
            BoreProgram parsed;
            string error;
            check = BoreProgram.TryParse(text, out parsed, out error) ? "OK" : "Invalid: " + error;
            status = "";
            RefreshBindings();
        }

        private void OnStart()
        {
            BoreProgram parsed;
            string error;
            if (!BoreProgram.TryParse(program.Text, out parsed, out error))
            {
                check = "Invalid: " + error;
                RefreshBindings();
                return;
            }

            BoringService.SelectCustom(parsed.ToString());
            BoringService.RequestStart(consolePos, opener, parsed.ToString());
            status = "Start requested: " + parsed;
            RefreshBindings();
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            switch (bindingName)
            {
                case "tbmtitle":
                    value = "TUNNEL BORING MACHINE";
                    return true;
                case "tbmcheck":
                    value = check;
                    return true;
                case "tbmstatus":
                    value = status;
                    return true;
            }

            return base.GetBindingValueInternal(ref value, bindingName);
        }
    }
}

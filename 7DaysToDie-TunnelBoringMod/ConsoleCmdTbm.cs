using System.Collections.Generic;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>
    /// F1 console: "tbm program N100 NE50 MD*" sets a custom program for the next Start, "tbm list" shows presets,
    /// "tbm select &lt;n&gt;" picks one, "tbm status" lists running jobs (server / single-player only).
    /// </summary>
    public class ConsoleCmdTbm : ConsoleCmdAbstract
    {
        public override bool IsExecuteOnClient => true;

        public override string[] getCommands() => new[] { "tbm" };

        public override string getDescription() => "Tunnel boring machine: choose a boring program, list presets, show job status.";

        public override string getHelp()
        {
            return "tbm program <tokens>  - set a custom program, e.g. tbm program N100 NE50 L90/8 F50 D1:4x*\n" +
                   "   N NE E SE S SW W NW <metres|*> go that way; F forward; M/MD manhole up/down (options :L/:R/:A side, :3-24 hallway, :s/:c/:- lining, :dw/:di/:ds door);\n" +
                   "   L/R<deg>/<radius> turn relative to the current heading; U/D<rise>:<run>x<metres|*> slope; grades 1:8 1:6 1:4 1:3 1:2 1:1 (climb at most 1:3)\n" +
                   "tbm list             - show presets\n" +
                   "tbm select <n>       - pick a preset\n" +
                   "tbm undo <job>      - restore the world as it was before a stopped job (server / single-player)\n" +
                   "tbm status           - show running jobs (server / single-player)\n" +
                   "tbm                  - show the selected program";
        }

        public override void Execute(List<string> _params, CommandSenderInfo _senderInfo)
        {
            var sub = _params.Count > 0 ? _params[0].ToLowerInvariant() : "";
            switch (sub)
            {
                case "program":
                    if (_params.Count < 2)
                    {
                        Say("Usage: tbm program <tokens>");
                        return;
                    }

                    var text = string.Join(" ", _params.GetRange(1, _params.Count - 1));
                    if (!BoreProgram.TryParse(text, out var program, out var error))
                    {
                        Say("Invalid program: " + error);
                        return;
                    }

                    BoringService.SelectCustom(program.ToString());
                    Say("Selected: " + BoringService.SelectedName);
                    return;

                case "ladder":
                    int rot;
                    if (_params.Count < 2 || !int.TryParse(_params[1], out rot) || rot < 0 || rot > 31)
                    {
                        Say("Ladder rotation is " + BoringJobs.LadderRotation + ". Usage: tbm ladder <0..31> (server / single-player)");
                        return;
                    }

                    BoringJobs.LadderRotation = rot;
                    Say("Ladder rotation set to " + rot);
                    return;

                case "carrier":
                    if (_params.Count > 1 && _params[1].ToLowerInvariant() == "stop")
                    {
                        CarrierSpike.Stop();
                        Say("Carrier spike stopped.");
                        return;
                    }

                    if (_params.Count > 1 && _params[1].ToLowerInvariant() == "follow")
                    {
                        Say(CarrierSpike.StartFollow(GameManager.Instance?.World?.GetPrimaryPlayer()));
                        return;
                    }

                    float cspeed = 2f;
                    if (_params.Count > 1)
                    {
                        float.TryParse(_params[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cspeed);
                    }

                    Say(CarrierSpike.Start(GameManager.Instance?.World?.GetPrimaryPlayer(), cspeed));
                    return;

                case "heading":
                    int hd;
                    if (_params.Count < 2 || !int.TryParse(_params[1], out hd) || hd < 0 || hd > 7)
                    {
                        Say("Heading offset is " + BoringService.HeadingOffset + " (0..7 compass steps). Usage: tbm heading <0..7>; 4 flips the direction.");
                        return;
                    }

                    BoringService.HeadingOffset = hd;
                    Say("Heading offset set to " + hd);
                    return;

                case "height":
                    float hh;
                    if (_params.Count < 2 || !float.TryParse(_params[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hh))
                    {
                        Say("Carrier height override is " + CarrierDrive.HeightOverride + " (-1 = measured). Usage: tbm height <metres above the floor, -1 to measure>");
                        return;
                    }

                    CarrierDrive.HeightOverride = hh;
                    Say("Carrier height set to " + hh + " (applies to the next job).");
                    return;

                case "torch":
                    int trot;
                    if (_params.Count < 2 || !int.TryParse(_params[1], out trot) || trot < 0 || trot > 3)
                    {
                        Say("Torch rotation offset is " + BoringJobs.TorchRotation + ". Usage: tbm torch <0..3> (server / single-player)");
                        return;
                    }

                    BoringJobs.TorchRotation = trot;
                    Say("Torch rotation offset set to " + trot);
                    return;

                case "findprism":
                    Say(BoringJobs.FindPrisms());
                    return;

                case "findslopes":
                    Say(BoringJobs.FindSlopes());
                    return;

                case "shapes":
                    Say(BoringJobs.FrameFitReport());
                    return;

                case "testframe":
                    var tw = GameManager.Instance.World;
                    var me = tw.GetPrimaryPlayer();
                    if (me == null)
                    {
                        return;
                    }

                    var fwdv = me.GetForwardVector();
                    var alongX = System.Math.Abs(fwdv.x) >= System.Math.Abs(fwdv.z);
                    var spot = new Vector3i(me.position + fwdv * 3f);
                    var test = new List<BlockChangeInfo>();
                    var placed = BoringJobs.BuildFrame(tw, spot, alongX, test, false);
                    GameManager.Instance.SetBlocksRPC(test);
                    Say("Test frame: " + placed + " pieces at " + spot + (alongX ? " (tunnel along X)" : " (tunnel along Z)") + "; needs air there.");
                    return;

                case "plate":
                    int prot;
                    if (_params.Count < 2 || !int.TryParse(_params[1], out prot) || prot < 0 || prot > 23)
                    {
                        Say("Plate rotation is " + BoringJobs.PlateRotation + ". Usage: tbm plate <0..23> (server / single-player)");
                        return;
                    }

                    BoringJobs.PlateRotation = prot;
                    Say("Plate rotation set to " + prot);
                    return;

                case "hatch":
                    int hrot;
                    if (_params.Count < 2 || !int.TryParse(_params[1], out hrot) || hrot < 0 || hrot > 3)
                    {
                        Say("Hatch rotation offset is " + BoringJobs.HatchRotation + ". Usage: tbm hatch <0..3> (server / single-player)");
                        return;
                    }

                    BoringJobs.HatchRotation = hrot;
                    Say("Hatch rotation offset set to " + hrot);
                    return;

                case "door":
                    int drot;
                    if (_params.Count < 2 || !int.TryParse(_params[1], out drot) || drot < 0 || drot > 3)
                    {
                        Say("Door rotation offset is " + BoringJobs.DoorRotation + ". Usage: tbm door <0..3> (server / single-player)");
                        return;
                    }

                    BoringJobs.DoorRotation = drot;
                    Say("Door rotation offset set to " + drot);
                    return;

                case "list":
                    for (var i = 0; i < BorePresets.All.Length; i++)
                    {
                        Say($"{i + 1}. {BorePresets.All[i].Name}  [{BorePresets.All[i].Text}]");
                    }

                    return;

                case "select":
                    if (_params.Count < 2 || !int.TryParse(_params[1], out var n) || n < 1 || n > BorePresets.All.Length)
                    {
                        Say("Usage: tbm select <1.." + BorePresets.All.Length + ">");
                        return;
                    }

                    BoringService.SelectPreset(n - 1);
                    Say("Selected: " + BoringService.SelectedName);
                    return;

                case "undo":
                    int undoId;
                    if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                    {
                        Say("Undo is only available on the server / in single-player.");
                        return;
                    }

                    if (_params.Count < 2 || !int.TryParse(_params[1], out undoId))
                    {
                        Say("Usage: tbm undo <job id> (see tbm status). Restores everything that job (and its shafts) changed; stop it first.");
                        return;
                    }

                    Say(BoringJobs.Undo(undoId));
                    return;

                case "status":
                    if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                    {
                        Say("Job status is only available on the server / in single-player.");
                        return;
                    }

                    var sb = new StringBuilder();
                    foreach (var job in BoringJobs.All)
                    {
                        sb.AppendLine($"Job {job.Id}: {job.State} at {job.ConsolePos}, {job.Steps} m, program '{job.Program}'");
                    }

                    var recent = BoringJobs.RecentEvents;
                    if (recent.Count > 0)
                    {
                        sb.AppendLine("Recent events:");
                        for (var i = System.Math.Max(0, recent.Count - 10); i < recent.Count; i++)
                        {
                            sb.AppendLine("  " + recent[i]);
                        }
                    }

                    Say(sb.Length == 0 ? "No jobs." : sb.ToString().TrimEnd());
                    return;

                default:
                    Say("Selected: " + BoringService.SelectedName + "\n(tbm help for usage)");
                    return;
            }
        }

        private static void Say(string line)
        {
            SingletonMonoBehaviour<SdtdConsole>.Instance.Output(line);
        }
    }
}

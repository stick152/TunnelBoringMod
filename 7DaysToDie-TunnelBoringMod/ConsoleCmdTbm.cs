using FieldbookCore;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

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
                   "tbm survey cost on|off / tier 1|2 - survey costs paper (and gunpowder for the deep one); free for testing / the deepest survey on offer\n" +
                   "tbm records          - projects, alignments and the newest sections with their chainage (server / single-player)\n" +
                   "tbm project rename <name> / new <name> - rename the current project (its code stays), or start a new one (the next carrier programs open new alignments in it)\n" +
                   "tbm smoothslopes on|off - smooth the steps of unlined slopes into floor and ceiling ramps (on by default; carrier jobs)\n" +
                   "tbm smoothfloor [run] [rise 0..1] [width, 0 = whole open floor] | undo - test: ramp the unlined terrain floor ahead of you by changing densities\n" +
                   "tbm look [more]      - name the block you are aiming at; more: every block in the 5x5x5 around it (with rotation)\n" +
                   "tbm vehiclefp on|off|up|down|fwd|back <m>|reset - experiment: zooming fully in while driving puts the camera at the eyes (player stays third person)\n" +
                   "tbm round [on|off|steps|rails] - round shafts: a new lined shaft straight down with no levels gets a 4 m round inside and our own ladder\n" +
                   "tbm rings [0..8] | standoff [0..8] | undo | measure - developer test: round rings of each size with ladders, north of you; the number is layers underground (default 1)\n" +
                   "tbm list             - show presets\n" +
                   "tbm select <n>       - pick a preset\n" +
                   "tbm undo [job] [step|<metres>] - take back the newest applied program (or that job), its last step or last N metres; refunds supplies; carrier and player return (server / single-player)\n" +
                   "tbm redo [job]      - replay the oldest undone program (or that job)\n" +
                   "tbm history         - list the programs run this session and their state\n" +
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

                case "rings": Say(RingTest.Command(_params)); return;

                case "pad":
                    Say(_params.Count > 3 && int.TryParse(_params[2], out var padX) && int.TryParse(_params[3], out var padZ) ? PadTest.Run(_params[1].ToLowerInvariant(), padX, padZ) : PadTest.Run(_params.Count > 1 ? _params[1].ToLowerInvariant() : ""));
                    return;
                case "round":
                {
                    GlobalSettings.EnsureLoaded();
                    var choice = _params.Count > 1 ? _params[1].ToLowerInvariant() : "";
                    if (choice == "test" || choice == "climb")
                    {
                        if (_params.Count < 3 || !int.TryParse(_params[2], out var amount) || amount < 0 || amount > 200)
                        {
                            Say("Usage: tbm round test <depth> [levels, e.g. :Y8:XE] | climb <0..3>");
                            return;
                        }

                        Say(choice == "test" ? RoundShaftTest.Dig(System.Math.Max(3, amount), _params.Count > 3 ? _params[3].Replace(';', ':') : "") : RoundShaftTest.Climb(amount));
                        return;
                    }

                    if (choice == "tunnel" && _params.Count > 2)
                    {
                        Say(RoundShaftTest.Tunnel(_params[2].Replace(';', ':')));
                        return;
                    }

                    if (choice == "map" && _params.Count > 4 && int.TryParse(_params[2], out var mx) && int.TryParse(_params[3], out var my) && int.TryParse(_params[4], out var mz))
                    {
                        Say(RoundShaftTest.Map(mx, my, mz));
                        return;
                    }

                    if (choice == "on" || choice == "off")
                    {
                        RoundShaft.Enabled = choice == "on";
                    }
                    else if (choice == "steps" || choice == "rails")
                    {
                        RoundShaft.Rails = choice == "rails";
                    }
                    else if (choice != "")
                    {
                        Say("Usage: tbm round [on|off|steps|rails]");
                        return;
                    }

                    Say("Round shafts are " + (RoundShaft.Enabled ? "on" : "off") + ", ladder: " + (RoundShaft.Rails ? "railed" : "step irons")
                        + ". Round applies to a new lined shaft, down or up, with one level or bedrock chamber at most.");
                    return;
                }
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

                    if (_params.Count > 1 && _params[1].ToLowerInvariant() == "away")
                    {
                        BoringJobs.KeepRunningAway = !(_params.Count > 2 && _params[2].ToLowerInvariant() == "off");
                        Say("Carrier jobs " + (BoringJobs.KeepRunningAway ? "keep running with no player near (their chunks stay loaded)." : "pause when no player is near."));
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

                case "smoothslopes":
                    if (_params.Count > 1)
                    {
                        BoringJobs.SmoothUnlinedSlopes = _params[1].ToLowerInvariant() != "off";
                    }

                    Say("Smoothing of unlined slopes (floor and ceiling ramps shaped by densities): " + (BoringJobs.SmoothUnlinedSlopes ? "on" : "off") + ". Usage: tbm smoothslopes on|off");
                    return;

                case "smoothfloor":
                    SmoothFloorTest(_params);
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

                case "key":
                    KeyCode droneKey;
                    if (_params.Count < 2 || !System.Enum.TryParse(_params[1], true, out droneKey))
                    {
                        Say("The key that opens the TBM window while riding is " + TbmKey.Key + ". Usage: tbm key <UnityEngine KeyCode name, e.g. P or F6>");
                        return;
                    }

                    TbmKey.Key = droneKey;
                    Say("The TBM window key is now " + droneKey + ".");
                    return;

                case "probe":
                {
                    var pw = GameManager.Instance.World;
                    var probePlayer = pw != null ? pw.GetPrimaryPlayer() : null;
                    if (probePlayer == null)
                    {
                        Say("No player.");
                        return;
                    }

                    var probeAt = new Vector3i(probePlayer.position);
                    Say("Blocks around " + probeAt + " (x z: from 2 below your feet to 1 above, bottom first):");
                    for (var px = -2; px <= 2; px++)
                    {
                        for (var pz = -2; pz <= 2; pz++)
                        {
                            var row = "";
                            for (var py = -2; py <= 1; py++)
                            {
                                var cell = new Vector3i(probeAt.x + px, probeAt.y + py, probeAt.z + pz);
                                var bv = pw.GetChunkFromWorldPos(cell) == null ? BlockValue.Air : pw.GetBlock(cell);
                                row += (py > -2 ? " | " : "") + (bv.isair ? "air" : bv.Block.GetBlockName() + (bv.Block.shape != null && bv.Block.shape.IsTerrain() ? "(t)" : "") + " r" + bv.rotation);
                            }

                            Say((probeAt.x + px) + " " + (probeAt.z + pz) + ": " + row);
                        }
                    }

                    return;
                }

                case "gyro":
                    Say(GyroAuto.Command(_params));
                    return;

                case "stake": Say(StakeBoxes.Command(_params)); return;
                case "fleetspike": Say(FleetSpike.Command(_params)); return;
                case "heat":
                    Say(HeatReader.Command(_params));
                    return;
                case "hit":
                    Say(ToolHitSpike.Command(_params));
                    return;

                case "gate":
                    Say(GateMarkers.Command(_params));
                    return;

                case "runway":
                    Say(Runway.Command(_params));
                    return;

                case "vehiclefp":
                    Say(VehicleView.Command(_params));
                    return;

                case "flight":
                {
                    var rule = _params.Count > 2 && _params[1].ToLowerInvariant() == "rules" ? _params[2].ToLowerInvariant() : "";
                    if (rule == "off" || rule == "bloodmoon")
                    {
                        FlightRules.Mode = rule == "off" ? 0 : 1;
                    }

                    Say("Flight rules: " + (FlightRules.Mode == 0 ? "off (the autopilots fly any time)" : "blood moon only (no autonomous flight from an hour before dusk on the horde night until dawn)") + ". Usage: tbm flight rules <off|bloodmoon>");
                    return;
                }

                case "worksite":
                {
                    // tbm worksite show [plan id] | hide | status | section <metres>: stake out a runway plan in sections and read each from the world (slice W1)
                    var wverb = _params.Count > 1 ? _params[1].ToLowerInvariant() : "";
                    if (wverb == "show")
                    {
                        Plan wplan = null;
                        if (_params.Count > 2)
                        {
                            wplan = ProjectRecords.AllPlans.Find(pl => pl.Id.Equals(_params[2], System.StringComparison.OrdinalIgnoreCase));
                        }
                        else
                        {
                            wplan = ProjectRecords.ActivePlan;
                        }

                        Say(Worksites.Show(wplan));
                    }
                    else if (wverb == "test" && _params.Count > 5)
                    {
                        // tbm worksite test x0 z0 x1 z1 [width]: a strip between two points, to try the reading where there is no plan
                        var wn = new float[5];
                        wn[4] = Runway.DefaultWidth;
                        for (var wi = 0; wi < 5 && wi + 2 < _params.Count; wi++)
                        {
                            float.TryParse(_params[wi + 2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out wn[wi]);
                        }

                        Say(Worksites.Show("TEST", "Test strip", wn[0], wn[1], wn[2], wn[3], wn[4]));
                    }
                    else if (wverb == "testroad" && _params.Count > 6)
                    {
                        // tbm worksite testroad <width> x0 z0 x1 z1 [x z ...]: a road through the points, to try the road worksite where there is no plan
                        var rn = new List<float>();
                        for (var ri = 2; ri < _params.Count; ri++)
                        {
                            float rv;
                            if (float.TryParse(_params[ri], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rv))
                            {
                                rn.Add(rv);
                            }
                        }

                        var rpts = new List<RoadPoint>();
                        var rvia = new System.Text.StringBuilder();
                        for (var ri = 1; ri + 1 < rn.Count; ri += 2)
                        {
                            rpts.Add(new RoadPoint(rn[ri], 0, rn[ri + 1]));
                            if (ri > 1 && ri + 3 <= rn.Count)
                            {
                                rvia.Append(rvia.Length > 0 ? ";" : "").Append(rn[ri].ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append(rn[ri + 1].ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                            }
                        }

                        Say(rpts.Count < 2 ? "tbm worksite testroad <width> x0 z0 x1 z1 [x z ...]" : Worksites.ShowRoad("TESTROAD", "Test road", rpts, rn[0], rvia.ToString()));
                    }
                    else if (wverb == "hide")
                    {
                        Worksites.Hide();
                        Say("Worksite boxes removed.");
                    }
                    else if (wverb == "status")
                    {
                        Say(Worksites.Status());
                    }
                    else if (wverb == "clear" || wverb == "stop")
                    {
                        // tbm worksite clear [section] [drones]: lumberjack drones cut every tree in a section (0 or none: the next uncleared one); tbm worksite stop [section]
                        var wme = GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() as EntityPlayerLocal : null;
                        int wsec = 0, wdr = 1;
                        if (_params.Count > 2)
                        {
                            int.TryParse(_params[2], out wsec);
                        }

                        if (_params.Count > 3)
                        {
                            int.TryParse(_params[3], out wdr);
                        }

                        if (wverb == "stop")
                        {
                            Say("Stopped " + Worksites.StopClear(wsec) + " worksite drone job(s).");
                        }
                        else
                        {
                            Say(Worksites.StartClear(wme, wsec, Mathf.Min(wdr, Fleet.MaxDrones)) ?? "Clearing drones are out.");
                        }
                    }
                    else if (wverb == "railaxis")
                    {
                        // tbm worksite railaxis x|z: which way the guard rail model lies at rotation 0 (a test switch)
                        if (_params.Count > 2 && (_params[2] == "x" || _params[2] == "z"))
                        {
                            RoadRails.ModelAlongZ = _params[2] == "z";
                        }

                        Say("The guard rail model is taken to lie along " + (RoadRails.ModelAlongZ ? "Z" : "X") + " at rotation 0.");
                    }
                    else if (wverb == "plant")
                    {
                        // tbm worksite plant <block> <x> <z>: a test aid, puts a block (treeStump, resourceRock01, rock01 ...) on the ground at x, z
                        int px, pz;
                        if (_params.Count > 4 && int.TryParse(_params[3], out px) && int.TryParse(_params[4], out pz))
                        {
                            var w = GameManager.Instance.World;
                            int ptop;
                            var ps = Runway.SurfaceOf(w, px, pz, out ptop);
                            var bv = Block.GetBlockValue(_params[2]);
                            if (ps < 0 || bv.isair)
                            {
                                Say(ps < 0 ? "That spot is not loaded." : "No such block: " + _params[2]);
                            }
                            else
                            {
                                var cell = new Vector3i(px, ps + 1, pz);
                                RoadBuild.Apply(new List<BlockChangeInfo> { new BlockChangeInfo(cell, bv, MarchingCubes.DensityAir) }, "plant " + _params[2]);
                                Say("Put " + _params[2] + " at " + cell + ".");
                            }
                        }
                        else
                        {
                            Say("Usage: tbm worksite plant <block> <x> <z>");
                        }
                    }
                    else if (wverb == "rails")
                    {
                        // tbm worksite rails on|off: the guard rail stage for new worksite roads (parked, off by default)
                        if (_params.Count > 2)
                        {
                            RoadRails.WorksiteStage = _params[2] == "on";
                        }

                        Say("The guard rail stage on new worksite roads is " + (RoadRails.WorksiteStage ? "on (parked, unfinished)." : "off (default)."));
                    }
                    else if (wverb == "raildrop")
                    {
                        // tbm worksite raildrop <blocks>: how far the paving must stand over the ground beside it for a guard rail (a test setting; the default is 3)
                        int rd;
                        if (_params.Count > 2 && int.TryParse(_params[2], out rd))
                        {
                            RoadRails.MinDrop = Mathf.Max(0, rd);
                        }

                        Say("Guard rails go where the paving stands " + RoadRails.MinDrop + " blocks or more over the ground beside it.");
                    }
                    else if (wverb == "cost" || wverb == "rate")
                    {
                        // tbm worksite cost <columns per unit of concrete mix, 0 = free> | rate <columns a second at tier 1> [more per tier]
                        float w1 = 0f, w2 = -1f;
                        if (_params.Count > 2)
                        {
                            float.TryParse(_params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out w1);
                        }

                        if (_params.Count > 3)
                        {
                            float.TryParse(_params[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out w2);
                        }

                        if (wverb == "cost" && _params.Count > 2)
                        {
                            WorksiteBuild.ColumnsPerMix = Mathf.Max(0, Mathf.RoundToInt(w1));
                        }
                        else if (wverb == "rate" && _params.Count > 2)
                        {
                            SiteJob.BaseRate = Mathf.Max(0.5f, w1);
                            if (w2 >= 0f)
                            {
                                SiteJob.PerTier = w2;
                            }
                        }

                        Say("Paving: " + (WorksiteBuild.ColumnsPerMix > 0 ? "1 concrete mix per " + WorksiteBuild.ColumnsPerMix + " columns" : "free") + ". Building drones: " + SiteJob.BaseRate.ToString("0.0") + " columns a second at tier 1, plus " + SiteJob.PerTier.ToString("0.0") + " per tier.");
                    }
                    else if (wverb == "section")
                    {
                        float wlen;
                        if (_params.Count > 2 && float.TryParse(_params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out wlen))
                        {
                            Worksites.SectionLength = Mathf.Clamp(wlen, 20f, 300f);
                        }

                        Say("Sections are cut to about " + Worksites.SectionLength.ToString("0") + " m (tbm worksite show again to re-cut).");
                    }
                    else
                    {
                        Say("Usage: tbm worksite show [plan id] (the active runway plan if none), tbm worksite hide, tbm worksite status, tbm worksite section <metres>, tbm worksite clear [section] [drones], tbm worksite stop [section]");
                    }

                    break;
                }
                case "trees":
                {
                    // tbm trees grow [radius]: each wild tree near you grows a stage now (a test aid: the real rate is 7 game days)
                    var tworld = GameManager.Instance.World;
                    var tplayer = tworld != null ? tworld.GetPrimaryPlayer() : null;
                    if (tplayer == null || tworld.IsRemote() || _params.Count < 2 || _params[1].ToLowerInvariant() != "grow")
                    {
                        Say("Usage: tbm trees grow [radius m] (in your own or a hosted game)");
                        break;
                    }

                    int tradius;
                    if (_params.Count < 3 || !int.TryParse(_params[2], out tradius))
                    {
                        tradius = 15;
                    }

                    Say(WildTrees.GrowNear(tworld, tplayer.GetBlockPosition(), Mathf.Clamp(tradius, 1, 60)));
                    break;
                }
                case "fire":
                {
                    // tbm fire [status|level light|standard|realistic|natural on|off|strike|light|tree [explode]|car|stand|loose|out|flame <particle>|size <n>|reach <n>|list]: trees alight (everything but status is a test aid)
                    var bworld = GameManager.Instance.World;
                    var bplayer = bworld != null ? bworld.GetPrimaryPlayer() : null;
                    if (bplayer == null || bworld.IsRemote())
                    {
                        Say("Usage: tbm fire [status|level|natural|strike|light|tree [explode]|car|stand|loose|out|flame <particle>|size <n>|reach <n>|list] (in your own or a hosted game)");
                        break;
                    }

                    Say(TreeFire.Command(bworld, bplayer.GetBlockPosition(), _params.Count > 1 ? _params[1].ToLowerInvariant() : "status", _params.Count > 2 ? _params[2] : ""));
                    break;
                }
                case "forest":
                {
                    // tbm forest [status|here|trees|on|off|speed <n>|skip <days>|fire [small|big]]: the forest cycle (skip and fire are test aids)
                    var fworld = GameManager.Instance.World;
                    var fplayer = fworld != null ? fworld.GetPrimaryPlayer() : null;
                    if (fplayer == null || fworld.IsRemote())
                    {
                        Say("Usage: tbm forest [status|here|trees|on|off|speed <n>|skip <days>|fire [small|big]] (in your own or a hosted game)");
                        break;
                    }

                    var fverb = _params.Count > 1 ? _params[1].ToLowerInvariant() : "status";
                    int fdays;
                    if (fverb == "skip" && _params.Count > 2 && int.TryParse(_params[2], out fdays) && fdays > 0)
                    {
                        Say(ForestRecovery.Skip(Mathf.Min(fdays, 10000)));
                    }
                    else if (fverb == "speed" && _params.Count > 2 && float.TryParse(_params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fspeed))
                    {
                        Say(ForestRecovery.SetSpeed(fworld, Mathf.Clamp(fspeed, 0.1f, 100f)));
                    }
                    else if (fverb == "fire")
                    {
                        Say(ForestRecovery.Ignite(fworld, fplayer.GetBlockPosition(), _params.Count > 2 && _params[2].ToLowerInvariant() == "big"));
                    }
                    else if (fverb == "trees")
                    {
                        Say(TreeRecord.Census());
                        Say(TreeRecord.Check(fworld, fplayer.GetBlockPosition()));
                    }
                    else if (fverb == "here")
                    {
                        Say(ForestRecovery.Here(fworld, fplayer.GetBlockPosition()));
                    }
                    else
                    {
                        GlobalSettings.EnsureLoaded();
                        if (fverb == "on" || fverb == "off")
                        {
                            ForestRecovery.Enabled = fverb == "on";
                        }

                        Say(ForestRecovery.Status(fworld));
                    }

                    break;
                }
                case "mushroom":
                {
                    // tbm mushroom ripen [radius]: each planted mushroom near you moves on a stage now (a test aid: the real stages take about an hour)
                    var mworld = GameManager.Instance.World;
                    var mplayer = mworld != null ? mworld.GetPrimaryPlayer() : null;
                    if (mplayer == null || mworld.IsRemote() || _params.Count < 2 || _params[1].ToLowerInvariant() != "ripen")
                    {
                        Say("Usage: tbm mushroom ripen [radius m] (in your own or a hosted game)");
                        break;
                    }

                    int mradius;
                    if (_params.Count < 3 || !int.TryParse(_params[2], out mradius))
                    {
                        mradius = 10;
                    }

                    Say(MushroomCleanup.RipenNear(mworld, mplayer.GetBlockPosition(), Mathf.Clamp(mradius, 1, 60)));
                    break;
                }
                case "lumber":
                {
                    var logger = GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() as EntityPlayerLocal : null;
                    var lverb = _params.Count > 1 ? _params[1].ToLowerInvariant() : "";
                    float lnum;
                    var lval = _params.Count > 2 && float.TryParse(_params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lnum) ? lnum : 0f;
                    if (logger == null)
                    {
                        Say("No player.");
                    }
                    else if (lverb == "base")
                    {
                        Say(Lumber.SetBase(logger) ?? "The base crate is " + Lumber.BaseCrate + ".");
                    }
                    else if (lverb == "crate")
                    {
                        Say(Lumber.PlaceBase(logger));
                    }
                    else if (lverb == "arm")
                    {
                        // tbm lumber arm [quality] [fuel]: a chainsaw into the storage of each free drone
                        int larmFuel;
                        Say(Lumber.Arm(logger, lval > 0 ? (int)lval : 4, _params.Count > 3 && int.TryParse(_params[3], out larmFuel) ? larmFuel : 0));
                    }
                    else if (lverb == "give")
                    {
                        // tbm lumber give <axe|steelaxe|saw|kit> [n] [quality] [crate]: into each free drone's storage, or the base crate
                        int gn, gq;
                        var gcrate = _params.Count > 5 && _params[5] == "crate";
                        Say(Lumber.Give(logger, _params.Count > 2 ? _params[2] : "", _params.Count > 3 && int.TryParse(_params[3], out gn) ? gn : 1, _params.Count > 4 && int.TryParse(_params[4], out gq) ? gq : 0, gcrate));
                    }
                    else if (lverb == "wear")
                    {
                        // tbm lumber wear <percent left>: the tools in the free drones' storage
                        Say(Lumber.Wear(logger, lval / 100f));
                    }
                    else if (lverb == "tier")
                    {
                        // tbm lumber tier <1-6>: every drone counts as this tier (0: read the drone item), to try the tool rules
                        DroneTools.ForceTier = (int)lval;
                        Say(DroneTools.ForceTier > 0 ? "Every drone counts as tier " + DroneTools.ForceTier + "." : "Drones use their own tier (the quality of their item).");
                    }
                    else if (lverb == "tiers")
                    {
                        Say(Lumber.Tiers(logger));
                    }
                    else if (lverb == "gas")
                    {
                        Say(Lumber.PutGas(lval > 0 ? (int)lval : 300));
                    }
                    else if (lverb == "start")
                    {
                        // tbm lumber start [radius] [drones]: the drones fell the trees within the radius of where you stand
                        int lmost;
                        Say(Lumber.Start(logger, lval > 0 ? lval : 40f, _params.Count > 3 && int.TryParse(_params[3], out lmost) ? lmost : 1) ?? "Lumberjack drones are out (tbm drone jobs, tbm drone stop).");
                    }
                    else if (lverb == "replant")
                    {
                        // tbm lumber replant [on|off]: a sapling goes back where a tree was felled
                        if (_params.Count > 2)
                        {
                            Lumber.Replant = _params[2].ToLowerInvariant() == "on";
                        }

                        Say("Lumberjack replanting is " + (Lumber.Replant ? "on." : "off."));
                    }
                    else if (lverb == "carry")
                    {
                        Lumber.CarryLimit = (int)lval;
                        Say("A drone counts as full at " + (Lumber.CarryLimit > 0 ? Lumber.CarryLimit + " wood" : "no room in its storage") + ".");
                    }
                    else if (lverb == "stop")
                    {
                        Fleet.StopAll<LumberJob>("stopped");
                        Say("Stopped.");
                    }
                    else
                    {
                        Say("Usage: tbm lumber base (aim at the crate they unload into; it also holds the gas cans for the saws), tbm lumber arm [quality] [fuel] (a chainsaw into each free drone's storage), tbm lumber gas [n] (gas cans into the base crate), tbm lumber start [radius m] [drones], tbm lumber carry <wood> (0: until the storage is full), tbm lumber replant [on|off], tbm lumber stop");
                    }

                    return;
                }

                case "drone":
                {
                    var flyer = GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
                    var verb = _params.Count > 1 ? _params[1].ToLowerInvariant() : "";
                    if (flyer == null)
                    {
                        Say("No player.");
                    }
                    else if (verb == "lane")
                    {
                        float metres;
                        if (_params.Count < 3 || !float.TryParse(_params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out metres))
                        {
                            metres = 400f;
                        }

                        int laneId;
                        if (_params.Count < 4 || !int.TryParse(_params[3], out laneId))
                        {
                            laneId = 0;
                        }

                        Say(DroneLane.Start(flyer, metres, laneId) ?? "Your drone sets off along the way you face, " + metres + " m. Backspace or tbm drone stop ends it.");
                    }
                    else if (verb == "lanes")
                    {
                        // every drone of yours flies a lane at the same moment, from where it is (a test of drones sharing the air)
                        float laneMetres;
                        if (_params.Count < 3 || !float.TryParse(_params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out laneMetres))
                        {
                            laneMetres = 150f;
                        }

                        foreach (var f in Fleet.List(flyer))
                        {
                            if (!f.IsGyro)
                            {
                                Say("drone " + f.Id + ": " + (DroneLane.Start(flyer, laneMetres, f.Id) ?? "set off"));
                            }
                        }
                    }
                    else if (verb == "jobstop" && _params.Count > 2)
                    {
                        // tbm drone jobstop <drone id>: ends that drone's job as if it had been lost (a survey piece goes to another drone)
                        int stopId;
                        var stopJob = int.TryParse(_params[2], out stopId) ? Fleet.JobOf(stopId) : null;
                        if (stopJob == null)
                        {
                            Say("That drone has no job.");
                        }
                        else
                        {
                            stopJob.Stop("stopped by the console");
                            Say("Ended the " + stopJob.Kind + " job of drone " + stopId + ".");
                        }
                    }
                    else if (verb == "apart" && _params.Count > 2)
                    {
                        Fleet.Separate = _params[2].ToLowerInvariant() != "off";
                        Say("Drones with jobs keep apart: " + (Fleet.Separate ? "on" : "off") + ".");
                    }
                    else if (verb == "jobs")
                    {
                        var running = Fleet.Jobs();
                        if (running.Count == 0)
                        {
                            Say("No drone job is running.");
                        }

                        foreach (var j in running)
                        {
                            Say("drone " + j.Drone.entityId + ": " + j.Status);
                        }
                    }
                    else if (verb == "view")
                    {
                        int chunks;
                        if (_params.Count > 2 && int.TryParse(_params[2], out chunks))
                        {
                            DroneCam.ViewChunks = Mathf.Clamp(chunks, 2, 8);
                        }

                        Say("The drone view draws " + DroneCam.ViewChunks + " chunks each way. Usage: tbm drone view <2 to 8>");
                    }
                    else if (verb == "follow")
                    {
                        float m;
                        if (_params.Count > 2 && float.TryParse(_params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out m))
                        {
                            DroneCam.FollowDistance = Mathf.Clamp(m, DroneCam.MinFollow, DroneCam.MaxFollow);
                        }

                        Say("The third-person view follows " + DroneCam.FollowDistance.ToString("0.0") + " m behind. Usage: tbm drone follow <0.5 to 8>");
                    }
                    else if (verb == "size")
                    {
                        int px;
                        if (_params.Count > 2 && int.TryParse(_params[2], out px))
                        {
                            DroneCam.PictureWidth = Mathf.Clamp(px, 256, 1024);
                        }

                        Say("The drone view is " + DroneCam.PictureWidth + " pixels wide. Usage: tbm drone size <256 to 1024>");
                    }
                    else if (verb == "altitude")
                    {
                        float metres;
                        if (_params.Count > 2 && float.TryParse(_params[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out metres))
                        {
                            DroneLane.Clearance = Mathf.Clamp(metres, 10f, 150f);
                        }

                        Say("The drones cruise " + DroneLane.Clearance.ToString("0") + " m above the highest ground and building ahead. Usage: tbm drone altitude <10 to 150>");
                    }
                    else if (verb == "owned")
                    {
                        // tbm drone owned: every drone the game counts as yours, loaded or not, with the last place it was seen (an unloaded one comes back when you go there)
                        var ownerNow = GameManager.Instance.World.GetPrimaryPlayer();
                        var lines = new System.Text.StringBuilder();
                        if (_params.Count > 2 && _params[2].ToLowerInvariant() == "prune")
                        {
                            // forget the drones that are gone: not loaded although the chunk of their last known place is (they were lost with a forced close); they count against the limit
                            var gone = new List<OwnedEntityData>();
                            foreach (var o in ownerNow.ownedEntities)
                            {
                                if (o.ClassId == EntityClass.junkDroneClass && GameManager.Instance.World.GetEntity(o.Id) == null && o.hasLastKnownPosition && GameManager.Instance.World.GetChunkFromWorldPos(new Vector3i(o.LastKnownPosition)) != null)
                                {
                                    gone.Add(o);
                                }
                            }

                            foreach (var o in gone)
                            {
                                ownerNow.RemoveOwnedEntity(o);
                            }

                            lines.Append("\n  forgot " + gone.Count + " drones that are gone.");
                        }

                        foreach (var o in ownerNow.ownedEntities)
                        {
                            if (o.ClassId != EntityClass.junkDroneClass)
                            {
                                continue;
                            }

                            var live = GameManager.Instance.World.GetEntity(o.Id) as EntityDrone;
                            lines.Append("\n  drone " + o.Id + (live != null ? " loaded at " + live.position.ToString("0") : o.hasLastKnownPosition ? " not loaded, last seen " + o.LastKnownPosition.ToString("0") : " not loaded, position unknown"));
                        }

                        Say("Drones you own:" + lines);
                    }
                    else if (verb == "home")
                    {
                        Say(DroneLane.Home(flyer));
                    }
                    else if (verb == "map")
                    {
                        DroneCam.ShowMap = !(_params.Count > 2 && _params[2].ToLowerInvariant() == "off");
                        Say("Drone minimap " + (DroneCam.ShowMap ? "on (under the drone cam)." : "off."));
                    }
                    else if (verb == "cam")
                    {
                        var off = _params.Count > 2 && _params[2].ToLowerInvariant() == "off";
                        if (off)
                        {
                            DroneCam.Hide();
                            Say("Drone cam off.");
                        }
                        else
                        {
                            Say(DroneCam.Show(flyer) ?? "Drone cam on, top right of the screen (tbm drone cam off).");
                        }
                    }
                    else if (verb == "max")
                    {
                        int cap;
                        if (_params.Count > 2 && int.TryParse(_params[2], out cap))
                        {
                            Fleet.MaxDrones = Mathf.Clamp(cap, 1, 8);
                            GlobalSettings.Save();
                        }

                        Say("You may own up to " + Fleet.MaxDrones + " drones (the game allows 1). Change it: tbm drone max <1-8>");
                    }
                    else if (verb == "fleet")
                    {
                        int pick;
                        if (_params.Count > 2 && (_params[2] == "none" || int.TryParse(_params[2], out pick) && (Fleet.Selected = pick) >= 0))
                        {
                            if (_params[2] == "none") Fleet.Selected = 0;
                        }

                        var all = Fleet.List(flyer);
                        var cur = Fleet.Current(flyer);
                        if (all.Count == 0) Say("No drone or gyrocopter of yours is in the world.");
                        foreach (var f in all)
                        {
                            Say((cur != null && cur.Id == f.Id ? "> " : "  ") + f.Id + " " + f.Name + ": " + f.Loadout.Name + ", tier " + f.Loadout.MaxTier + (f.Available ? ", ready" : ", " + f.Unavailable));
                        }

                        Say("Pick one: tbm drone fleet <id>, or tbm drone fleet none (the nearest drone).");
                    }
                    else if (verb == "tender")
                    {
                        var tenderVerb = _params.Count > 2 ? _params[2].ToLowerInvariant() : "";
                        if (tenderVerb == "stop")
                        {
                            Tender.Stop("stopped");
                            Say("Tender stopped.");
                        }
                        else if (tenderVerb == "status")
                        {
                            Say(Tender.Status());
                        }
                        else if (tenderVerb == "crate")
                        {
                            Say(_params.Count > 3 && _params[3] == "base" ? Tender.SetCrateAt(Lumber.HasBase ? Lumber.BaseCrate : (Vector3i?)null) ?? "The lumber base crate is the drop-off." : Tender.SetCrate(flyer) ?? "That crate is the drop-off.");
                        }
                        else if (tenderVerb == "fill")
                        {
                            int fillN;
                            Say(Tender.FillTest(_params.Count > 3 && int.TryParse(_params[3], out fillN) ? fillN : 200));
                        }
                        else if (tenderVerb == "vehicle")
                        {
                            var arg = _params.Count > 3 ? _params[3].ToLowerInvariant() : "";
                            Say(arg == "clear" || arg == "none" ? Tender.ClearVehicle() : Tender.SetVehicle(flyer));
                        }
                        else if (tenderVerb == "full")
                        {
                            int pct;
                            if (_params.Count > 3 && int.TryParse(_params[3], out pct) && pct >= 0 && pct <= 100)
                            {
                                Tender.FullPercent = pct;
                            }

                            Say("The tender sets off when the carrier's storage is " + Tender.FullPercent + "% full (slots in use). Change it: tbm drone tender full <0-100>");
                        }
                        else if (tenderVerb == "reserve")
                        {
                            int keep;
                            if (_params.Count > 3 && int.TryParse(_params[3], out keep) && keep >= 0)
                            {
                                Tender.Reserve = keep;
                            }

                            Say("The tender leaves " + Tender.Reserve + " units of each lining stock (cobblestones, clay, small rocks, concrete mix) in the carrier. Change it: tbm drone tender reserve <n>");
                        }
                        else
                        {
                            Say(Tender.Start(flyer) ?? "Your drone sets off down the recorded tunnel line with what is in its storage (tbm drone tender stop).");
                        }
                    }
                    else if (verb == "stop")
                    {
                        Tender.Stop("stopped");
                        SurveySwarm.Stop("Survey stopped");
                        Fleet.StopAll<LumberJob>("stopped");
                        DroneLane.Stop("stopped");
                        Say("Stopped.");
                    }
                    else
                    {
                        Say("Usage: tbm drone lane [metres] [drone id] (your picked or nearest drone, or the one with that id, flies a straight lane the way you face), tbm drone jobs (what each drone is doing), tbm drone stop (it stays where it is), tbm drone home (it follows you again and comes back), tbm drone cam [off] (its camera in the corner of the screen), tbm drone map [off] (the minimap under it)");
                    }

                    return;
                }

                case "survey":
                    var what2 = _params.Count > 1 ? _params[1].ToLowerInvariant() : "";
                    var arg2 = _params.Count > 2 ? _params[2].ToLowerInvariant() : "";
                    if (what2 == "cost" && (arg2 == "on" || arg2 == "off"))
                    {
                        Survey.Charge = arg2 == "on";
                    }
                    else if (what2 == "ambush" && int.TryParse(arg2, out var ambushSeismic))
                    {
                        // tbm survey ambush <seismic %> [gpr %] [bandits %]: the chance of each of the four tries in a station read
                        SurveyAmbush.SeismicPercent = Mathf.Clamp(ambushSeismic, 0, 100);
                        int gprPercent, banditPercent;
                        if (_params.Count > 3 && int.TryParse(_params[3], out gprPercent))
                        {
                            SurveyAmbush.GprPercent = Mathf.Clamp(gprPercent, 0, 100);
                        }

                        if (_params.Count > 4 && int.TryParse(_params[4], out banditPercent))
                        {
                            SurveyAmbush.BanditPercent = Mathf.Clamp(banditPercent, 0, 100);
                        }

                        Say("Survey ambush, chance of each of 4 tries per station read: seismic " + SurveyAmbush.SeismicPercent + "%, radar " + SurveyAmbush.GprPercent + "%, bandits along " + SurveyAmbush.BanditPercent + "% (0 is off).");
                    }
                    else if (what2 == "stats")
                    {
                        Say(SurveyCheck.Stats());
                    }
                    else if (what2 == "forget" && _params.Count > 2)
                    {
                        ProjectRecords.EnsureLoadedPublic();
                        var forgetPlan = ProjectRecords.Plans.Find(p => p.Id == _params[2]);
                        Say(forgetPlan == null ? "No such plan (tbm plan list)." : "Forgot " + Survey.ForgetArea(forgetPlan) + " chunks of " + forgetPlan.Name + ".");
                    }
                    else if (what2 == "press")
                    {
                        // tbm survey press [plan id]: the SURVEY button of the map and the Surveys app, for testing without the laptop
                        ProjectRecords.EnsureLoadedPublic();
                        var pressPlan = _params.Count > 2 ? ProjectRecords.Plans.Find(p => p.Id == _params[2]) : null;
                        if (pressPlan != null)
                        {
                            ProjectRecords.SelectPlan(pressPlan);
                        }

                        var pressUi = LocalPlayerUI.GetUIForPrimaryPlayer();
                        if (pressUi == null)
                        {
                            Say("No player UI.");
                        }
                        else
                        {
                            PlanActions.RunSurvey(pressUi.xui);
                            Say("Pressed SURVEY (tbm drone jobs shows the drones).");
                        }
                    }
                    else if (what2 == "drones")
                    {
                        // tbm survey drones [0-8]: how many drones one survey uses (0: every free one), the Surveys app's "Survey drones" setting
                        int swarmN;
                        if (_params.Count > 2 && int.TryParse(_params[2], out swarmN))
                        {
                            Survey.SwarmDrones = Mathf.Clamp(swarmN, 0, 8);
                        }

                        Say("A survey uses " + (Survey.SwarmDrones == 0 ? "every free drone" : "up to " + Survey.SwarmDrones + " drones") + ".");
                    }
                    else if (what2 == "swarm" && _params.Count > 2)
                    {
                        // tbm survey swarm <plan id> [tier] [most drones]: the survey of the plan read by several drones at once
                        int swarmTier, swarmMost;
                        ProjectRecords.EnsureLoadedPublic();
                        var swarmPlan = ProjectRecords.Plans.Find(p => p.Id == _params[2]);
                        var swarmer = GameManager.Instance.World.GetPrimaryPlayer() as EntityPlayerLocal;
                        Say(swarmPlan == null || swarmer == null ? "No such plan (tbm plan list)." : SurveySwarm.Start(swarmer, swarmPlan, _params.Count > 3 && int.TryParse(_params[3], out swarmTier) ? swarmTier : 1, _params.Count > 4 && int.TryParse(_params[4], out swarmMost) ? swarmMost : 0) ?? "The survey of " + swarmPlan.Name + " is under way (tbm drone jobs, tbm drone stop).");
                    }
                    else if (what2 == "run" && _params.Count > 2)
                    {
                        int runTier;
                        Say(SurveyCheck.Run(_params[2], _params.Count > 3 && int.TryParse(_params[3], out runTier) ? runTier : 1));
                    }
                    else if (what2 == "flight" && (arg2 == "on" || arg2 == "off"))
                    {
                        SurveyFlight.Enabled = arg2 == "on";
                    }
                    else if (what2 == "flight" && (arg2 == "drone" || arg2 == "gyro"))
                    {
                        SurveyFlight.Enabled = true;
                        SurveyFlight.Drone = arg2 == "drone";
                        SurveyFlight.Gyro = arg2 == "gyro";
                    }
                    else if (what2 == "type" && (arg2 == "corridor" || arg2 == "box" || arg2 == "single"))
                    {
                        Survey.Pattern = arg2 == "box" ? 1 : arg2 == "single" ? 2 : 0;
                    }
                    else if (what2 == "lanes" && int.TryParse(arg2, out var sideLanes) && sideLanes >= 1 && sideLanes <= 4)
                    {
                        Survey.SideLanes = sideLanes;
                    }
                    else if (what2 == "drone" && (arg2 == "lidar" || arg2 == "survey"))
                    {
                        SurveyDrone.Current = arg2 == "lidar" ? SurveyDrone.Lidar : SurveyDrone.Survey;
                        Survey.TierCap = 2; // the drone now sets the depth; lift any cap
                    }
                    else if (what2 == "ore")
                    {
                        var which = System.Array.FindIndex(Survey.OreNames, n => n.StartsWith(arg2, System.StringComparison.Ordinal));
                        Survey.OreFilter = arg2.Length == 0 || arg2 == "all" ? -1 : which;
                        Survey.Version++;
                    }
                    else if (what2 == "tier" && (arg2 == "1" || arg2 == "2"))
                    {
                        Survey.AvailableTier = int.Parse(arg2);
                    }
                    else if (what2 == "station")
                    {
                        // test aid until the station block exists: read a disc round the player into the active plan's survey. tbm survey station [radius m, default 24] [seismic|gpr]
                        var stationUser = GameManager.Instance?.World?.GetPrimaryPlayer();
                        var stationPlan = ProjectRecords.ActivePlan ?? ProjectRecords.Plans.FindLast(p => p.HasEnd);
                        if (stationUser == null || stationPlan == null)
                        {
                            Say("Survey station: needs a plan (make one on the map first).");
                            return;
                        }

                        var stationRadius = 24;
                        var stationSet = Instrument.Surface | Instrument.Seismic;
                        for (var wi = 2; wi < _params.Count; wi++)
                        {
                            var word = _params[wi].ToLowerInvariant();
                            int r;
                            if (int.TryParse(word, out r) && r >= 4 && r <= 64)
                            {
                                stationRadius = r;
                            }
                            else if (word == "gpr")
                            {
                                stationSet = Instrument.Surface | Instrument.Gpr;
                            }
                        }

                        Say("Survey station: " + Survey.ReadDisc(stationPlan, stationUser.position, stationRadius, 2, stationSet));
                        return;
                    }
                    else if (what2 == "stations")
                    {
                        // the settings of the stations along a lane: tbm survey stations [radius 4-64] [overlap 0-0.9]
                        for (var wi = 2; wi + 1 < _params.Count; wi += 2)
                        {
                            float v;
                            if (!float.TryParse(_params[wi + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
                            {
                                continue;
                            }

                            if (_params[wi].ToLowerInvariant() == "radius")
                            {
                                SurveyStations.Radius = (int)v;
                            }
                            else if (_params[wi].ToLowerInvariant() == "overlap")
                            {
                                SurveyStations.Overlap = v;
                            }
                            else if (_params[wi].ToLowerInvariant() == "cache")
                            {
                                SurveyStations.CachePercent = (int)v;
                            }
                            else if (_params[wi].ToLowerInvariant() == "tolerance")
                            {
                                SurveyStations.CacheTolerance = v;
                            }
                            else if (_params[wi].ToLowerInvariant() == "rigspeed")
                            {
                                RigBonus.SpeedPercent = (int)v;
                            }
                        }

                        Say("Survey stations read " + SurveyStations.Radius + " m round; along a lane they stand at most " + SurveyStations.Spacing.ToString("0.#") + " m apart (" + (int)(SurveyStations.Overlap * 100f) + "% of a disc read twice). Placement bonus: a station within " + SurveyStations.CacheTolerance.ToString("0.0") + " m of its marker's centre has a " + SurveyStations.CachePercent + "% chance of a buried cache. Usage: tbm survey stations [radius 4-64] [overlap 0-0.9] [cache 0-100] [tolerance 0.2-5] [rigspeed 0-200]. A perfectly placed shaft rig digs " + RigBonus.SpeedPercent + "% faster. Applies to the next SURVEY (the markers) and the next read.");
                        return;
                    }
                    else if (what2 == "blur" && (arg2 == "on" || arg2 == "off"))
                    {
                        // test aid until an instrument makes probable readings itself: marks every ore run of the survey on show as probable (or exact again) and saves it
                        var marked = Survey.MarkOre(arg2 == "on");
                        Say("Survey: " + marked + " ore runs now " + (arg2 == "on" ? "probable" : "exact") + ".");
                    }

                    Say("Survey: " + (Survey.Charge ? "paid for in paper and gunpowder" : "free") + ", deepest tier " + Survey.AvailableTier + ", the " + SurveyDrone.Current.Name + ", " + (SurveyFlight.Enabled ? (SurveyFlight.Gyro ? "flown by your gyrocopter" : "flown by your drone") : "read from the ground") + ". Usage: tbm survey cost on|off, tbm survey tier 1|2, tbm survey flight on|off|drone|gyro, tbm survey type corridor|box|single, tbm survey lanes 1-4 (lanes either side of the plan line, now " + Survey.SideLanes + "), tbm survey drone lidar|survey");
                    return;

                case "screen":
                    {
                        var screenUser = GameManager.Instance?.World?.GetPrimaryPlayer();
                        if (screenUser == null)
                        {
                            Say("No player to open the screen for.");
                            return;
                        }

                        LaptopWindows.Show(TbmApps.Map.Index);
                        Laptop.OpenWindow(screenUser.PlayerUI);
                        Say("Laptop opened on the terminal map. Close the console (F1) to use it.");
                        return;
                    }

                case "diggers":
                    if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                    {
                        Say("The shaft digger registry lives on the host.");
                        return;
                    }

                    Say(ShaftDiggers.List.Count + " shaft digger(s) known:");
                    foreach (var dg in ShaftDiggers.List)
                    {
                        Say("  #" + dg.Id + " at " + dg.Pos + (dg.Spawned ? ", spawned by job " + dg.ParentJob : ", placed by hand") + ", settings " + (MachineSettings.HasDigger(dg.Id) ? "own" : "defaults"));
                    }

                    return;

                case "records":
                    if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                    {
                        Say("The project records live on the host.");
                        return;
                    }

                    foreach (var line in ProjectRecords.Report().Split('\n'))
                    {
                        Say(line);
                    }

                    return;

                case "plan":
                    // a way to build and read back multi-leg plans without the map: tbm plan list | extend <plan> <x> <z> | via <plan> <leg> <x> <z> | delnode <plan> <node id>
                    if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                    {
                        Say("The project records live on the host.");
                        return;
                    }

                    ProjectRecords.EnsureLoadedPublic();
                    var planVerb = _params.Count > 1 ? _params[1].ToLowerInvariant() : "list";
                    if (planVerb == "list")
                    {
                        foreach (var pl in ProjectRecords.Plans)
                        {
                            Say(pl.Id + " " + pl.Name + " " + pl.PlanStatus + ", " + pl.LegCount + " legs, current " + (pl.CurrentLegIndex + 1) + ", " + (int)pl.ChainLength + " m");
                            for (var ni = 0; ni < pl.Chain.Nodes.Count; ni++)
                            {
                                var nd = pl.Chain.Nodes[ni];
                                Say("    node " + nd.Id + " at " + nd.At.X + ", " + nd.At.Z);
                            }

                            for (var li = 0; li < pl.LegCount; li++)
                            {
                                var lg = pl.Chain.Legs[li];
                                Say("    leg " + (li + 1) + " " + lg.From + "->" + lg.To + " " + lg.Mode + " " + lg.Status + ", " + lg.Vias.Count + " vias");
                            }
                        }

                        return;
                    }

                    int sx, sz, sr;
                    if (planVerb == "site" && _params.Count > 3 && int.TryParse(_params[2], out sx) && int.TryParse(_params[3], out sz))
                    {
                        var siteWorld = GameManager.Instance != null ? GameManager.Instance.World : null;
                        var site = ProjectRecords.NewSite(new Vector3i(sx, siteWorld != null ? (int)siteWorld.GetHeightAt(sx, sz) : 64, sz), _params.Count > 4 && int.TryParse(_params[4], out sr) ? sr : 32, _params.Count > 5 ? string.Join(" ", _params.GetRange(5, _params.Count - 5).ToArray()) : "");
                        Say(site.Name + " (" + site.Id + ") marked at " + sx + ", " + sz + ", radius " + site.SiteRadius + " m.");
                        return;
                    }

                    int nr0, nr1, nr2, nr3;
                    if (planVerb == "newroad" && _params.Count > 5 && int.TryParse(_params[2], out nr0) && int.TryParse(_params[3], out nr1) && int.TryParse(_params[4], out nr2) && int.TryParse(_params[5], out nr3))
                    {
                        // a test verb: a straight road plan between two columns, with no vias (the build follows the plan's own survey, so copy one to TunnelBoringMod.survey.<id>.txt to test it)
                        var rp = ProjectRecords.NewPlan(new Vector3i(nr0, 64, nr1), "road");
                        ProjectRecords.SetPlanEnd(rp, new Vector3i(nr2, 64, nr3));
                        Say(rp.Name + " (" + rp.Id + ") is a straight road from " + nr0 + ", " + nr1 + " to " + nr2 + ", " + nr3 + ".");
                        return;
                    }

                    var target = _params.Count > 2 ? ProjectRecords.Plans.Find(x => x.Id.ToLowerInvariant() == _params[2].ToLowerInvariant() || x.Name.ToLowerInvariant().Replace(" ", "") == _params[2].ToLowerInvariant()) : null;
                    if (target == null)
                    {
                        Say("Name a plan by its id (tbm plan list), for example BD-P01.");
                        return;
                    }

                    int a1, a2, a3;
                    if (planVerb == "extend" && _params.Count > 4 && int.TryParse(_params[3], out a1) && int.TryParse(_params[4], out a2))
                    {
                        Say(ProjectRecords.ExtendPlan(target, new Vector3i(a1, target.End.y, a2)) ? "Extended; " + target.Name + " has " + target.LegCount + " legs." : "Could not extend it.");
                    }
                    else if (planVerb == "via" && _params.Count > 5 && int.TryParse(_params[3], out a1) && int.TryParse(_params[4], out a2) && int.TryParse(_params[5], out a3))
                    {
                        Say(ProjectRecords.InsertPlanVia(target, a1 - 1, new Vector3i(a2, target.End.y, a3)) ? "Via added." : "Could not add it (built leg or no such leg).");
                    }
                    else if (planVerb == "delnode" && _params.Count > 3 && int.TryParse(_params[3], out a1))
                    {
                        Say(ProjectRecords.DeletePlanNode(target, a1) ? "Node deleted." : "Could not delete it.");
                    }
                    else if (planVerb == "mode" && _params.Count > 3 && (_params[3] == "tunnel" || _params[3] == "runway" || _params[3] == "road"))
                    {
                        Say(ProjectRecords.SetPlanMode(target, _params[3]) ?? target.Name + " is now a " + _params[3] + ".");
                    }
                    else if (planVerb == "roadbuild")
                    {
                        Say(RoadBuild.Build(target));
                    }
                    else if (planVerb == "roadcheck")
                    {
                        Say(RoadBuild.Check(target));
                    }
                    else if (planVerb == "roadrepair")
                    {
                        Say(RoadBuild.Repair(target));
                    }
                    else if (planVerb == "roadundo")
                    {
                        Say(RoadBuild.Undo(target));
                    }
                    else if (planVerb == "ridge")
                    {
                        double ridgeLength = 120, ridgeWidth = 9, ridgeDrop = 2;
                        if (_params.Count > 3) { double.TryParse(_params[3], out ridgeLength); }
                        if (_params.Count > 4) { double.TryParse(_params[4], out ridgeWidth); }
                        if (_params.Count > 5) { double.TryParse(_params[5], out ridgeDrop); }
                        Say(RidgeScan.Run(target, ridgeLength, ridgeWidth, ridgeDrop));
                    }
                    else if (planVerb == "road")
                    {
                        Say(RoadPlanner.Plan(target));
                    }
                    else
                    {
                        Say("Usage: tbm plan list | extend <plan> <x> <z> | via <plan> <leg> <x> <z> | delnode <plan> <node id> | mode <plan> <tunnel|runway|road> | road <plan> | roadbuild <plan> | roadundo <plan> | site <x> <z> [radius] [purpose]");
                    }

                    return;

                case "project":
                    if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                    {
                        Say("The project records live on the host.");
                        return;
                    }

                    var what = _params.Count > 1 ? _params[1].ToLowerInvariant() : "";
                    var pname = _params.Count > 2 ? string.Join(" ", _params.GetRange(2, _params.Count - 2).ToArray()) : "";
                    var world0 = GameManager.Instance != null ? GameManager.Instance.World : null;
                    if (what == "rename" && pname.Length > 0 && ProjectRecords.RenameCurrent(pname))
                    {
                        Say("Current project is now called " + pname + ".");
                    }
                    else if (what == "new" && pname.Length > 0 && world0 != null)
                    {
                        var created = ProjectRecords.NewProject(pname, world0.worldTime);
                        ProjectRecords.Save();
                        Say("Started project " + created.Name + " (" + created.Code + ").");
                    }
                    else
                    {
                        Say("Usage: tbm project rename <name>  or  tbm project new <name>");
                    }

                    return;

                case "look":
                    var viewer = GameManager.Instance != null && GameManager.Instance.World != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
                    if (viewer == null || !viewer.HitInfo.bHitValid)
                    {
                        Say("Aim at a block first (within reach), then run tbm look.");
                        return;
                    }

                    var at = viewer.HitInfo.hit.blockPos;
                    var lw = GameManager.Instance.World;
                    Say("Aiming at: " + Block.list[lw.GetBlock(at).type].GetBlockName());
                    if (_params.Count < 2 || !_params[1].EqualsCaseInsensitive("more"))
                    {
                        return;     // "tbm look more" lists everything around it
                    }

                    Say("Looking at " + at + ", you face " + viewer.rotation.y.ToString("0") + " degrees (0 = +Z, 90 = +X).");
                    for (var dy = 2; dy >= -2; dy--)
                    {
                        var rowText = new StringBuilder("y" + (dy >= 0 ? "+" : "") + dy + ":");
                        var any = false;
                        for (var dz = -2; dz <= 2; dz++)
                        {
                            for (var dx = -2; dx <= 2; dx++)
                            {
                                var p = new Vector3i(at.x + dx, at.y + dy, at.z + dz);
                                if (lw.GetChunkFromWorldPos(p) == null)
                                {
                                    continue;
                                }

                                var bv = lw.GetBlock(p);
                                if (bv.isair)
                                {
                                    continue;
                                }

                                any = true;
                                rowText.Append("  (" + dx + "," + dz + ") " + Block.list[bv.type].GetBlockName() + " r" + bv.rotation);
                            }
                        }

                        Say(any ? rowText.ToString() : rowText + " all air");
                    }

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
                case "redo":
                case "history":
                    if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                    {
                        Say("Undo, redo and history are only available on the server / in single-player.");
                        return;
                    }

                    if (sub == "history")
                    {
                        Say(BoringJobs.HistoryReport());
                        return;
                    }

                    int jobArg = 0, amountArg = 0;
                    foreach (var word in _params.GetRange(1, _params.Count - 1))
                    {
                        int number;
                        if (word.ToLowerInvariant() == "step")
                        {
                            amountArg = -1;
                        }
                        else if (word.ToLowerInvariant() == "program")
                        {
                            amountArg = 0;
                        }
                        else if (int.TryParse(word, out number))
                        {
                            // The first number is a job id if one is known by that number, otherwise it is metres.
                            if (jobArg == 0 && (sub == "redo" || BoringJobs.IsKnownJob(number)))
                            {
                                jobArg = number;
                            }
                            else
                            {
                                amountArg = number;
                            }
                        }
                        else
                        {
                            Say("Usage: tbm undo [job] [step|<metres>]   tbm redo [job]   tbm history");
                            return;
                        }
                    }

                    Say(sub == "undo" ? BoringJobs.ConsoleUndo(jobArg, amountArg) : BoringJobs.ConsoleRedo(jobArg));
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

        private static List<BlockChangeInfo> lastSmoothUndo;

        /// <summary>Test for smoothing an unlined floor into a ramp: "tbm smoothfloor [run] [rise] [width]" ramps the floor ahead of the
        /// player (axis-snapped) over run columns, rising rise blocks (0..1), width columns wide; "tbm smoothfloor undo" restores it.
        /// Logs every density before, requested and read back, so the mesher arithmetic can be checked against the real game.</summary>
        private static void SmoothFloorTest(List<string> p)
        {
            var w = GameManager.Instance.World;
            var me = w?.GetPrimaryPlayer();
            if (me == null)
            {
                return;
            }

            if (p.Count > 1 && p[1].ToLowerInvariant() == "undo")
            {
                if (lastSmoothUndo == null)
                {
                    Say("Nothing to undo.");
                    return;
                }

                GameManager.Instance.SetBlocksRPC(lastSmoothUndo);
                lastSmoothUndo = null;
                Say("Floor restored.");
                return;
            }

            int run = 4, width = 0;
            double rise = 1.0;
            if (p.Count > 1) int.TryParse(p[1], out run);
            if (p.Count > 2) double.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rise);
            if (p.Count > 3) int.TryParse(p[3], out width);
            run = System.Math.Max(1, System.Math.Min(32, run));
            width = System.Math.Max(0, System.Math.Min(15, width)); // 0 = the whole open floor
            rise = System.Math.Max(0.0, System.Math.Min(1.0, rise));

            var fwd = me.GetForwardVector();
            var alongX = System.Math.Abs(fwd.x) >= System.Math.Abs(fwd.z);
            var dir = alongX ? new Vector3i(fwd.x >= 0 ? 1 : -1, 0, 0) : new Vector3i(0, 0, fwd.z >= 0 ? 1 : -1);
            var side = alongX ? new Vector3i(0, 0, 1) : new Vector3i(1, 0, 0);
            var origin = new Vector3i(me.position);
            var changes = new List<BlockChangeInfo>();
            var undo = new List<BlockChangeInfo>();
            var rows = new List<string>();
            var occupiedCount = 0;

            // Air or a small piece (upright, wall torch, ladder): not terrain and not a full cube.
            bool Small(BlockValue bv) => bv.isair || (!bv.Block.shape.IsTerrain() && !bv.Block.shape.IsSolidCube);

            // The floor cell of a column (first non-air cell going down from the player's height) when it is terrain with two air cells above it.
            bool Eligible(Vector3i col, out Vector3i floor, out string why, out bool occupied)
            {
                floor = col;
                while (floor.y > 1 && Small(w.GetBlock(floor)))
                {
                    floor.y--; // air and small pieces (torches, uprights) are looked through to the floor below
                }

                var fbv = w.GetBlock(floor);
                var abv = w.GetBlock(floor + Vector3i.up);
                var bbv = w.GetBlock(floor + Vector3i.up * 2);
                why = "floor y" + floor.y + " " + fbv.Block.GetBlockName() + ", above " + abv.Block.GetBlockName() + " / " + bbv.Block.GetBlockName();
                // A frame upright, torch or other small piece may stand in the cell above the floor: the floor under it is still raised (density only, the piece stays)
                occupied = !abv.isair;
                return floor.y >= origin.y - 3 && fbv.Block.shape.IsTerrain() && Small(abv) && Small(bbv);
            }

            for (var i = 0; i < run; i++)
            {
                var s = FloorSmoothMath.ColumnHeight(i, run, rise);
                var d = FloorSmoothMath.DensityAbove(s, out var solid);
                var row = origin + dir * (i + 1);
                var start = 0;
                var found = false;
                foreach (var cand in new[] { 0, 1, -1, 2, -2 })
                {
                    if (Eligible(row + side * cand, out _, out _, out _))
                    {
                        start = cand;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    Eligible(row, out _, out var whyRow, out _);
                    Say("Row " + (i + 1) + ": no open terrain floor near the middle (" + whyRow + ").");
                    continue;
                }

                // grow outward from the first open column while the floor stays open, up to the width given (0 = no limit but 15)
                var lo = start;
                var hi = start;
                var cap = width == 0 ? 15 : width;
                while (hi - lo + 1 < cap)
                {
                    var grew = false;
                    if (Eligible(row + side * (hi + 1), out _, out _, out _))
                    {
                        hi++;
                        grew = true;
                    }

                    if (hi - lo + 1 < cap && Eligible(row + side * (lo - 1), out _, out _, out _))
                    {
                        lo--;
                        grew = true;
                    }

                    if (!grew)
                    {
                        break;
                    }
                }

                for (var j = lo; j <= hi; j++)
                {
                    Eligible(row + side * j, out var f, out _, out var occ);
                    var a = f + Vector3i.up;
                    undo.Add(occ ? new BlockChangeInfo(a, w.GetDensity(a.x, a.y, a.z), true) : new BlockChangeInfo(a, w.GetBlock(a), w.GetDensity(a.x, a.y, a.z)));
                    if (occ)
                    {
                        changes.Add(new BlockChangeInfo(a, d, true)); // density only, forced past the clamp for non-terrain cells
                        occupiedCount++;
                    }
                    else
                    {
                        changes.Add(new BlockChangeInfo(a, solid ? w.GetBlock(f) : BlockValue.Air, d));
                    }
                }

                if (i == 0)
                {
                    // cross-section of the first row for the log: offsets across, height down; T terrain, . air, # other block; then the density
                    Eligible(row + side * lo, out var cf, out _, out _);
                    for (var y = cf.y + 3; y >= cf.y - 1; y--)
                    {
                        var line = new System.Text.StringBuilder("smoothfloor: section y" + y + ":");
                        for (var o = lo - 3; o <= hi + 3; o++)
                        {
                            var cp = row + side * o;
                            cp.y = y;
                            var cb = w.GetBlock(cp);
                            line.Append(' ').Append(cb.isair ? '.' : cb.Block.shape.IsTerrain() ? 'T' : '#').Append(w.GetDensity(cp.x, cp.y, cp.z));
                        }

                        Tbm.Log.Out(line.ToString());
                    }
                }

                rows.Add("row " + (i + 1) + ": " + (hi - lo + 1) + " wide, offsets " + lo + ".." + hi + " from the middle, d" + d + " s=" + s.ToString("0.00"));
            }

            foreach (var r in rows)
            {
                Tbm.Log.Out("smoothfloor: " + r);
            }

            if (changes.Count == 0)
            {
                Say("No columns could be smoothed; stand on an unlined floor facing along the tunnel.");
                return;
            }

            lastSmoothUndo = undo;
            GameManager.Instance.SetBlocksRPC(changes);
            foreach (var c in changes)
            {
                var q = c.blockValueRef.BlockPosition;
                Tbm.Log.Out("smoothfloor: " + q + " wanted d" + c.density + " read back d" + w.GetDensity(q.x, q.y, q.z));
            }

            Say("Smoothed " + changes.Count + " columns (" + occupiedCount + " under uprights or torches), run " + run + ", rise " + rise.ToString("0.00") + ". See the log lines 'smoothfloor:'. Undo: tbm smoothfloor undo.");
        }

        private static void Say(string line)
        {
            SingletonMonoBehaviour<SdtdConsole>.Instance.Output(line);
            Tbm.Log.Out($"console: {line}"); // the client log keeps the output too
        }
    }
}

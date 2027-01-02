using System;
using System.Collections.Generic;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>
    /// The one list of console commands: "tbm help" prints from it and Documentation/Console.md is written from it (ConsoleHelpTests fails when the two
    /// differ, or when ConsoleCmdTbm has a sub-command that is not listed here). Uses no game types, so the tests compile it in.
    /// </summary>
    public static class ConsoleHelp
    {
        public struct Entry
        {
            public string Usage;
            public string Text;
            public bool Test; // a developer or test aid: not part of normal play
        }

        public sealed class Topic
        {
            public string Key;
            public string Title;
            public string[] Notes = new string[0];
            public Entry[] Entries;
        }

        private static Entry C(string usage, string text) => new Entry { Usage = usage, Text = text };

        private static Entry T(string usage, string text) => new Entry { Usage = usage, Text = text, Test = true };

        public static readonly Topic[] Topics =
        {
            new Topic
            {
                Key = "tunnel", Title = "Tunnel boring: programs and jobs",
                Notes = new[] { "Pick a program here, then start it from the machine." },
                Entries = new[]
                {
                    C("tbm", "Show the selected program."),
                    C("tbm list", "List the preset programs."),
                    C("tbm select <number>", "Pick a preset for the next Start."),
                    C("tbm program <tokens>", "Set your own program. Token list: tbm help tokens"),
                    C("tbm status", "Running jobs and the last events. Host or single player."),
                    C("tbm history", "Programs run this session and their state. Host or single player."),
                    C("tbm undo [job] [step or metres]", "Take back the newest program (or that job): all of it, its last step, or the last N metres. Refunds supplies."),
                    C("tbm redo [job]", "Replay the oldest undone program (or that job)."),
                    C("tbm carrier away on|off", "Keep carrier jobs running with no player near, or pause them."),
                    C("tbm smoothslopes on|off", "Ramp the steps of unlined slopes into smooth floor and ceiling. On by default."),
                    C("tbm key <key name>", "Key that opens the TBM window while riding, for example P or F6."),
                    C("tbm heading <0..7>", "Turn every program by compass steps. 4 flips the direction."),
                    C("tbm height <metres>", "Carrier height above the floor for the next job. -1 measures it."),
                    C("tbm diggers", "List the shaft diggers the host knows about."),
                    C("tbm farterrain [on|off|status|clear|paint on|off]", "Show your earthworks and roads in the distance (experiment). Records the ground near you; on by default."),
                    T("tbm farterrain probe <x> <z>", "Far terrain heights at a point: held, the world's own, drawn and paving."),
                },
            },
            new Topic
            {
                Key = "tokens", Title = "Program tokens (for tbm program)",
                Notes = new[] { "Example: tbm program N100 NE50 L90/8 F50 D1:4x*", "* means until stopped." },
                Entries = new[]
                {
                    C("N NE E SE S SW W NW <metres or *>", "Go that way. Example: N100"),
                    C("F <metres or *>", "Go forward."),
                    C("L<degrees>/<radius>  R<degrees>/<radius>", "Turn left or right from the current heading. Example: L90/8"),
                    C("U<metres or *>  D<metres or *>", "Straight up or down."),
                    C("U<rise>:<run>x<metres or *>  D<rise>:<run>x<metres or *>", "Slope. Grades 1:8 1:6 1:4 1:3 1:2 1:1. Climbing is at most 1:3."),
                    C("M <metres or *>  MD <metres or *>", "Manhole up or down (its own shaft job)."),
                    C("M options :L :R :A", "Which side of the tunnel: left, right, auto."),
                    C("M option :3 to :24", "Hallway length in metres."),
                    C("M options :s :c :-", "Lining: cobblestone, concrete, none."),
                    C("M options :dw :di :ds", "Door: wood, iron, steel."),
                },
            },
            new Topic
            {
                Key = "shafts", Title = "Round shafts",
                Entries = new[]
                {
                    C("tbm round", "Show the round shaft settings."),
                    C("tbm round on|off", "A new lined shaft with one level or bedrock chamber at most gets a round inside."),
                    C("tbm round steps|rails", "Ladder style: step irons or railed."),
                    T("tbm round test <depth> [levels]", "Dig a test shaft. Write levels with ; for : (example ;Y8;XE)."),
                    T("tbm round climb <0..3>", "Climb a test shaft made with round test."),
                    T("tbm round tunnel <program>", "Start a digger 12 m north of you, 20 m down, running the program."),
                    T("tbm round map <x> <y> <z>", "Write the blocks around a point to the log."),
                },
            },
            new Topic
            {
                Key = "plan", Title = "Route plans, roads and project records",
                Notes = new[] { "Plan ids look like BD-P01: see tbm plan list. Host or single player." },
                Entries = new[]
                {
                    C("tbm screen", "Open the laptop on the terminal map."),
                    C("tbm plan list", "Every plan with its nodes and legs."),
                    C("tbm plan extend <plan> <x> <z>", "Add a leg to a plan."),
                    C("tbm plan via <plan> <leg> <x> <z>", "Add a via point to a leg."),
                    C("tbm plan delnode <plan> <node id>", "Delete a node."),
                    C("tbm plan mode <plan> tunnel|runway|road", "Change what kind of plan it is."),
                    C("tbm plan site <x> <z> [radius] [purpose]", "Mark a site."),
                    C("tbm plan build <plan> <leg> [size] [lining] [frame] [frame every] [torch every]", "Show or set a tunnel leg's build. Size 0-10 (as the carrier's list), lining 0-2, frame 0-3."),
                    C("tbm plan road <plan>", "Plan a road route."),
                    C("tbm plan roadbuild <plan>", "Build the road."),
                    C("tbm plan roadcheck <plan>", "Check the built road."),
                    C("tbm plan roadrepair <plan>", "Repair the built road."),
                    C("tbm plan roadundo <plan>", "Remove the built road."),
                    C("tbm plan ridge <plan> [length] [width] [drop]", "Scan for ridges. Defaults 120 9 2."),
                    T("tbm plan newroad <x1> <z1> <x2> <z2>", "Make a straight road plan between two points."),
                    C("tbm records", "Projects, alignments and the newest tunnel sections."),
                    C("tbm project new <name>", "Start a new project."),
                    C("tbm project rename <name>", "Rename the current project."),
                },
            },
            new Topic
            {
                Key = "survey", Title = "Surveys",
                Entries = new[]
                {
                    C("tbm survey", "Show the survey settings."),
                    C("tbm survey type corridor|box|single", "Survey pattern."),
                    C("tbm survey lanes <1..4>", "Lanes either side of the plan line."),
                    C("tbm survey flight on|off|drone|gyro", "Fly the survey (and with what), or read it from the ground."),
                    C("tbm survey drone lidar|survey", "Which survey drone."),
                    C("tbm survey drones <0..8>", "Drones used by one survey. 0 is every free one."),
                    C("tbm survey tier 1|2", "Deepest survey on offer."),
                    C("tbm survey cost on|off", "Survey costs paper (and gunpowder for the deep one), or is free."),
                    C("tbm survey ore <name or all>", "Show only one ore."),
                    C("tbm survey stations [radius n] [overlap n] [cache n] [tolerance n] [rigspeed n]", "Station settings. Ranges: 4-64, 0-0.9, 0-100, 0.2-5, 0-200."),
                    C("tbm survey ambush <seismic %> [radar %] [bandit %]", "Ambush chances for a station read. 0 is off."),
                    C("tbm survey swarm <plan> [tier] [drones]", "Survey a plan with several drones at once."),
                    C("tbm survey forget <plan>", "Throw away the survey of a plan."),
                    T("tbm survey press [plan]", "Press the SURVEY button without the laptop."),
                    T("tbm survey run <plan> [tier]", "Forget the plan's survey and fly it again."),
                    T("tbm survey station [radius 4..64] [seismic or gpr]", "Read a disc around you into the active plan."),
                    T("tbm survey stats", "Checksum figures of the survey data."),
                    T("tbm survey blur on|off", "Mark ore readings probable, or exact."),
                },
            },
            new Topic
            {
                Key = "drone", Title = "Drones",
                Entries = new[]
                {
                    C("tbm drone fleet", "List your drones and gyrocopters."),
                    C("tbm drone fleet <id or none>", "Pick the one that takes orders. none means the nearest."),
                    C("tbm drone jobs", "What each drone is doing."),
                    C("tbm drone stop", "Stop survey, tender, lumber and lane jobs. Drones stay where they are."),
                    C("tbm drone home", "The drone follows you again and comes back."),
                    C("tbm drone standaside on|off", "A following drone keeps out of the way while you mine or fight."),
                    C("tbm drone lane [metres] [id]", "Fly a straight lane the way you face. Default 400 m."),
                    C("tbm drone lanes [metres]", "Every drone flies a lane at once. Default 150 m."),
                    C("tbm drone cam [off]", "Drone camera in the corner of the screen."),
                    C("tbm drone map [off]", "Minimap under the drone camera."),
                    C("tbm drone view <2..8>", "View distance of the drone camera, in chunks."),
                    C("tbm drone size <256..1024>", "Picture width in pixels."),
                    C("tbm drone follow <0.5..8>", "Third person distance in metres."),
                    C("tbm drone altitude <10..150>", "Cruise height above ground and buildings."),
                    C("tbm drone max <1..8>", "How many drones you may own (the game allows 1)."),
                    C("tbm drone owned [prune]", "Every drone counted as yours. prune forgets the lost ones."),
                    C("tbm drone apart on|off", "Drones with jobs keep apart."),
                    C("tbm drone jobstop <id>", "End one drone's job."),
                },
            },
            new Topic
            {
                Key = "tender", Title = "Drone tender (hauls the carrier's storage)",
                Entries = new[]
                {
                    C("tbm drone tender", "Send your drone down the tunnel with what is in its storage."),
                    C("tbm drone tender stop", "Stop it."),
                    C("tbm drone tender status", "Show its state."),
                    C("tbm drone tender crate [base]", "Set the drop-off crate. base uses the lumber base crate."),
                    C("tbm drone tender vehicle [clear]", "Set or clear the vehicle."),
                    C("tbm drone tender full <0..100>", "Set off when the carrier's storage is this full."),
                    C("tbm drone tender reserve <n>", "Lining stock left in the carrier."),
                    T("tbm drone tender fill [n]", "Put test items in the storage."),
                },
            },
            new Topic
            {
                Key = "lumber", Title = "Lumberjack drones",
                Entries = new[]
                {
                    C("tbm lumber base", "Aim at a crate: drones unload into it, and saw gas goes there."),
                    C("tbm lumber start [radius] [drones]", "Fell trees around where you stand. Defaults 40 m, 1 drone."),
                    C("tbm lumber stop", "Stop."),
                    C("tbm lumber replant [on|off]", "Plant a sapling where a tree was felled."),
                    C("tbm lumber carry <wood>", "Wood a drone holds before unloading. 0 is until full."),
                    C("tbm lumber tiers", "Show the drone tiers and their tools."),
                    T("tbm lumber crate", "Place a base crate."),
                    T("tbm lumber arm [quality] [fuel]", "Put a chainsaw in each free drone."),
                    T("tbm lumber gas [n]", "Put gas cans in the base crate. Default 300."),
                    T("tbm lumber give <item> [n] [quality] [crate]", "Items: axe steelaxe saw shovel steelshovel auger kit mix."),
                    T("tbm lumber wear <percent left>", "Wear down the tools in the drones."),
                    T("tbm lumber tier <0..6>", "Treat every drone as this tier. 0 is its own."),
                },
            },
            new Topic
            {
                Key = "gyro", Title = "Gyrocopter autopilot",
                Notes = new[] { "Sit in the driver's seat with an autopilot fitted. Backspace or P takes the controls back." },
                Entries = new[]
                {
                    C("tbm gyro auto [height]", "Hold your heading at this height above ground."),
                    C("tbm gyro to <x> <z> [height]", "Fly to a point. Autopilot tier 4."),
                    C("tbm gyro takeoff [height]", "Take off by itself. Tier 5."),
                    C("tbm gyro land", "Find a strip and land. Tier 5."),
                    C("tbm gyro pattern [landings]", "Fly the runway circuit. Tier 5."),
                    C("tbm gyro rings on|off", "Training rings round the runway pattern."),
                    C("tbm gyro off", "Autopilot off."),
                    C("tbm flight rules off|bloodmoon", "Let autopilots fly any time, or ground them on the blood moon."),
                    T("tbm gyro engineout", "Simulate an engine failure. Tier 5."),
                    T("tbm gyro finaltune [on|off]", "Show or switch the power-off final."),
                    T("tbm gyro finaltune <glide nose> <flare nose> [flare height] [cut distance]", "Tune the power-off final."),
                    T("tbm gyro glidetest <nose angle> [floor height]", "Power off and log speed and sink."),
                    T("tbm gyro geometry", "Report the landing gear geometry."),
                },
            },
            new Topic
            {
                Key = "gate", Title = "Flight gates (rings and markers)",
                Entries = new[]
                {
                    C("tbm gate lane [spacing] [height]", "A chain along the plan's survey path: rings in the gyro, markers on foot."),
                    C("tbm gate skip", "Give up the next gate."),
                    C("tbm gate ground [metres ahead]", "A floating marker to walk into."),
                    C("tbm gate ring [metres ahead] [radius]", "A ring in the air at your height."),
                    C("tbm gate auto on|off", "Make gates when a survey starts from the ground or gyro."),
                    C("tbm gate clear", "Remove all gates."),
                },
            },
            new Topic
            {
                Key = "runway", Title = "Runways",
                Notes = new[] { "CAREFUL: tbm runway with no arguments BUILDS a runway in front of you. Host only." },
                Entries = new[]
                {
                    C("tbm runway [length] [width] [grade %]", "Build ahead of you. Length 30-1000 (80), width 5-21 (9), grade 0-3 (1.5)."),
                    C("tbm runway between <x1> <z1> <x2> <z2> [width]", "Build between two points."),
                    C("tbm runway list", "List runways."),
                    C("tbm runway undo [number]", "Remove a runway."),
                    C("tbm runway repair [number]", "Repair a runway."),
                    C("tbm runway name [number] <text>", "Name it."),
                    C("tbm runway home [number]", "Make it your home field."),
                    C("tbm runway obstacles [number]", "List trees and buildings in the approach."),
                    C("tbm runway profile [number]", "Show the height profile."),
                    C("tbm runway mark [off]", "Amber markers over obstructions."),
                    C("tbm runway rails on|off", "Guard rails along built roads."),
                    T("tbm runway probe", "Report the ground under you."),
                    T("tbm runway hold on|off", "Hold the stability check while blocks are set."),
                },
            },
            new Topic
            {
                Key = "worksite", Title = "Worksites (staked construction)",
                Entries = new[]
                {
                    C("tbm worksite show [plan] [leg]", "Stake a road, runway or tunnel leg (the active plan's current leg if none)."),
                    C("tbm worksite hide", "Remove the boxes."),
                    C("tbm camp [remove]", "Where the camp is; remove takes it down once it is empty. Removing: host only."),
                    C("tbm worksite status", "Read each section."),
                    T("tbm worksite check", "Dry run of the levelling: what would stop the drones. Host only."),
                    C("tbm worksite section <metres>", "Section length, 20-300. Run show again to re-cut."),
                    C("tbm worksite clear [section] [drones]", "Drones clear the trees. 0 is the next uncleared section."),
                    C("tbm worksite stop [section]", "Stop the drones."),
                    C("tbm worksite cost <columns per mix>", "Concrete mix used. 0 is free."),
                    C("tbm worksite rate <columns per second> [per tier]", "Building speed."),
                    C("tbm worksite rails on|off", "Guard rail stage on new roads (unfinished, off)."),
                    C("tbm worksite raildrop <blocks>", "Drop that calls for a guard rail."),
                    T("tbm worksite railaxis x|z", "Which way the rail model lies."),
                    T("tbm worksite test <x1> <z1> <x2> <z2> [width]", "Stake a strip without a plan."),
                    T("tbm worksite testroad <width> <x1> <z1> <x2> <z2> ...", "Stake a road without a plan."),
                    T("tbm worksite plant <block> <x> <z>", "Put a block on the ground."),
                },
            },
            new Topic
            {
                Key = "forest", Title = "Forest, trees and mushrooms",
                Notes = new[] { "In your own or a hosted game." },
                Entries = new[]
                {
                    C("tbm forest", "Forest cycle status."),
                    C("tbm forest on|off", "Switch the forest cycle."),
                    C("tbm forest speed <0.1..100>", "How fast it runs."),
                    C("tbm forest here", "What the cycle knows about this spot."),
                    C("tbm forest trees", "Tree record: census and check."),
                    T("tbm forest skip <days>", "Jump ahead."),
                    T("tbm forest fire [big]", "Start a forest-cycle fire here."),
                    T("tbm trees grow [radius]", "Grow each wild tree near you one stage."),
                    T("tbm mushroom ripen [radius]", "Move planted mushrooms on a stage."),
                },
            },
            new Topic
            {
                Key = "fire", Title = "Fire",
                Notes = new[] { "In your own or a hosted game." },
                Entries = new[]
                {
                    C("tbm fire", "Status: wind, rain, what is burning."),
                    C("tbm fire level light|standard|realistic", "How much burns and is drawn."),
                    C("tbm fire natural [on|off]", "Lightning fires."),
                    C("tbm fire out", "Put everything out."),
                    T("tbm fire light [row|house]", "Light the nearest thing, the test row, or a building."),
                    T("tbm fire tree [explode]", "Light a tree."),
                    T("tbm fire car [flare|blast|burn]", "Light a parked vehicle."),
                    T("tbm fire explode", "Explode the nearest burning tall conifer."),
                    T("tbm fire strike", "Lightning 25 m ahead of you."),
                    T("tbm fire stand", "Find the biggest stand of trees."),
                    T("tbm fire loose", "Clear pieces left hanging in the air."),
                    T("tbm fire mortal", "God mode off."),
                    T("tbm fire size <0.2..8>", "Flame size."),
                    T("tbm fire reach <0.3..3>", "Fire reach."),
                    T("tbm fire list", "Fire and smoke particle names."),
                    T("tbm fire flame <particle>", "Change the flame particle."),
                    T("tbm fire parts <particle>", "Write a particle's parts to the log."),
                    T("tbm fire row <names,comma,separated>", "Place a test row. Start with clear, to remove trees first."),
                    T("tbm fire check", "Report the test row."),
                    T("tbm fire perf", "Timing report."),
                    T("tbm fire verify", "Self check."),
                    T("tbm fire freeze [off]", "Freeze the fire."),
                    T("tbm fire hide <parts or none>", "Leave out fire parts."),
                },
            },
            new Topic
            {
                Key = "laptop", Title = "Laptop and shared core (fieldbook, fbc)",
                Notes = new[] { "Use fieldbook, not fb: the game has its own fb command." },
                Entries = new[]
                {
                    C("fieldbook open", "Open the laptop without holding it."),
                    C("fieldbook battery [percent]", "Show or set the held laptop's battery."),
                    C("fieldbook signal", "Link strength to every carrier, digger and drone."),
                    T("fieldbook laptop", "Show the held model's placement."),
                    T("fieldbook laptop pos|rot|hand <x> <y> <z>", "Move the held model."),
                    T("fieldbook laptop scale <n>", "Size of the held model."),
                    T("fieldbook laptop hand off", "Detach it from the hand."),
                    T("fieldbook laptop reset", "Default placement."),
                    T("fieldbook laptop dump", "Write the screen layout to the log."),
                    C("fbc", "Core version, installed child mods, stray DLL check."),
                },
            },
            new Topic
            {
                Key = "dev", Title = "Developer tools (test copies only)",
                Notes = new[] { "These change the world or internal settings. Use them on a test save." },
                Entries = new[]
                {
                    T("tbm look [more]", "Name the block you aim at; more: everything around it."),
                    T("tbm probe", "List the blocks around your feet."),
                    T("tbm ladder|hatch|door|torch <n>", "Rotation offsets for built pieces. ladder 0-31, the others 0-3."),
                    T("tbm plate <0..23>", "Plate rotation."),
                    T("tbm findprism", "Search for prism shapes."),
                    T("tbm findslopes", "Search for slope shapes."),
                    T("tbm shapes", "Frame fit report."),
                    T("tbm testframe", "Place a test frame 3 m ahead."),
                    T("tbm testpad [size]|redo|undo", "Level and clear a square ahead of you (16-128 m, 64). redo levels the last one again."),
                    T("tbm smoothfloor [run] [rise 0..1] [width]", "Ramp the unlined floor ahead. Width 0 is all of it."),
                    T("tbm smoothfloor undo", "Restore it."),
                    T("tbm rings [0..8]", "Rings with ladders north of you; the number is layers underground."),
                    T("tbm rings standoff [0..8]|measure|undo", "Ladder trials, measure, remove."),
                    T("tbm bore test [length] [width]", "Round lining with a flat floor to drive through: 7 and 11 wide, or one width."),
                    T("tbm bore roof <width> <cover> stone|dirt|ground [bare]", "Ground over one piece; reports what falls."),
                    T("tbm bore drive <metres> [cobblestone|concrete|none] [depth] [7|11|s<size>]", "Start a tunnel job on a carrier beside you (or a new one): round, or a square size by number."),
                    T("tbm bore hill", "Find hillsides nearby to try a tunnel mouth on."),
            T("tbm bore face full|narrow", "Tunnel mouths: a concrete wall over the whole cut face, or only a frame."),
                    T("tbm bore undo", "Remove it."),
                    T("tbm pad find|dig|up|look|dump [x z]", "Shaft pad on a slope."),
                    T("tbm vehiclefp on|off|reset", "Eye camera while driving."),
                    T("tbm vehiclefp up|down|fwd|back <metres>", "Move that camera."),
                    T("tbm carrier [speed]", "Carrier movement trial."),
                    T("tbm carrier follow|stop", "Follow you, or stop."),
                    T("tbm stake box [length] [width]", "Stake a box ahead."),
                    T("tbm stake grid [n]", "Many boxes."),
                    T("tbm stake height <m>|level <y or here or off>|state <0..3>", "Box settings."),
                    T("tbm stake clear|stats", "Remove boxes, or frame time."),
                    T("tbm chair [stand|pose <n>|move <r u f>|turn <degrees>|foot <o u f> [toe]|hand <o u f> [x y z]|hand off]", "Trial: sit on a wooden chair within 3 m, and tune the pose, place, facing, feet and hands. Wheel zooms, fully in to the eyes. Host or single player only."),
                    T("tbm digger excavator|claw|backhoe|forklift|farmtruck|armytruck|tractor|bus|off", "Trial: the nearest vehicle wears a machine's model. All eight also have vehicles of their own in the creative menu."),
                    T("tbm digger doors open|shut|warn", "Trial: the truck's doors, or the school bus's: open has the stop arm out and red flashers, warn the amber ones ([ steps through them from the seat)."),
                    T("tbm digger windows|hatches open|shut", "Trial: drop the school bus's windows (] from the seat) or lift its roof hatches."),
                    T("tbm digger cover on|off", "Trial: put the army truck's canvas cover on or take it off."),
                    T("tbm digger hood open|shut", "Trial: lift or shut the farm tractor's hood (backslash from the seat), or tilt the school bus's forward."),
                    T("tbm digger chain low|high|off", "Trial: chain the farm tractor to a stake behind it, by the drawbar or high behind the seat. Pulling from high up rolls it over backwards."),
                    T("tbm 4x4 doors|hood|tailgate [open|shut]", "Trial: open or shut the doors, hood or tailgate of the nearest trial 4x4 within 20 m; without a word, the other way from now. With a supercharger fitted the hood is lifted off, as no hinge clears the blower."),
                    T("tbm 4x4 plow up|down|carry|straight|v|left|right", "Trial: lift or angle the V-plow of the nearest trial 4x4 (needs the plow mod, which takes the push bumper off). down: edge on the ground; up: 21 to 25 cm off; carry: as it comes. left and right throw to that side. Down and driving forward it strips snow to dirt and shaves proud snow; straight carries the load until lifted or backed off."),
                    T("tbm 4x4 spin [idle full]", "Trial, for tuning: how fast the supercharger's pulley turns, in turns a second, idling and flat out (10 and 25). Not saved."),
                    T("tbm shake [strength]", "Shaker rig for every empty vehicle within 40 m: the player's, the game's and our trial ones side by side, and the machines we made drivable. Lifted so the wheels hang (excavators stay down), they work everything they can move, the body's things all at once. Strength is the share of the suspension travel. Again to set them down."),
                    T("tbm shake lift", "Only hold them up, wheels hanging."),
                    T("tbm shake suspension|lights|doors|stopsigns|hood|tailgate|windows|wipers|plow", "Repeat that one thing."),
                    T("tbm shake swing|boom|stick|bucket|extras", "Repeat one joint of the arms, loader and forks; extras is the claw, tines and stabilisers."),
                    T("tbm 4x4 shake [strength]", "tbm shake for the 4x4s only."),
                    T("tbm 4x4 push [strength]", "Trial: hold the trial 4x4's body still and push up under its tyres, one and several at a time, letting the axles answer on their springs. Again to stop."),
                    T("tbm 4x4 flex", "Trial: work the trial 4x4's wheels, axles, steering and body about, to look at it standing still. Again to stop."),
                    T("tbm moto lift", "tbm shake lift for the motorcycles only: held upright, the trial one's suspension hanging."),
                    T("tbm moto shake", "tbm shake for the motorcycles only."),
                    T("tbm moto run", "Trial: idle the engines of parked trial motorcycles (pushrods and front chain; the back chain moves only with its wheel), to look at them. Again to stop."),
                    T("tbm moto spin [idle full]", "Trial, for tuning: how fast the trial motorcycle's crank turns as seen, in turns a second, idling and flat out (6 and 14). Not saved."),
                    C("tbm digger undo", "Put back what the machines last dug or broke (one stint; run again for the one before). Blocks only: not drops or container contents."),
                    T("tbm digger right", "Trial: stand a rolled-over farm tractor or school bus back on its wheels."),
                    T("tbm digger forks <metres> [degrees] [apart]", "Trial: set the forks, mast and tines. In the seat: Down/Up lift, Left/Right tilt, [ ] move the tines; pad right stick, click it for tines."),
                    T("tbm digger pallet [block]", "Trial: put a loaded pallet ahead of the forklift. Drive the forks into one and raise them to pick it up; lower them to set it down."),
                    T("tbm digger lineup [metres]", "Trial: stand the forklift square to the nearest loaded pallet, its middle that far ahead (3 clear of it, 1.9 tines in)."),
                    T("tbm digger load", "Trial: where the fork tines are, what block is there and what is aboard."),
                    T("tbm digger tilt <seconds>", "Trial: how much the machine's body rocks over that time, to the log."),
                    T("tbm digger centre <up>", "Trial: move the machine's centre of mass up or down."),
                    T("tbm digger sit|parts|pieces [block]|turn <box> <axis>|seat <x y z>|model <x y z> [turn]", "Trial: sit in it, list the model's parts or mesh pieces, move the seat or model."),
                    T("tbm digger hand l|r <x y z>|smoke <x y z>|wheels <w f r>|susp <t s d>|physics", "Trial: tune the hands, smoke, wheels and springs; physics lists them."),
                    T("tbm digger loader <degrees> <metres>|grip <x y z> <rx ry rz>", "Trial: set the backhoe's loader, or move the hand on its joystick. Arrow keys work the loader."),
                    T("tbm digger dig|rear <swing> <boom> <stick> <metres> <leg degrees>|palm l|r <x y z> <rx ry rz>", "Trial: turn to the rear arm (J in the seat), set it, or move a hand on its levers. Pad: D-pad right."),
                    T("tbm digger arm <swing> <boom> <stick> <bucket> [turn] [jaws]", "Trial: set an excavator's arm from outside (degrees; the bucket cylinder in metres). Keys: WASD drive, left/right mouse held for swing+stick / boom+bucket, Z/C jaws, comma/period turn. Pad: sticks for the arm, LT/RT tracks (LB/RB reverse), L3 swing/claw turn, R3 claw tip/jaws, D-pad right look."),
                    T("tbm digger pattern backhoe|iso", "Trial: the rear arm's controls, backhoe (the default: A/D swing, W/S boom, arrows stick and bucket; holding the right mouse button does the arrows' work) or excavator, with boom and stick changed over. Z and C stabilisers; on a pad the two sticks, LB and RB."),
                    T("tbm digger mouse <travel>", "Trial: how far the mouse moves to push a lever fully (default 12)."),
                    T("tbm fleetspike [status]", "Drone fleet trial status."),
                    T("tbm fleetspike spawn [n]|goto [metres]|stop", "Spawn drones, send them, stop."),
                    T("tbm heat", "Heat map around you."),
                    T("tbm heat sens <n>", "Heat map sensitivity this session."),
                    T("tbm hit on|off", "Log tool hits."),
                    T("tbm hit mode log|block|credit|pass", "What a hit inside a box does."),
                    T("tbm hit frame|check|saw|fell|give|aim|near|place|find", "Tool-hit trials."),
                },
            },
        };

        private const string TestTag = "[test] ";

        /// <summary>The front page: the topics and how to read one.</summary>
        public static string Index()
        {
            var sb = new StringBuilder("=== TUNNEL BORING MOD: CONSOLE HELP ===\n");
            sb.Append("tbm help <topic>   one topic\n");
            sb.Append("tbm help <word>    every command containing the word\n");
            sb.Append("tbm help all       everything (scroll with Page Up / Page Down)\n");
            sb.Append(" \nTOPICS\n");
            foreach (var t in Topics)
            {
                sb.Append("  ").Append(t.Key).Append("  -  ").Append(t.Title).Append('\n');
            }

            return sb.ToString().TrimEnd('\n');
        }

        /// <summary>What "tbm help [word]" prints.</summary>
        public static string Help(string word)
        {
            word = (word ?? "").Trim();
            if (word.Length == 0)
            {
                return Index();
            }

            if (word.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                // one line a command, so the whole list fits the console's 300-line memory
                var all = new StringBuilder();
                foreach (var t in Topics)
                {
                    all.Append("=== ").Append(t.Title.ToUpperInvariant()).Append(" ===\n");
                    foreach (var e in t.Entries)
                    {
                        all.Append(e.Usage).Append("  -  ").Append(e.Test ? TestTag : "").Append(e.Text).Append('\n');
                    }
                }

                return all.ToString().TrimEnd('\n');
            }

            foreach (var t in Topics)
            {
                if (t.Key.Equals(word, StringComparison.OrdinalIgnoreCase))
                {
                    var page = new StringBuilder("=== " + t.Title.ToUpperInvariant() + " ===\n");
                    foreach (var note in t.Notes)
                    {
                        page.Append(note).Append('\n');
                    }

                    foreach (var e in t.Entries)
                    {
                        Append(page, e);
                    }

                    return page.ToString().TrimEnd('\n');
                }
            }

            var found = new StringBuilder();
            foreach (var t in Topics)
            {
                foreach (var e in t.Entries)
                {
                    if (e.Usage.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 || e.Text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Append(found, e);
                    }
                }
            }

            return found.Length == 0 ? "Nothing about '" + word + "'.\n" + Index() : "=== COMMANDS WITH '" + word + "' ===\n" + found.ToString().TrimEnd('\n');
        }

        private static void Append(StringBuilder sb, Entry e)
        {
            sb.Append(e.Usage).Append('\n').Append("        ").Append(e.Test ? TestTag : "").Append(e.Text).Append('\n');
        }

        /// <summary>Documentation/Console.md.</summary>
        public static string Markdown()
        {
            var sb = new StringBuilder();
            sb.Append("# Console commands and scripts\n\n");
            sb.Append("Written from `7DaysToDie-TunnelBoringMod/ConsoleHelp.cs`. Do not edit by hand: change that file, then run\n");
            sb.Append("`$env:UPDATE_CONSOLE_DOC=1; dotnet test Fieldbook.Tests; $env:UPDATE_CONSOLE_DOC=$null`.\n\n");
            sb.Append("Open the in-game console with **F1**. In game, `tbm help` shows the same list by topic.\n");
            sb.Append("`[test]` marks developer and test commands.\n\n## Topics\n\n");
            foreach (var t in Topics)
            {
                sb.Append("- `tbm help ").Append(t.Key).Append("`: ").Append(t.Title).Append('\n');
            }

            foreach (var t in Topics)
            {
                sb.Append("\n## ").Append(t.Title).Append("\n\n");
                foreach (var note in t.Notes)
                {
                    sb.Append(note).Append("\n\n");
                }

                sb.Append("| Command | What it does |\n|---|---|\n");
                foreach (var e in t.Entries)
                {
                    sb.Append("| `").Append(e.Usage.Replace("|", "\\|")).Append("` | ").Append(e.Test ? TestTag : "").Append(e.Text.Replace("|", "\\|").Replace("<", "&lt;")).Append(" |\n");
                }
            }

            sb.Append(Scripts);
            return sb.ToString();
        }

        private const string Scripts = @"
## PowerShell scripts

Run from the repository root, outside the game. Close the game first, except for drive-game.

| Script | What it does |
|---|---|
| `dotnet build -c Release` (in `7DaysToDie-TunnelBoringMod`) | Build and deploy the mod. Add `-p:DeployMod=false` to build only. |
| `dotnet test Fieldbook.Tests` | Unit tests. |
| `pwsh Scripts\launch-sandbox.ps1` | Start the game in the sandbox folder and load its last save. |
| `pwsh Scripts\run-selftest.ps1 [-Build] [-TimeoutSec n]` | In-game self tests. Exit code 0 pass, 1 fail, 2 no result. |
| `. Scripts\drive-game.ps1` | Dot-source it for functions that drive the running game (focus, screenshot, keys, mouse). |

### launch-sandbox.ps1 switches

| Switch | What it does |
|---|---|
| `-Build` | Build first. |
| `-NoContinue` | Stop at the main menu. |
| `-AutoSpawn` | Spawn without clicking. |
| `-World <name>` `-Save <name>` | Which save to load. |
| `-Sandbox <folder>` | Sandbox folder (default `%USERPROFILE%\TbmSandbox`). |
| `-ExtraMods <mod folders>` | Link other mods in. |
| `-Only <mod names>` | Load only these mods of the suite. |
| `-WithSample` | Also load the demo app. |
| `-Extra <arguments>` | Extra game launch arguments, for example `-tbmcmdfile=<file>`: console commands written to that file are run in game. |
";
    }
}

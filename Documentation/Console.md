# Console commands and scripts

Written from `7DaysToDie-TunnelBoringMod/ConsoleHelp.cs`. Do not edit by hand: change that file, then run
`$env:UPDATE_CONSOLE_DOC=1; dotnet test Fieldbook.Tests; $env:UPDATE_CONSOLE_DOC=$null`.

Open the in-game console with **F1**. In game, `tbm help` shows the same list by topic.
`[test]` marks developer and test commands.

## Topics

- `tbm help tunnel`: Tunnel boring: programs and jobs
- `tbm help tokens`: Program tokens (for tbm program)
- `tbm help shafts`: Round shafts
- `tbm help plan`: Route plans, roads and project records
- `tbm help survey`: Surveys
- `tbm help drone`: Drones
- `tbm help tender`: Drone tender (hauls the carrier's storage)
- `tbm help lumber`: Lumberjack drones
- `tbm help gyro`: Gyrocopter autopilot
- `tbm help gate`: Flight gates (rings and markers)
- `tbm help runway`: Runways
- `tbm help worksite`: Worksites (staked construction)
- `tbm help forest`: Forest, trees and mushrooms
- `tbm help fire`: Fire
- `tbm help laptop`: Laptop and shared core (fieldbook, fbc)
- `tbm help dev`: Developer tools (test copies only)

## Tunnel boring: programs and jobs

Pick a program here, then start it from the machine.

| Command | What it does |
|---|---|
| `tbm` | Show the selected program. |
| `tbm list` | List the preset programs. |
| `tbm select <number>` | Pick a preset for the next Start. |
| `tbm program <tokens>` | Set your own program. Token list: tbm help tokens |
| `tbm status` | Running jobs and the last events. Host or single player. |
| `tbm history` | Programs run this session and their state. Host or single player. |
| `tbm undo [job] [step or metres]` | Take back the newest program (or that job): all of it, its last step, or the last N metres. Refunds supplies. |
| `tbm redo [job]` | Replay the oldest undone program (or that job). |
| `tbm carrier away on\|off` | Keep carrier jobs running with no player near, or pause them. |
| `tbm smoothslopes on\|off` | Ramp the steps of unlined slopes into smooth floor and ceiling. On by default. |
| `tbm key <key name>` | Key that opens the TBM window while riding, for example P or F6. |
| `tbm heading <0..7>` | Turn every program by compass steps. 4 flips the direction. |
| `tbm height <metres>` | Carrier height above the floor for the next job. -1 measures it. |
| `tbm diggers` | List the shaft diggers the host knows about. |
| `tbm farterrain [on\|off\|status\|clear\|paint on\|off]` | Show your earthworks and roads in the distance (experiment). Records the ground near you; on by default. |
| `tbm farterrain probe <x> <z>` | [test] Far terrain heights at a point: held, the world's own, drawn and paving. |

## Program tokens (for tbm program)

Example: tbm program N100 NE50 L90/8 F50 D1:4x*

* means until stopped.

| Command | What it does |
|---|---|
| `N NE E SE S SW W NW <metres or *>` | Go that way. Example: N100 |
| `F <metres or *>` | Go forward. |
| `L<degrees>/<radius>  R<degrees>/<radius>` | Turn left or right from the current heading. Example: L90/8 |
| `U<metres or *>  D<metres or *>` | Straight up or down. |
| `U<rise>:<run>x<metres or *>  D<rise>:<run>x<metres or *>` | Slope. Grades 1:8 1:6 1:4 1:3 1:2 1:1. Climbing is at most 1:3. |
| `M <metres or *>  MD <metres or *>` | Manhole up or down (its own shaft job). |
| `M options :L :R :A` | Which side of the tunnel: left, right, auto. |
| `M option :3 to :24` | Hallway length in metres. |
| `M options :s :c :-` | Lining: cobblestone, concrete, none. |
| `M options :dw :di :ds` | Door: wood, iron, steel. |

## Round shafts

| Command | What it does |
|---|---|
| `tbm round` | Show the round shaft settings. |
| `tbm round on\|off` | A new lined shaft with one level or bedrock chamber at most gets a round inside. |
| `tbm round steps\|rails` | Ladder style: step irons or railed. |
| `tbm round test <depth> [levels]` | [test] Dig a test shaft. Write levels with ; for : (example ;Y8;XE). |
| `tbm round climb <0..3>` | [test] Climb a test shaft made with round test. |
| `tbm round tunnel <program>` | [test] Start a digger 12 m north of you, 20 m down, running the program. |
| `tbm round map <x> <y> <z>` | [test] Write the blocks around a point to the log. |

## Route plans, roads and project records

Plan ids look like BD-P01: see tbm plan list. Host or single player.

| Command | What it does |
|---|---|
| `tbm screen` | Open the laptop on the terminal map. |
| `tbm plan list` | Every plan with its nodes and legs. |
| `tbm plan extend <plan> <x> <z>` | Add a leg to a plan. |
| `tbm plan via <plan> <leg> <x> <z>` | Add a via point to a leg. |
| `tbm plan delnode <plan> <node id>` | Delete a node. |
| `tbm plan mode <plan> tunnel\|runway\|road` | Change what kind of plan it is. |
| `tbm plan site <x> <z> [radius] [purpose]` | Mark a site. |
| `tbm plan build <plan> <leg> [size] [lining] [frame] [frame every] [torch every]` | Show or set a tunnel leg's build. Size 0-10 (as the carrier's list), lining 0-2, frame 0-3. |
| `tbm plan road <plan>` | Plan a road route. |
| `tbm plan roadbuild <plan>` | Build the road. |
| `tbm plan roadcheck <plan>` | Check the built road. |
| `tbm plan roadrepair <plan>` | Repair the built road. |
| `tbm plan roadundo <plan>` | Remove the built road. |
| `tbm plan ridge <plan> [length] [width] [drop]` | Scan for ridges. Defaults 120 9 2. |
| `tbm plan newroad <x1> <z1> <x2> <z2>` | [test] Make a straight road plan between two points. |
| `tbm records` | Projects, alignments and the newest tunnel sections. |
| `tbm project new <name>` | Start a new project. |
| `tbm project rename <name>` | Rename the current project. |

## Surveys

| Command | What it does |
|---|---|
| `tbm survey` | Show the survey settings. |
| `tbm survey type corridor\|box\|single` | Survey pattern. |
| `tbm survey lanes <1..4>` | Lanes either side of the plan line. |
| `tbm survey flight on\|off\|drone\|gyro` | Fly the survey (and with what), or read it from the ground. |
| `tbm survey drone lidar\|survey` | Which survey drone. |
| `tbm survey drones <0..8>` | Drones used by one survey. 0 is every free one. |
| `tbm survey tier 1\|2` | Deepest survey on offer. |
| `tbm survey cost on\|off` | Survey costs paper (and gunpowder for the deep one), or is free. |
| `tbm survey ore <name or all>` | Show only one ore. |
| `tbm survey stations [radius n] [overlap n] [cache n] [tolerance n] [rigspeed n]` | Station settings. Ranges: 4-64, 0-0.9, 0-100, 0.2-5, 0-200. |
| `tbm survey ambush <seismic %> [radar %] [bandit %]` | Ambush chances for a station read. 0 is off. |
| `tbm survey swarm <plan> [tier] [drones]` | Survey a plan with several drones at once. |
| `tbm survey forget <plan>` | Throw away the survey of a plan. |
| `tbm survey press [plan]` | [test] Press the SURVEY button without the laptop. |
| `tbm survey run <plan> [tier]` | [test] Forget the plan's survey and fly it again. |
| `tbm survey station [radius 4..64] [seismic or gpr]` | [test] Read a disc around you into the active plan. |
| `tbm survey stats` | [test] Checksum figures of the survey data. |
| `tbm survey blur on\|off` | [test] Mark ore readings probable, or exact. |

## Drones

| Command | What it does |
|---|---|
| `tbm drone fleet` | List your drones and gyrocopters. |
| `tbm drone fleet <id or none>` | Pick the one that takes orders. none means the nearest. |
| `tbm drone jobs` | What each drone is doing. |
| `tbm drone stop` | Stop survey, tender, lumber and lane jobs. Drones stay where they are. |
| `tbm drone home` | The drone follows you again and comes back. |
| `tbm drone standaside on\|off` | A following drone keeps out of the way while you mine or fight. |
| `tbm drone lane [metres] [id]` | Fly a straight lane the way you face. Default 400 m. |
| `tbm drone lanes [metres]` | Every drone flies a lane at once. Default 150 m. |
| `tbm drone cam [off]` | Drone camera in the corner of the screen. |
| `tbm drone map [off]` | Minimap under the drone camera. |
| `tbm drone view <2..8>` | View distance of the drone camera, in chunks. |
| `tbm drone size <256..1024>` | Picture width in pixels. |
| `tbm drone follow <0.5..8>` | Third person distance in metres. |
| `tbm drone altitude <10..150>` | Cruise height above ground and buildings. |
| `tbm drone max <1..8>` | How many drones you may own (the game allows 1). |
| `tbm drone owned [prune]` | Every drone counted as yours. prune forgets the lost ones. |
| `tbm drone apart on\|off` | Drones with jobs keep apart. |
| `tbm drone jobstop <id>` | End one drone's job. |

## Drone tender (hauls the carrier's storage)

| Command | What it does |
|---|---|
| `tbm drone tender` | Send your drone down the tunnel with what is in its storage. |
| `tbm drone tender stop` | Stop it. |
| `tbm drone tender status` | Show its state. |
| `tbm drone tender crate [base]` | Set the drop-off crate. base uses the lumber base crate. |
| `tbm drone tender vehicle [clear]` | Set or clear the vehicle. |
| `tbm drone tender full <0..100>` | Set off when the carrier's storage is this full. |
| `tbm drone tender reserve <n>` | Lining stock left in the carrier. |
| `tbm drone tender fill [n]` | [test] Put test items in the storage. |

## Lumberjack drones

| Command | What it does |
|---|---|
| `tbm lumber base` | Aim at a crate: drones unload into it, and saw gas goes there. |
| `tbm lumber start [radius] [drones]` | Fell trees around where you stand. Defaults 40 m, 1 drone. |
| `tbm lumber stop` | Stop. |
| `tbm lumber replant [on\|off]` | Plant a sapling where a tree was felled. |
| `tbm lumber carry <wood>` | Wood a drone holds before unloading. 0 is until full. |
| `tbm lumber tiers` | Show the drone tiers and their tools. |
| `tbm lumber crate` | [test] Place a base crate. |
| `tbm lumber arm [quality] [fuel]` | [test] Put a chainsaw in each free drone. |
| `tbm lumber gas [n]` | [test] Put gas cans in the base crate. Default 300. |
| `tbm lumber give <item> [n] [quality] [crate]` | [test] Items: axe steelaxe saw shovel steelshovel auger kit mix. |
| `tbm lumber wear <percent left>` | [test] Wear down the tools in the drones. |
| `tbm lumber tier <0..6>` | [test] Treat every drone as this tier. 0 is its own. |

## Gyrocopter autopilot

Sit in the driver's seat with an autopilot fitted. Backspace or P takes the controls back.

| Command | What it does |
|---|---|
| `tbm gyro auto [height]` | Hold your heading at this height above ground. |
| `tbm gyro to <x> <z> [height]` | Fly to a point. Autopilot tier 4. |
| `tbm gyro takeoff [height]` | Take off by itself. Tier 5. |
| `tbm gyro land` | Find a strip and land. Tier 5. |
| `tbm gyro pattern [landings]` | Fly the runway circuit. Tier 5. |
| `tbm gyro rings on\|off` | Training rings round the runway pattern. |
| `tbm gyro off` | Autopilot off. |
| `tbm flight rules off\|bloodmoon` | Let autopilots fly any time, or ground them on the blood moon. |
| `tbm gyro engineout` | [test] Simulate an engine failure. Tier 5. |
| `tbm gyro finaltune [on\|off]` | [test] Show or switch the power-off final. |
| `tbm gyro finaltune <glide nose> <flare nose> [flare height] [cut distance]` | [test] Tune the power-off final. |
| `tbm gyro glidetest <nose angle> [floor height]` | [test] Power off and log speed and sink. |
| `tbm gyro geometry` | [test] Report the landing gear geometry. |

## Flight gates (rings and markers)

| Command | What it does |
|---|---|
| `tbm gate lane [spacing] [height]` | A chain along the plan's survey path: rings in the gyro, markers on foot. |
| `tbm gate skip` | Give up the next gate. |
| `tbm gate ground [metres ahead]` | A floating marker to walk into. |
| `tbm gate ring [metres ahead] [radius]` | A ring in the air at your height. |
| `tbm gate auto on\|off` | Make gates when a survey starts from the ground or gyro. |
| `tbm gate clear` | Remove all gates. |

## Runways

CAREFUL: tbm runway with no arguments BUILDS a runway in front of you. Host only.

| Command | What it does |
|---|---|
| `tbm runway [length] [width] [grade %]` | Build ahead of you. Length 30-1000 (80), width 5-21 (9), grade 0-3 (1.5). |
| `tbm runway between <x1> <z1> <x2> <z2> [width]` | Build between two points. |
| `tbm runway list` | List runways. |
| `tbm runway undo [number]` | Remove a runway. |
| `tbm runway repair [number]` | Repair a runway. |
| `tbm runway name [number] <text>` | Name it. |
| `tbm runway home [number]` | Make it your home field. |
| `tbm runway obstacles [number]` | List trees and buildings in the approach. |
| `tbm runway profile [number]` | Show the height profile. |
| `tbm runway mark [off]` | Amber markers over obstructions. |
| `tbm runway rails on\|off` | Guard rails along built roads. |
| `tbm runway probe` | [test] Report the ground under you. |
| `tbm runway hold on\|off` | [test] Hold the stability check while blocks are set. |

## Worksites (staked construction)

| Command | What it does |
|---|---|
| `tbm worksite show [plan] [leg]` | Stake a road, runway or tunnel leg (the active plan's current leg if none). |
| `tbm worksite hide` | Remove the boxes. |
| `tbm camp [remove]` | Where the camp is; remove takes it down once it is empty. Removing: host only. |
| `tbm worksite status` | Read each section. |
| `tbm worksite check` | [test] Dry run of the levelling: what would stop the drones. Host only. |
| `tbm worksite section <metres>` | Section length, 20-300. Run show again to re-cut. |
| `tbm worksite clear [section] [drones]` | Drones clear the trees. 0 is the next uncleared section. |
| `tbm worksite stop [section]` | Stop the drones. |
| `tbm worksite cost <columns per mix>` | Concrete mix used. 0 is free. |
| `tbm worksite rate <columns per second> [per tier]` | Building speed. |
| `tbm worksite rails on\|off` | Guard rail stage on new roads (unfinished, off). |
| `tbm worksite raildrop <blocks>` | Drop that calls for a guard rail. |
| `tbm worksite railaxis x\|z` | [test] Which way the rail model lies. |
| `tbm worksite test <x1> <z1> <x2> <z2> [width]` | [test] Stake a strip without a plan. |
| `tbm worksite testroad <width> <x1> <z1> <x2> <z2> ...` | [test] Stake a road without a plan. |
| `tbm worksite plant <block> <x> <z>` | [test] Put a block on the ground. |

## Forest, trees and mushrooms

In your own or a hosted game.

| Command | What it does |
|---|---|
| `tbm forest` | Forest cycle status. |
| `tbm forest on\|off` | Switch the forest cycle. |
| `tbm forest speed <0.1..100>` | How fast it runs. |
| `tbm forest here` | What the cycle knows about this spot. |
| `tbm forest trees` | Tree record: census and check. |
| `tbm forest skip <days>` | [test] Jump ahead. |
| `tbm forest fire [big]` | [test] Start a forest-cycle fire here. |
| `tbm trees grow [radius]` | [test] Grow each wild tree near you one stage. |
| `tbm mushroom ripen [radius]` | [test] Move planted mushrooms on a stage. |

## Fire

In your own or a hosted game.

| Command | What it does |
|---|---|
| `tbm fire` | Status: wind, rain, what is burning. |
| `tbm fire level light\|standard\|realistic` | How much burns and is drawn. |
| `tbm fire natural [on\|off]` | Lightning fires. |
| `tbm fire out` | Put everything out. |
| `tbm fire light [row\|house]` | [test] Light the nearest thing, the test row, or a building. |
| `tbm fire tree [explode]` | [test] Light a tree. |
| `tbm fire car [flare\|blast\|burn]` | [test] Light a parked vehicle. |
| `tbm fire explode` | [test] Explode the nearest burning tall conifer. |
| `tbm fire strike` | [test] Lightning 25 m ahead of you. |
| `tbm fire stand` | [test] Find the biggest stand of trees. |
| `tbm fire loose` | [test] Clear pieces left hanging in the air. |
| `tbm fire mortal` | [test] God mode off. |
| `tbm fire size <0.2..8>` | [test] Flame size. |
| `tbm fire reach <0.3..3>` | [test] Fire reach. |
| `tbm fire list` | [test] Fire and smoke particle names. |
| `tbm fire flame <particle>` | [test] Change the flame particle. |
| `tbm fire parts <particle>` | [test] Write a particle's parts to the log. |
| `tbm fire row <names,comma,separated>` | [test] Place a test row. Start with clear, to remove trees first. |
| `tbm fire check` | [test] Report the test row. |
| `tbm fire perf` | [test] Timing report. |
| `tbm fire verify` | [test] Self check. |
| `tbm fire freeze [off]` | [test] Freeze the fire. |
| `tbm fire hide <parts or none>` | [test] Leave out fire parts. |

## Laptop and shared core (fieldbook, fbc)

Use fieldbook, not fb: the game has its own fb command.

| Command | What it does |
|---|---|
| `fieldbook open` | Open the laptop without holding it. |
| `fieldbook battery [percent]` | Show or set the held laptop's battery. |
| `fieldbook signal` | Link strength to every carrier, digger and drone. |
| `fieldbook laptop` | [test] Show the held model's placement. |
| `fieldbook laptop pos\|rot\|hand <x> <y> <z>` | [test] Move the held model. |
| `fieldbook laptop scale <n>` | [test] Size of the held model. |
| `fieldbook laptop hand off` | [test] Detach it from the hand. |
| `fieldbook laptop reset` | [test] Default placement. |
| `fieldbook laptop dump` | [test] Write the screen layout to the log. |
| `fbc` | Core version, installed child mods, stray DLL check. |

## Developer tools (test copies only)

These change the world or internal settings. Use them on a test save.

| Command | What it does |
|---|---|
| `tbm look [more]` | [test] Name the block you aim at; more: everything around it. |
| `tbm probe` | [test] List the blocks around your feet. |
| `tbm ladder\|hatch\|door\|torch <n>` | [test] Rotation offsets for built pieces. ladder 0-31, the others 0-3. |
| `tbm plate <0..23>` | [test] Plate rotation. |
| `tbm findprism` | [test] Search for prism shapes. |
| `tbm findslopes` | [test] Search for slope shapes. |
| `tbm shapes` | [test] Frame fit report. |
| `tbm testframe` | [test] Place a test frame 3 m ahead. |
| `tbm testpad [size]\|redo\|undo` | [test] Level and clear a square ahead of you (16-128 m, 64). redo levels the last one again. |
| `tbm smoothfloor [run] [rise 0..1] [width]` | [test] Ramp the unlined floor ahead. Width 0 is all of it. |
| `tbm smoothfloor undo` | [test] Restore it. |
| `tbm rings [0..8]` | [test] Rings with ladders north of you; the number is layers underground. |
| `tbm rings standoff [0..8]\|measure\|undo` | [test] Ladder trials, measure, remove. |
| `tbm bore test [length] [width]` | [test] Round lining with a flat floor to drive through: 7 and 11 wide, or one width. |
| `tbm bore roof <width> <cover> stone\|dirt\|ground [bare]` | [test] Ground over one piece; reports what falls. |
| `tbm bore drive <metres> [cobblestone\|concrete\|none] [depth] [7\|11\|s<size>]` | [test] Start a tunnel job on a carrier beside you (or a new one): round, or a square size by number. |
| `tbm bore hill` | [test] Find hillsides nearby to try a tunnel mouth on. |
| `tbm bore face full\|narrow` | [test] Tunnel mouths: a concrete wall over the whole cut face, or only a frame. |
| `tbm bore undo` | [test] Remove it. |
| `tbm pad find\|dig\|up\|look\|dump [x z]` | [test] Shaft pad on a slope. |
| `tbm vehiclefp on\|off\|reset` | [test] Eye camera while driving. |
| `tbm vehiclefp up\|down\|fwd\|back <metres>` | [test] Move that camera. |
| `tbm carrier [speed]` | [test] Carrier movement trial. |
| `tbm carrier follow\|stop` | [test] Follow you, or stop. |
| `tbm stake box [length] [width]` | [test] Stake a box ahead. |
| `tbm stake grid [n]` | [test] Many boxes. |
| `tbm stake height <m>\|level <y or here or off>\|state <0..3>` | [test] Box settings. |
| `tbm stake clear\|stats` | [test] Remove boxes, or frame time. |
| `tbm chair [stand\|pose <n>\|move <r u f>\|turn <degrees>\|foot <o u f> [toe]\|hand <o u f> [x y z]\|hand off]` | [test] Trial: sit on a wooden chair within 3 m, and tune the pose, place, facing, feet and hands. Wheel zooms, fully in to the eyes. Host or single player only. |
| `tbm digger excavator\|claw\|backhoe\|forklift\|farmtruck\|armytruck\|tractor\|bus\|off` | [test] Trial: the nearest vehicle wears a machine's model. All eight also have vehicles of their own in the creative menu. |
| `tbm digger doors open\|shut\|warn` | [test] Trial: the truck's doors, or the school bus's: open has the stop arm out and red flashers, warn the amber ones ([ steps through them from the seat). |
| `tbm digger windows\|hatches open\|shut` | [test] Trial: drop the school bus's windows (] from the seat) or lift its roof hatches. |
| `tbm digger cover on\|off` | [test] Trial: put the army truck's canvas cover on or take it off. |
| `tbm digger hood open\|shut` | [test] Trial: lift or shut the farm tractor's hood (backslash from the seat), or tilt the school bus's forward. |
| `tbm digger chain low\|high\|off` | [test] Trial: chain the farm tractor to a stake behind it, by the drawbar or high behind the seat. Pulling from high up rolls it over backwards. |
| `tbm 4x4 doors\|hood\|tailgate [open\|shut]` | [test] Trial: open or shut the doors, hood or tailgate of the nearest trial 4x4 within 20 m; without a word, the other way from now. With a supercharger fitted the hood is lifted off, as no hinge clears the blower. |
| `tbm 4x4 plow up\|down\|carry\|straight\|v\|left\|right` | [test] Trial: lift or angle the V-plow of the nearest trial 4x4 (needs the plow mod, which takes the push bumper off). down: edge on the ground; up: 21 to 25 cm off; carry: as it comes. left and right throw to that side. Down and driving forward it strips snow to dirt and shaves proud snow; straight carries the load until lifted or backed off. |
| `tbm 4x4 spin [idle full]` | [test] Trial, for tuning: how fast the supercharger's pulley turns, in turns a second, idling and flat out (10 and 25). Not saved. |
| `tbm shake [strength]` | [test] Shaker rig for every empty vehicle within 40 m: the player's, the game's and our trial ones side by side, and the machines we made drivable. Lifted so the wheels hang (excavators stay down), they work everything they can move, the body's things all at once. Strength is the share of the suspension travel. Again to set them down. |
| `tbm shake lift` | [test] Only hold them up, wheels hanging. |
| `tbm shake suspension\|lights\|doors\|stopsigns\|hood\|tailgate\|windows\|wipers\|plow` | [test] Repeat that one thing. |
| `tbm shake swing\|boom\|stick\|bucket\|extras` | [test] Repeat one joint of the arms, loader and forks; extras is the claw, tines and stabilisers. |
| `tbm 4x4 shake [strength]` | [test] tbm shake for the 4x4s only. |
| `tbm 4x4 push [strength]` | [test] Trial: hold the trial 4x4's body still and push up under its tyres, one and several at a time, letting the axles answer on their springs. Again to stop. |
| `tbm 4x4 flex` | [test] Trial: work the trial 4x4's wheels, axles, steering and body about, to look at it standing still. Again to stop. |
| `tbm moto lift` | [test] tbm shake lift for the motorcycles only: held upright, the trial one's suspension hanging. |
| `tbm moto shake` | [test] tbm shake for the motorcycles only. |
| `tbm moto run` | [test] Trial: idle the engines of parked trial motorcycles (pushrods and front chain; the back chain moves only with its wheel), to look at them. Again to stop. |
| `tbm moto spin [idle full]` | [test] Trial, for tuning: how fast the trial motorcycle's crank turns as seen, in turns a second, idling and flat out (6 and 14). Not saved. |
| `tbm digger undo` | Put back what the machines last dug or broke (one stint; run again for the one before). Blocks only: not drops or container contents. |
| `tbm digger right` | [test] Trial: stand a rolled-over farm tractor or school bus back on its wheels. |
| `tbm digger forks <metres> [degrees] [apart]` | [test] Trial: set the forks, mast and tines. In the seat: Down/Up lift, Left/Right tilt, [ ] move the tines; pad right stick, click it for tines. |
| `tbm digger pallet [block]` | [test] Trial: put a loaded pallet ahead of the forklift. Drive the forks into one and raise them to pick it up; lower them to set it down. |
| `tbm digger lineup [metres]` | [test] Trial: stand the forklift square to the nearest loaded pallet, its middle that far ahead (3 clear of it, 1.9 tines in). |
| `tbm digger load` | [test] Trial: where the fork tines are, what block is there and what is aboard. |
| `tbm digger tilt <seconds>` | [test] Trial: how much the machine's body rocks over that time, to the log. |
| `tbm digger centre <up>` | [test] Trial: move the machine's centre of mass up or down. |
| `tbm digger sit\|parts\|pieces [block]\|turn <box> <axis>\|seat <x y z>\|model <x y z> [turn]` | [test] Trial: sit in it, list the model's parts or mesh pieces, move the seat or model. |
| `tbm digger hand l\|r <x y z>\|smoke <x y z>\|wheels <w f r>\|susp <t s d>\|physics` | [test] Trial: tune the hands, smoke, wheels and springs; physics lists them. |
| `tbm digger loader <degrees> <metres>\|grip <x y z> <rx ry rz>` | [test] Trial: set the backhoe's loader, or move the hand on its joystick. Arrow keys work the loader. |
| `tbm digger dig\|rear <swing> <boom> <stick> <metres> <leg degrees>\|palm l\|r <x y z> <rx ry rz>` | [test] Trial: turn to the rear arm (J in the seat), set it, or move a hand on its levers. Pad: D-pad right. |
| `tbm digger arm <swing> <boom> <stick> <bucket> [turn] [jaws]` | [test] Trial: set an excavator's arm from outside (degrees; the bucket cylinder in metres). Keys: WASD drive, left/right mouse held for swing+stick / boom+bucket, Z/C jaws, comma/period turn. Pad: sticks for the arm, LT/RT tracks (LB/RB reverse), L3 swing/claw turn, R3 claw tip/jaws, D-pad right look. |
| `tbm digger pattern backhoe\|iso` | [test] Trial: the rear arm's controls, backhoe (the default: A/D swing, W/S boom, arrows stick and bucket; holding the right mouse button does the arrows' work) or excavator, with boom and stick changed over. Z and C stabilisers; on a pad the two sticks, LB and RB. |
| `tbm digger mouse <travel>` | [test] Trial: how far the mouse moves to push a lever fully (default 12). |
| `tbm fleetspike [status]` | [test] Drone fleet trial status. |
| `tbm fleetspike spawn [n]\|goto [metres]\|stop` | [test] Spawn drones, send them, stop. |
| `tbm heat` | [test] Heat map around you. |
| `tbm heat sens <n>` | [test] Heat map sensitivity this session. |
| `tbm hit on\|off` | [test] Log tool hits. |
| `tbm hit mode log\|block\|credit\|pass` | [test] What a hit inside a box does. |
| `tbm hit frame\|check\|saw\|fell\|give\|aim\|near\|place\|find` | [test] Tool-hit trials. |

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

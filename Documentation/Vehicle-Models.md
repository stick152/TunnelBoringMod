# Vanilla vehicle models: what can be articulated

To work on one, read [Vehicle-Workflow.md](Vehicle-Workflow.md) first (tools in `Scripts/vehicle/`).

Surveyed 2027-01-01 (V3.4) from the asset bundles in `Data\Addressables\Standalone\automatic_assets_entities` (mostly `vehicles.bundle`), read offline without running the game. Each mesh's most detailed level was split into its separate shells (vertices welded at 1 mm) and drawn with one colour per shell. Burnt, abandoned, crumpled and crushed wrecks were skipped. To redo it: `python -I Scripts/dump-models.py <bundle> <outdir> [name ...]` (needs `pip install UnityPy numpy pillow`).

"Separate" below means its own shell, so it can be cut out and moved, as `DiggerWheels` and `DiggerTruck` already do. Judged from pictures of the geometry only: textures, seat fit, hinge positions and in-game looks are **not checked**. A door painted on a one-piece body is not counted, though it could still be cut along a line, with nothing modelled behind it.

## Worth doing

| Model (block) | Separate and movable | Missing | Ideas |
|---|---|---|---|
| **Farm tractor** (`tractorWhite`), 33 shells, 4.1 m | 4 tyres, front axle, steering wheel and column, seat, levers, pedals, engine, exhaust stack, air cleaner, drawbar parts, lamps | No cab to enter (open seat) | Drive and steer, pivoting front axle, shaking engine, rear hitch for towing or implements |
| **School bus** (`cntBusSchool`, short, shuttle) | 4 wheels, folding door leaves, stop sign, front clip (hood and fenders), window panes, roof hatches, wipers, mirrors, all seats | No modelled steering wheel found | Opening door, swinging stop arm, tilt-forward hood, passenger carrier, mobile base |
| **City bus** (`cntBusCity`) | 4 wheels, folding door, window panes, wipers, mirrors, seats | Same; a flat card at the driver's place may be the wheel (unverified) | Crew bus with an opening door |
| **Army truck** (`cntArmyTruckOpen/Closed`) | The farm truck's chassis and cab: all wheels, doors, steering wheel, wipers, pedals; canvas cover is its own shell | No tailgate | Nearly free: `DiggerTruck` should fit it. Cover on or off |
| **Semi tractor** (`cntSemiTruck01`) | 10 tyres, fifth-wheel plate, spare wheel, wipers, mirrors | Sealed cab, no interior | Tows a trailer: the coupler is modelled |
| **Flatbed trailer** (`semiFlatbed*`) | Tandem wheels, axles, suspension, air tanks and hoses, deck | No landing legs or kingpin seen | Partner for the semi; lowboy for the excavator |
| **Service / box trucks** (`cntServiceTruck*`, `cntBoxTruck`) | 4 wheels, steering wheel, both seats, dash, mirrors, wipers; roof ladders and rack | Doors and rear box are one shell; no rear door | Enterable cab (open windows, real interior). Ladders to take down |
| **Ambulance** (`cntAmbulanceTruck01`) | Same chassis and cab as the service trucks, plus light lenses | No rear doors | Flashing lights and siren, enterable cab |
| **Cement mixer** (`cementMixer`) | Drum is its own object; wheels, engine | | Turning drum while it crafts |

## Limited: roll, steer, lights

| Model | Separate | Not there |
|---|---|---|
| **Fire truck** (`cntFireTruck01`), 10.2 m | 4 wheels, roof water nozzle, side ladder rack, pump panel knobs and gauges, light bars, mirrors | Sealed cab, no interior, no doors, no aerial ladder. The nozzle could aim and spray (it would suit the forest fire work) |
| **Police car** (`cntPoliceCar01`) | 4 wheels, light bar, two spotlights, push bar, wipers, mirrors, handles | Sealed body, no interior |
| **Pickup** | 4 wheels, roll bar with lamps, side steps, wipers, mirrors | Sealed cab; tailgate is part of the body (the bed is open) |
| **Sedan, SUV, minivan** | 4 wheels, wipers, mirrors, handles | Sealed body, no interior |

## Hand-pushed and other

- **Wild West wagon:** 191 shells; spoked wheels, tongue, boards, torn cover. Could roll if something pulled it.
- **Carts** (shopping, utility, janitor, tilt truck, hand truck): wheels are separate.
- **Raft** (`raft_Prefab`): separate sail and timbers.

## Already built as separate objects

The player 4x4 (`VTruck4x4P`) has `Hood`, `TailGate`, `4X4doorL`, `4X4doorR` and `SteeringWheel` as their own objects, not just shells. Its mods already hide `Hood` and `TailGate` (`vehicles.xml`), so opening them is likely cheap. Which of these the game itself moves was not checked. The other player vehicles and the trader's static copies were not studied.

## Farm tractor, as built (2027-01-01, play-tested: "Everything looks great")

User's rule for it: whatever can articulate should. `DiggerTractor.cs` moves: front axle (swings on its pin, wheels with it), knuckles, hubs and tie rod (steer about a king pin at each end; split from the axle by shared corners), steering cylinder, drive shaft, engine, exhaust and hoses (shake), seat and driver (sprung), gear, range, brake and throttle levers, front and rear shackles (swing), hood with air cleaner and headlamps (lifts); `DiggerWheels.cs` the wheels, steering wheel and pedals. Fixed: body (radiator, fenders, rear axle), the two steps, the two rear lamps. The model has no separate fan, pulley, hitch arms or PTO shaft.

Next for it: field implements (`Roadmap/Drones.md`); the physics below are a first pass that plays well.

**Physics, first pass (play-tested 2027-01-01: flips "pretty realistically" at full speed over rough ground, suspension liked, "overall, it's fantastic"; the high chain had it over in about 7 s, 18.3 kN; the low chain was tried only briefly):** weight where a tractor's is (30% in front, centre 25 cm over the rear axle), rear-wheel drive and brakes on a governed engine, stiff back axle, its own collision boxes, no self-righting. `tbm digger chain low|high|off` chains it to a stake; `tbm digger right` stands it up. Figures in `TractorStability.cs`; code in `DiggerHitch.cs`. By the statics, the drawbar takes 43 kN to lift the front (the tyres give 24 at most) and the high hitch 13 kN. Also from the numbers: hard turns at speed can roll it sideways.

Trap: a shell welded by position can still be separate parts that share no corners (the front axle's knuckles, hubs and tie rod); where even the corners are shared (the steering arms), cut by triangle position. Check the rule on every level of detail, which split differently.

## School bus, as built (play-test passed 2027-01-01)

Long bus only (`DiggerBus.cs`). Moves: the two door leaves, stop sign (given a second face), 8 warning lamps, 18 sliding window panes, driver's window, 2 wipers, 2 roof hatches, hood and fenders (one piece, tilts forward), 2 mud flaps; `DiggerWheels.cs` the wheels, pedals and steering wheel (a flat card, so the survey's "no steering wheel" above was wrong). The model has no engine under the hood, no drive shaft or underside, and the emergency door is painted on the body.
- Tyres: modelled flat on sound rims, 24 equal slices; hub 0.58 m below the tyre's top, 1.3 cm behind the middle of its length, radius 0.60; one tyre per side at the back. Pulling the points round left bulge and folds. What worked (`TyreShape.Lathe`, play-test passed): keep the rim and hub (told apart by their own texture patch), copy one sound slice (from 44 degrees) all the way round, move each copy's u on by its place so the tread runs unbroken, and set the rim's outer ring on the slice positions (it is about 1 cm off centre; otherwise light shows through). A twin tyre 0.4 m inward of each back wheel. The low-detail meshes show the same wheels.
- Driving, tuned to real figures (`BusStability.cs`, `DiggerCoach.cs`; built 2027-01-01, play-tested):

| Figure | Used | Source |
|---|---|---|
| Weight | 7,500 kg | [Vision curb weight 15,100-18,400 lb](https://en.wikipedia.org/wiki/Blue_Bird_Vision) |
| Pulling away | 7 m/s at 5 s, 12 at 14 s, 19 at 33 s (unit-tested) | [Gattis, Nelson, Tubbs 1998, average buses from a stop](https://rosap.ntl.bts.gov/view/dot/37736/dot_37736_DS1.pdf) |
| Braking | 4.5 m/s2 | [at least 60 mph to a stop in 280 ft](https://www.nhtsa.gov/sites/nhtsa.gov/files/121_stopping_distance_fr.pdf) |
| Governor | 65 mph with Shift, 45 without (the 45 is our choice) | [bus order with a 65 mph governor](https://meetings.boardbook.org/Documents/DownloadPDF/11262621?org=1941) |
| Reverse | 4.5 m/s | our estimate from Allison 2500 ratios |
| Steering | 40 degrees, 50 a second | [Vision turning radius 34.9 ft](https://centralstatesbus.com/wp-content/uploads/2025/04/DriverHandbook.pdf), scaled to this longer wheelbase |
| Centre of mass | 1.25 m | none found for a full-size school bus; [motorcoach estimate 1.22 m](https://www.federalregister.gov/documents/2014/08/06/2014-18326/federal-motor-vehicle-safety-standards-bus-rollover-structural-integrity-motorcoach-safety-plan); [small school buses tip at 0.72-0.81 g](https://www.ccmta.ca/web/default/files/PDF/CCMTA_Evaluation_of_15-Passenger_Vans_2013_2_22_1138a.pdf) |

  Power (145 kW at the wheels), the pull above 44 mph and the coasting drag are estimates. The game's per-step speed loss and its stay-upright push are switched off for the bus. Engine size and wheelbases: [Blue Bird spec sheet](https://d20zhcxsm1cs5t.cloudfront.net/uploads/documents/type-c-blue-bird-vision/Blue-Bird-BBCV-Diesel-Spec-Sheet.pdf) (ours is 7.64 m, longest Vision 7.11 m).
- What a heavy vehicle on the borrowed 4x4 needed (found in play-testing 2027-01-01; remember for the other big ones): wheels of 200 kg, not its 45 kg, and `ConfigureVehicleSubsteps(5, 12, 12)`, or they spin back and forth and lock (rim speed seen between -28 and +45 m/s at 9 m/s); the body's drag of 0.05 zeroed (it held the bus to 22 mph); coasting drag on the body, not as wheel brake; the drag field `AirDragVelScale` is a field, so it cannot be patched as a property (a failed patch stops all the mod's later patches); spring sag needs no allowance.
- The slow launch was the game's gear change: `VPEngine` calls `AddRelativeForce(0, 0.2, -2)` (velocity change) on each upshift above 4 m/s, three of them below 27 mph (found with a per-step trace after wrong guesses at a dip and the tyres). Skipped for all our machines.
- Play-tested: on a flat 1000 m runway, two runs gave 16 mph in 5.1 s, 27 in 14.1-14.2 s, 42 in 35.3-35.4 s (real 5.1, 14.0, 33.4); braking 4.3 m/s2; reverse 4.5 m/s; rolls over and stays over until `tbm digger right`. Highest speed 52 mph with Shift, still gaining, when it ran off the end of the runway into a gorge. 65 mph needs about 1.7 km by estimate and is not yet seen.
- Ride height: on the 4x4's wheel positions the bus sat low; `Level` sets the wheel height, and the drawn wheels follow the wheel colliders. Measured in game: ground 0.097 m below the vehicle's origin, so the body rides about 0.1 m higher on its wheels than the model draws it (it subtracted a spring sag that doesn't happen; removed 2027-01-01, checked in the log: wheels on the ground within 5 cm).

## Player 4x4 (`VTruck4x4P`), being built (2027-01-01)

The user wants every single part broken out. Surveyed from the prefab:

- **Underside** (197 shells): live axles front and rear, leaf springs and U-bolts, 4 two-part shocks, 4 radius arms, steering arms, tie rod, two steering rods, front drive shaft with U-joints, a short rear one, transfer case, tank, twin exhausts. The front shaft ends in a box on the chassis above the axle, not at the axle: that is how the model is made.
- **Plow** (65 shells, mod): a V-plow. Two blades on a centre post, 4 two-stage rams, mount frame. Each wing can angle by itself.
- **Supercharger** (84 shells, mod): engine, blower, belt, two pulleys, three intake butterflies on a rod.
- **Already objects of their own:** both doors, hood, tailgate, steering wheel; **mods:** fuel cans, roof rack load, light bar.

**Slice 1, built, underside play-test passed 2027-01-01 (parked, on the shaker)** (`Truck4x4Rig.cs`, `Truck4x4Shape.cs`). On a trial vehicle of its own, `vehicleTbm4x4` (creative menu, "4x4 (trial)"; the vanilla 4x4 is left alone, to compare), which also skips the gear-change shove. Axles and wheels ride and lean with the game's wheels, springs bend, shocks and steering rods follow, the radius arms are bars of one length that the axles swing on (so an axle goes a few cm fore and aft as it travels), knuckles and tie rod steer, each wheel's inner hub steers and rides with them without going round, drive shafts spin, exhaust shakes. Looks only. `tbm 4x4 flex` works the wheels, steering and body while parked; `tbm 4x4 shake` (every empty 4x4 within 20 m at once, to compare vanilla and trial side by side) lifts them by the chassis so the wheels hang, then unseen pads carry the wheels from full droop to full compression, turning the front wheels and spinning all four both ways without torque; `tbm 4x4 push` holds the body and pushes up under the tyres, the axles answering on the game's springs (15,000 N/m, 2,000 N s/m a side) placed where the model draws them (`AxleShake.cs`; axle weight 240 kg is an estimate). First look in game (user, 2027-01-01): both steering bars came apart at their joints (a bar between two knuckle arms must slide without stretching; fixed), and a flex of the axles alone "looks too weird without the wheels and body moving" (they now do). Later looks found radius arms stretching and the inner hubs spinning; both fixed, and the user then called the underside "amazing". Driving it over ground is not yet tried. On the shaker the trial and vanilla trucks log the same figures (same suspension settings). The far levels of detail have fewer parts to move.

**Slice 2, built and play-test passed 2027-01-01** (the hood's inside face not separately confirmed) (seen by the user: throttle plates open, pulleys turn, engine trembles; pulleys were far too slow at 1 to 3 turns a second, the user picked 10 to 25 in game with `tbm 4x4 spin`) (`Truck4x4Body.cs`, `Truck4x4Engine.cs` unit-tested). `tbm 4x4 doors|hood|tailgate [open|shut]`. Doors swing 65 degrees on the hinge lines the model draws, and each also opens for a moment as someone gets in or out on its side. The tailgate drops 90 degrees on the game's own pivot (the seat mod's open position). The hood tilts up 45 degrees from the cowl, with an inside face added (the model draws only the outside, so an open hood was see-through from below; seen by the user, fix not yet seen); the body has no engine under it, so the game's loose car engine (`decoCarMotorFlat`, as in Trader Bob's yard; V8, gearbox and air cleaner) sits in the bay at 80% size, trembling while it runs (the user's idea). Offline its oil pan crosses the front axle's space at hard compression, seen only from below. With the supercharger fitted no hinge clears the blower (checked offline: it hits from 10 degrees, and lifting straight up catches the front pulley), so the hood is lifted and set aside. The blower's two pulleys turn with the engine and its three throttle plates open with the pedal; the belt does not visibly run. Doors, hood and tailgate state is not saved.

**Slice 3a, the plow moving: built and play-test passed 2027-01-01** (`Truck4x4Plow.cs`, `Truck4x4PlowShape.cs` unit-tested). `tbm 4x4 plow up|down|carry|straight|v|left|right`, plow mod fitted. The whole plow lifts about its pins on the truck (edge on the ground, as modelled at 10 cm, or 21 to 25 cm up), each wing swings on the centre post between 30 degrees back and 20 forward (modelled at 25.6, which is the [Western MVP 3](https://westernplows.com/products/mvp-3/)'s 7'8" V against 8'6" straight), and the four rams follow, opening like telescopes: a thin rod from the frame into a fat barrel on the wing, two thinner stages copied from the barrel and a second length of rod, nothing stretched (the first try stretched the barrel, seen by the user in the straight pose). Lift and swing speeds are set by eye.

**Limits of the model (2027-01-01, after the user saw parts passing through each other):** every wing angle and lift height was tested offline for parts crossing, against the truck, its front wheels at full steer and travel, and each other. The push bumper was in the way of the frame and upper rams, so the plow mod takes it off (two short stubs then carry the bar the plow hangs on). Both wings forward run their inner ends into each other (21 cm at 30 degrees), so there is no scoop; straight overlapped 4 cm, mitred off. A wing 30 degrees forward would need a ram 2.3 times its shortest, more than three nested stages give, so a wing angled forward stops at 20. Angled keeps the trailing wing back at 30, as in the V, and moves only the other (the user, 2027-01-01, as a real V-plow does). Blades, wheels and lift are clear throughout.

**Slice 3b, pushing: built and play-test passed 2027-01-01** ("This feels pretty good"; some left-over bits of snow make bumps, which the user finds not far off real plowing, so they are left) (`Truck4x4PlowWork.cs`). The user chose to strip the snow layer to dirt (the snow biome's ground is one layer of `terrSnow` blocks over dirt). Blade down and going forward, `terrSnow` under the edge turns to dirt at the same height (the layer is a whole cell of the ground), and snow standing over 0.15 m above the truck's own ground is shaved, up to 0.3 m a pass; the plow's own piles go back to the height they were laid on. Dirt work was built, then dropped by the user after play-testing ("causing us more problems than it's worth"): only `terrSnow` is touched; built ground and trader areas are left. The load leaves the trailing end as a windrow, or rides ahead of a straight blade (2.5 m3) until it is lifted or backed off. Put-down loads are spread over several columns, none built more than 0.4 m above the truck (the first play-test dumped a straight blade's 2.5 m3 on one square metre, which the truck then sat on). The game's ground is rigid and a windrow hit like rock (seen by the user), so a pile the plow laid is crushed flat just ahead of the truck that drives into it, with the cutting equation's drag; which columns were piled is remembered only until the game closes, and only a truck with the plow fitted crushes. The drag is the earthmoving equation already used for the diggers (`SoilForce.Cut`) plus the carried heap's friction. The 0.3 m of snow per square metre, the 2.5 m3 and the shave limits are chosen, not sourced.

## The other player vehicles, every part (examined 2027-01-02)

Bicycle (`VBikeMountainP`), minibike (`VBikeMiniP`), motorcycle (`VMotorcycleP`) and gyrocopter (`VGyrocopterP`); the helicopter and joke blimp are commented out in `entityclasses.xml` and were not looked at. Read offline from `vehicles.bundle`, most detailed level only; every shell was sorted into a named part (`Scripts/vehicle/part_map.py`, which draws `<prefab>/parts.png` in `%TEMP%\tbm_assets`). Part names are a reading of the shapes, with a few shells possibly in the wrong group. Nothing was checked in game, and the far levels of detail were not looked at.

**What the game already moves** (`VPSteering`, `VPPedals`, `EntityVehicle.UpdateMotors` and its wheel update): forks and handlebars steer (bicycle 31 degrees, minibike and motorcycle 30), their wheels spin, the bicycle's crank turns and the pedals stay level, the gyro's rotor and propeller spin. None of the four has wheel travel (`tireSuspensionPercent` unset), and **the gyro's three wheels never spin** (no `tireTransform`) and its controls never move (`steerMaxAngle` 0).

**Bicycle** (348 shells without the mods):

| Part | Could do | Catch |
|---|---|---|
| Chain, one smooth loop | Run round with the crank | No links modelled, so it needs a moving texture to show |
| Rear derailleur, cage and two jockey wheels | Jockey wheels spin, cage swings on a gear change | |
| Chainring and crank arms; pedals; wheels and sprocket | Already move | |
| Brake levers and shifters on the bar | Squeeze on braking | |
| Front and rear brake calipers, straddle wires | Close on the rim | |
| Cables (2) | Bend with the steering | A cable is one shell; its points would have to be bent |
| Suspension fork: lower blades and collars separate | Travel | Tubes, crown and bellows are one shell, to be squashed or cut. No rear suspension modelled |
| Kickstand | Down when parked, up when ridden | |
| Saddle and post; mirror; rear rack; luggage, bottles, straps | Sway or shake | Decoration |

**Minibike** (356 shells):

| Part | Could do | Catch |
|---|---|---|
| Chain, links modelled | Run round | One shell: its points slid along the loop |
| Engine: block, finned barrel, carburettor, pipes (130) | Tremble with revs | No flywheel or pull cord seen |
| Exhaust (4) | Shake, smoke is already there | |
| Fork: springs and lower legs separate | Travel | |
| Rear shocks and springs (6) | Little | The rails from axle to front are one piece: no rear arm to swing |
| Brake lever and cable (left bar) | Squeeze | |
| Seat pad and rack, tail lamp and rear fender, footpegs, bottles, headlamp | Shake or sit still | |
| Supercharger mod: a motor, battery, two pulleys and a belt | Pulleys spin | |

**Motorcycle** (836 shells):

| Part | Could do | Catch |
|---|---|---|
| **Radial engine, 8 cylinders, 16 separate pushrods** with forked ends (482) | Pushrods pump in firing order, engine shakes | The best thing in the four models |
| Toothed drive belt and its two pulleys | Belt runs, pulleys turn | Belt is one shell |
| Chain, links modelled | Run round | Same |
| Springer fork: sliding legs, springs, yokes | Travel | Which shells slide is not worked out |
| Rear shocks and springs (5) | Travel | Whether the rear arm is free of the frame is not checked |
| Hand levers, grips, switches, mirror | Clutch and brake levers squeeze, throttle grip twists | |
| Foot levers and pegs, kickstand | Shift and brake; stand folds | |
| Front brake blocks; wheels (the rear has sprocket and disc) | Wheels already spin | |
| Saddle, hide tank covers, racks, fenders, bird skull and feathers, headlamp | Feathers flutter; the rest sits | |
| Supercharger mod: radiator, pump, pulley and cord | Pulley spins | |

**Gyrocopter** (748 shells without the other mods):

| Part | Could do | Catch |
|---|---|---|
| Control stick (10), one | Move with pitch and roll | |
| Two long control rods up the mast | Follow the stick | |
| Rotor and teeter head (39) | Tilt with the stick, teeter, flap; spin already happens | |
| Rudder pedals, two pairs, with their cylinders (22) | Push with yaw | |
| Tail fin and stabilisers | Rudder swings with yaw | The fin is one piece with no hinged rudder: the whole fin turns, or it is cut |
| Two main wheels (own objects), nose wheel and its leg and strut | Spin on the ground; nose wheel steers | Nose wheel is part of the body mesh, to be cut out |
| Flat engine, intake, pipes, radiator can (306) | Tremble; propeller already spins | |
| Flexible line from engine to rotor head | Spin-up before take-off | Taken to be the pre-rotator drive: a guess |
| Instrument panel, 6 or so gauges (8) | Needles for speed, height, fuel, rotor speed | Needles not modelled: we would add them |
| Seats, nose cowl, packs and bottles, headlamp, keel and struts | Sit still | No suspension modelled |

## Motorcycle, as built (`vehicleTbmMotorcycle`, 2027-01-02, slices 1 and 2 play-test passed)

Separate trial vehicle beside the vanilla one (`MotoRig.cs`; piece table `MotoShape.cs` made by `Scripts/vehicle/motorcycle/shape_emit.py`; arithmetic `MotoMath.cs`, unit-tested). "Go all out" (user). Built in slices:

1. **Running gear (play-test passed):** the 16 valve assemblies (10 shells each: tappet, forked rod, pins, rocker eye) slide 12 mm on their own axes in firing order, the tappet's neck telescoping; engine trembles, with its ring on the left, the exhaust mod (fading to still where it rests on the frame) and the supercharger mod (shown by the trial bike; pulley turns, belt teeth run in the texture); frame tubes, footpeg mounts and bolts stay still; chain to the rear wheel goes with the wheel, chain to the crank and the gearbox sprocket with the engine. `tbm moto run` runs parked bikes; `tbm moto spin idle full` (6 and 14).
2. **Suspension (play-test passed):** rear arm on the pivot bolts at the foot of its tubes, carrying fender, rack, tail lamps, brake, wheel, and the seat and storage mods; long shock follows; the two folded passenger pegs ride on the arm; the chain swings about the gearbox sprocket. Springer fork: fender, brake and rockers slide, the four tubes are parted inside their sleeves (at -0.42 up the fork) and the lower halves slide rigidly; the sleeves stay (squashing them was rejected in play-test). Travel front -7 to +2 cm (the bridge stops under the sleeves), rear -6 to +1 cm (the fender is modelled right under the saddle). `tbm moto lift` (holds every empty motorcycle within 20 m upright in the air, suspension hanging) and `tbm moto shake` (`MotoShaker.cs`). Driven movement, not springs: the game gives a motorcycle no wheel travel. Nothing moves the suspension on the road yet.
3. **Controls and the rest (to do):** clutch and brake levers, throttle grip, foot levers, feathers.

Also corrected from the table above: the right-hand "toothed belt" is a second linked chain. **Kickstand left as it is:** it is modelled tight under the frame and no swing lifts the foot more than about 2 cm without passing through something.

## Driving fixes every converted vehicle needs (`DiggerRoad.cs`)

- Applied to every machine we wear: the gear-change shove (`VPEngine`, 2 m/s backward and a hop on each upshift above 4 m/s) is skipped.
- Applied to machines with their own drive (tractor, bus): no stay-upright force (`UpForce`), no stopped-vehicle nudge (`UnstickForce`).
- To call when a vehicle gets real weight and speeds: `DiggerRoad.NoDrag` (the game's 0.997 per step and the truck body's drag; add the machine's own) and `DiggerRoad.HeavyWheels` (45 kg wheels are unstable under several tonnes). Used by the bus only so far.
- Still per vehicle, at its conversion: mass, centre of mass and whether it rolls over, steering, speeds and pull. The trucks, backhoe, forklift and excavators have not had this.

## The train in Area 7 (`bunker_00`)

Read from the prefab files 2027-01-01; not looked at in game.

- **Not a model.** It is built from ordinary shape blocks, so there are no parts to cut out. No asset in the game bundles has "train" or "subway" in its name.
- **Body:** 17 blocks long (x 64-80), 5 wide (z 84-88), floor at y 5-6, windows at y 7, arched roof at y 8. Blue seats in two groups, control panels at both ends. It reads as two halves, but it is one continuous body; the same blocks appear nowhere else in the POI.
- **Track:** one concrete beam (a monorail) on columns every 6 blocks, about 4 blocks above the tunnel floor, running the full 100-block width of the POI.
- **No wheels and no door blocks** in the train itself (the one door block nearby, a trailer door, is on the platform side).
- **To make it run:** our own entity that builds its look from these blocks and moves along the beam, with seats. Rails are on the subway-link goal, so this would be a first rail vehicle.

## The tower cranes

Read from the prefab files 2027-01-02, after the user named the two places. The parts were not examined up close in game.

- **Not models.** Tower, jib and cab are blocks. No model named crane, pulley, winch or boom in the entity bundles (other bundles not searched), so anything that looks like a pulley is probably a small block. The parts `part_crane_tip`, `part_crane_rear` and `part_container_mobile_crane` are blocks too.
- **Doominium Tower (`skyscraper_04`):** truss jib at y40 from x14 to 44 at z24, mast at x34 z24 up to y46 or higher, glassed cab (x32-36, y37-41) with control panels, ladder and hatch. No rope or hoist models.
- **Meridian Center (`remnant_skyscraper_04`), high crane:** mast at (56,27) to y48, `steelShapes:trussing` jib at y43 from x34 to 55, a `theaterSeat` at (55,41,26), hanging `modularRope` at (33,38-43,26).
- **Meridian Center, low crane:** mast at (33,38) to y39, boom at y34 along z 19-37, a `theaterSeat` at (34,32,37). Another rope at (51,32-35,8), purpose unknown.
- **Real hoist models** (`industrial.bundle`, the `decoHoist*` blocks): trolley with motor (`hoistTopMount`), hook block (`hoistHook`), chains, spreader frame, magnet.

## The user's list (2027-01-01)

Order: **farm tractor, then school bus.** The army truck is done; the tractor is built and play-tested (`vehicleTbmTractor`, `tbm digger tractor`). Then, order not set:

- Ambulance and service trucks.
- Player 4x4, the entire thing, plow included.
- Grocery cart, tilt truck, utility cart, hand truck, janitor cart: later they become loot containers for early-game travel on foot, and hold dirt and rock once buckets and truck beds can be filled.
- Cement mixer.
- Wild West wagon, if possible: the game has complete front and back wheel models (`wildWestWagonWheelFront/Back`), so one could be restored and articulated, maybe with a tow mod.
- Bicycle, minibike, motorcycle and gyrocopter: examined part by part 2027-01-02 (above). Motorcycle first, "go all out": slices 1 and 2 done (above).
- Semi: wanted drivable. The cab is sealed (nothing modelled inside), which does not stop driving it; only a view from inside would be missing.

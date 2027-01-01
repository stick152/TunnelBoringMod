# Vanilla vehicle models: what can be articulated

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
- Ride height: on the 4x4's wheel positions the bus sat low; `Level` sets the wheel height from radius, spring and mass, and the drawn wheels follow the wheel colliders. Measured in game: ground 0.097 m below the vehicle's origin, so the body rides about 0.1 m higher on its wheels than the model draws it (not complained of).

## The train in Area 7 (`bunker_00`)

Read from the prefab files 2027-01-01; not looked at in game.

- **Not a model.** It is built from ordinary shape blocks, so there are no parts to cut out. No asset in the game bundles has "train" or "subway" in its name.
- **Body:** 17 blocks long (x 64-80), 5 wide (z 84-88), floor at y 5-6, windows at y 7, arched roof at y 8. Blue seats in two groups, control panels at both ends. It reads as two halves, but it is one continuous body; the same blocks appear nowhere else in the POI.
- **Track:** one concrete beam (a monorail) on columns every 6 blocks, about 4 blocks above the tunnel floor, running the full 100-block width of the POI.
- **No wheels and no door blocks** in the train itself (the one door block nearby, a trailer door, is on the platform side).
- **To make it run:** our own entity that builds its look from these blocks and moves along the beam, with seats. Rails are on the subway-link goal, so this would be a first rail vehicle.

## The user's list (2027-01-01)

Order: **farm tractor, then school bus.** The army truck is done; the tractor is built and play-tested (`vehicleTbmTractor`, `tbm digger tractor`). Then, order not set:

- Ambulance and service trucks.
- Player 4x4, the entire thing, plow included.
- Grocery cart, tilt truck, utility cart, hand truck, janitor cart: later they become loot containers for early-game travel on foot, and hold dirt and rock once buckets and truck beds can be filled.
- Cement mixer.
- Wild West wagon, if possible: the game has complete front and back wheel models (`wildWestWagonWheelFront/Back`), so one could be restored and articulated, maybe with a tow mod.
- Semi: wanted drivable. The cab is sealed (nothing modelled inside), which does not stop driving it; only a view from inside would be missing.

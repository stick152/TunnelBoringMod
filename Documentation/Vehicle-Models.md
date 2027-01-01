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

## Suggested order

1. Army truck (reuses the farm truck code). **Built and play-tested 2027-01-01.**
2. Farm tractor (best unused model).
3. School bus.
4. Semi and flatbed (needs towing physics, which nothing in the game has).

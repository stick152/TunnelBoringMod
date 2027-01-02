# Working on a vehicle's model: start here

How to take a vanilla vehicle and make its parts move. Read this, then the vehicle's entry in [Vehicle-Models.md](Vehicle-Models.md) (what each model has, and what was learned building each one). Done so far: army truck, farm tractor, school bus, trial 4x4, trial motorcycle.

## What the user wants

- **If it _can_ articulate, it _should_ articulate.** Drive shaft and all. "Go all out."
- A converted vehicle is a **separate trial vehicle** beside the vanilla one (creative menu, "... (trial)"), so the two can be compared. The vanilla one is not changed.
- A **shaker rig** that takes the trial and vanilla vehicle side by side: lift, let the suspension hang, then work it through its travel, steer, and drive the driveline in the air. **Everything that articulates goes through its motion on the rig.** It is one command for every vehicle, `tbm shake` (`VehicleShaker.cs`, timetable in `ShakeMath.cs`): do not write a new shaker for a vehicle. For a new moving part, have its code read `VehicleShaker.Of(vehicle)` (`Open(act)`, `Sweep(act, ...)`, `Lever(act)`, `Spin`, `Throttle`), and add the act to `VehicleShaker.Has`.
- Build in **slices** (running gear, then suspension, then controls), each play-tested before the next.

What they catch by eye, so check it offline first:

- Joints that come apart; rods and arms that stretch or shrink (a rigid link keeps its length and constrains what it holds).
- Squashing where a real part slides: sliding parts are cut at a hidden place and move rigidly.
- Parts passing through each other (find the limits offline; taking a part off, like the plow's push bumper, is acceptable).
- Things that shake with the engine but are welded or bolted to the frame, and things that sit still but are fixed to something that moves.
- Wheels, chains and belts: a chain to a wheel moves only when the wheel does; a pulley's belt must run too.
- Anything left behind when its neighbours move, and wheels or hubs that spin or steer when they should not (or the reverse).
- A drawn part that vanishes or stays at a far level of detail.

## Setup (once per machine)

```powershell
python -m venv $env:TEMP\tbm_assets\venv
& $env:TEMP\tbm_assets\venv\Scripts\python.exe -m pip install -r Scripts\vehicle\requirements.txt
```

Below, `py` is that `python.exe`; run from `Scripts\vehicle`. The work folder is `%TEMP%\tbm_assets` (`TBM_ASSETS` overrides it; the game folder is `TBM_GAME`). Dumps and pictures go there, **never into the repo**: they are the game's assets. The user wants the pictures kept there with the earlier ones.

## The tools (`Scripts/vehicle/`)

| Script | Does |
|---|---|
| `dump_prefab.py <Prefab>` | Reads **any** model from the game's bundles: node tree, every mesh split into shells, a numbered picture and a textured picture per mesh, and `shells.txt` (number, size, place). `--find <text>` lists model names. |
| `table.py` | Writes a new vehicle's C# shape table from a list of shell numbers per role; no emitter to write (example in its header). |
| `look.py <Prefab> <mesh> ...` | Close-up of chosen shells (by id, region, size), highlighted or textured, with their centre, size and colour. |
| `part_map.py [vehicle ...]` | Sorts every shell of bicycle, minibike, motorcycle, gyrocopter into named parts and draws a map. |
| `meshlib.py` | The shared functions: load, draw, `gap` (a joint), `samples` and `cells` (overlap). Use it for any new check. |
| `motorcycle/pose.py` | Poses the suspension offline: picture at both ends of travel, then what would cross what. |
| `motorcycle/shape_emit.py` | Regenerates `MotoShape.cs` (`roles.py`, `rig.py` hold which shell is which). |
| `truck4x4/shape_emit.py` | Regenerates `Truck4x4Shape.cs` (`rig.py` holds roles and the underside's kinematics). |
| `truck4x4/joints.py` | How far the steering joints open over steer and travel. |
| `truck4x4/plow_limits.py` | Every plow angle and lift tried for parts crossing. The pattern for limits of any moving attachment. |
| `../dump-models.py` | Older whole-bundle survey: one picture per prefab. |

The `shape_emit.py` scripts only compare unless given `--write`. On 2027-01-02 both reproduced the committed files exactly. **After a game update** dump again and run them: a difference means the model or the shell numbers changed, and the numbers in the role tables must be checked by eye.

## Finding a model

A block's model is its `Model` property in `<game>\Data\Config\blocks.xml`; a drivable vehicle's is `Prefab` in `entityclasses.xml`. Or `py dump_prefab.py --find bus`.

| Vehicle | Prefab |
|---|---|
| Drivable | `VTruck4x4P`, `VMotorcycleP`, `VBikeMountainP`, `VBikeMiniP`, `VGyrocopterP` |
| School bus | `bus_shortPrefab` (block `cntBusSchoolShort`), `bus_shuttlePrefab`, `busPrefab` |
| Machines | `excavatorPrefab`, `excavatorClawPrefab`, `backhoePrefab`, `ForkliftPrefab`, `tractorPrefab` |
| Trucks | `armyTruckPrefab`, `farmTruckPrefab`, `serviceTruckGenericPrefab`, `ambulanceTruck01Prefab`, `fireTruckPrefab` |
| Hand-pushed and other | `groceryCartEmptyPrefab`, `utilityCartEmptyPrefab`, `janitorCartPrefab`, `handTruckPrefab`, `cementMixerPrefab`, `wildWestWagonPrefab` |

**Which way it faces differs.** The pictures' `left`/`front` names assume +z is forward; on the excavator the arm runs along x. Check before naming sides or picking axes.

## A new vehicle, step by step

1. **Read the model.** `py dump_prefab.py <Prefab>`. Read `tree.txt` first: parts that are already objects of their own (doors, hood, wheels, steering wheel, mods) need no cutting, and the transform names tell you what the game already moves. Then the numbered and textured pictures. Check the decompiled source for what the game animates (`VPSteering`, `VPPedals`, `VPEngine`, `EntityVehicle`), so nothing is moved twice.
2. **Name the shells.** Look with `look.py` until every shell that will move, and everything near it, is identified. Position rules go a long way; the exceptions are lists of ids. To tell frame from engine, colour by the game texture: the motorcycle's frame paint is rust (red minus blue over 28), engine metal is grey.
3. **Report and agree.** Tell the user what can move, what cannot and why; add the table to `Vehicle-Models.md`.
4. **Write the kinematics in Python and pose it** (`motorcycle/pose.py`, `truck4x4/rig.py` are the models). Pivots and axes are measured from shells, not guessed. Look at the pictures at both ends of travel, check joint gaps and crossings, and set the travel limits to what is clear.
5. **Emit the C# table** with `table.write` in `Scripts/vehicle/<vehicle>/shape_emit.py`: one box (low and high corner) per shell of the most detailed mesh, with its role. At run time a shell of any level of detail takes the role of the nearest box, so no vertex indices are stored. Commit what says which shell is which; never leave it only in temp.
6. **Put the arithmetic in game-free files** (`<Vehicle>Math.cs`, `<Vehicle>Shape.cs`), link them in `Fieldbook.Tests.csproj`, and unit-test them.
7. **Build the rig and command, and hook it into the shaker** (below), build, and have the user look.

## What is reusable, and what each vehicle needs of its own

Reusable as it is: reading, numbering, drawing, overlap and joint checks, the shape table, and the C# mesh cutting. Per vehicle, and not avoidable: **which shell is which** (looked at by eye), **how the parts move** (pivots, axes, travel), and its rig class. Put those in `Scripts/vehicle/<vehicle>/`; anything general goes in the shared files, not in a throwaway script.

The bus, tractor, army truck and excavators were converted before these tools: they cut by rules written in their C# (`DiggerBus.cs`, `DiggerTractor.cs`, `DiggerTruck.cs`, `DiggerExcavator.cs`), with no table and no scripts here. Their parts can be inspected with the tools; leave working rules alone unless asked to redo them.

## The C# side

Models to copy: `MotoRig.cs` (newest, smallest), `Truck4x4Rig.cs` (axles, steering links), `DiggerBus.cs` and `DiggerTractor.cs` (machines with their own drive).

**Registering a trial vehicle** (follow `vehicleTbmMotorcycle` through each):

- `Mod/Config/entityclasses.xml`: a copy of the vanilla entity class under the new name, same `Prefab`.
- `Mod/Config/items.xml`: `<name>Placeable` that `Extends` the vanilla placeable.
- `Mod/Config/Localization.csv`: both names.
- `DiggerSpike.cs`: `DiggerVehiclePatch` (which `vehicles.xml` entry it borrows, lower case) and `DiggerAppearPatch` (call your rig's `Appeared`).
- `ConsoleCmdTbm.cs` (the sub-command) and `ConsoleHelp.cs`, then regenerate `Console.md` (`UPDATE_CONSOLE_DOC=1 dotnet test Fieldbook.Tests`).
- `Documentation/Releases/Unreleased.md`, `Vehicle-Models.md`, `Roadmap/Drones.md`.

**Cutting a mesh** (`MotoRig.Cut`): `MeshCopy.Positions/Triangles` read it, `MeshPieces.Find(positions, triangles, 0.001f)` splits it into shells, the shape table's `Match` gives each a role, `MeshCopy.Subset` makes a mesh per role, `DiggerWheels.Part` adds it as a child sharing the material, paint, tag and LOD group; the original gets what is left. `MeshCopy.Copies` builds new triangles (used to part a tube partway, `MotoRig.Parted`). Destroy made meshes in `OnDestroy`.

**Moving it:** in `LateUpdate`. Whole rigid parts move by transform; only parts that deform or flow (chains, springs, a telescoping neck) rewrite vertices (`MarkDynamic` once). A belt with no modelled links runs by scrolling its UVs.

**Traps:**

- A mesh's own space can be offset from the model's (motorcycle: mesh = model - (0, 0.042, 0.462), and its mods share it). Check before writing pivots into C#.
- Apply the prefab's transforms when reading offline (`dump_prefab.py` does).
- Levels of detail split into different shells: check every level (`motorcycle/shape_emit.py` prints the role counts per level).
- One welded shell can be several parts: split by shared corners, or by triangle position if even corners are shared. Several shells can also be one part.
- The game switches mod parts on by tags; some vanilla models have a part no XML ever shows (motorcycle supercharger).
- The game gives a motorcycle no wheel travel, and stands wheels upright on a solid axle: what the game does not move, the rig must.
- Fast spinning or scrolling aliases; `MotoMath.Seen` limits the apparent step. The user tunes speeds with a `spin` command.
- A tyre modelled flat cannot be stretched round: copy a sound slice (`TyreShape.Lathe`).
- Long pure-Python distance checks time out. Use `meshlib.cells` overlap on a grid.

**Driving changes** (weight, speeds, suspension) are a separate job: shared fixes are in `DiggerRoad.cs` and go on every converted vehicle (see Vehicle-Models.md). Use real figures with sources, and log per physics step before theorising.

## Play-testing

Follow `CLAUDE.md`. Build with the game closed (`dotnet build -c Release` deploys). On "load me in": check no game is running, run `Scripts\load-me-in.ps1`, then watch the log (`[TunnelBoringMod]` lines, ` ERR `, `Exception`). The user drives; no teleports or keystrokes. Have the rig log what it cut and fitted (counts per role), so a wrong model shows in the log before it shows on screen. The user reports with screenshots, circling pieces: find them with `look.py` from the same side. Nothing is "confirmed" until they say so.

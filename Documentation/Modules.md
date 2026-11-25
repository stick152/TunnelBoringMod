# Machine family and add-on modules (plan, 2026-11-24)

Planning document. Nothing here is built yet unless marked. Status lives in `Roadmap.md`; engine findings in `Design.md`.

## Principles
- **The TBM is a large machine that bores a tunnel and nothing else.** Forward, turns and slopes only, with a **limit on how steeply it can ascend** (decision 2026-11-24; limit set 2026-11-24: climb at most 1:3, about 18 degrees; diving still allows up to 1:1). It never digs vertical shafts, and the plain vertical `U`/`D` tokens are to be removed from the TBM. Vertical travel comes only from the Manhole Drill. (Today's `M`/`MD` tokens are the prototype of the shaft logic; they move to the manhole drill below.)
- Capabilities come from **modules** (mounted add-ons) and **upgrades** (tiers), not from one do-everything block. Each module is a separate vanilla-style block/item with its own recipe and unlock.
- Everything that places or removes blocks runs through the shared **BoringJobs core** (server-authoritative, persisted, staged placement). New machines reuse the stability findings (staged cap, bottom-up lining, `StabilityFull` blocks, `DensityAir`).
- Costs come from machine storage (Phase 3). Until then everything is free.

## Module 1: Manhole Drill (vertical shafts)
Two forms sharing one engine:
1. **Mounted module** on the TBM: bores shafts **up or down** from the tunnel it is in, then returns control to the TBM. This is the way to connect multi-layered tunnels.
2. **Portable unit** (carry item, placed on the surface): drills **down** from the surface with its own small program.

Programming (portable unit, later also mounted):
- A list of **levels**: depth/length per level, and a **branch** at each level (none, 1-, 2-, 3-, 4-way box, or a tunnel stub to bore later by a TBM).
- Shape: **square** (today's 3x3 + ring) and **round** variants (round lining shapes from Phase 5).
- Level boxes: the 1/2/3/4-way junction blocks from the backlog, with platforms and guard rails.
- Same stored-program / AFK rules as the TBM.

**Offset from the tunnel (design change).** A shaft should not sit directly on the tunnel. It is offset sideways by a short **connector stub** with a **doorway** (frame, optional door) so you walk out of the tunnel into the shaft and the tunnel stays clear. Needed pieces: choose the offset side (a solid side wall, as the ladder-side check does today), bore and line the stub, place the door frame, keep the ladder on the far wall, landing at the doorway.

Already built (prototype, inside the TBM today): 3x3 shaft, ladder on a side wall chosen with an air check, staged cap with thin `tbmPlate` plates flush with the highest ground, hatch hinged over the ladder, platforms at tunnel floors, final bottom-up lining.

### Stationary drilling rig (idea added 2026-11-24, for later)
A third form of the Manhole Drill, alongside the TBM-mounted module and the portable unit: a **stationary rig for down shafts**. A **control head** sits on the surface; the drill works down inside the shaft below it.
- **Status at the head:** a player who stays in range (the usual ~48 m rule) can walk past and check progress, either on a **modeled screen** on the head unit (model work, Phase 6) or through the **pie menu** (as the console does today): depth, current level, state, ETA, materials collected, any stop reason.
- **Multi-level stations:** the rig can drill a shaft with stations at chosen depths, so tunnels can be bored at many depths. Each level is a program entry: depth, then a station box at that depth (1/2/3/4-way, or plain landing, with doorways facing the chosen directions). The rig pauses at the level, builds the box (platform, doorway frames, guard rails later), then goes on. The shaft stays one continuous ladder column through every station.
- **Reuse:** same shaft job engine (staged cap, bottom-up lining, ladder/platform logic, storage routing and bundling); the head unit replaces the console block as the machine's anchor and owns the program, the status and the output storage. The stations are the "junction blocks" already on the backlog.
- **Output:** a storage in the head unit (like the carrier's), backpack of the owner as fallback; the head is pickup-able when empty.
- **Status for other players:** needs the server-to-client status replication from Phase 3 (the screen and pie menu must show live data on remote clients too).
- **Programming:** levels and branches use the same text/queue idea as the TBM program (new tokens or a separate shaft program); the window gets a "levels" editor instead of segment kinds.
Open: head unit as a block (like the console, a placeable that stays put) or as a stationary vehicle; whether a modeled screen is practical with vanilla assets (research: what vanilla offers for text or screens on a block); how deep a rig may go and its fuel/power; whether the rig can also drill up from a lower station.

## Module 2: Cutting heads (speed and hardness)
- Head tiers (names TBD), e.g. basic, carbide, diamond. Each has a **power** value.
- Each block/material has a **hardness**. Step time = base time scaled by hardness / head power, so soil, clay and rock cut fast and **metal ores and metal blocks cut very slowly** until a better head is fitted. A head may also have a hard limit (cannot cut X at all).
- Data: read vanilla block/material hardness (`MaxDamage`, material damage category) at runtime where possible; fall back to a small table in XML.
- Window shows current head, estimated time and a "slow: metal ahead" warning.

## Module 3: Bore size and support kits
- Bore sizes 3x3 / 5x5 / 7x7 as machine upgrades (Phase 4). Larger bores need bigger heads and power.
- **Support progression** while boring, taken from storage:
  1. Start: **wood** supports, ladders and **torches at intervals**.
  2. Upgrade: concrete/steel lining (`tbmLining` family), round and half-round shapes.
  3. Later: rail-ready tunnel (Ashen Rails).
- Interval and kind are chosen in the program window; a missing item pauses the machine with a reason.

## Module 4: Storage, conveyor, smelter (Phase 3 and 5)
- Output conveyor into adjacent storage; ground overflow when full.
- Auto-smelt on the way into storage (vanilla forge recipes).

## Module 5: Rail layer (Phase 5)
- Ashen Rails soft dependency: lays track as it bores; curve clearance rules are in `Design.md`.

## Module 6: Construction tools (new line)
Same job engine, other footprints. Candidates, roughly in value order:
- **Terrain leveler**: flatten a rectangle to a target height (cut and fill), for building pads and rail beds.
- **Trencher**: shallow straight cut with optional lining (drainage, cables).
- **Ramp / cutting builder**: cut a graded slope into a hillside with side walls.
- **Backfill / filler**: fill holes or old tunnels with a chosen block.
- **Foundation pad**: lay a level concrete or gravel slab.
Each is a block/item with a small program like the TBM (queue of segments).

## Smooth movement (research item)
Decision 2026-11-24: try a **vanilla vehicle (minibike) as the holder of the console**; the TBM is a very slow vehicle. See "Vehicle carrier research" below.

Goal: the machine glides forward instead of hopping one block per step; cutting stays per-block.
- A placed block cannot move between cells, so smooth motion needs a **visual entity** (or vehicle-like entity) carrying the model and moved continuously, with the logical console block kept as the anchor.
- Options to evaluate in a spike (none tried yet):
  - A. **Entity model that glides** along the path while the console block hops under it (or is hidden). Needs a custom model, so it ties to Phase 6 (asset bundles).
  - B. **Vehicle-based machine** (a vanilla vehicle entity as the carrier). Smooth movement and rider/storage behaviour from vanilla, but physics and collision with a freshly cut tunnel need testing.
  - C. Keep block hops but shorten the step interval and add dust/sound (cheapest, not smooth).
- Needed regardless: multiplayer sync of the entity position, and cleanup if the job stops or crashes.
- Decide after the spike. Suggested order: C now (cheap), A or B with the real model in Phase 6.

## Vehicle carrier research (2026-11-24, from the decompiled game code and configs; nothing run in game yet)
Facts found:
- A vehicle is pure XML plus a prefab: `vehicles.xml` (parts: chassis, wheels, steering, seat, engine, fuel tank, headlight, **storage**), an `entity_class` (`Class` = `EntityMinibike` etc., `Prefab`), and a placeable item with `Action1 Class=SpawnVehicle`. A new vehicle can **reuse the minibike prefab**, so no asset bundle is needed for a first version.
- `VPStorage` is a vehicle part, so the carrier can have its **own storage** (a possible conveyor target instead of adjacent storage blocks).
- Physics: `EntityVehicle` owns a Rigidbody (`vehicleRB`, gravity applied by hand). Only the non-remote instance simulates; remote copies are kinematic and lerp towards the synced position, so other players see a smoothed position and it is multiplayer-capable. Motion is wheel-torque driven (`motorTorque`, `velocityMax_*` in `vehicles.xml`), so a slow top speed is a config value.
- `RBActive`: a vehicle with no driver goes to sleep (`PhysicsResetAndSleep`, kinematic). An unattended carrier is therefore **not simulated**; we would have to move it ourselves (set position, or wake it and apply torque), which needs a Harmony patch or our own `EntityVehicle` subclass (the `Class` attribute resolves types in the mod DLL, to be verified).
- Persistence: `VehicleManager` saves active and unloaded vehicles; a vehicle unloads with its chunks, so a job must cope with its carrier being absent.
- The console block would be replaced or paired with the vehicle: interaction moves from the block radial to the vehicle's activate command, and the job anchor becomes the vehicle position (the bore still cuts per block ahead of it).

Risks / unknowns: wheels collide with terrain colliders, which update after voxel edits, so a freshly cut tunnel may lag under the wheels; a 3x3 tunnel against vehicle size and `RotateToGround`; steering and slope handling under mod control; server-side driving of an unattended vehicle; interaction with Ashen Rails track.

Things to test (in game, mostly no code):
1. **Fit and drive**: spawn a minibike (`giveself vehicleMinibikePlaceable`) and ride it through a bored tunnel: straight, a 90-degree curve, a slope, past a manhole. Does it fit, collide or snag?
2. **Collision lag**: park a minibike, bore a TBM tunnel under or through its position, see whether it falls into the freshly cut space and how fast.
3. **Unattended behaviour**: leave a minibike in a tunnel, walk away and return, relog and reload the chunk: does it stay, sleep, drift or despawn?
4. **Slow speed**: I can add a test vehicle (a minibike clone in a mod `vehicles.xml`/`entityclasses.xml`/`items.xml` with a very low `velocityMax`) so you can drive it at TBM speed and check it still climbs a slope and feels right.
5. **Rider and passengers**: can a player stand on or ride the carrier while it moves (seat parts, standing on top)?
6. **Multiplayer smoothness** (when possible): driver on one client, another watching from a distance.
7. **Storage**: add a storage part to the test vehicle and confirm slot count and access.
8. **Rails**: does a minibike sit sanely on Ashen Rails track, since both want the tunnel floor?
Outcome of tests 1 to 3 decides the vehicle versus entity-glide question.

Results so far (play-tested 2026-11-24):
- Test 1: a minibike drives through bored tunnels fine.
- Test 2: **a minibike left in place floats** when the TBM digs a slope under it (physics sleeps and does not notice the lowered ground). A carrier must be actively moved or woken, never left to the ground to follow.
- Test 3: after leaving and relogging, the minibike was sitting on the lowered surface (it settles on reload).
- Test 5: a player cannot stand on the console block while it moves (it moves out from under them), which is another point for a vehicle carrier. The machine destroys track it passes over; track must be laid **behind** it (Phase 5 rail layer).
- Test 4 (slow wheel-driven carrier): three variants (torque 700 / 1400 / 2800, both wheels driven, no kick/hop) all stalled at the same spot on a hilly road. **Wheel-driven slow vehicles are a dead end** (torque is not the limit; bumps need momentum). The variants stay in the mod as test items (`vehicleTbmTestA/B/CPlaceable`).
- **Kinematic drive spike (`tbm carrier [speed]`, `CarrierSpike.cs`): works** (play-tested 2026-11-24). Our code moves the vehicle's rigidbody (kinematic) at a fixed speed and follows the ground with raycasts; the minibike climbs hills at 2 m/s. A driverless vehicle is put to sleep every physics tick and snapped back, so the drive keeps `RBActive = true`. This is the chosen approach: **vehicle as a holder, moved by our code along the boring path.**
- **Standing on the kinematic carrier fails** (play-tested 2026-11-24): the vehicle moves out from under a standing player, same as the block console. A kinematic body moved by `MovePosition` does not carry the player controller. Riders would have to be **seated** (seat part) or attached; to be tested.
- Still to check: seated riding while it moves, other players watching, turning along curves, vertical shaft (manhole) cases, unload/reload of the carrier.

## TBM carrier vehicle (decision 2026-11-24): the vehicle replaces the console block
The TBM becomes a special minibike-based vehicle ("TBM carrier") that already has a base cutting head. It replaces the console block: the program window opens from the vehicle, its own storage collects everything it bores, and as a vehicle it can already be picked up.

Findings from the decompiled game code (nothing built yet):
- **UI on a vehicle:** `EntityVehicle.InitLocalActivationCommands` registers the interaction entries (drive, ride, service, storage, take, ...). A Harmony postfix can add a "TBM program" entry for our vehicle only, and a prefix on `OnEntityActivated` can open our XUi window for it, the same way `XUiC_BagStorageWindowGroup.Open` is used for the vehicle's storage. Feasible.
- **Pick-up:** the vanilla "take" command already handles it (only when empty and undriven; `take` is allowed when the storage is empty), and it returns the placeable item. No work needed beyond the item.
- **Storage size:** it comes from a `lootcontainer` entry (`size="10,3"` for the minibike) named by the vehicle's loot list. We add our own container (for example `vehicleTbmCarrier`, 10x9) in a mod `loot.xml` and point the carrier's entity class at it.
- **Capturing the bore output:** the vehicle holds a `Bag` (`bag`, with `AddItem(ItemStack)`). Instead of spawning item entities for each dug block, the job computes the block's harvest drops and adds them to the bag, with ground overflow when it is full. The job needs the carrier's entity id.
- **Job anchor:** the job is anchored to the carrier's position (cell under it) instead of a console block; no console block, no console support voxel, no tipping or stability problems for the machine. The carrier is moved by our kinematic drive (already proven) along the boring path in step with the cutting.
- **Base cutting head:** the carrier needs a visible head. As a stand-in use a part of the minibike prefab or a short block/entity in front; a real head model belongs to Phase 6. Head tiers later replace it.
- **Spawn:** a custom placeable item (`SpawnVehicle`) based on the minibike clones already in the mod; the new vehicle must define its storage part and a very low top speed (manual driving stays possible but is secondary).

Risks: a custom `EntityVehicle` subclass may be needed to stop the game putting it to sleep and to own the job (Harmony postfix works for the spike); vehicle persistence (`VehicleManager` unloads vehicles with chunks, so a running job must tolerate an unloaded carrier); multiplayer: the drive runs where the vehicle is simulated, jobs run on the server, so the owner/authority has to match.

## Suggested build order
1. Finish Phase 2c leftovers; verify the remaining manhole cases (`M*`, bounded, chained, other facings).
2. Phase 3: storage output and costs (unlocks support kits and the cost model).
3. Cutting heads and hardness-based speed (data-driven, small).
4. Cap the TBM ascent angle and drop the vertical tokens. Manhole drill: offset shaft and doorway first (still inside the TBM), then split into the mounted and portable items with the level/branch program.
5. Bore sizes and support-kit progression (wood to concrete), torches at intervals.
6. Auto-smelt, rail layer, round lining shapes.
7. Construction tools, one at a time (leveler first).
8. Smooth movement spike alongside the Phase 6 model.

## Idea: best-fit corners and junctions (2026-11-24)
Where tunnels turn or intersect (tracks, support frames, lining, multi-level stations), choose the best-fitting vanilla block or shape for the layout instead of one fixed piece. Classify each junction cell by which sides are open (straight, corner, tee, cross, up/down) and pick the matching corner, tee or four-way piece and rotation. Used by: rail-ready tunnels and Ashen Rails curves, the wood pole frames (corner rotation is already derived from one calibrated base rotation), manhole junction blocks and the stationary rig stations, later lining shapes.

## Open questions
- Maximum ascent angle of the TBM (value TBD; descent limit too?).
- Portable manhole unit: placed block or carried item that deploys? Power or fuel?
- Offset size: stub length and doorway width (1 or 3 wide)?
- Names, recipes and unlock order for modules and head tiers.
- How a program expresses levels and branches in the text syntax (new tokens or a separate shaft program).

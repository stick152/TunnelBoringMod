# Worksites, work orders and the drone ecosystem (design draft, 2026-12-20)

Planning only. Nothing here is built. Status lives in `Roadmap/Drones.md` (entry "Worksites and the drone ecosystem") and `Roadmap/Route-Survey.md`. Related: `Forestry.md` (felling findings), `Modules.md`.

## Why (from the user, 2026-12-20)
Today runways and roads are made by magic (`Runway.Build`, `RoadBuild`: one press, the ground changes). Goal: construction as real end-game content. The user plays a level 300+ main server where the late game is boring; a construction mod (and the hacker mod) should give end-game players something to work towards, with bandits as the other pressure. Up to 8 drones per player is wanted (`Fleet.MaxDrones`, setting 1 to 8).

Target experience: a plan section is staked out as a transparent green box on the ground. Players and/or drones have to do the work with real tools (axe, pickaxe, hammer, later construction vehicles). Airports need trees and boulders cleared first, then the ground flattened, then surfaced, section by section. Same shape for roads.

## What we already have (read from code 2026-12-20)
- **Plans** with kinds (`tunnel`, `runway`) in `ProjectRecords.cs`; legs, vias, saved in our own file. Runway plan = start, end, width, survey spots.
- **Site zones** (`SiteMath.cs`, `RunwaySite.cs`): runway box, side boxes, approach fans; structures per 2x2 cell in `TunnelBoringMod.structures.txt`; blocker markers (`tbmBlocker` nav objects); terrain map outlines.
- **Magic builders to reuse as the "instant executor"**: `Runway.Build*` (levels with densities, fills `terrDirt`, paves `terrAsphalt`, removes trees and plants by setting air, journals for undo) and `RoadBuild` (windows of 250 m, journaled). Both already work on cells, so a section can be applied cell batch by cell batch as work is credited.
- **Obstacle reading**: `DroneAvoid.TopKind` (tree `T`, plant `V`, structure `S`), `Runway.ScanPattern`, `ObstacleMath`.
- **World-space drawing**: `GateMarkers.cs` builds one `MeshRenderer` mesh (`Hidden/Internal-Colored`) per frame; local to the player, not networked. A green box can use the same path.
- **Drones**: `Fleet.cs` (list, pick, `MaxDrones`, `DroneLimitPatch` on `isValidForPlayer`, built, not play-tested), `DroneLane` (sentry-point steering, chunk observer, `Cruise`, `LinkHold`), `Tender` (work loop between a carrier and a crate, no-clip `SetPosition` flight, locked-slot rules, play-tested), `SurveyFlight`. Decision 2026-12-15: vanilla `EntityDrone` class, the job kept in our own record (drone id to job).
- **Vanilla drone abilities** (decompiled `EntityDrone`): states Follow/Sentry/Heal/Attack/Shutdown/NoClip, storage, taser and heal mods. No work action. `DroneManager.cMaxActiveDronePlayerRange = 32`: beyond it a Follow drone is teleported to the owner; unloaded drones are saved as `EntityCreationData`.
- **Felling** (`Forestry.md`): a tree is a `ModelTree` block, not an entity; `OnBlockDestroyedBy` / `startToFall` fells it and spawns an `EntityFallingTree` (despawns after about 3 s, hard-coded). Untested from our code.
- **Vanilla construction**: `ItemActionRepair` (repair and upgrade with the hammer) acts on placed blocks with `UpgradeBlock` properties. Terrain (marching-cubes density cells) is not a placed block: whether any vanilla tool changes it as a "build" step is unknown.

## What is missing
1. **A work order model** (game-free, unit tested): Worksite > Section > Task, with state and per-cell progress.
2. **The staking box** drawn in the world, state-coloured, and the same state on every client.
3. **A way for real tool use to count as progress** (the hard design problem, below).
4. **Drone work**: per-drone job record, a scheduler with claims, per-flier flight instances (the old fleet step 4: `DroneLane`, `SurveyFlight`, `Tender` hold their drone as statics today), a work action (hover, delay, effect) so it is not instant magic.
5. **Materials and cost**: what a section consumes and who delivers it (the tender already moves items between a crate and a machine).
6. **Persistence and multiplayer**: server-authoritative worksite state, saved with the world (same pattern as `BoreStore` / `ProjectRecords`), sent to clients for drawing.
7. **Eight drones at once**: chunk observer per drone, separation between drones, unloaded-drone handling.

## Model sketch
- `Worksite { id, name, plan id, sections[] }`.
- `Section { id, footprint (oriented box on the ground, from a plan leg slice), stage, tasks }`. Stage order for a runway or road: Survey, Clear (trees, plants, boulders), Cut and fill (level), Surface, Finish (lights, markers, hangars later).
- Stage gate: a stage cannot start until the one before is done in that section, but different sections run in parallel (drones clear section 3 while the player surfaces section 1).
- Progress is per cell (2x2 or 4x4 blocks) so partial work is honest and a section can be re-read after the player or a bandit changes things.
- `Task { kind, target cells or objects, claimed by (worker id, expiry), state }`. Claims time out so a drone that dies or leaves does not hold a tree forever.
- **Worker interface** with capabilities: player on foot, drone (lumberjack: fell and clear plants, boulders only if feasible), vehicle later (dozer clears, grader levels, roller and paver surface). Each worker advertises which task kinds it can do and its rate. The scheduler and the box do not care who the worker is.
- The existing magic builders become executors: "apply this cell batch to the world" with the journal and undo kept. Magic is the engine under real work, plus a debug/creative switch that applies a whole section at once.

## The hard part: real tools as progress
Vanilla has no ghost blocks, and terrain is not hammerable. Options, none tested:
- **A. Work meter (most likely).** Inside the box, swinging the right tool (axe on trees, pickaxe or stone tool on boulders, shovel or hammer for level and surface) credits cells near the hit point; cells then get applied by the executor. Needs a Harmony hook on tool use or on block damage, filtered by box and tool class. Fully ours, works on terrain, multiplayer needs the server to see the hit.
- **B. Placed frame blocks.** Staking places real low-tier frame blocks that the player upgrades with the hammer (vanilla `ItemActionRepair`), like any base building. Feels vanilla, but the road surface is terrain, so it only suits structures (hangars, lights, taxi markers), not the paving itself.
- **C. Deliver-and-trigger.** The player or drones bring materials into the box (crate or site stockpile) and run the stage from the laptop; real effort is hauling and clearing. Simplest, least tactile.
Likely mix: A for trees, boulders, level and surface; B for buildings; C for material supply.

## Drone roles (the ecosystem)
Role is per drone, in our record: bodyguard (vanilla Follow + attack/taser, already fun), tender (done, play-tested), lumberjack (new), survey (done for one drone), scout (backlog), later site guard (sentry round a worksite while work runs). A swarm is a group of fliers with a leader; the leader can be the player, a gyrocopter or a vehicle. The role decides default behaviour; the scheduler hands out tasks only to idle drones with the right role and capability.

## Phased plan (each step shippable and play-testable)
0. **Spikes** (no design commitment): (a) `tbm tree fell` from code, as in `Forestry.md`; (b) does a tool hit on terrain or a tree reach a hook we can filter by box, on server and client; (c) three to eight vanilla drones: coexist, persist, chunk-load, 32 m rule, `isValidForPlayer` patch; (d) green box in the world, state colours, cost with many boxes.
1. **Fleet refactor**: per-flier instances of lane, observer, avoid, cruise; the job record; recall by id. Also unblocks the survey swarm.
2. **Worksite record and stake boxes** for existing runway plans, display only, replacing nothing yet.
3. **Clearing stage**: player with axe, then a lumberjack drone with claims, then 2 to 8 drones with separation. Boulders: check what vanilla offers.
4. **Level and surface stage** by tool, with materials and the tender supplying them. Magic builders stay as the executor and the creative switch.
5. **Roads**: same stages on road plans.
6. **Survey swarm**: leader's track is the plan line, followers one lane apart (`Survey.SideLanes`), reads merged per column.
7. **Construction vehicles** on the carrier family and `CarrierDrive`.
8. **Balance and end-game hooks**: costs, time, fuel, bandits raiding a site, site guards, payoff features (a base airport, supply routes).

## Open questions (for the user)
- Which tool counts for which stage, and should drones do level and surface too, or only clear and haul?
- Should progress need player presence, or can drones work while the player is elsewhere (loaded chunks, the 32 m rule)?
- Do felled trees give wood, and who collects it (drone bag, tender, ground)?
- Multiplayer: does anyone on the server work a site, or only the plan's owner and their drones?
- Cost scale for a level 300 player: what is a real sink for iron, concrete and time?

## Preferred interaction model (user, 2026-12-20): the Medieval Dynasty build loop
Reference: Medieval Dynasty and similar survival games. A translucent preview of the thing shows where it goes; you whack at it with the right tool and the ingredients come out of your bag; it fills in as you work. This replaces "A, B, C" as the main design; the options above remain as the technical notes.
- **Preview**: the staked box is not an empty outline but a translucent picture of the finished result for that stage (cleared ground, levelled grade, paving), plus the green box edge. Cells not yet done are ghosted, done cells are solid (the executor has applied them). Drawn locally from synced state, same mesh path as `GateMarkers`.
- **Work**: with the stage's tool in hand and aimed into the box, each swing credits cells at the hit point. It is our own hook (7 Days has no ghost blocks and terrain is not hammerable), filtered by box, stage and tool class; the server decides credit.
- **Materials**: each credited unit of work takes its ingredients from the worker's bag (and, as an option, from nearby crates, like the game's own "craft from nearby containers"). Missing material shows as a message and stops progress, so the cost is real. Drones and the tender can top up the bag or a site stockpile; a drone's own bag pays for its work.
- **Stages and tools** (draft, to confirm): clear trees = axe; boulders = pickaxe; cut and fill = shovel or a heavier tool; surface = hammer plus paving material; buildings (hangar, lights) = placed frames upgraded with the hammer as in vanilla. Vehicles later do the same jobs faster and at scale with fuel instead of bag material.
- **Drones** follow the same rule: a lumberjack drone claims a tree cell, flies to it, hovers for the work time the tool would take, and the executor applies it. Same preview, same credit, so players and drones can share a section.
- **Undo and the old magic**: the journaled executor stays under it, so a finished or half-done section can still be undone, and a creative switch can still apply a whole section at once.
- **Open for this model**: the tool-hit hook on server and client (spike b); how many units of work a cell takes (balance, so a section is minutes of effort and not hours); whether a cell's cost scales with what it replaces (a boulder, a tree trunk, deep cut) so end-game players feel the size of a job.

## Spike log
- **2026-12-20, spike b (tool-hit hook): built, compiles clean (0 errors), NOT run in game.** `ToolHitSpike.cs`: Harmony prefix/postfix on the static `ItemActionAttack.Hit` (every melee swing, `ItemActionMelee` and `ItemActionDynamicMelee` both call it), console `tbm hit on|off`. Logs `hit:` lines with side (server/client), attacker, held item and its action class, block name, terrain flag, material, position, damage asked and given, destroyed. Reading the decompiled code first: terrain and trees go through the same `block.DamageBlock` path as any block (`blockValue.isTerrain` is just a flag), the call happens on the machine that swings (the client), and `DamageBlock` then sends the change to the server. So for credit on a dedicated server we will probably need our own client-to-server package carrying the hit; the log will show whether the server side ever sees the call. To check: swing an axe at a tree, a pickaxe at a rock, a shovel at ground, a hammer at a placed block, with the log on, in single player and (if possible) as a client.
- Decision 2026-12-20: materials come from the worker's bag and nearby crates.
- **2026-12-20, spike b RUN by the assistant in the sandbox (single player = the server and the client in one; PLAYED by the assistant, not the user).** `tbm hit on` then swings with real tools. Results:
  - **Works for everything melee.** Steel axe, iron pickaxe, iron shovel and claw hammer all reach `ItemActionAttack.Hit` (action class `ItemActionDynamicMelee`). Terrain: `terrForestGround`, tag `T_Mesh`. Plants: `treeShortGrass`, `treeTallGrassDiagonal`, tag `B_Mesh`, material `Mtallgrass`, hit points 1 (destroyed on one swing). A standing tree: `treeJuniper4m`, tag `T_Deco`, material `MtreeWoodSmall`, 300 hit points, destroyed on the third axe swing (damage asked 165.9 per swing). Each line carries the block position, held item, attacker id and damage asked.
  - **Ranged fire passes through the same method** (an M60 on slot 3: `ItemActionRanged`, damage asked 10.5), so the work-credit hook must filter by action class (melee tool classes only) and by held item tags, or bullets would count as digging.
  - **The `given` number is useless for terrain**: it is a difference against a cycling damage counter (33, -33, -66, 62, -144 ...). Credit work from the hit itself (position, tool, damage asked), never from `damageGiven`.
  - **Grass and bushes are named `tree...`** (`treeShortGrass`, `treeTallGrassDiagonal`, `treeAzalea`). Real trees are `BlockModelTree` (`treeJuniper4m`, `treeMountainPine19m`, `treeDeadTree01`). The nearest 6 listed by `tbm hit find` at the test spot were all `ModelTree`; 81 within 80 m. **To check next:** the roadmap says `DroneAvoid.TopKind` calls a block named `tree...` a tree; `Runway`'s tree markers and clearing should be re-read for grass named `tree...` (the plant kind `V` may already cover it; not checked today).
  - **The hammer's real work does not go through `Hit`.** Repair and upgrade are `ItemActionRepair.ExecuteAction` (it calls `DamageBlock` with a negative number and takes the resources itself), so a worksite hook for the hammer is a second patch.
  - **Not tested:** a real client on a dedicated server (the swing runs on the client, `DamageBlock` then sends a set-block to the server: read from code only); a pickaxe on rock; trees felling visually; the `tbm hit find` helper is a spike tool and can be removed later.
- **2026-12-20, `TopKind` grass check, answered (read from code and vanilla `blocks.xml`; the build is clean, nothing run in game).** `DroneAvoid.TopKind` does return `'T'` for any block named `tree...`, before the plant test, so grass is called a tree. Of the 74 vanilla `tree*` blocks only the ones that extend `treeMaster` are real trees (class `ModelTree`); the rest are grass (`treeGrassMaster` family, 1 m), shrubs (`treeAzalea`, `treeDesertShrub`, `treeSnowyDeadBush`), `treeCactus01` to `06` (2 to 6 m, class `Cactus`) and stumps (`treeStump`, `treeStumpPOI`). **Effect on what exists today: none that matters.** Every runway and road use of `TopKind` either asks only "is it `S`" (structure) where `T` and `V` are both fine (`Runway.cs` 938 and 1120, `RoadBuild.cs` 433, `RunwaySite.cs` 239), or runs after a height filter (`Runway.cs` 293 and 376 skip anything under `ObstacleMath.MinTree`, 5 m, and the pattern scan needs more than `SafeTree`, 15 m), which grass and shrubs never pass. A tall cactus in a desert lane could be labelled "tree ... can be felled", and the build clears it anyway. **Why not change `TopKind`:** several non-tree blocks (`treeStump`, `treePlainsTree`, `treeDeadPineLeaf`) have no class, so a stricter test could turn them into `S` and make the runway tool refuse strips over them. **For the worksite work:** `DroneAvoid.IsStandingTree(BlockValue)` (class `BlockModelTree`) is the test for "a tree a drone or player fells"; grass, shrubs, cactus and stumps are a separate "clear" target kind (one hit, 1 hit point for grass).

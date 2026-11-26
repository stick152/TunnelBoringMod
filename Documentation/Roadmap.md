# Tunnel Boring Machine — Roadmap and status

Single place for "where are we and what is left". The machine-family / add-on module plan is in `Modules.md`. Design rationale and engine findings live in `Design.md`; this file tracks status, backlog and test checklists. Update it whenever a slice is finished or a new request comes in.

Last updated: 2026-11-24.

## Phase status

| Phase | What | Status |
|---|---|---|
| 0 | Scaffold: net48, refs, ModInfo, deploy, git | Done |
| 1 | Proof of dig: console block, 3x3 bore, server-side | Done, play-tested |
| 2a | Program/path/profile model, stop conditions, pause rule, text programs, `tbm` command | Done, play-tested, pushed |
| 2b | Persistence (`TunnelBoringMod.jobs.txt`, stable job IDs, event log) | Done, play-tested, pushed |
| 2c | XUi window | In progress (see below). First slice pushed (`98ed789`); everything after is **uncommitted** |
| 3a | TBM carrier vehicle: vehicle replaces the console (UI, pick-up, base head, driven by our code) | Planned, next |
| 3 | Storage output into the vehicle, ground overflow, multiplayer-safe, status replication to clients | Not started (moves up with 3a) |
| 4 | Upgrades (5x5 / 7x7, head tiers), recipes, progression, power/fuel | Not started |
| 5 | Auto-smelt, tunnel lining (round / half-round / square), Ashen Rails track laying | Not started |
| 6 | Real model, spinning head, animation (asset bundles) | Not started |

## Phase 2c: window (in progress)

Done (built; play-tested unless noted):
- Window opens from the console radial ("Program Window"); buttons, steppers and Esc/Close work.
- Segment queue with a **separate draft editor**: edits change the draft only; Add appends it, Update writes it to the selected entry, Delete / Move Up / Move Down / `< Seg` `Seg >`. The `>` is only a cursor. Start runs exactly the listed queue.
- Type box: Go, Turn, Slope, Manhole Up, Manhole Down; per-type steppers; step-size box (1/5/10/50/100).
- Raw program text field kept in sync both ways; OK/Invalid check; preset buttons.
- The queue is published as the selected program, so the radial Start and the window agree. Radial Start with no program opens the window.
- Window opens empty (restores the last queue of the session); it never auto-loads a preset.

To do:
- [ ] Path preview (runtime-drawn side/plan view) and gauges.
- [ ] Saved-program picker. **Open decision:** programs per console or per player.
- [ ] Live job status for remote clients (needs server replication, see Phase 3). Today status is shown only on the server / single-player (`tbm status`).
- [ ] Check window size on smaller screens (it is 690 px tall).
- [x] Click-and-hold repeat on the number steppers (mouse left button on an arrow, or the controller right stick while selected); play-tested 2026-11-24. The stepper arrows are named `back` / `forward` in the game template.
- [ ] Rail-ready constraints expressed in a program (open question).

## Manholes / shafts (added during 2c)

Program tokens: `M` / `MU` up, `MD` down; metres or `*` (`M*` = to the surface, `MD*` = to the bedrock layer). Shaft = 3x3 interior, square to N/E/S/W, one-block lining ring, ladder centred on the back wall (3-wide face), lid with hatch flush with the surface, lined floor at the bottom.

Behaviour (built, partly play-tested):
- Digging is a plain 3x3 vertical bore with the ladder placed as it goes. **Lining is a final pass, bottom to top** (placing lining while digging made the stability system collapse blocks into rubble).
- Lining block is our own `tbmLining` (`StabilityFull`). Terrain voxels and the console support follow the machine.
- Support: the console rides on one terrain voxel (terrain is exempt from structural stability) that follows it up; level/sloped moves get a terrain floor across the bore width when the floor would be air.
- Cap (play-tested 2026-11-24): the ring walls are filled up from the ground to the top ground layer; the 3x3 under the cap is full `tbmLining` except the ladder cell; **thin `tbmPlate` plates** (vanilla `plate` shape) lie on top, flush with the highest ground in the 5x5 footprint, with the hatch over the ladder (hinge over the ladder). Down shafts build the cap in **stages** (footings, edges, lid) as soon as the hole is two layers under it, before digging deeper; this stopped the top-layer rubble collapse. `tbm ladder|hatch|plate` calibrate rotations.
- A new shaft inherits the side of an existing ladder next to the console; the final pass fills ladder gaps and builds **platforms** (floor except the ladder cell) at every layer where a tunnel opens into the shaft, so you can step off the ladder, cross, and carry on.

Needs testing:
- [ ] `MD20 F10 MD20`: platform at the first tunnel level, continuous ladder, second shaft's ladder side.
- [x] (down shaft lid flush, play-tested 2026-11-23) lid height fix. [ ] `M*` from below ground: interior dug to one layer under the lid, hatch flush, ladder reaches it.
- [ ] Ladder facing (`tbm ladder <0..31>` calibrates an offset; derived from vanilla placement logic, unverified).
- [x] Hatch hinge over the ladder, ladder against the back wall, plates flush (play-tested 2026-11-24, down shaft on a slope and flat ground).
- [x] Up shaft with staged cap, ladder on a solid side wall (air check beside the tunnel), floor only on open cells, platform only at the tunnel floor (play-tested 2026-11-24).
- [ ] Other compass facings; `M*` from below ground; bounded `M20`; `MD20 F10 MD20`.
- [ ] Climb a bounded shaft (`M20`) that does not reach the surface (no lid, dead end at the top).

Backlog:
- [x] **Manhole split (built 2026-11-24, untested):** an `M`/`MD` segment in a tunnel program now spawns a separate shaft job (a second console block) set 5 m to the side of the tunnel with a 2-cell doorway through the tunnel wall; the tunnel machine waits where it is and resumes when the shaft is done. The ladder goes on the wall away from the doorway, the platform at the tunnel floor; the shaft machine is removed at the end. A manhole as the very first segment (nothing bored yet) still runs in place (portable-unit style). Still to do: mounted/portable item forms, level/branch programming, round shape, merge consecutive manholes into one shaft.
- [ ] Remaining Manhole Drill work: separate mounted and portable items, levels and branches, offset/doorway options (stub length, doorway width). See `Modules.md`.
- [ ] Smooth / beveled edges on the lid, and a collar around it. A 5x5 collar one layer above the ring lining collapsed (play-test 2026-11-23); the bare 3x3 lid stood. Build any collar from supported shapes.
- [ ] Junction blocks at shaft bases: 1-, 2-, 3- and 4-way boxes.
- [ ] Platform / doorway handling when a later tunnel is bored through an existing shaft (today platforms are built only by the shaft's own final pass).
- [ ] Guard rails or fall protection around platforms.
- [ ] Climb/descend through every junction and terminal as a checked guarantee (a validation pass that walks the shaft and reports gaps).
- [ ] Optional: 1-wide ladder tube variant.
- [ ] Support/lining/ladder/hatch cost from machine storage (Phase 3/4); free for now.
- [ ] Remove or clean the `Bore5` leftovers (unused profile constant).

## Known limits / small issues
- Hill exit (play-tested 2026-11-24): level and descending moves stop with "no ground under the machine ahead" when the floor at the new position is not solid ground (open air or a drop). Plants/grass under the console count as no ground (a grass tuft made the console fall). The floor is never built in the row ahead (that built a stone ramp). Support voxels never bridge open air (they collapse). Ascents still fill floor cells.
- Heading: the machine goes away from the console front (module direction), not where the player looks; `tbm heading <0..7>` calibrates (4 flips it). Unverified for the console block.
- Manholes: `M*`/`MD*` may now be followed by more segments (the shaft is its own job).
- Carrier spike: collision handling is switched off while it is driven (it destroyed the console when sitting on it); the carrier is released the moment the job ends.
- Breakout: a tunnel job now stops ("broke out into open air") when the ground at its level is more than 2 blocks below it (coming out of a hillside). A ramp-down option is open.
- Carrier spike (`tbm carrier follow`): the vehicle follows the console's trail; single-player only, placed by hand.
- Diagonal tunnels come out wider than 3 across (the profile is an axis-aligned box swept along the path).
- Step rate fixed at one step per 0.5 s.
- Pause/resume events can spam if a player oscillates at the 48 m range.
- Climbs leave terrain support voxels under the machine's path on slopes (intended; floor).
- Everything uncommitted since `98ed789`: segment editor, manholes, support voxels, `tbmLining`, fixes.

## Phase 3a: TBM carrier vehicle (see `Modules.md`)
First slice built and play-tested 2026-11-24 (UI entry, job, storage capture, drive, hold at the end, stop before an edge with a 3-cell lookahead, rest height measured with a ray; `tbm height` overrides): item `vehicleTbmCarrierPlaceable` (`giveself vehicleTbmCarrierPlaceable`), a minibike clone with its own 10x9 storage (`loot.xml`); an interaction "TBM Program" on it opens the window; Start/Stop run a job anchored to the vehicle (`BoreJob.CarrierId`, `StartCarrier`); `CarrierDrive` glides the vehicle along the dug cells; bored drops go into the vehicle bag (ground overflow when full). Manholes in a carrier program still spawn a console-based shaft drill. The console block still works for now. Limits: single-player / host only for the drive; no visible cutting head yet; the test variants were removed.
- [ ] Special minibike-based carrier item with a base cutting head; program window opens from the vehicle; job anchored to the vehicle.
- [ ] Replace the console block (and its support-voxel hacks).
- [ ] Kinematic drive along the boring path (from the `tbm carrier follow` spike).
- [ ] Own loot container sized for the machine; everything bored goes into vehicle storage.
- [ ] **Tool panel redesign (decided 2026-11-25):** tabs (Route, Machine, Supplies, Run) in safety yellow on charcoal with a hazard-stripe header; red Stop, green Start, yellow Resume. Stage 1 built, untested: tabs, palette, always-visible status strip and buttons, button tooltips (Localization.csv `tbmTip*`). Stage 2 built 2026-11-26, untested: supplies traffic lights on the Supplies tab (green when storage holds the estimated need, amber at half or more, red below, grey when the program is open-ended; shafts are not estimated). Stage 3 built 2026-11-26, untested: presets on the Run tab. Prev and Next cycle the built-in programs then your saved ones; "Save as preset" stores the queue plus size, tunnel, frame, lining, support and torch settings under the typed name (blank = numbered; same name overwrites); "Delete preset" removes a saved one. Per player, not per console: stored in the user data folder file TunnelBoringMod-presets.txt. Stage 4: tooltips for combo boxes, the live status strip with progress, heading and depth, a progress bar, the program preview. The window code keeps every control name; tabs are bindings `tbmtab0..3`. Traffic-light dots are a shrunk text bullet that sits slightly high; later swap them for small coloured sprites so they centre on the line.
- [ ] **Program window as the default interaction (idea 2026-11-25, to be play-tested first):** on the carrier, the primary interaction should open the program window, and the player should have to choose "Drive" explicitly to ride it (today riding is the default and the program window is the extra "TBM Program" interaction). Open: whether the vanilla minibike controls and the mount prompt can be swapped without breaking the vehicle, and what the interaction labels read.

## Phase 3: storage and multiplayer
- [ ] Output into the vehicle storage (replaces the adjacent-storage plan), ground overflow when full.
- [ ] Replicate job status to clients (window shows live state on remote clients).
- [ ] Verify drops land correctly; `itemsDropped` redirect still unverified.
- [ ] Multiplayer / dedicated server test pass.

## Later: stationary drilling rig (see `Modules.md`)
- [ ] Surface control head + in-shaft drill for down shafts, status on a screen / pie menu for players in range, multi-level stations (1/2/3/4-way boxes at chosen depths). Needs status replication (Phase 3) and the junction blocks.

## Phase 4: upgrades, recipes, power (module plan in `Modules.md`)
- [ ] Bore sizes 3x3 / 5x5 / 7x7, cutting-head tiers (speed vs block hardness; metals cut slowly until a better head).
- [ ] Support progression: wood supports, ladders and torches at intervals first; concrete/steel lining on upgrade.
- [ ] Construction tools line (terrain leveler, trencher, ramp builder, backfill, pad).
- [ ] Smooth machine movement: vanilla-vehicle (minibike) carrier moved by our code (kinematic spike works, see `Modules.md`). Next: drive it along the boring path with the cutting in step, rider/passenger test, console on the vehicle.
- [x] Limit the TBM's ascent angle (slopes use a fixed grade list 1:8 1:6 1:4 1:3 1:2 1:1; climbing max 1:3, about 18 degrees; diving up to 1:1) and remove plain vertical `U`/`D` from the TBM (parser rejects them, window no longer offers Up/Down). Shafts up **or down** from a tunnel come only from the Manhole Drill (`M`/`MD`). Built 2026-11-24, untested in game.
- [ ] Recipes, progression, unlocks, power/fuel.
- [x] Supplies from storage, first slice (built 2026-11-24, untested): carrier jobs set a wood pole frame (2 posts, 2 top corners, 1 beam; vanilla `woodShapes:pole*` shapes chosen by fit, 4 `resourceWood` per piece) every N m and hang a torch (`meleeToolTorch`, block `wallTorchLightPlayer`) every N m, 4 m behind the machine; N is set in the window (0 = off, defaults 6 and 12); the job waits with a message when the storage runs out and resumes when restocked. Frame pieces are fitted by their real mesh geometry (flush to the rock; `tbm shapes` shows the fit, `tbm testframe` places one); `tbm torch <0..3>` adjusts the torch facing. Torches slide along the tunnel when a frame occupies the spot. Still to do: ladders/hatches for manholes from storage, concrete lining upgrade, status shown in the window, wait state across reloads.
- [x] Ladders and hatches from storage (tested 2026-11-25): a manhole pays one ladder per layer dug (ladder item from wood, metal or steel in storage, else 3 `resourceWood`; the matching ladder block is placed) and one hatch for the lid (a `manholeHatch` item, else 5 `resourceForgedIron`; vanilla has no hatch recipe). Storage = the carrier that spawned the shaft drill, else the local owner backpack. Bundles are unpacked on demand. The job waits with a message when something is missing; the final lining pass cannot wait, so it places the hatch (and ladders it adds for layers the machine did not dig) regardless. Lining blocks and plates are still free.
- [x] Shaft lining paid from storage, slice 1 (built 2026-11-25, untested): a "Lining" setting in the program window (none / cobblestone / concrete, remembered between openings, inherited by shaft drills, persisted). Lining cells use the vanilla `cobblestoneShapes:cube` or `concreteShapes:cube` and cost `LiningPerCell` (1) unit each, plates included. Cobblestone units are `resourceCobblestones` first, then clay + rock pairs; concrete units are `resourceConcreteMix`; bundles count and are unpacked. The cap stages wait for material; the final pass lines as many cells as the stock pays for (bottom to top) and logs the rest as unlined. "None" skips lining, cap and hatch. Open: on-screen tally of cells per material (slice 2), a wooden hatch tier, per-cell cost tuning.
- [x] Fixes after lining test (built 2026-11-25, untested): frames and torches wait for a straight axis-aligned stretch (3+ steps in a row), so none are placed on diagonals or in curves, and none are rotated wrongly at the end of a curve; torches need a solid wall behind them (full cube or terrain density <= -64); any dig step with water in or touching the cells stops the job (Blocked) so a shaft under a pond or a tunnel into a lake cannot flood. Open: frames that follow diagonals and curves (best-fit pieces), see Modules.md.
- [x] Manhole options (tested 2026-11-25): per-manhole side (Auto/Left/Right; auto joins an existing shaft, else the side with more rock), hallway length (3-24 m, default 3; the shaft centre is hallway + 4 cells out and the hallway is bored 1x2), and lining (default/none/cobblestone/concrete), as token options `M*:L:10:s` and window controls on the manhole segment. Frames and torches keep 3 cells clear of the hallway box. Open: recess check for squared-up curve corners, a door at the shaft end (wood/iron/steel by tier), a lined hallway.
- [x] Lined hallway and door (built 2026-11-25, tested except as noted): a manhole's hallway is lined (walls, floor, ceiling, except the cell at the tunnel mouth) and paid with the same lining material; optional door `:dw` wood / `:di` iron in the doorway (`oldWoodDoor` / `ironDoorWhite`, 1x2 multi-block; a door item from storage, else 10 wood / 10 forged iron). The final pass cannot wait, so an unpaid door is skipped with a message. Door rotation is calibrated with `tbm door <0..3>`. Open: steel door tier, recipe-book gating, recess check for squared curves, door state.
- [x] Door at the tunnel end of the hallway, steel vault door tier `:ds` (`vaultDoor01` item, else 10 forged steel + 10 springs + 10 mechanical parts if the owner has the recipe), and Resume / Clear (built 2026-11-25, untested): Stop now keeps the job (state Stopped, persisted); the window has RESUME (continues where it left off; a carrier job needs the carrier back within 6 m of where it stopped) and CLEAR; START replaces a stopped program; jobs that end Blocked are kept the same way. A stopped manhole resumes by spawning a shaft that joins the existing one. Open: status replication for remote clients (the stopped-program text only shows on the host).
- [x] Down shafts from a tunnel keep the lid at the top chamber (built 2026-11-25, untested): a shaft drill spawned by a tunnel job placed its lid at the surface and opened the interior up to it, so it dug a second shaft to the surface and capped it (even in a lake). Its lid and hatch now go at the tunnel floor over the top chamber, and nothing is dug or built above the tunnel. Open: a proper chamber with doorway at the bottom of a down shaft (today: the 3-high bottom of the shaft with lined floor).
- [x] Hallway lined all round, steel door check (built 2026-11-25, untested): the shaft height limit (the lid layer) was cutting off every hallway cell above the tunnel floor, so only the floor and lower walls were lined; hallway cells are now exempt. A program with `:ds` doors is refused in the check line (and at Start) unless storage holds enough vault doors, or the owner has the recipe and 10 each of forged steel, springs and mechanical parts per door.
- [x] Frames material (built 2026-11-25, untested): window row "Frames" (wood, cobblestone, concrete, steel) next to the lining default (relabelled "Default"). Frames use the same fitted pole shapes from `woodShapes`/`cobblestoneShapes`/`concreteShapes`/`steelShapes`; wood costs 4 per piece, the others 2 units per piece (cobblestone or clay+rock, concrete mix, forged steel). Waits for stock like wood did; the tally shows frames per material. Stored in the job (`framemat`) and sent over the network.
- [x] Hallway ends lined (built 2026-11-25, untested): hand-testing showed terrain poking into the hallway at both ends. The lining now starts at the doorway through the shaft ring (it only covered the part below the lid level) and runs to the wall plane around the door at the tunnel end (that plane was skipped).
- [ ] Material costs (supports, lining, ladders, hatches, rail pieces).

## Phase 5: smelt, lining, rails
- [ ] Auto-smelt (vanilla forge recipes).
- [ ] Tunnel lining with vanilla shapes (`3mTunnelCenter`, `3mTubeCenter`, `cube5mArch*`, `cube5mRound*`); round / half-round / square finishes.
- [ ] **Large round bore (research 2026-11-25):** vanilla builds its big tunnels (mountain tunnels, `perishton_tunnel_01/02`, `part_7m_tunnel`, 9x9x21 = a 7 m round bore plus a 1-block wall) from ordinary 1x1x1 shaped blocks, no special block: `concreteShapes:cubeQuarter7mRound01..05` + `cubeQuarter7mRoundFiller` (+ `...CatwalkFiller01..05`), also in `corrugatedMetalShapes`; `01`/`05` and `02`/`04` are mirror siblings. Related families in `shapes.xml`: `cube7mRound*`, `cubeHalf7mRound*`, `cube5mRound*`, `cube5mArch02..05` (arched sections in `perishton_tunnel_*`), catwalk variants, and the small square `3mTunnel*` set (`part_tunnel_corner`). Plan: a "large round bore" profile (7 m) lined cell by cell with the right shape and rotation around the circle, in the same materials as frames. Still to do: read the ring layout (which facet and rotation per cell) from the `.tts` block data (format not decoded yet) or fit it from the meshes; corners and slopes unsolved (see best-fit corners).
- [ ] **Custom lining shapes from Blender (idea 2026-11-25):** vanilla shapes are just 1x1x1 m cubes with modified faces, so we can build our own for every bore size (3x3, 3x4, 5x3, 5x4, later round and larger). Plan: a Python script run through Blender (headless) that builds a solid block of the profile's cells, boolean-cuts the tunnel cross-section out of it, and exports the pieces (wall, ceiling, corner, floor, portal/transition) as FBX/meshes. To verify before committing to it: how a mod adds new shapes and models (vanilla points `shapes.xml` at models in its own bundle; a mod most likely needs its meshes packed into a Unity asset bundle, which means a Unity project and the matching Unity 2022.3 version), collision/UV/vertex-colour requirements of the shape system, and the stability/material settings for a new shape block. Fallback if custom meshes are too heavy: the vanilla shape families above.
- [x] Lining trailer, slice 1 (built 2026-11-25, untested): window setting "Tunnel" (none / cobblestone / concrete), carrier only. Every metre bored queues a lining order 2 cells behind the machine: solid rock touching the bore square by a face (walls, ceiling, floor) becomes a lining cube, paid per cell from carrier storage (waits when out). Works on any heading. Not yet: entrance/exit portals, larger shapes (arch/round), cells reserved for hallways before a shaft exists (shaft hallways are carved later through the lining).
- [x] (superseded by the smoothing lookup table) Diagonal wedge smoothing (built 2026-11-25, untested): each inside corner of the staircase wall on a lined diagonal run gets a standard `ramp` turned on its side (its triangle lies in the floor plan, so it is a vertical 45-degree half cube), hypotenuse along the heading. Idea from the user; `cubeHalfCorner` is an L-shaped three-quarter block and `tbm findprism` found nothing else. Rotation fitted from the mesh (log "Frame fit: wedge"). Only with Tunnel lining on.
- [x] (superseded by the smoothing lookup table) Slope ramps (built 2026-11-25, untested): on a lined cardinal run, each inside corner of the vertical staircase (floor and ceiling steps where a slope changes elevation) gets a standard `ramp` with its solid corner in the corner, so the step becomes a 45 degree face; a corner is an air cell with rock on one vertical side, rock ahead or behind, and open space diagonally past it. Fitted from the mesh (log "Frame fit: ramp"). Later: flattened-edge / beveled blocks for rounder finishes, ramps on diagonal slopes.
- [x] **Smoothing lookup table, version 1 (built 2026-11-25, untested):** one generic pass replaces the special-case wedge and slope-ramp code. Each air cell of the bore is read through its 26 neighbours (a 26-bit solid mask) and looked up in a lazily filled table of 12 templates (3 extrusion axes x 4 corner orientations of a ramp). A cell is an inside corner of a staircase when neighbours a, b and a+b are solid, the cells opposite a and b are open, and the staircase continues (a-b or b-a open; flat walls and floors fail, so straight tunnels stay untouched). It gets a standard `ramp` with its solid corner in that corner, rotation fitted from the real mesh (log "Frame fit: smoothing template"). Covers diagonal walls, curve stair-steps (1:1 chamfers), slope floors and ceilings, diagonal slopes. Window "Tunnel" has 3 values: none, cobblestone, concrete (lined and smoothed; the smooth-only modes were removed 2026-11-25 as confusing, so unlined rock is not smoothed). A 3-wide bore loses up to 0.5 m at each smoothed corner (accepted). Next: low-angle shapes (`rampSplit*`) for shallow curves, inside/outside corner ramps where two staircases meet, beveled cubes for soft bore edges.
- [ ] Beveled bore edges: DISABLED 2026-11-25 (`BevelEdges = false`; the "Edges" window row was removed; the job flag stays for later). Play-test: a 1 m ramp in each floor-wall and wall-ceiling edge of a 3 to 5 m bore makes chunky slabs, piles up on curves and slopes and leaves loose triangle ends. Needs smaller shapes (custom half-height or quarter-size bevels, Blender pipeline). Staircase smoothing (diagonals, curves, slopes) stays on. Also: lined tunnels (Tunnel cobblestone / concrete) skip timber frames; smooth-only modes still place them.
- [ ] **Lining trailer (idea 2026-11-25):** the full tunnel lining is a separate component added to the primary TBM, not a setting on it. It trails behind the machine and lines the tunnel as it goes, including a portal at the entrance when the TBM drives from flat ground into a hillside; when the TBM stops at a slope exit, the trailer lines that opening as the exit portal (like the tunnel transition parts in Navezgane, `part_highway_transition`). Starts at 3x3 but is meant to scale to larger profiles. Needs: component slot/attachment on the carrier, a portal builder for entrance and exit, and the shape lining above.
- [ ] **Bore size for Ashen Rails (decided 2026-11-25): 5 wide x 4 high.** Plan: add selectable bore sizes on the existing odd profile (3x3 now, 5x4 next, 3x4 also valid: one side of the train accessible). 5 wide keeps a centre column, so frames, torches, lining and doorways keep working; it leaves room for two tracks to pass with a block between them, or a 4-wide train centred with an even gap each side. 4 high lets wagons unpack at full height (the 3x3 tunnel only fits 2-high boxes). Even widths (off-centre profile) are dropped for now. Needs: height as a program/window setting, bore-size aware frames (posts at the wider walls, taller posts), torches, shaft doorways and hallways, ladders/lining unchanged.
- [x] Bore size selector (built 2026-11-25, untested): window row "Size" with 3 x 3, 3 x 4, 5 x 3, 5 x 4 (width x height), saved in the job (`size`) and sent over the network. Tunnels stamp the chosen profile; shafts stay 3x3 (also a manhole as the first segment). Frames put posts at the side walls and the beam across the whole top, taller with the height; torches hang on the wide walls; the cover check uses the height; shafts from a tunnel sit further out for a wider bore (hallway length counts from the tunnel wall, door position unchanged) and the frame exclusion box widens. Frame tally counts the real pieces per frame for the chosen size. Not done: ladders/lining are unchanged, lining trailer and diagonals not checked at 5 wide.
- [x] Shaft after a bend bores on (built 2026-11-25, untested): the hallway corridor (walls, floor, ceiling) of each candidate side is checked for open cells; auto side picks a clear side, and if every side runs into the open tunnel (right after a 90-degree bend) and the heading is cardinal, the tunnel is bored one more cell and checked again, up to 8 cells (`PathWalker.Nudge`). A forced side is nudged the same way; joining an existing shaft is never nudged. Frames/torches still only on straight cardinal runs; diagonal frames need best-fit pieces (open).
- [ ] Frames on diagonals: DISABLED 2026-11-25 (`DiagonalFrames = false` in BoringJobs.cs). Play-test of the 45-degree rotation approach (rotation slots 24-27) still left misaligned, gapped beams, because 1 m stock poles cannot span a diagonal band. Revisit with custom diagonal frame models (Blender shapes, see custom shapes entry); the builder code is kept.
- [x] Torches on diagonals (built 2026-11-25, untested): after 3 steps on one diagonal heading a due torch is queued; it is placed in the last open cell before the rock on the side being crossed and hung on the solid cardinal neighbour (a diagonal tunnel wall is a staircase), sliding up to 3 cells along the heading if the spot is taken. Frames on diagonals still open (need best-fit pieces).
- [x] Frames on diagonals (built 2026-11-25, play-test 1: pieces appeared but did not line up; reworked, untested): a diagonal tunnel is a band of cells across the heading. First version used horizontal elbows (all candidate shapes scored the same, 0.062, so an arbitrary tee won; `poleTwoWayCorner` is a true centred elbow but does not sit flush). Finding: the game has 32 rotation slots, **24-27 are 45/135/225/315 degrees about the vertical** (`BlockShapeNew.rotationsToQuats`), so a straight pole can lie diagonally. Now: a 45-degree beam in each cell across the band (fitted with 28 rotations) and a 45-degree corner over a cardinal post at each end. Known: beams are 1 m long on a 1.41 m diagonal pitch, so there are small gaps between them; true continuous diagonals or elbows flush to the ceiling would need custom shapes (see the Blender shapes idea).
- [ ] Ashen Rails soft dependency: detect `AshenRails`, look blocks up by name, read `AD2RailPlanner` first. A 90-degree curve needs the full 32-cell wedge cleared; prefer 45-degree pieces (see `Design.md`). Slope phase (2026-11-26, untested): a descent steps down first, then runs (the 1 m step half a run in); an ascent now runs first and steps up at the end of each run, so a tunnel has the same shape from either end for the rail slope pieces.

## Phase 6: model and animation
- [ ] Real machine model, spinning cutting head, animation.

## Open questions
- Saved programs: per console or per player.
- How rail-ready constraints are expressed in a program.
- Lid size (5x5 slab now vs a bare 3x3 cap).

## Decisions log
See `Design.md` ("Open questions" section) for the dated decisions: whole machine travels, no power until Phase 4, server-authoritative, stand-in console block `controlPanelBase01`, queue = list of segments, AFK-near-machine pause rule, persistence in our own save file, build order path -> persistence -> rich UI.
Added during 2c: shafts are 3x3 interior, square to the compass, ladder on the centre of the 3-wide back wall, lid flush with the surface, hatch above the ladder; lining as a final pass.

## Process notes
- Ask before anything outward-facing (pushes); local edits are fine.
- Test in game after each slice; record the result here.

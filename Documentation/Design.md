# Tunnel Boring Machine — Design (draft)

Target: 7 Days to Die V3.4 (b10), Unity 2022.3.62, Mono, net48 DLL mod + HarmonyX (game-provided).

## Vision
- Bore sizes 3x3 -> 5x5 -> 7x7; cutting-head tiers = dig speed vs. block hardness.
- Instruction-queue UI ("North: 1000m, Northeast: 500m, Down: 5 ...").
- Spinning cutting head removes blocks as it advances.
- Conveyor: rubble (vanilla harvest/destroy drops) to ground debris or attached storage.
- Optional auto-smelting (vanilla forge recipes).
- Higher tiers line walls with vanilla 3mTube*/3mTunnel* shapes (native 3x3; 5x5/7x7 need tiling).

## Phases
0. Scaffold (done): net48, refs, ModInfo, IModApi entry, deploy, git.
1. Proof of dig: custom console block (XML + Class), activation digs 3x3 x ~20 north, one slice/tick, server-side.
2. Programs, persistence and UI, in sub-phases (decided 2026-11-23):
   - 2a: path/profile/program model, stop conditions, pause-when-no-player-near, text programs (F1 `tbm` command + radial preset cycling). **Done, play-tested, pushed.**
   - 2b: persistence (own save file `TunnelBoringMod.jobs.txt` in the save-game dir, stable job IDs, event log in `tbm status`). **Done, play-tested, pushed.**
   - 2c (in progress; see `Roadmap.md`): XUi window with a draft segment editor and queue; manhole shafts added. Path preview, gauges and saved-program picker still to do.
3. Output to adjacent storage, ground overflow, multiplayer-safe.
4. Upgrades, recipes, progression, power/fuel.
5. Auto-smelt + lining.
6. Real model/animation (Unity 2022.3.62 asset bundles).

## Architecture principles
- Server-authoritative; block changes via the game's network-safe paths (e.g. SetBlocksRPC).
- Job state lives in persisted save data (our own file in the save-game dir), not in behaviour objects. A custom TileEntity is not practical: `TileEntityType` is a fixed enum.
- Three independent layers: **path** (`PathWalker`: centerline cells from a program), **profile** (`BoreProfile`: cross-section stamp), **lining/extras** (post-step passes: lining, rails, storage). Round/half-round finishes and rails plug into the last two without touching the path.
- Programs are text (`BoreProgram`): the same string is the save format, the network payload and the future UI's output.
- Directions are relative where possible (turns, F = forward) so saved programs are reusable anywhere; the start heading is the player's facing snapped to 45 degrees.
- Spread removal across ticks (7x7 = 49 blocks/slice); only the *new* cells of the stamp are processed each step.

> Status, backlog and test checklists live in `Roadmap.md`.

## Program syntax (Phase 2a)
Tokens separated by spaces, e.g. `N1000 NE500 D5 L90/8 F50 D1:4x*`.
- `N NE E SE S SW W NW` + metres or `*` (until stopped): absolute compass heading. `F` = keep heading. `U`/`D` + metres are no longer accepted (vertical shafts are manholes `M`/`MD`); slopes are `U`/`D1:<run>x<metres|*>` with run 8, 6, 4, 3, 2 or 1 only; climbing is limited to 1:3.
- `L`/`R` + `degrees/radius`: arc turn relative to the current heading (radius 3-64).
- `U`/`D` + `rise:run` + `x` + metres or `*`: slope along the current heading (fixed grades only: 1:8, 1:6, 1:4, 1:3, 1:2, 1:1; 1:1 is 45 degrees). Length counts horizontal metres.
- Nothing may follow an until-stopped (`*`) segment. Lengths are metric (a 10 m diagonal is about 7 cells each way).
- Stop conditions: program complete, bedrock block or y < 3, trader area / land claim (`World.CanPlaceBlockAt`), water ahead, console removed, job length cap (4000 m).
- **Pause rule (decided):** the machine runs only while a player is within 48 m of it; otherwise it pauses and resumes when a player returns. No chunk force-loading (`ChunkManager.AddChunkObserver` exists if ever wanted).
- Known limit: the profile is an axis-aligned box swept along the path, so diagonal tunnels come out wider (about 4 blocks across for a 3-wide bore). A true oriented/round profile comes with the finishes work.

## Ashen Rails integration (Phase 5, soft dependency)
Mod `AshenRails` v3.4.1.3 by Red_Torch_TV (assembly `AD2Railroads`, all blocks `ad2Rail*`). Detect with `ModManager.GetMod("AshenRails")`; look blocks up by name, never reference its DLL. Keep block names in a small adapter config.
- Track pieces are multi-blocks: straight 2x1x2, short 2x1x1, 90-degree curve 7x1x7, 45-degree curves/diagonals/offsets/switches/crossings. Ramps rise 1 over 4 / 6 / 8 blocks (`ad2RailTrackRamp4`, `ad2RailTrackRamp`, `ad2RailTrackRamp8`, plus `...Free` variants); ramps use a concrete subgrade (`RailSubgrade` = `concreteShapes:ramp6m0` / `ramp8m0`).
- Placement rules (public `AD2RailPlacement.CheckPiece`): cells free, not trader-protected, claim rights, solid level ground. A rail-ready program must use rail-compatible radii and slopes (steepest ramp is 1:4, about 14 degrees).
- Recipes: `ad2RailTrackVariantHelper` = 1 forged iron + 3 wood (workbench); ramp helper = 3 track helpers + 60 concrete mix. Source from the machine's storage in Phase 3+.
- Ashen Rails has a ~6000-line track planner (`AD2RailPlanner`); read it before writing our own rail layout.

## Lining shapes (Phase 5)
Vanilla shapes: `3mTunnelCenter` (+ Corner, Cross, Tee, Inside/Outside variants), `3mTubeCenter`/`3mTubeCorner`/`3mTubeCenterStraight`, `cube5mArch01-05`, `cube5mRound01-04`. 3 m shapes fit a 3x3 bore; the 5 m shapes suit 5x5. Rotation/orientation values still to be worked out.

## UI (Phase 2c) - XUi capabilities
Window layout is XML (mod `Config/XUi_InGame/windows.xml` + `xui.xml` appends) with C# controllers. Available: `XUiC_List`, `XUiC_TextInput`, `XUiC_SimpleButton`, `XUiC_ToggleButton`, combo boxes (`ComboBoxInt/Float/Enum/List/Bool`; stepper style, controller friendly), `XUiV_Texture` (takes a runtime `Texture2D`, so a side-profile / plan-view path preview and gauges can be drawn from code with no art assets), rotatable sprites for dials/compass. No ready-made free-drag slider: use stepper combo boxes. UI is client-only; it reads server-replicated state.

## Risks
- Chunk unloading at distance: handled by the pause rule (no force-loading).
- Protection: trader areas, land claims, bedrock, water, POIs.
- Diagonals stair-step on the voxel grid; lining probably straight runs only.

## Open questions
- DECIDED (2026-11-23): whole machine travels (console + machine move with the dig). Needs a moving entity or block-relocation logic.
- DECIDED: no power in early phases; revisit in Phase 4.
- DECIDED: dedicated-server/multiplayer support, server-authoritative from the start.
- DECIDED: stand-in console block is `controlPanelBase01`.
- DECIDED (2026-11-23): queue format = ordered list of segments; direction set = 8 compass + up/down (plus relative turns and slopes); jobs are saved; several saved programs per user/console to pick from.
- DECIDED: "unattended" means AFK near the machine, not far away: the machine pauses when no player is within range.
- DECIDED: build order = path/profile/program model first with a simple UI, then persistence, then the rich UI.
- Open: where saved programs live (per console vs per player); how rail-ready constraints are expressed in a program.

## Dev workflow
- `dotnet build 7DaysToDie-TunnelBoringMod` builds and deploys to `%APPDATA%\7DaysToDie\Mods\TunnelBoringMod\`
  (`-p:DeployMod=false` to skip, `-p:GamePath=...` to override install path).
- Launch via `7DaysToDie.exe` (not the EAC launcher). Check the log / F1 console for `[TunnelBoringMod]`.
- Mod content (ModInfo.xml, Config/*.xml, Resources/) lives in `7DaysToDie-TunnelBoringMod/Mod/`.
- **Sandbox launch:** `pwsh Scripts\launch-sandbox.ps1` starts the game in an isolated user-data folder (default `%USERPROFILE%\TbmSandbox`)
  and auto-loads that sandbox's last save. It uses the game's own launch arguments `-UserDataFolder=<dir>/`, `-quick-continue` (loads the
  last save via `<save>\gameOptions.sdf`; not passed until the sandbox has a save) and `-skipintro`. Mods load from `<dir>\Mods`, so the
  script junctions the deployed `TunnelBoringMod` and `FieldbookCore` folders (from `%APPDATA%\7DaysToDie\Mods`) into it; a normal build is
  picked up with no copy step. Options: `-Build` (run `dotnet build -c Release` first), `-NoContinue` (stop at the main menu),
  `-ExtraMods <folder>,...` (junction other mods, each folder holding `ModInfo.xml`), `-Sandbox <dir>`, `-Extra <game args>`.
  `-RunAutomation` is stubbed out in the retail build ("Disabled for this build type"), so quick-continue is the only auto-load.
  `-AutoSpawn` passes `-SkipSpawnButton=true` (a game pref the command line parser accepts), which skips the "Ready to spawn in the world?" dialog (verified 2026-12-11: spawned with no click, log shows `GamePref.SkipSpawnButton = True`).
  Play-tested by the user (2026-12-07).
- **Driving the game from outside (assistant play-testing, tried 2026-12-11).** `Scripts\drive-game.ps1` (dot-source it) wraps plain Win32 calls: `Focus-Game`, `Shot <name>` (window to `%TEMP%\<name>.png`, then read the image), `Run-Cmd '<console command>'` (F1, type, Enter, F1), `[A]::Tap/Down/Up <vk>`, `[A]::Move dx dy steps` (relative mouse, for mouse look), `Wait-Log`. The game window must be in the foreground; no hooking is needed.
  - **Works:** launch with `launch-sandbox.ps1 -AutoSpawn`, wait for `PlayerSpawnedInWorld` in the log; F1 console commands (our `tbm` lines come back in the log as `[TunnelBoringMod] console:`; vanilla commands such as `le` print nothing to the log); mouse look (400 counts is about 50 degrees; `tbm look` prints the heading and aimed block, so it measures the result); screenshots; absolute clicks on menu buttons (`SetCursorPos` in two steps, then `mouse_event`; the Spawn button worked); `teleport x y z`; Tab opens the inventory, I opens the Players tab.
  - **Gotchas:** `giveself <item>` drops the item on the ground; `giveself <item> 1 1 true` puts it in the bag. Dragging an item with synthetic clicks did not register; shift-click moves a stack from the bag to the hotbar (hold Shift with `[A]::Down(0x10)`). A left click with the carrier item held did not place it (cause unknown; the player's drone was hovering in front). Screenshots are large, so use log lines where they are enough.
  - **Not yet done:** a real dig. The sandbox world already holds carriers 486 (2758, 45, -3207) and 493 (1883, 28, -2894) from earlier digs; 486 reports `IDLE, FUEL 0%`. Still to try: fuel it, mount it, `tbm program ...`, open the panel with P, Start, then read `tbm status` and `tbm records`.

## Engine findings (from decompiled Assembly-CSharp, V3.4 b10)
Decompiled source lives outside the repo: `C:\Users\edwar\repo\_decompiled\Assembly-CSharp\` (ilspycmd; regenerate with `ilspycmd -p -o <dir> Assembly-CSharp.dll`).

- **Block class lookup:** `ReflectionHelpers.GetTypeWithPrefix("Block", name)` tries `Block<name>` then raw `<name>` via `Type.GetType`,
  so `<property name="Class" value="TunnelBoringMod.ShaftDigger, TunnelBoringMod"/>` -> class `TunnelBoringMod.BlockShaftDigger` (namespace required). No `[Preserve]` needed for mod types.
- **Activation:** `Block.OnBlockActivated(string cmd, World, pos, BlockValue, EntityPlayerLocal)` runs on the *client* that interacted.
  Commands come from `GetBlockActivationCommands`/`HasBlockActivationCommands`. Vanilla switches just call `SetBlockRPC` from there.
- **Client -> server:** define a `NetPackage` subclass in our assembly (read/write/ProcessPackage, `PackageDirection`).
  `NetPackageManager` finds subclasses in mod assemblies by `Type.Name` (via `ModManager.GetLoadedAssemblies`), so no manual registration;
  keep the class name unique. Must exist on both server and client (mod is required on both).
- **Block edits:** `World.SetBlocksRPC(List<BlockChangeInfo>)` applies locally and broadcasts (client sends to server). Call it on the server.
- **Server tick:** `ModEvents.GameUpdate` (per frame) / `UnityUpdate`; `Block.UpdateTick` (default rate 10) also available. Gate on `ConnectionManager.Instance.IsServer`.
- **Drops:** `SetBlocksRPC` alone does NOT drop items. Vanilla destruction goes through `Block.DamageBlock` -> `OnBlockDestroyedBy`;
  falling/tree code calls `block.DropItemsOnEvent(world, bv, EnumDropEvent.Destroy, prob, pos, randomOffset, lifetime, entityId, getSameItemIfNoneFound)`.
  Plan: for each block, call `DropItemsOnEvent(... Destroy ...)` (or collect `itemsDropped` for the conveyor), then `SetBlocksRPC` to Air.
- Still unverified: where `itemsDropped` ends up / whether it returns a list we can redirect into containers (Phase 3); terrain-density blocks need `SetBlockRPC(pos, bv, density)`.
- **Localization (3.4):** mods must ship `Config/Localization.csv` (`Localization.LoadPatchDictionaries` only reads `.csv`; `.txt` is silently ignored). Radial command labels use keys `blockcommand_<cmd>`.
- **Moving console:** the console block's position changes every step, so commands from a radial may carry a stale position; the server matches the nearest job (`BoringJobs.FindJobKey`). Phase 2 should give jobs stable IDs.

## Ashen Rails: curve clearance (findings, 2026-11-23)
- `ad2RailTrackCurve` (the 90-degree piece) is a 7x1x7 multiblock with an explicit footprint mask `MultiBlockLayer0 = XX,XXX,XXX,XXXX,XXXXXX,XXXXXXX,XXXXXXX` (32 cells). Vanilla multiblock placement needs *every* masked cell free, including the wedge on the inside of the bend that the rail never touches. That is why the inside corner has to be squared off before it will place.
- The newer 45-degree curves/offsets use `RailAutoCells=true`: the footprint is computed from the cells the rail actually crosses (sampled along the path +/-0.7 m, or `RailOwnedCells` with `RailOwnedHalfWidth`), so they need far less clearance.
- `AD2RailPlacement.CheckPiece` itself only checks the rail cells: y 1..253 and chunk loaded, cell air or replaceable, not trader-protected, claim rights, no collider (entities) on the cells, and the parent `CanPlaceBlockAt`. Ground rule: every rail cell needs a full-top solid block directly below (`HasFullTop`: terrain or solid cube); ramps need matching support shapes; `RailSupportAny` pieces also accept air with solid two below.
- Implication for a rail-ready bore: a 90-degree turn must clear the full 7x7 wedge (plus floor support under rail cells), not just the 3-wide tunnel; prefer 45-degree curves (auto cells) where possible.
- Checked against the 3.4.1.3 "Hotfix RailColliders" DLL (decompiled to `_decompiled/AD2Railroads_hotfix`; the earlier `AD2Railroads` folder is the 3.3.4.0 DLL). The only difference is one added line in `BlockAD2RailTrack` (collider child gets a `RootTransformRefParent`), so placement and clearance rules are unchanged. The hotfix ships only the DLL; block XML still comes from the 3.3.4.0 mod folder in Vortex.

## Stale falls: placed blocks collapsing (found 2026-12-22, game 3.5.0)

`StabilityCalculator.BlockRemovedAt` puts the emptied cell, and cells that lost their support with it, on `queueStabilityEmpty`; a coroutine works through the list later and `physicsIsolation` adds each listed cell to the falling set without looking at it again. A block placed there in between falls even at stability 15. Measured with `tbm rings`: 155 ring blocks fell out of one batch that removed and placed together (all stability 15 right after placing, all columns on solid ground); with `StaleFalls.Cancel` straight after `SetBlocksRPC` (strikes placed cells with stability above 0 off the list) none fell and 288 entries were cancelled. Only `RingTest.cs` calls it so far. Probably, not verified, the cause of collapses at tunnel entrances and exits and in the earlier cap problems: `BoringJobs.Apply` is the place to try it.

## Manhole shafts (added during 2c, 2026-11-23)
- Tokens: `M` / `MU` up, `MD` down, metres or `*` (`M*` to the surface, `MD*` to the bedrock layer). Segments of kind Go with `GoDir.Manhole` / `GoDir.ManholeDown`.
- Manhole options, after the length, each optional and in any order: `:L` / `:R` / `:A` side of the tunnel (auto picks the side with more rock, and joins a shaft that is already there), `:<3-24>` metres of hallway between the tunnel and the shaft (default and minimum 3), `:s` / `:s` / `:c` / `:-` lining stone (cobblestone) / concrete / none, `:dw` / `:di` / `:ds` a wood / iron / steel (vault) door at the tunnel end of the hallway (10 wood or 10 forged iron, or a door item; the hallway is also lined when the shaft is) (default: the window Lining setting). Example: `M*:L:10:s`. The shaft centre sits hallway + 4 cells from the tunnel axis; frames and torches keep 3 cells clear of the hallway.
- Shape: 3x3 interior, square to N/E/S/W (local frame: `u` toward the back wall = tunnel heading snapped to a cardinal, `l` across). Console at the centre, ladder at `(0,1)` = middle of the 3-wide back wall, one-block lining ring (5x5 outside), lined floor, lid.
- Digging is a plain vertical 3x3 bore with the ladder placed as it goes. **Lining is a final pass, bottom to top** (`FinishShaft`): placing lining under blocks that already stand makes the stability system re-run upward and collapse the top row. Own block `tbmLining` has `StabilityFull`.
- Console support: the machine rides on one terrain voxel (terrain is exempt from structural stability); level / sloped moves get a terrain floor across the bore width where the floor would be air.
- Terrain is a density field: placing a block with the plain `BlockChangeInfo(pos, bv)` constructor leaves the old rock density, which bulges into the cell. Always pass `MarchingCubes.DensityAir` when placing blocks over rock.
- `World.GetHeight(x, z)` is the layer of the topmost non-air block (Chunk.RecalcHeightAt; plants, grass and trees count). `GroundTop` walks down to the first terrain / solid-cube block; the cover layer is `GroundTop` of the shaft's centre column + 1 (the hatch sits on top of the ground; the ladder reaches the layer under it). Ring lining is only placed on solid ground cells, never on plants.
- Ladder rotation follows vanilla `TowardsPlacerInverted`: the ladder faces its placer (0 faces +Z, 1 +X, 2 -Z, 3 -X). `tbm ladder <n>` adds a calibration offset.
- Continuing from an existing box: a new shaft inherits the side of an existing ladder next to the console; the final pass fills ladder gaps and adds platforms (floor except the ladder cell) at every layer where a doorway opens into the shaft.
- Lining `tbmLining` and ladders/hatch (`ladderSteel`, `manholeHatch`) are free for now; costs come with storage (Phase 3/4).

## Project records, naming and chainage (draft, 2026-11-27, nothing built yet)
Engineers name and locate tunnel works by project, alignment and chainage, not by raw coordinates. The mod should keep the same records so that history, the route map, the survey, maintenance and undo all talk about the same things.

### Principles
- **Chainage is the address, coordinates are derived.** A position along a tunnel is the distance travelled along the alignment (`0+450` = 450 m from the start, written km+m). It stays valid if the world position of a cell is corrected, and it is what people say ("the lining is cracked at 0+450"). World coordinates are kept alongside as an index for lookup and for the map.
- **IDs are structured, not random.** A random generator is for names people remember, never for identifiers.
- **A program is an alignment.** The program text already is an ordered list of legs, turns and slopes that the walker turns into cells. A *design* (the preset) is the alignment as planned. An *as-built record* is what was actually dug: when, which carrier, which settings, which cells, where it stopped. The History tab is the start of the as-built record.

### Record hierarchy
| Record | What it is | Identifier example |
|---|---|---|
| Project | A named piece of work spanning one or more alignments, per save game | name `Old Kemaru Tunnel`, code `OKT` |
| Alignment | One route from a start to an end, usually one program run (or a chain of runs on one carrier) | `OKT-A`, `OKT-B` |
| Section | One program segment (a leg, turn or slope) with a chainage range | `OKT-A-S012`, `0+120 to 0+180` |
| Asset | A thing the machine placed: lining ring, rail piece, torch, manhole shaft, support frame | section id plus chainage, e.g. `OKT-A-S012@0+145 torch` |

- **Names.** Only projects get a generated name (the county-style recipe in `PresetNames.cs`, see below). The player can rename it. The project code is the initials, made unique per save.
- **Section numbers** run in the order the sections were dug and are never reused, so an id keeps its meaning after an undo (an undone section is marked void, not renumbered).
- **Station marks.** A section stores its start and end chainage, its start and end cell, its heading, grade and turn data. A manhole is a spur: its own section on a branch alignment that starts at the chainage where it leaves the main line.

### What gets saved, and where
- Per save game, in the save folder next to `TunnelBoringMod.carry.txt`: the project list, alignments, sections and a chainage-to-cell index (one entry per station mark every 10 m plus every section start and end; cells in between are recomputed by walking the stored section geometry). Assets are not stored one by one: they are found by walking the section at its stored geometry and the lining and rail rules.
- Per player, in the user data folder next to the presets: designs (presets). A preset can be started as a new alignment in any project.
- Format: plain text lines, tab separated, versioned by a first line, like the carry and preset files, so it can be read and repaired by hand.
- Multiplayer: the server owns the records. Clients get them in the same way as the history, through the existing network packets, read-only.

### What it enables
- Route map and survey: the plan and profile views are drawn from alignments and sections, labelled with chainage and section ids (see the roadmap items for the map).
- History and undo by section or alignment, not only by program.
- Maintenance: the machine, or a handheld controller, can go to `0+450` and repair or relight a section.
- Cost and supply reports per section and per project.
- Hand-offs between machines and later vehicles (rail layers, loaders) by section.

### Name generation
- The game names counties from a seed with `WorldGenerationEngineFinal.RandomCountyNameGenerator`: an optional direction (Old, New, North, East, South, West), three or four consonant and vowel syllables, then a place word. It reseeds the shared random generator that other systems use, so `PresetNames.cs` runs the same recipe on a private generator, with tunnel place words instead of County and Valley.
- Open: move the prefix, syllable and place-word tables into a data file so they can be changed or localised without rebuilding (the idea of mapping each vanilla piece to our own table). The seed for a project name should come from the project (its first alignment text and the save name), so the same project always gets the same name.
- Open: whether a project should also carry the game's county name for the place it was started in.

### Status (2026-11-27)
First slice built: projects, alignments and sections with chainage, saved per save game, shown on the history rows and listed by `tbm records` (see the roadmap entry). Open questions below still stand: chainage across turns is counted in steps (one per cell, as the program lengths are), a hand-moved carrier starts a new alignment unless it is within three cells of where the last program ended, and the chainage of a partial undo is trimmed rather than renumbered.

### Open questions
- Chainage across turns: measure along the centreline (arc length) as engineers do. Manholes and multi-carrier jobs need a rule for which alignment owns a cell.
- Where an as-built record ends when the carrier is moved by hand between programs: a new alignment, or a gap in the chainage.
- How much to keep: a long-lived save could collect many thousands of sections, so records of fully lined, long-finished sections may be summarised.
- Naming of the other record kinds (alignments, sections, assets) by the player: free text names on top of the ids, or ids only.

## Route map and survey (draft, 2026-11-28; the map is now built on the game's own map, see "Route map on the game's map" below, which supersedes the rendering and window parts of this section)
An engineer's view of the works: where each alignment runs, how it climbs and how much rock is above it. It answers different questions from the game's M map (the world), so it does **not** replace the M key (which would clash with other map mods). It is a mod window opened from the console, later also from the handheld laptop; a key binding to open it can be added without redesign.

### Views
- **Plan (top-down).** North up. Each alignment is a line coloured by project and labelled with its route letter; ticks every 10 m of chainage, labels every 50 m. Section boundaries are cross-ticks; undone or void work is faint and dashed. Markers: carriers (arrow), the player (dot), manholes, the work order in progress highlighted.
- **Profile (long section).** Chainage along the horizontal axis, elevation up. Draws the ground surface above the route (sampled live from the world), the tunnel floor and roof, the grade in percent per section, and the cover (rock above the roof; thin cover is flagged). It follows the selected alignment, so bends do not distort it.
- **Linked.** Selecting a chainage in either view selects it in the other and shows the section, its work order, length and materials.
- **Scope.** Whole project, or one alignment. Pan and zoom; zoom to fit.

### Survey: dry-run preview (first version)
The current program is walked offline with the existing `PathWalker` (no digging, no cost) from the carrier's position and heading, and drawn as a ghost line in both views, with estimated length, climb, where it breaks out of the ground and estimated materials. Collision with existing tunnels or unbreakable blocks is not simulated at first (it can be, by testing the walked cells against the world). Click-to-place waypoints that write a program are a later step.

### Rendering
`XUiV_Texture` has a public `Texture` setter, so the window owns a `Texture2D` (point filtered, around 600x300) painted from code: grid, lines, ticks, markers. Text labels are normal XUi labels laid over it, not drawn into the texture. The picture is repainted only when the data or the view changes, never per frame. A spike (a test image in the Records tab, 2026-11-28) confirmed that XUi shows a runtime texture, with the origin at the bottom-left; the spike was removed again.

### Data
- Plan and profile come from the per-metre trails of the work orders, but the history can be cleared and the records outlive it, so each **section stores a compact polyline** (cell per metre, run-length coded for straight legs) in `TunnelBoringMod.records.txt`. This is a version bump of that file; old files load with no geometry (drawn as a straight line between the section's start and end cells).
- Terrain height along the route is sampled when drawing, not saved.
- Host and single player draw from the server records; remote clients wait on the same network read-only copy planned for the history.

### Open questions
- Window or seventh tab: leaning to a separate, larger window opened from the Records tab and the console.
- Chainage is still counted in steps; the plan view may show a small mismatch with metres on diagonals until arc length is used.
- How much of a long project to keep drawn: simplify or merge old fully lined sections when zoomed out.

## Route map on the game's map (revised 2026-11-28)
The first idea (our own map window, then a pane in the Records tab) was dropped: it was cramped and needed hand-built pan, zoom, keyboard, mouse and controller input. The game's own map (the M key) already has all of that, plus waypoints, so the route map lives on it.

### Built
- **Route layer** (`RouteMap.cs`, built 2026-11-28, verified on screen): one transparent texture under the map's icons, drawn from the project records (every section's bored cells), kept in step with the map's pan and zoom through a Harmony postfix on `XUiC_MapArea.Update`. The world-to-screen mapping is the map's own (`(x - mapMiddlePosPixel.x) * 2.1190476 / zoomScale + cTexMiddle.x`; the game's `worldPosToScreenPos` is private, its inputs are public). Line weight follows the zoom; chainage marks every 10 m and larger every 50 m; green squares at route starts; undone work is dim and dashed; sections recorded before the polylines are a dashed straight guess. The Records tab has a MAP button that closes the laptop and opens the map centred on the selected project and zoomed to fit. Host and single player only, as the records are.

### Planning pins (to do)
- A pin is a normal saved game waypoint named `TBM 1`, `TBM 2`, ... in order, with a TBM icon. They show in the player's waypoint list (rename, delete, compass tracking and sharing come free). The game allows one *quick* waypoint but any number of saved ones.
- **Menu entries:** the right-click (keyboard) or A (controller) popup on the map, `mapAreaSetWaypoint` in the game's `windows.xml`, is a two-row list wired only to its first two children. A mod patch can append rows and enlarge the window; a Harmony postfix on `XUiC_MapPopupList.Init` attaches our handlers. Planned entries: **TBM PIN** (adds the next pin of the working route at the clicked spot, no icon picker, no name dialog; the click position comes from the map's screen-to-world mapping, as `OnWaypointCreated` does) and **TBM CLEAR PINS**. Guard against a game update that reorders that window.
- **Icon:** mods can ship UI sprites (`ModManager` loads a mod's `UIAtlases` folder); to be tested. Fallback: an existing game symbol.
- **Data popups:** the map already finds the nearest nav object under the cursor (`closestMouseOverNavObject`, 20 px, also for the controller cursor) and enlarges its icon. A new small window and controller (`XUiC_TbmPinInfo`) shows the pin's facts next to it when it is one of ours (number and role, bearing and distance to the next pin, grade, ground height, cover, estimated materials). Over a route line the map has no hit test, so we add one (a lookup of the recorded cells near the cursor): chainage, section, work order, ground depth. A left click on one of our pins opens the detail popup instead of toggling its compass visibility (a prefix patch for our pins only).
- Multiplayer: waypoints are per player; the records and survey live on the host. A client's pins need to reach the host (later).

### Profile view by map mode (to do)
- **Idea (from the player):** use the map itself for the side view. A toggle (menu entry, later a key) saves the map position and moves the view to a blank corner of the world map where our profile image sits on an opaque background. Along the image, east is chainage and north is elevation, so panning, scroll and controller zoom, and the keyboard keys all work with no input code of our own. Switching back restores the plan view.
- The map scales both axes equally, so the image stretches the vertical axis (vertical exaggeration, to be tuned, about 4 times, adjustable, labelled).
- The coordinate readout would show nonsense there; patch it to show chainage and elevation under the cursor.
- **Fog of war:** reveal only what is known (dug stretches, surveyed stretches of proposed routes); the rest stays fogged.
- **Data:** the world heightmap is on disk as `dtm.raw` (16 bit, width times height values; the game converts a value to metres with `255 / 65535`) and in memory through `World.GetHeightAt(x, z)`, which reads the terrain generator and needs no loaded chunk. It is the natural terrain: player digging, building and the levelling under points of interest are not in it, so loaded chunks use the real surface (`GetHeight`) and the heightmap fills in elsewhere. The bedrock layer is a fixed line (the mod already stays above y=3). Ore, water and caves need real voxel sampling: that is the survey, where chunks must load.
- **Linked plan and profile** (a marker moving in both views) is not possible in this mode, since only one is shown; a later strip could do it at the cost of our own input handling.
- To verify: that the chosen corner is blank and unclamped on a normal world, and the feel of pan and zoom there.

### Survey and the three routes (later)
From two endpoints (pins) the survey proposes up to three routes (fastest, most minerals, safest or cheapest, as in the roadmap), each drawn in its own colour on the map and as its own line in the profile, with the program written for the one chosen. The dry-run preview (walking the program offline with `PathWalker`) draws a ghost line in the plan layer.

## Plans, task nodes and the three proposals (draft, 2026-11-29, nothing built yet)

**Plan.** A plan lives in the project records beside alignments and sections: id, project, name, status (draft, chosen, bored), the carrier's tunnel size, a start and an end, and the chosen proposal. The start and end are real waypoints (`<plan> START`, `<plan> END`, saved waypoints, as the pins are today). Everything between them is drawn by this mod and is not a waypoint.

**Task nodes.** A plan is a program for the carrier, so a plan's nodes are the ends of its program's segments (a go, a slope, a turn, a manhole), found by walking the program with `PathWalker`, the same walk the ghost route does. Each node is a small square on the map layer and on the profile, with the segment it ends and its chainage, shown in the cursor readout when hovered. Nothing is added to the waypoint list. Editing (moving a node, changing a depth) is held back until the rules for it are written (see the Roadmap entry on adjusting a plan within the machine's rules); the first version shows the nodes and lets a proposal be chosen.

**Generating a proposal.** From a start (position, level, heading) and an end (position, optionally a level), search for a program that gets from one to the other:
- Moves are whole segments the machine can bore: a straight run (level), a slope (1:run, length a multiple of run), a turn (radius, angle), a manhole where the level must change faster than the slopes allow. Headings stay in eighths of the compass.
- State is position and heading and level on a coarse grid; the search is an A* or a Dijkstra over those moves, bounded to the area around the straight line, with the cost set by the proposal.
- The result is program text under the 32 segment limit (longer plans split into chained programs), shown as the ghost and as a profile before it is chosen.
- Terrain comes from the world heightmap (cover over the roof, where a climb must stop, how deep a dive may go). Ore, water, caves and rock type need the voxels: readable only in loaded chunks, so the first version uses the heightmap alone and the voxel survey comes after it (a pre-scan that loads chunks as it goes).

**The three proposals.** The same search with three costs:
- Fastest: least metres and fewest turns, grades as steep as the machine may climb and dive, keeping the rock cover minimum.
- Most minerals: as fastest, with a credit for ore along the way (needs the voxel survey, so not in the first version; until then it is offered as a deeper route with more rock cover, which is where ore tends to be).
- Safest or cheapest: least steep, greatest cover, least water and cave (again needs the survey), fewest manholes and turns, so least supplies.
Each is shown in the plan and the profile in its own colour, with length, time at the carrier's speed, supplies and the least cover; the player chooses one and it becomes the plan's program.

**Built in slices.**
1. The plan record, the start and end pins, and the nodes drawn from a program (the program may be one the player wrote).
2. Generation with the heightmap only: the fastest proposal, then the safest.
3. The chosen proposal into the carrier's queue.
4. The voxel survey, the minerals proposal, and the survey strip chart.
5. Editing within the rules.

**Decisions (2026-11-29).**
- The first version has no voxel survey: proposals use the heightmap only.
- **Long plans** are split automatically into legs, never refused and never warned about for length alone. The plan is one object; its program is cut into legs of about 24 segments (under the limit of 32) at natural breaks, the end of a level run or a turn, never inside a slope. Leg ends are drawn as a different square. The carrier carries on from where the last leg ended (the carry-over it already has), so each leg is loaded as the one before finishes. Warnings are kept for real problems: thin cover, a breakout, short supplies.
- **The survey as a flight (later).** Ordering a survey takes the player along the route on a bird's-eye view that replaces the normal HUD, which also loads the chunks along the way (the game loads chunks around the player, not around a camera, so the player is what moves). Cancelling returns the player to where they were and ends the survey: no results, or the partial results of the strips already read. While it flies the player must be held safe (no damage, no input, nothing attacking), and on a server it moves a real player, so it needs the host's care. This gives the voxel data the minerals and safest proposals need.

## UI arrangement (sketch, 2026-12-01)

Three places, each with one job, so nothing is hunted for in the console or in the wrong menu.

- **The laptop** (held item; raises into view like the map) is home for everything the player has deployed or planned. Tabs: **Plans** (list, new, route, survey, use), **Carriers** (every carrier: status, start, stop, resume, queue; the carrier's own panel opens from here), **Drones** (every drone: follow, stay, survey, **view** with its minimap and a first/third person switch), **Surveys** (cards with ore counts by kind, a legend, age), **Settings** (the toggles now in the console: survey by drone or by player, cost on or off, drone view size). A search box and a list of every deployed object sit at the top of the tab bar; selecting one jumps to its tab.
- **The carrier panel** (P or X on a carrier, or its map button) is for that one machine: route, machine, supplies, presets, history. Projects and their records are in the laptop's Projects app (the carrier panel's Records tab was removed 2026-12-11). It does not hold plans or drones.
- **The map menu** (right click or A) is for map actions only, and only the ones that apply now: top or side view; new plan or plan end; plan route; survey or cancel survey; use route; next route; clear pins. Side view rows are not offered in the top view; survey becomes cancel while one flies.
- **The M key** is the game's own map. The mod's map layer shows only from the laptop or a carrier's panel.
- **Corner text** is small and in fixed corners (plan label top left, survey card top right, hover readout bottom), one card per corner, with padding, never overlapping.
- **Drone view** is a window (draggable, remembers its place) with a title bar holding icons: first/third person, minimap on/off, zoom, close. Opened from the Drones tab, a key, or an icon on the map.

Build order: map menu (dynamic rows), corner text and ore kinds, drone view icons and openers, then the laptop tabs and settings.
